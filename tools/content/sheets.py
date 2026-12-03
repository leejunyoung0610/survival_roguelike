#!/usr/bin/env python3
"""
Spreadsheet ⇄ game JSON for cards and strings (기획서 19-3).

Writers work in one spreadsheet (Google Sheets / Excel) with tabs — cards, choices, strings, and for perspective
cards (기획서 0-3) modes and outcomes — and short notation in condition/effect cells. This tool turns it into cards/<pack>.json + strings/<lang>.json, refuses to
write anything when a row is wrong (tab + row + column in every message), and then runs tools/validate.py on the
result before copying it into the game.

  python3 tools/content/sheets.py export content/sheets            # game JSON → CSV tabs (bootstrap / review)
  python3 tools/content/sheets.py build  content/sheets            # CSV tabs → validate → game JSON
  python3 tools/content/sheets.py build  content/cards.xlsx        # same, from an .xlsx with the three tabs
  python3 tools/content/sheets.py build  content/sheets --check    # validate only, write nothing
  python3 tools/content/sheets.py roundtrip                        # export → build into a temp dir → compare
  python3 tools/content/sheets.py verify content/sheets            # fail if the game JSON is stale vs the sheet
  python3 tools/content/sheets.py xlsx   content/cards.xlsx        # game JSON → one workbook for writers

Short notation (cells; `;` separates terms, `|` separates alternatives; a cell starting with { or [ is raw JSON):

  conditions   affection>=40   money>=20000   counter.date>=2   item.ring>=2   item:letter_set
               week:1-2  week:3   stage:some   her.situation=grad   her.mine=late|phone
               routine.night_call=daily|alt   flag:x  !flag:x   memory:x  !memory:x   trait:x
               lastAction:date   lastPlace:restaurant   lastPlace:cafe|movie   beatDone:first_date
               fact:said_whatever  !fact:x  fact.put_off_her>=2   impression:x   weather:rain|checked|umbrella
               weather.chance>=30
               any(flag:a; flag:b)   all(...)   not(flag:x)        — several terms in a cell = all of them
  effects      affection+5  money-30000  tension+1   setFlag:x  clearFlag:x|y   remember:x  remember:x@permanent
               forget:x   addItem:ring  addItem:ring*2   useItem:x   schedule:c12_card@2   setRoutine:night_call=daily
               addTrait:x   incr:boss_annoyed   incr:k+3   setCounter:k=2   fx:hearts   haptic:pop   reply:key
               date:cafe   ending:friend_zone   endingCheck   fact:went_out_at_bday   impression:takes_plans_lightly
  affectionBy  contact.frequent+2; personality.tsundere-1
  statMods     affection*0.1; looks*0.05

Perspective cards: `modes` tab = card, mode, weight, requires, mods ("her.sensitive=loyalty *3; fact.put_off_her>=2 *1.5"),
face (her expression cue), plain (true = nothing rides on it), note. `outcomes` tab = card, mode, no (choice number),
if (optional; several rows for one mode × choice are checked top to bottom), tier (worse | mend | turn | plain),
effects, reply. The choice's own `effects` column is applied first whatever the perspective; `stance` (her | keep | own)
tells the simulator's strategies which way an answer leans.
"""
import csv
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from collections import OrderedDict

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
DATA = os.path.join(ROOT, "unity", "Assets", "StreamingAssets", "data")

CARD_COLS = ["pack", "id", "category", "stage", "tone", "speaker", "scene", "pool", "repeatable", "source",
             "trigger", "weight", "cooldown", "chance", "onShow", "text", "text_key", "variants", "observe",
             "topics", "tier", "extra"]
CHOICE_COLS = ["card", "no", "type", "label", "label_key", "requires", "effects", "dc", "mods", "statMods", "critMargin",
               "onSuccess", "onFail", "onCrit", "onCritFail", "affectionBy", "love", "mine", "reply", "reply_key",
               "minigame", "answer", "branches", "stance", "extra"]
STRING_COLS = ["key", "ko", "note"]
# Perspective cards (docs: 기획서 0-3). One row per perspective, and one row per perspective × choice outcome
# (several rows with an "if" for the same perspective × choice = branches checked top to bottom).
MODE_COLS = ["card", "mode", "weight", "requires", "mods", "face", "plain", "note"]
OUTCOME_COLS = ["card", "mode", "no", "if", "tier", "effects", "reply", "reply_key", "note"]
TIERS = ("worse", "mend", "turn", "plain")

CARD_KNOWN = {"id", "schema", "category", "stage", "tone", "speaker", "scene", "pool", "repeatable", "source", "trigger",
              "onShow", "text", "variants", "observe", "choices", "topics", "tier", "modes"}
CHOICE_KNOWN = {"label", "type", "requires", "effects", "dc", "mods", "statMods", "critMargin", "onSuccess", "onFail",
                "onCrit", "onCritFail", "affectionBy", "love", "mine", "reply", "minigame", "answer", "branches",
                "stance", "byMode"}
TRIGGER_META = ("weight", "cooldown", "chance")
OPS = [(">=", "gte"), ("<=", "lte"), ("!=", "ne"), ("==", "eq"), (">", "gt"), ("<", "lt")]
OP_SYM = {v: k for k, v in OPS}


class SheetError(Exception):
    pass


# ============================================================ notation: parse

def split_top(s, sep=";"):
    """Split on `sep` outside parentheses/brackets/braces/quotes."""
    out, depth, cur, q = [], 0, [], None
    for ch in s:
        if q:
            cur.append(ch)
            if ch == q:
                q = None
            continue
        if ch in "\"'":
            q = ch
        elif ch in "([{":
            depth += 1
        elif ch in ")]}":
            depth -= 1
        if ch == sep and depth == 0:
            out.append("".join(cur).strip())
            cur = []
        else:
            cur.append(ch)
    if "".join(cur).strip():
        out.append("".join(cur).strip())
    return [x for x in out if x]


def num(s):
    s = s.strip()
    if re.fullmatch(r"[+-]?\d+", s):
        return int(s)
    if re.fullmatch(r"[+-]?\d*\.\d+", s):
        return float(s)
    raise SheetError(f"'{s}' is not a number")


def alts(s):
    parts = [p.strip() for p in s.split("|") if p.strip()]
    return parts


def parse_cond_term(t, stats):
    t = t.strip()
    if t.startswith("{") or t.startswith("["):
        return json.loads(t)
    m = re.fullmatch(r"(all|any|not)\((.*)\)", t, re.S)
    if m:
        inner = [parse_cond_term(x, stats) for x in split_top(m.group(2))]
        if m.group(1) == "not":
            if len(inner) != 1:
                raise SheetError("not(...) takes one term")
            return {"not": inner[0]}
        return {m.group(1): inner}
    neg = t.startswith("!")
    body = t[1:] if neg else t
    m = re.fullmatch(r"(flag|memory):(.+)", body)
    if m:
        key = ("not" + m.group(1)[0].upper() + m.group(1)[1:]) if neg else m.group(1)
        return {key: m.group(2).strip()}
    m = re.fullmatch(r"(fact|impression|weather):([\w.]+)", body)
    if m:
        leaf = {m.group(1): m.group(2)}
        return {"not": leaf} if neg else leaf
    if neg:
        raise SheetError(f"'!' only works with flag:/memory:/fact:/impression:/weather: (got '{t}')")
    m = re.fullmatch(r"week:(\d+)(?:-(\d+))?", t)
    if m:
        return {"week": [int(m.group(1)), int(m.group(2))]} if m.group(2) else {"week": int(m.group(1))}
    m = re.fullmatch(r"(her|routine)\.(\w+)=(.+)", t)
    if m:
        vals = alts(m.group(3))
        return {m.group(1): m.group(2), "is": vals[0]} if len(vals) == 1 else {m.group(1): m.group(2), "in": vals}
    m = re.fullmatch(r"lastPlace:(.+)", t)
    if m:
        vals = alts(m.group(1))
        return {"lastPlace": vals[0]} if len(vals) == 1 else {"lastPlace": "any", "in": vals}
    m = re.fullmatch(r"stage:(.+)", t)
    if m:
        vals = alts(m.group(1))
        return {"stage": vals[0] if len(vals) == 1 else vals}
    m = re.fullmatch(r"(item|trait|lastAction|beatDone):([\w.]+)", t)
    if m:
        return {m.group(1): m.group(2)}
    for sym, op in OPS:
        if sym in t:
            left, right = t.split(sym, 1)
            left = left.strip()
            val = num(right)
            if left.startswith("counter."):
                return {"counter": left[len("counter."):], op: val}
            if left.startswith("item."):
                return {"item": left[len("item."):], op: val}
            for pre in ("fact", "impression"):
                if left.startswith(pre + "."):
                    return {pre: left[len(pre) + 1:], op: val}
            if left == "weather.chance":
                return {"weather": "chance", op: val}
            if left not in stats:
                raise SheetError(f"unknown stat '{left}' (counters: counter.<name>, items: item.<id>)")
            return {"stat": left, op: val}
    raise SheetError(f"can't read condition '{t}'")


def parse_cond(cell, stats):
    cell = (cell or "").strip()
    if not cell:
        return None
    if cell[0] in "{[":
        return json.loads(cell)
    terms = [parse_cond_term(t, stats) for t in split_top(cell)]
    return terms[0] if len(terms) == 1 else {"all": terms}


def put(obj, key, val, merge_list=False):
    if key in obj and merge_list:
        cur = obj[key]
        obj[key] = (cur if isinstance(cur, list) else [cur]) + [val]
    elif key in obj and isinstance(obj[key], dict) and isinstance(val, dict):
        obj[key].update(val)
    elif key in obj:
        raise SheetError(f"'{key}' appears twice — combine with |")
    else:
        obj[key] = val


def parse_effects(cell, stats):
    cell = (cell or "").strip()
    if not cell:
        return None
    if cell[0] in "{[":
        return json.loads(cell, object_pairs_hook=OrderedDict)
    fx = OrderedDict()
    for t in split_top(cell):
        m = re.fullmatch(r"(\w+)\s*([+-])\s*(\d+(?:\.\d+)?)", t)
        if m:
            if m.group(1) not in stats and m.group(1) != "tension":
                raise SheetError(f"unknown stat '{m.group(1)}' in '{t}' (stats: {', '.join(sorted(stats))})")
            v = num(m.group(3))
            put(fx, m.group(1), v if m.group(2) == "+" else -v)
            continue
        if t == "endingCheck":
            put(fx, "endingCheck", True)
            continue
        m = re.fullmatch(r"(\w+):(.*)", t, re.S)
        if not m:
            raise SheetError(f"can't read effect '{t}'")
        k, v = m.group(1), m.group(2).strip()
        if k in ("setFlag", "clearFlag", "forget", "useItem", "addTrait", "fact", "impression"):
            vals = alts(v)
            put(fx, k, vals[0] if len(vals) == 1 else vals)
        elif k == "tier":
            if v not in TIERS:
                raise SheetError(f"tier must be one of {', '.join(TIERS)} (got '{v}')")
            put(fx, "tier", v)
        elif k == "remember":
            name, _, slot = v.partition("@")
            put(fx, "remember", name.strip())
            if slot:
                put(fx, "slot", slot.strip())
        elif k == "addItem":
            name, _, n = v.partition("*")
            put(fx, "addItem", {name.strip(): int(n)} if n else name.strip())
        elif k == "schedule":
            card, _, wk = v.partition("@")
            put(fx, "schedule", OrderedDict([("card", card.strip()), ("inWeeks", int(wk) if wk else 1)]), merge_list=True)
        elif k in ("setRoutine", "setCounter"):
            name, _, val = v.partition("=")
            put(fx, k, OrderedDict([(name.strip(), val.strip() if k == "setRoutine" else int(val))]))
        elif k == "incr":
            mm = re.fullmatch(r"([\w.]+)([+-]\d+)?", v)
            if not mm:
                raise SheetError(f"incr:{v} — use incr:name or incr:name+3")
            put(fx, "incr", OrderedDict([(mm.group(1), int(mm.group(2)) if mm.group(2) else 1)]))
        elif k in ("fx", "haptic", "reply", "date", "ending"):
            put(fx, k, v)
        else:
            raise SheetError(f"unknown effect '{k}'")
    return fx


def parse_affection_by(cell):
    cell = (cell or "").strip()
    if not cell:
        return None
    if cell[0] == "{":
        return json.loads(cell, object_pairs_hook=OrderedDict)
    out = OrderedDict()
    for t in split_top(cell):
        m = re.fullmatch(r"(\w+)\.(\w+)\s*([+-]\d+(?:\.\d+)?)", t)
        if not m:
            raise SheetError(f"affectionBy term '{t}' — use category.id+2")
        out.setdefault(m.group(1), OrderedDict())[m.group(2)] = num(m.group(3))
    return out


def parse_stat_mods(cell):
    cell = (cell or "").strip()
    if not cell:
        return None
    if cell[0] == "{":
        return json.loads(cell, object_pairs_hook=OrderedDict)
    out = OrderedDict()
    for t in split_top(cell):
        m = re.fullmatch(r"(\w+)\s*\*\s*(\d*\.?\d+)", t)
        if not m:
            raise SheetError(f"statMods term '{t}' — use affection*0.1")
        out[m.group(1)] = num(m.group(2))
    return out


# ============================================================ notation: format (export)

def fmt_cond_term(c, top=False):
    if not isinstance(c, dict) or len(c) == 0:
        return json.dumps(c, ensure_ascii=False)
    if set(c) == {"all"} and not top:
        return "all(" + "; ".join(fmt_cond_term(x) for x in c["all"]) + ")"
    if set(c) == {"any"}:
        return "any(" + "; ".join(fmt_cond_term(x) for x in c["any"]) + ")"
    if set(c) == {"not"}:
        inner = c["not"]
        if isinstance(inner, dict) and len(inner) == 1 and next(iter(inner)) in ("fact", "impression", "weather"):
            (k2, v2), = inner.items()
            return f"!{k2}:{v2}"
        return "not(" + fmt_cond_term(c["not"]) + ")"
    keys = set(c)
    one = lambda k: keys == {k}
    if one("flag"): return f"flag:{c['flag']}"
    if one("notFlag"): return f"!flag:{c['notFlag']}"
    if one("memory"): return f"memory:{c['memory']}"
    if one("notMemory"): return f"!memory:{c['notMemory']}"
    if one("week"):
        w = c["week"]
        return f"week:{w[0]}-{w[1]}" if isinstance(w, list) else f"week:{w}"
    if keys <= {"her", "is", "in"} and "her" in keys or keys <= {"routine", "is", "in"} and "routine" in keys:
        k = "her" if "her" in keys else "routine"
        v = c.get("is") if "is" in c else "|".join(c["in"])
        return f"{k}.{c[k]}={v}"
    if one("lastPlace"): return f"lastPlace:{c['lastPlace']}"
    if keys == {"lastPlace", "in"}: return "lastPlace:" + "|".join(c["in"])
    if one("stage"):
        v = c["stage"]
        if isinstance(v, list) and len(v) == 1:
            return json.dumps(c, ensure_ascii=False)
        return "stage:" + ("|".join(v) if isinstance(v, list) else v)
    for k in ("item", "trait", "lastAction", "beatDone", "fact", "impression", "weather"):
        if one(k): return f"{k}:{c[k]}"
    if set(c) == {"not"} and isinstance(c["not"], dict) and len(c["not"]) == 1:
        (k2, v2), = c["not"].items()
        if k2 in ("fact", "impression", "weather"):
            return f"!{k2}:{v2}"
    for k in ("stat", "counter", "item", "fact", "impression", "weather"):
        if k in keys and len(keys) == 2:
            op = next(iter(keys - {k}))
            if op in OP_SYM:
                left = c[k] if k == "stat" else f"{k}.{c[k]}"
                return f"{left}{OP_SYM[op]}{fmt_num(c[op])}"
    return json.dumps(c, ensure_ascii=False)


def fmt_num(v):
    return str(v)


def fmt_cond(c):
    if c is None:
        return ""
    if isinstance(c, dict) and set(c) == {"all"} and len(c["all"]) > 1:
        return "; ".join(fmt_cond_term(x) for x in c["all"])
    return fmt_cond_term(c, top=True)


def fmt_effects(fx, stats):
    if not fx:
        return ""
    out = []
    keys = list(fx.keys())
    for k in keys:
        v = fx[k]
        if k in stats or k == "tension":
            if not isinstance(v, (int, float)):
                return json.dumps(fx, ensure_ascii=False)
            out.append(f"{k}{'+' if v >= 0 else '-'}{abs(v)}")
        elif k == "endingCheck":
            if v is not True:
                return json.dumps(fx, ensure_ascii=False)
            out.append("endingCheck")
        elif k in ("setFlag", "clearFlag", "forget", "useItem", "addTrait", "fact", "impression"):
            out.append(f"{k}:" + ("|".join(v) if isinstance(v, list) else str(v)))
        elif k == "tier":
            out.append(f"tier:{v}")
        elif k == "remember":
            out.append(f"remember:{v}" + (f"@{fx['slot']}" if "slot" in fx else ""))
        elif k == "slot":
            if "remember" not in fx:
                return json.dumps(fx, ensure_ascii=False)
        elif k == "addItem":
            if isinstance(v, dict):
                out += [f"addItem:{i}*{n}" for i, n in v.items()]
            else:
                out.append(f"addItem:{v}")
        elif k == "schedule":
            for sc in (v if isinstance(v, list) else [v]):
                if set(sc) - {"card", "inWeeks"}:
                    return json.dumps(fx, ensure_ascii=False)
                out.append(f"schedule:{sc['card']}@{sc.get('inWeeks', 1)}")
        elif k in ("setRoutine", "setCounter"):
            out += [f"{k}:{n}={val}" for n, val in v.items()]
        elif k == "incr":
            out += [f"incr:{n}" + (f"{'+' if d >= 0 else ''}{d}" if d != 1 else "") for n, d in v.items()]
        elif k in ("fx", "haptic", "reply", "date", "ending"):
            out.append(f"{k}:{v}")
        else:
            return json.dumps(fx, ensure_ascii=False)
    return "; ".join(out)


def fmt_affection_by(m):
    if not m:
        return ""
    return "; ".join(f"{cat}.{i}{'+' if d >= 0 else ''}{d}" for cat, ids in m.items() for i, d in ids.items())


def fmt_stat_mods(m):
    if not m:
        return ""
    return "; ".join(f"{k}*{v}" for k, v in m.items())


def jcell(v):
    return "" if v is None else json.dumps(v, ensure_ascii=False)


# ============================================================ io

def read_tabs(src):
    """Return {tab: [(rownum, dict)]} from a directory of CSVs or an .xlsx workbook."""
    tabs = {}
    if src.lower().endswith(".xlsx"):
        import openpyxl
        wb = openpyxl.load_workbook(src, read_only=True, data_only=True)
        for name in ("cards", "choices", "strings", "modes", "outcomes"):
            if name not in wb.sheetnames:
                if name in ("modes", "outcomes"):
                    tabs[name] = []
                    continue
                raise SheetError(f"{src}: missing tab '{name}'")
            rows = list(wb[name].iter_rows(values_only=True))
            head = [str(h or "").strip() for h in rows[0]]
            tabs[name] = [(i + 2, {h: ("" if v is None else str(v)) for h, v in zip(head, r) if h})
                          for i, r in enumerate(rows[1:]) if any(v not in (None, "") for v in r)]
        return tabs
    for name in ("cards", "choices", "strings", "modes", "outcomes"):
        path = os.path.join(src, name + ".csv")
        if not os.path.exists(path):
            if name in ("modes", "outcomes"):
                tabs[name] = []
                continue
            raise SheetError(f"missing {path}")
        with open(path, encoding="utf-8-sig", newline="") as f:
            rows = list(csv.DictReader(f))
        tabs[name] = [(i + 2, {k.strip(): (v or "") for k, v in r.items() if k}) for i, r in enumerate(rows)
                      if any((v or "").strip() for v in r.values())]
    return tabs


def write_csv(path, cols, rows):
    with open(path, "w", encoding="utf-8-sig", newline="") as f:   # BOM: Excel opens Korean correctly
        w = csv.DictWriter(f, fieldnames=cols, extrasaction="raise")
        w.writeheader()
        for r in rows:
            w.writerow({c: r.get(c, "") for c in cols})


def load_data(data_dir):
    manifest = json.load(open(os.path.join(data_dir, "manifest.json"), encoding="utf-8"))
    config = json.load(open(os.path.join(data_dir, manifest["config"]), encoding="utf-8"))
    stats = set(config.get("startStats", {}))
    packs = []
    for rel in manifest["cards"]:
        packs.append((rel, json.load(open(os.path.join(data_dir, rel), encoding="utf-8"), object_pairs_hook=OrderedDict)))
    strings = OrderedDict()
    for rel in manifest["strings"]["ko"]:
        strings.update(json.load(open(os.path.join(data_dir, rel), encoding="utf-8"), object_pairs_hook=OrderedDict))
    return manifest, stats, packs, strings


# ============================================================ export

def export(out_dir, data_dir=DATA):
    manifest, stats, packs, strings = load_data(data_dir)
    os.makedirs(out_dir, exist_ok=True)
    cards_rows, choice_rows, mode_rows, outcome_rows, owned = [], [], [], [], set()
    for rel, doc in packs:
        pack = doc.get("pack") or os.path.splitext(os.path.basename(rel))[0]
        for c in doc["cards"]:
            trig = OrderedDict(c.get("trigger") or {})
            meta = {k: trig.pop(k) for k in TRIGGER_META if k in trig}
            extra = {k: v for k, v in c.items() if k not in CARD_KNOWN}
            row = {
                "pack": pack, "id": c["id"], "category": c.get("category", ""), "stage": "|".join(c.get("stage") or []),
                "tone": c.get("tone", ""), "speaker": c.get("speaker", ""), "scene": c.get("scene", ""),
                "pool": "" if c.get("pool", True) else "false", "repeatable": "true" if c.get("repeatable") else "",
                "source": c.get("source", ""), "trigger": fmt_cond(trig if trig else None),
                "weight": meta.get("weight", ""), "cooldown": meta.get("cooldown", ""), "chance": meta.get("chance", ""),
                "onShow": fmt_effects(c.get("onShow"), stats), "text": strings.get(c.get("text"), ""),
                "text_key": c.get("text", ""), "variants": jcell(c.get("variants")), "observe": jcell(c.get("observe")),
                "topics": "|".join(c.get("topics") or []), "tier": c.get("tier", ""),
                "extra": jcell(extra) if extra else "",
            }
            for m in c.get("modes") or []:
                mode_rows.append({
                    "card": c["id"], "mode": m["id"], "weight": m.get("weight", ""), "requires": fmt_cond(m.get("requires")),
                    "mods": "; ".join(f"{fmt_cond_term(md['if'], top=True)} *{md.get('x', 1)}" for md in m.get("mods") or []),
                    "face": m.get("face", ""), "plain": "true" if m.get("plain") else "", "note": m.get("note", ""),
                })
            owned.add(c.get("text"))
            cards_rows.append(row)
            for i, ch in enumerate(c.get("choices") or []):
                cextra = {k: v for k, v in ch.items() if k not in CHOICE_KNOWN}
                choice_rows.append({
                    "card": c["id"], "no": i + 1, "type": ch.get("type", "safe"),
                    "label": strings.get(ch.get("label"), ""), "label_key": ch.get("label", ""),
                    "requires": fmt_cond(ch.get("requires")), "effects": fmt_effects(ch.get("effects"), stats),
                    "dc": ch.get("dc", ""), "mods": jcell(ch.get("mods")), "statMods": fmt_stat_mods(ch.get("statMods")),
                    "critMargin": ch.get("critMargin", ""),
                    "onSuccess": fmt_effects(ch.get("onSuccess"), stats), "onFail": fmt_effects(ch.get("onFail"), stats),
                    "onCrit": fmt_effects(ch.get("onCrit"), stats), "onCritFail": fmt_effects(ch.get("onCritFail"), stats),
                    "affectionBy": fmt_affection_by(ch.get("affectionBy")), "love": ch.get("love", ""), "mine": ch.get("mine", ""),
                    "reply": strings.get(ch.get("reply"), "") if ch.get("reply") else "", "reply_key": ch.get("reply", ""),
                    "minigame": jcell(ch.get("minigame")), "answer": ch.get("answer", ""), "branches": jcell(ch.get("branches")),
                    "stance": ch.get("stance", ""),
                    "extra": jcell(cextra) if cextra else "",
                })
                for mid, out in (ch.get("byMode") or {}).items():
                    branches = out if isinstance(out, list) else [{"then": out}]
                    for b in branches:
                        fx = OrderedDict(b.get("then") or {})
                        tier = fx.pop("tier", "")
                        rkey = fx.pop("reply", "")
                        outcome_rows.append({
                            "card": c["id"], "mode": mid, "no": i + 1, "if": fmt_cond(b.get("if")) if "if" in b else "",
                            "tier": tier, "effects": fmt_effects(fx, stats), "reply": strings.get(rkey, "") if rkey else "",
                            "reply_key": rkey,
                        })
                        if rkey:
                            owned.add(rkey)
                owned.add(ch.get("label"))
                if ch.get("reply"):
                    owned.add(ch["reply"])
    string_rows = [{"key": k, "ko": v} for k, v in strings.items() if k not in owned]
    write_csv(os.path.join(out_dir, "cards.csv"), CARD_COLS, cards_rows)
    write_csv(os.path.join(out_dir, "choices.csv"), CHOICE_COLS, choice_rows)
    write_csv(os.path.join(out_dir, "strings.csv"), STRING_COLS, string_rows)
    write_csv(os.path.join(out_dir, "modes.csv"), MODE_COLS, mode_rows)
    write_csv(os.path.join(out_dir, "outcomes.csv"), OUTCOME_COLS, outcome_rows)
    print(f"exported {len(cards_rows)} cards, {len(choice_rows)} choices, {len(mode_rows)} perspectives, "
          f"{len(outcome_rows)} outcomes, {len(string_rows)} other strings → {out_dir}")


# ============================================================ build

def build(src, data_dir=DATA, out_dir=None, check_only=False, quiet=False):
    """Read the sheet, convert, validate in a temp copy of the data dir; copy into out_dir (default: the game)."""
    _, stats, packs_now, _ = load_data(data_dir)
    tabs = read_tabs(src)
    errors = []
    strings = OrderedDict()
    string_origin = {}

    def add_string(key, text, where):
        if not key:
            return
        if key in strings and strings[key] != text:
            errors.append(f"{where}: string key '{key}' already has different text (first at {string_origin[key]})")
            return
        strings[key] = text
        string_origin.setdefault(key, where)

    def cell(row, col, where, fn, *a):
        try:
            return fn(row.get(col, ""), *a)
        except SheetError as e:
            errors.append(f"{where} [{col}]: {e}")
        except json.JSONDecodeError as e:
            errors.append(f"{where} [{col}]: JSON error {e.msg} at {e.pos}")
        return None

    packs = OrderedDict()
    cards = OrderedDict()
    card_row, choice_row = {}, {}
    for rn, r in tabs["cards"]:
        where = f"cards row {rn}"
        cid = r.get("id", "").strip()
        if not cid:
            errors.append(f"{where}: id is empty")
            continue
        if cid in cards:
            errors.append(f"{where}: duplicate card id '{cid}'")
            continue
        c = OrderedDict()
        c["id"] = cid
        c["schema"] = 1
        for k in ("category",):
            c[k] = r.get(k, "").strip()
        c["stage"] = alts(r.get("stage", ""))
        c["tone"] = r.get("tone", "").strip() or "neutral"
        trig = cell(r, "trigger", where, parse_cond, stats)
        trig = OrderedDict(trig) if isinstance(trig, dict) else (OrderedDict() if trig is None else trig)
        for k in TRIGGER_META:
            v = r.get(k, "").strip()
            if v:
                try:
                    trig[k] = num(v)
                except SheetError as e:
                    errors.append(f"{where} [{k}]: {e}")
        c["trigger"] = trig
        c["speaker"] = r.get("speaker", "").strip() or "her"
        key = r.get("text_key", "").strip() or f"card.{cid}.text"
        c["text"] = key
        add_string(key, r.get("text", ""), where)
        c["source"] = r.get("source", "").strip() or "original"
        c["choices"] = []
        if r.get("scene", "").strip():
            c["scene"] = r["scene"].strip()
        if r.get("pool", "").strip().lower() == "false":
            c["pool"] = False
        if r.get("repeatable", "").strip().lower() == "true":
            c["repeatable"] = True
        fx = cell(r, "onShow", where, parse_effects, stats)
        if fx:
            c["onShow"] = fx
        if r.get("topics", "").strip():
            c["topics"] = alts(r["topics"])
        if r.get("tier", "").strip():
            c["tier"] = r["tier"].strip()
        for col in ("variants", "observe", "extra"):
            v = r.get(col, "").strip()
            if v:
                try:
                    j = json.loads(v, object_pairs_hook=OrderedDict)
                    if col == "extra":
                        c.update(j)
                    else:
                        c[col] = j
                except json.JSONDecodeError as e:
                    errors.append(f"{where} [{col}]: JSON error {e.msg}")
        if not r.get("text", "").strip():
            errors.append(f"{where} [text]: empty")
        cards[cid] = c
        card_row[cid] = rn
        packs.setdefault(r.get("pack", "").strip() or "main", []).append(cid)

    seen_no = {}
    for rn, r in tabs["choices"]:
        where = f"choices row {rn}"
        cid = r.get("card", "").strip()
        if cid not in cards:
            errors.append(f"{where} [card]: unknown card '{cid}'")
            continue
        try:
            no = int(r.get("no", "").strip())
        except ValueError:
            errors.append(f"{where} [no]: must be 1, 2, 3…")
            continue
        if (cid, no) in seen_no:
            errors.append(f"{where} [no]: {cid} #{no} repeated (also row {seen_no[(cid, no)]})")
            continue
        seen_no[(cid, no)] = rn
        choice_row[(cid, no - 1)] = rn
        ch = OrderedDict()
        key = r.get("label_key", "").strip() or f"card.{cid}.c{no}"
        ch["label"] = key
        add_string(key, r.get("label", ""), where)
        if not r.get("label", "").strip():
            errors.append(f"{where} [label]: empty")
        ch["type"] = r.get("type", "").strip() or "safe"
        ch["_no"] = no
        req = cell(r, "requires", where, parse_cond, stats)
        if req is not None:
            ch["requires"] = req
        for col in ("effects", "onSuccess", "onFail", "onCrit", "onCritFail"):
            fx = cell(r, col, where, parse_effects, stats)
            if fx is not None:
                ch[col] = fx
        for col in ("dc", "critMargin"):
            v = r.get(col, "").strip()
            if v:
                try:
                    ch[col] = num(v)
                except SheetError as e:
                    errors.append(f"{where} [{col}]: {e}")
        for col in ("mods", "minigame", "branches"):
            v = r.get(col, "").strip()
            if v:
                try:
                    ch[col] = json.loads(v, object_pairs_hook=OrderedDict)
                except json.JSONDecodeError as e:
                    errors.append(f"{where} [{col}]: JSON error {e.msg}")
        sm = cell(r, "statMods", where, parse_stat_mods)
        if sm:
            ch["statMods"] = sm
        ab = cell(r, "affectionBy", where, parse_affection_by)
        if ab:
            ch["affectionBy"] = ab
        for col in ("love", "mine", "answer", "stance"):
            v = r.get(col, "").strip()
            if v:
                ch[col] = v
        if r.get("reply", "").strip() or r.get("reply_key", "").strip():
            rkey = r.get("reply_key", "").strip() or f"card.{cid}.c{no}.reply"
            ch["reply"] = rkey
            add_string(rkey, r.get("reply", ""), where)
        ex = r.get("extra", "").strip()
        if ex:
            try:
                ch.update(json.loads(ex, object_pairs_hook=OrderedDict))
            except json.JSONDecodeError as e:
                errors.append(f"{where} [extra]: JSON error {e.msg}")
        cards[cid]["choices"].append(ch)

    for cid, c in cards.items():
        c["choices"].sort(key=lambda ch: ch["_no"])
        nos = [ch.pop("_no") for ch in c["choices"]]
        if nos != list(range(1, len(nos) + 1)):
            errors.append(f"choices for {cid}: numbers {nos} — must be 1..n without gaps")
        if not c["choices"]:
            errors.append(f"cards: {cid} has no choices")

    # ---- perspectives (modes tab) and their outcomes (outcomes tab)
    for rn, r in tabs.get("modes", []):
        where = f"modes row {rn}"
        cid = r.get("card", "").strip()
        if cid not in cards:
            errors.append(f"{where} [card]: unknown card '{cid}'")
            continue
        mid = r.get("mode", "").strip()
        if not mid:
            errors.append(f"{where} [mode]: empty")
            continue
        m = OrderedDict([("id", mid)])
        if r.get("weight", "").strip():
            try:
                m["weight"] = num(r["weight"])
            except SheetError as e:
                errors.append(f"{where} [weight]: {e}")
        req = cell(r, "requires", where, parse_cond, stats)
        if req is not None:
            m["requires"] = req
        mods = []
        for term in split_top(r.get("mods", "") or ""):
            term = term.strip()
            if not term:
                continue
            mm = re.fullmatch(r"(.+?)\s*\*\s*(\d+(?:\.\d+)?)", term, re.S)
            if not mm:
                errors.append(f"{where} [mods]: '{term}' — write condition *multiplier, e.g. her.sensitive=loyalty *3")
                continue
            try:
                mods.append(OrderedDict([("if", parse_cond_term(mm.group(1), stats)), ("x", num(mm.group(2)))]))
            except SheetError as e:
                errors.append(f"{where} [mods]: {e}")
        if mods:
            m["mods"] = mods
        if r.get("face", "").strip():
            m["face"] = r["face"].strip()
        if r.get("plain", "").strip().lower() == "true":
            m["plain"] = True
        if r.get("note", "").strip():
            m["note"] = r["note"].strip()
        modes = cards[cid].setdefault("modes", [])
        if any(x["id"] == mid for x in modes):
            errors.append(f"{where} [mode]: {cid} already has perspective '{mid}'")
            continue
        modes.append(m)

    outs = OrderedDict()
    for rn, r in tabs.get("outcomes", []):
        where = f"outcomes row {rn}"
        cid = r.get("card", "").strip()
        if cid not in cards:
            errors.append(f"{where} [card]: unknown card '{cid}'")
            continue
        mid = r.get("mode", "").strip()
        if mid not in [m["id"] for m in cards[cid].get("modes", [])]:
            errors.append(f"{where} [mode]: {cid} has no perspective '{mid}' (add it to the modes tab)")
            continue
        try:
            no = int(r.get("no", "").strip())
        except ValueError:
            errors.append(f"{where} [no]: choice number 1, 2, 3…")
            continue
        if not 1 <= no <= len(cards[cid]["choices"]):
            errors.append(f"{where} [no]: {cid} has no choice {no}")
            continue
        fx = cell(r, "effects", where, parse_effects, stats) or OrderedDict()
        fx = OrderedDict(fx)
        tier = r.get("tier", "").strip()
        if tier not in TIERS:
            errors.append(f"{where} [tier]: one of {', '.join(TIERS)}")
            continue
        fx["tier"] = tier
        branch_list = outs.setdefault((cid, mid, no), [])
        if r.get("reply", "").strip() or r.get("reply_key", "").strip():
            rkey = r.get("reply_key", "").strip() or f"card.{cid}.{mid}.{no}" + (f".{len(branch_list) + 1}" if branch_list or r.get("if", "").strip() else "")
            fx["reply"] = rkey
            add_string(rkey, r.get("reply", ""), where)
        b = OrderedDict()
        cond = cell(r, "if", where, parse_cond, stats)
        if cond is not None:
            b["if"] = cond
        b["then"] = fx
        branch_list.append(b)
    for (cid, mid, no), bl in outs.items():
        ch = cards[cid]["choices"][no - 1]
        val = bl[0]["then"] if len(bl) == 1 and "if" not in bl[0] else bl
        ch.setdefault("byMode", OrderedDict())[mid] = val

    for rn, r in tabs["strings"]:
        k = r.get("key", "").strip()
        if not k:
            continue
        add_string(k, r.get("ko", ""), f"strings row {rn}")

    if errors:
        print(f"✗ {len(errors)} problem(s) in the sheet — nothing written:")
        for e in errors:
            print("  " + e)
        return 1

    # Write into a temp copy of the data dir, validate there, then copy over.
    tmp = tempfile.mkdtemp(prefix="sheets_")
    try:
        # Same layout as the Unity project (Assets/StreamingAssets/data + Assets/Resources) so the validator also
        # checks art coverage against the real sprite manifest.
        tmp_data = os.path.join(tmp, "Assets", "StreamingAssets", "data")
        shutil.copytree(data_dir, tmp_data, ignore=shutil.ignore_patterns("*.meta"))
        res = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(data_dir))), "Resources")
        if not os.path.isdir(res):
            res = os.path.join(ROOT, "unity", "Assets", "Resources")
        os.symlink(res, os.path.join(tmp, "Assets", "Resources"))
        manifest = json.load(open(os.path.join(tmp_data, "manifest.json"), encoding="utf-8"), object_pairs_hook=OrderedDict)
        for rel in manifest["cards"]:
            os.remove(os.path.join(tmp_data, rel))
        card_files = []
        for pack, ids in packs.items():
            rel = f"cards/{pack}.json"
            doc = OrderedDict([("schema", 1), ("pack", pack), ("cards", [cards[i] for i in ids])])
            with open(os.path.join(tmp_data, rel), "w", encoding="utf-8") as f:
                json.dump(doc, f, ensure_ascii=False, indent=2)
                f.write("\n")
            card_files.append(rel)
        manifest["cards"] = card_files
        with open(os.path.join(tmp_data, "manifest.json"), "w", encoding="utf-8") as f:
            json.dump(manifest, f, ensure_ascii=False, indent=2)
            f.write("\n")
        for rel in manifest["strings"]["ko"][1:]:
            os.remove(os.path.join(tmp_data, rel))
        manifest_strings = manifest["strings"]["ko"][:1]
        with open(os.path.join(tmp_data, manifest_strings[0]), "w", encoding="utf-8") as f:
            json.dump(strings, f, ensure_ascii=False, indent=2)
            f.write("\n")
        if manifest["strings"]["ko"] != manifest_strings:
            manifest["strings"]["ko"] = manifest_strings
            with open(os.path.join(tmp_data, "manifest.json"), "w", encoding="utf-8") as f:
                json.dump(manifest, f, ensure_ascii=False, indent=2)
                f.write("\n")

        v = subprocess.run([sys.executable, os.path.join(ROOT, "tools", "validate.py"), tmp_data],
                           capture_output=True, text=True)
        def locate(line):
            m = re.search(r"(\w+)\.choices\[(\d+)\]", line)
            if m and (m.group(1), int(m.group(2))) in choice_row:
                return line + f"   ← choices row {choice_row[(m.group(1), int(m.group(2)))]}"
            m = re.search(r"(?:ERROR|WARN)\s+(\w+)", line)
            if m and m.group(1) in card_row:
                return line + f"   ← cards row {card_row[m.group(1)]}"
            return line
        lines = [locate(l) for l in v.stdout.splitlines() if l.startswith(("ERROR", "WARN"))]
        if v.returncode != 0:
            print("✗ the sheet converts, but the data validator rejects it — nothing written:")
            for l in lines:
                print("  " + l)
            return 1
        if not quiet:
            for l in lines:
                print("  " + l)
            print(f"✓ {len(cards)} cards, {sum(len(c['choices']) for c in cards.values())} choices, {len(strings)} strings — validator OK")
        if check_only:
            return 0
        target = out_dir or data_dir
        if out_dir:
            os.makedirs(out_dir, exist_ok=True)
        for rel in card_files + [manifest_strings[0], "manifest.json"]:
            dst = os.path.join(target, rel)
            os.makedirs(os.path.dirname(dst), exist_ok=True)
            shutil.copyfile(os.path.join(tmp_data, rel), dst)
        if out_dir is None:
            # Remove card packs that no longer exist in the sheet.
            for rel, _ in packs_now:
                if rel not in card_files and os.path.exists(os.path.join(data_dir, rel)):
                    os.remove(os.path.join(data_dir, rel))
        if not quiet:
            print(f"wrote {', '.join(card_files)}, {manifest_strings[0]}, manifest.json → {target}")
        if out_dir is None and os.path.abspath(data_dir) == os.path.abspath(DATA):
            # New content = new content version (content.json), so a published pack can carry it to installed apps.
            sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
            import pack
            pack.manifest_cmd()
        return 0
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


# ============================================================ round trip

def canon(x):
    """Semantics-preserving normal form: all[single] → single, drop empty containers that mean 'nothing'."""
    if isinstance(x, dict):
        d = {k: canon(v) for k, v in x.items() if v != {}}
        if set(d) == {"all"} and isinstance(d["all"], list) and len(d["all"]) == 1:
            return d["all"][0]
        if "all" in d and isinstance(d["all"], list) and len(d["all"]) == 1 and set(d) - {"all"} <= set(TRIGGER_META):
            inner = d.pop("all")[0]
            if isinstance(inner, dict) and not (set(inner) & set(d)):
                d.update(inner)
            else:
                d["all"] = [inner]
        return d
    if isinstance(x, list):
        return [canon(v) for v in x]
    return x


def verify(src, data_dir=DATA):
    """The committed game JSON must equal what the sheet builds (the sheet is the source of truth)."""
    tmp = tempfile.mkdtemp(prefix="verify_")
    try:
        copy = os.path.join(tmp, "data")
        shutil.copytree(data_dir, copy, ignore=shutil.ignore_patterns("*.meta"))
        if build(src, data_dir=copy, quiet=True):
            return 1
        _, _, a_packs, a_str = load_data(data_dir)
        _, _, b_packs, b_str = load_data(copy)
        a = {c["id"]: canon(json.loads(json.dumps(c))) for _, d in a_packs for c in d["cards"]}
        b = {c["id"]: canon(json.loads(json.dumps(c))) for _, d in b_packs for c in d["cards"]}
        stale = sorted(k for k in set(a) | set(b) if a.get(k) != b.get(k))
        sstale = sorted(k for k in set(a_str) | set(b_str) if a_str.get(k) != b_str.get(k))
        if stale or sstale:
            print(f"✗ game JSON is stale vs {src}: cards {stale[:6]} strings {sstale[:6]} — run: sheets.py build {src}")
            return 1
        print(f"✓ game JSON matches {os.path.relpath(src, ROOT)} ({len(a)} cards, {len(a_str)} strings)")
        return 0
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def export_xlsx(path, data_dir=DATA):
    """One workbook (cards / choices / strings / 표기법) for Google Sheets or Excel."""
    import openpyxl
    from openpyxl.styles import Alignment, Font, PatternFill
    from openpyxl.worksheet.datavalidation import DataValidation
    tmp = tempfile.mkdtemp(prefix="xlsx_")
    try:
        export(tmp, data_dir)
        wb = openpyxl.Workbook()
        wb.remove(wb.active)
        widths = {"id": 24, "card": 24, "text": 60, "label": 44, "reply": 44, "ko": 70, "key": 30, "trigger": 40,
                  "requires": 32, "effects": 44, "onSuccess": 36, "onFail": 36, "affectionBy": 36, "onShow": 30}
        head_fill = PatternFill("solid", fgColor="FFE3EA")
        for name, cols in (("cards", CARD_COLS), ("choices", CHOICE_COLS), ("modes", MODE_COLS),
                           ("outcomes", OUTCOME_COLS), ("strings", STRING_COLS)):
            ws = wb.create_sheet(name)
            with open(os.path.join(tmp, name + ".csv"), encoding="utf-8-sig", newline="") as f:
                for row in csv.reader(f):
                    ws.append(row)
            for i, col in enumerate(cols, start=1):
                letter = openpyxl.utils.get_column_letter(i)
                ws.column_dimensions[letter].width = widths.get(col, 12)
                c = ws.cell(row=1, column=i)
                c.font = Font(bold=True)
                c.fill = head_fill
            for row in ws.iter_rows(min_row=2):
                for c in row:
                    c.alignment = Alignment(wrap_text=True, vertical="top")
            ws.freeze_panes = "C2" if name != "strings" else "B2"
            if name == "choices":
                dv = DataValidation(type="list", formula1='"safe,roll,observe,minigame,branch"', allow_blank=True)
                ws.add_data_validation(dv)
                dv.add(f"C2:C2000")
            if name == "cards":
                dv = DataValidation(type="list", formula1='"positive,neutral,negative"', allow_blank=True)
                ws.add_data_validation(dv)
                dv.add(f"E2:E2000")
            if name == "outcomes":
                dv = DataValidation(type="list", formula1='"worse,mend,turn,plain"', allow_blank=False)
                ws.add_data_validation(dv)
                dv.add(f"E2:E2000")
        help_ws = wb.create_sheet("표기법")
        help_ws.column_dimensions["A"].width = 120
        for line in __doc__.strip().splitlines():
            help_ws.append([line])
        wb.save(path)
        print("wrote", path)
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def roundtrip():
    tmp = tempfile.mkdtemp(prefix="rt_")
    try:
        sheet_dir = os.path.join(tmp, "sheets")
        export(sheet_dir)
        out = os.path.join(tmp, "out")
        data_copy = os.path.join(tmp, "data")
        shutil.copytree(DATA, data_copy, ignore=shutil.ignore_patterns("*.meta"))
        rc = build(sheet_dir, data_dir=data_copy, quiet=True)
        if rc:
            return rc
        _, _, orig_packs, orig_strings = load_data(DATA)
        _, _, new_packs, new_strings = load_data(data_copy)
        o = {c["id"]: canon(json.loads(json.dumps(c))) for _, d in orig_packs for c in d["cards"]}
        n = {c["id"]: canon(json.loads(json.dumps(c))) for _, d in new_packs for c in d["cards"]}
        diffs = [cid for cid in o if o[cid] != n.get(cid)] + [cid for cid in n if cid not in o]
        sdiff = [k for k in set(orig_strings) | set(new_strings) if orig_strings.get(k) != new_strings.get(k)]
        if diffs or sdiff:
            print(f"✗ round trip differs: cards {diffs[:5]}, strings {sdiff[:5]}")
            for cid in diffs[:2]:
                print(" orig:", json.dumps(o.get(cid), ensure_ascii=False)[:600])
                print(" new: ", json.dumps(n.get(cid), ensure_ascii=False)[:600])
            return 1
        print(f"✓ round trip: {len(o)} cards and {len(orig_strings)} strings identical (semantic) after export → build")
        print("  data copy for engine comparison:", data_copy)
        if "--keep" in sys.argv:
            return 0
        # Engine check: same seeds → same results with the rebuilt data.
        sim = os.path.join(ROOT, "sim")
        a = subprocess.run(["dotnet", "run", "--project", sim, "--", "--runs", "500", "--json", os.path.join(tmp, "a.json")],
                           capture_output=True, text=True)
        b = subprocess.run(["dotnet", "run", "--project", sim, "--", "--runs", "500", "--data", data_copy, "--json", os.path.join(tmp, "b.json")],
                           capture_output=True, text=True)
        if a.returncode or b.returncode:
            print("✗ simulator failed:", a.stderr[-400:], b.stderr[-400:])
            return 1
        ja, jb = json.load(open(os.path.join(tmp, "a.json"))), json.load(open(os.path.join(tmp, "b.json")))
        ja.pop("data", None); jb.pop("data", None)
        if json.dumps(ja, sort_keys=True) != json.dumps(jb, sort_keys=True):
            print("✗ simulator results differ between original and rebuilt data")
            return 1
        print("✓ engine: 500 runs × 3 policies give identical results on original and rebuilt data")
        return 0
    finally:
        if "--keep" not in sys.argv:
            shutil.rmtree(tmp, ignore_errors=True)


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    if not args:
        print(__doc__)
        return 2
    cmd = args[0]
    try:
        if cmd == "export":
            export(args[1] if len(args) > 1 else os.path.join(ROOT, "content", "sheets"))
            return 0
        if cmd == "build":
            src = args[1] if len(args) > 1 else os.path.join(ROOT, "content", "sheets")
            return build(src, check_only="--check" in sys.argv)
        if cmd == "roundtrip":
            return roundtrip()
        if cmd == "verify":
            return verify(args[1] if len(args) > 1 else os.path.join(ROOT, "content", "sheets"))
        if cmd == "xlsx":
            export_xlsx(args[1] if len(args) > 1 else os.path.join(ROOT, "content", "cards.xlsx"))
            return 0
    except SheetError as e:
        print("✗", e)
        return 1
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main())
