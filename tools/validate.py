#!/usr/bin/env python3
"""
Data validator for 연애 생존 시뮬레이터 (schema v1).

Checks everything the engine would otherwise discover at runtime (or never):
  - JSON syntax, schema version, duplicate ids
  - every string key referenced by data exists, and string tokens are known
  - conditions / effects use known keys and existing ids (stats, her elements, items, places, routines, cards, endings)
  - choice types are complete (roll has dc, observe has parts/answer, minigame has a spec, branch has a fallback)
  - story holes: flags/memories read but never written, chain cards nothing schedules, unreachable endings
  - coverage: every mine / love language is used by at least one choice, beat cards always offer a choice

Usage:  python3 tools/validate.py [data_dir] [--strict]
Exit code 1 on errors (and on warnings with --strict).
"""
import json
import os
import re
import sys
from collections import Counter, defaultdict

COND_COMBINATORS = {"all", "any", "not"}
COND_LEAVES = {"stat", "counter", "week", "stage", "her", "flag", "notFlag", "item", "trait",
               "routine", "lastAction", "lastPlace", "memory", "notMemory", "beatDone", "fact", "impression", "weather"}
COND_OPS = {"gte", "gt", "lte", "lt", "eq", "ne"}
COND_OPERANDS = COND_OPS | {"is", "in"}
TRIGGER_META = {"weight", "cooldown", "chance"}

EFFECT_KEYS = {"tension", "setFlag", "clearFlag", "remember", "slot", "forget", "addItem", "useItem", "schedule",
               "setRoutine", "addTrait", "incr", "setCounter", "fx", "haptic", "reply", "date", "ending", "endingCheck",
               "fact", "impression", "tier"}
TIERS = {"worse", "mend", "turn", "plain"}
STANCES = {"her", "keep", "own", ""}
WEATHER = {"rain", "checked", "umbrella", "chance"}
CHOICE_TYPES = {"safe", "roll", "observe", "minigame", "branch"}
MOD_SPECIAL = {"items", "flags", "memory", "traits", "facts", "impressions"}
TONES = {"positive", "negative", "neutral"}
MINIGAME_KINDS = {"tap", "hold", "cut", "photo"}

# Flags the engine sets itself (GameSession.DoDate etc.)
ENGINE_FLAGS = {"dated_this_week", "first_date_done", "knows_date_taste"}
ENGINE_FLAG_PREFIXES = ("knows_place.",)
ENGINE_COUNTERS = {"broke_weeks", "date"}
ENGINE_READ_FLAGS = {"has_memo"}  # read in GameSession.DoDate
TOKENS = {"her", "herFood", "herPlace", "observed", "place", "mine", "love", "rainChance"}
PARTICLES = {"이가", "을를", "은는", "과와", "아야", "이여"}


class Report:
    def __init__(self):
        self.errors, self.warnings, self.infos = [], [], []

    def err(self, where, msg):
        self.errors.append(f"{where}: {msg}")

    def warn(self, where, msg):
        self.warnings.append(f"{where}: {msg}")

    def info(self, where, msg):
        self.infos.append(f"{where}: {msg}")


def load_json(path, rep):
    try:
        with open(path, encoding="utf-8") as f:
            return json.load(f)
    except FileNotFoundError:
        rep.err(path, "missing file")
    except json.JSONDecodeError as e:
        rep.err(path, f"JSON error line {e.lineno} col {e.colno}: {e.msg}")
    return None


class Data:
    def __init__(self, root, rep, lang="ko"):
        self.root, self.rep = root, rep
        m = load_json(os.path.join(root, "manifest.json"), rep) or {}
        self.manifest = m
        g = lambda key, default: load_json(os.path.join(root, m.get(key, default)), rep) or {}
        self.config = g("config", "config.json")
        self.her = g("herGen", "her_gen.json")
        self.actions = (g("actions", "actions.json")).get("actions", [])
        self.routines = (g("routines", "routines.json")).get("routines", [])
        places = g("places", "places.json")
        self.places = places.get("places", [])
        self.items = (g("items", "items.json")).get("items", [])
        self.endings = (g("endings", "endings.json")).get("endings", [])
        self.beats = (g("beats", "beats.json")).get("beats", [])
        self.haptics = g("haptics", "haptics.json")
        # Designated test scenes (optional file, 현황 탭 판단 3)
        self.scenarios = (load_json(os.path.join(root, m["scenarios"]), rep) or {}).get("scenarios", []) if m.get("scenarios") else []
        self.cards = []
        for path in m.get("cards", []):
            doc = load_json(os.path.join(root, path), rep) or {}
            if doc.get("schema") != 1:
                rep.err(path, f"schema {doc.get('schema')} != 1")
            for c in doc.get("cards", []):
                c["_file"] = path
                self.cards.append(c)
        self.strings = {}
        for path in m.get("strings", {}).get(lang, []):
            self.strings.update(load_json(os.path.join(root, path), rep) or {})

        self.stats = set(self.config.get("startStats", {}).keys())
        self.her_cats = {cat: {e["id"] for e in lst} for cat, lst in self.her.get("elements", {}).items()}
        # Stress topics (기획서 0-1 필수 태그: 스트레스 분류) — the ids cards may use in "topics".
        self.topics = set(self.config.get("topics", []))
        self.item_ids = {i["id"] for i in self.items}
        self.place_ids = {p["id"] for p in self.places}
        self.routine_opts = {r["id"]: {o["id"] for o in r.get("options", [])} for r in self.routines}
        self.action_ids = {a["id"] for a in self.actions}
        self.card_ids = {c.get("id") for c in self.cards}
        self.ending_ids = {e["id"] for e in self.endings}
        self.beat_ids = {b["id"] for b in self.beats}
        self.stage_ids = {s["id"] for s in self.config.get("stages", [])} | set(self.config.get("stageAffectionMultiplier", {}).keys())

        # Cross-reference bookkeeping filled during validation
        self.flags_read, self.flags_written = defaultdict(set), defaultdict(set)
        self.mem_read, self.mem_written = defaultdict(set), defaultdict(set)
        self.counters_read, self.counters_written = defaultdict(set), defaultdict(set)
        self.facts_read, self.facts_written = defaultdict(set), defaultdict(set)
        self.imps_read, self.imps_written = defaultdict(set), defaultdict(set)
        self.strings_used = set()
        self.scheduled_cards = set()
        self.endings_triggered = set()
        self.mines_used, self.loves_used = Counter(), Counter()


def check_string(d, where, key):
    if key is None:
        return
    d.strings_used.add(key)
    if key not in d.strings:
        d.rep.err(where, f"missing string '{key}'")


def check_condition(d, where, cond, allow_meta=False):
    if cond is None:
        return
    if isinstance(cond, list):
        for i, c in enumerate(cond):
            check_condition(d, f"{where}[{i}]", c)
        return
    if not isinstance(cond, dict):
        d.rep.err(where, f"condition must be object/array, got {type(cond).__name__}")
        return
    keys = set(cond.keys())
    meta = keys & TRIGGER_META
    if meta and not allow_meta:
        d.rep.err(where, f"trigger-only keys {sorted(meta)} outside a trigger")
    keys -= TRIGGER_META
    comb = keys & COND_COMBINATORS
    leaves = keys & COND_LEAVES
    if comb:
        if len(comb) > 1 or leaves:
            d.rep.err(where, f"mixes combinators/leaves {sorted(keys)} — split into all/any")
        for k in comb:
            v = cond[k]
            if k == "not":
                check_condition(d, f"{where}.not", v)
            else:
                if not isinstance(v, list):
                    d.rep.err(where, f"'{k}' needs an array")
                    continue
                for i, c in enumerate(v):
                    check_condition(d, f"{where}.{k}[{i}]", c)
        return
    if not leaves:
        if keys:
            d.rep.err(where, f"unknown condition keys {sorted(keys)}")
        return
    if len(leaves) > 1:
        d.rep.err(where, f"one leaf per object, found {sorted(leaves)} — use all:[…]")
    leaf = sorted(leaves)[0]
    extra = keys - {leaf} - COND_OPERANDS
    if extra:
        d.rep.err(where, f"unknown operand keys {sorted(extra)} for '{leaf}'")
    v = cond[leaf]
    if leaf in ("stat", "counter"):
        if not keys & COND_OPS:
            d.rep.err(where, f"'{leaf}' needs an operator ({'/'.join(sorted(COND_OPS))})")
        if leaf == "stat" and v not in d.stats:
            d.rep.err(where, f"unknown stat '{v}'")
        if leaf == "counter":
            d.counters_read[v].add(where)
            if v.startswith("action.") and v[7:] not in d.action_ids:
                d.rep.err(where, f"counter '{v}' refers to unknown action")
    elif leaf == "week":
        if not (isinstance(v, int) or (isinstance(v, list) and 1 <= len(v) <= 2 and all(isinstance(x, int) for x in v))):
            d.rep.err(where, "week must be int or [from, to]")
        elif isinstance(v, list) and len(v) == 2 and v[0] > v[1]:
            d.rep.err(where, f"week range {v} is empty")
    elif leaf == "stage":
        for s in (v if isinstance(v, list) else [v]):
            if s not in d.stage_ids:
                d.rep.err(where, f"unknown stage '{s}'")
    elif leaf == "her":
        if v not in d.her_cats:
            d.rep.err(where, f"unknown her category '{v}'")
        else:
            ids = [cond["is"]] if "is" in cond else cond.get("in", [])
            if not ids:
                d.rep.err(where, "her condition needs 'is' or 'in'")
            for i in ids:
                if i not in d.her_cats[v]:
                    d.rep.err(where, f"unknown {v} '{i}'")
    elif leaf in ("flag", "notFlag"):
        d.flags_read[v].add(where)
    elif leaf == "item":
        if v not in d.item_ids:
            d.rep.err(where, f"unknown item '{v}'")
    elif leaf == "routine":
        if v not in d.routine_opts:
            d.rep.err(where, f"unknown routine '{v}'")
        else:
            ids = [cond["is"]] if "is" in cond else cond.get("in", [])
            if not ids:
                d.rep.err(where, "routine condition needs 'is' or 'in'")
            for i in ids:
                if i not in d.routine_opts[v]:
                    d.rep.err(where, f"unknown {v} option '{i}'")
    elif leaf == "lastAction":
        if v not in d.action_ids:
            d.rep.err(where, f"unknown action '{v}'")
    elif leaf == "lastPlace":
        ids = cond.get("in", []) if v == "any" else [v]
        for i in ids:
            if i not in d.place_ids:
                d.rep.err(where, f"unknown place '{i}'")
    elif leaf in ("memory", "notMemory"):
        d.mem_read[v].add(where)
    elif leaf == "beatDone":
        if v not in d.beat_ids:
            d.rep.err(where, f"unknown beat '{v}'")
    elif leaf == "fact":
        d.facts_read[v].add(where)
    elif leaf == "impression":
        d.imps_read[v].add(where)
    elif leaf == "weather":
        if v not in WEATHER:
            d.rep.err(where, f"weather must be one of {sorted(WEATHER)}")
        if v == "chance" and not keys & COND_OPS:
            d.rep.err(where, "weather:chance needs an operator")


def as_list(v):
    if v is None:
        return []
    return v if isinstance(v, list) else [v]


def check_effects(d, where, fx, card=None):
    if fx is None:
        return
    if not isinstance(fx, dict):
        d.rep.err(where, "effects must be an object")
        return
    caps = d.config.get("maxDeltaPerEffect", {})
    for k, v in fx.items():
        w = f"{where}.{k}"
        if k in d.stats:
            if not isinstance(v, (int, float)):
                d.rep.err(w, "stat delta must be a number")
            elif k in caps and abs(v) > caps[k]:
                d.rep.warn(w, f"delta {v} exceeds cap {caps[k]} (will be clamped)")
            continue
        if k not in EFFECT_KEYS:
            d.rep.err(w, f"unknown effect '{k}'")
            continue
        if k == "setFlag":
            for f in as_list(v):
                d.flags_written[f].add(where)
        elif k == "clearFlag":
            pass
        elif k == "remember":
            d.mem_written[v].add(where)
            if fx.get("slot", "recent") not in ("recent", "permanent"):
                d.rep.err(w, "slot must be recent|permanent")
        elif k in ("addItem", "useItem"):
            ids = list(v.keys()) if isinstance(v, dict) else as_list(v)
            for i in ids:
                if i not in d.item_ids:
                    d.rep.err(w, f"unknown item '{i}'")
        elif k == "schedule":
            for sc in as_list(v):
                cid = (sc or {}).get("card")
                if cid not in d.card_ids:
                    d.rep.err(w, f"schedules unknown card '{cid}'")
                else:
                    d.scheduled_cards.add(cid)
                if not isinstance((sc or {}).get("inWeeks", 1), int) or sc.get("inWeeks", 1) < 0:
                    d.rep.err(w, "inWeeks must be an int ≥ 0")
        elif k == "setRoutine":
            for r, o in (v or {}).items():
                if r not in d.routine_opts or o not in d.routine_opts[r]:
                    d.rep.err(w, f"unknown routine option {r}={o}")
        elif k in ("incr", "setCounter"):
            for c in (v or {}):
                d.counters_written[c].add(where)
        elif k == "reply":
            check_string(d, w, v)
        elif k == "date":
            if v != "her_favorite" and v not in d.place_ids:
                d.rep.err(w, f"unknown place '{v}'")
        elif k == "ending":
            if v not in d.ending_ids:
                d.rep.err(w, f"unknown ending '{v}'")
            d.endings_triggered.add(v)
        elif k == "fx":
            if d.haptics.get("patterns") and v not in d.haptics["patterns"]:
                d.rep.info(w, f"fx '{v}' has no haptic pattern (visual only)")
        elif k == "fact":
            for f in as_list(v):
                d.facts_written[f].add(where)
        elif k == "impression":
            for f in as_list(v):
                d.imps_written[f].add(where)
        elif k == "tier":
            if v not in TIERS:
                d.rep.err(w, f"tier must be one of {sorted(TIERS)}")


def check_her_map(d, where, m, value_is_effects=False):
    """{ category: { id: number | effects } }"""
    if m is None:
        return
    for cat, byid in m.items():
        if cat not in d.her_cats:
            d.rep.err(where, f"unknown her category '{cat}'")
            continue
        for i, val in (byid or {}).items():
            if i not in d.her_cats[cat]:
                d.rep.err(where, f"unknown {cat} '{i}'")
            if value_is_effects:
                check_effects(d, f"{where}.{cat}.{i}", val)


def check_minigame(d, where, mg):
    if not isinstance(mg, dict):
        d.rep.err(where, "minigame spec missing")
        return
    if mg.get("kind") not in MINIGAME_KINDS:
        d.rep.err(where, f"unknown minigame kind '{mg.get('kind')}'")
    t = mg.get("threshold", 0)
    if not (0 <= t <= 1):
        d.rep.err(where, "threshold must be in [0,1]")
    for s in (mg.get("scale") or {}):
        if s not in d.stats:
            d.rep.err(where, f"scale: unknown stat '{s}'")
    check_effects(d, f"{where}.onSuccess", mg.get("onSuccess"))
    check_effects(d, f"{where}.onFail", mg.get("onFail"))


def check_choice(d, card, idx, ch):
    where = f"{card['id']}.choices[{idx}]"
    check_string(d, where, ch.get("label"))
    check_string(d, where, ch.get("reply"))
    check_condition(d, f"{where}.requires", ch.get("requires"))
    t = ch.get("type", "safe")
    if t not in CHOICE_TYPES:
        d.rep.err(where, f"unknown type '{t}'")
    check_effects(d, f"{where}.effects", ch.get("effects"), card)
    for k in ("onSuccess", "onFail", "onCrit", "onCritFail"):
        check_effects(d, f"{where}.{k}", ch.get(k), card)
    if t == "roll":
        dc = ch.get("dc")
        if not isinstance(dc, int) or not (5 <= dc <= 25):
            d.rep.err(where, f"roll needs dc in 5..25 (got {dc})")
        if "onSuccess" not in ch and "onCrit" not in ch:
            d.rep.warn(where, "roll without onSuccess")
        if "onFail" not in ch:
            d.rep.warn(where, "roll without onFail")
        for cat, byid in (ch.get("mods") or {}).items():
            if cat in MOD_SPECIAL:
                for i in byid:
                    if cat == "items" and i not in d.item_ids:
                        d.rep.err(where, f"mods: unknown item '{i}'")
                    if cat == "flags":
                        d.flags_read[i].add(where)
                    if cat == "memory":
                        d.mem_read[i].add(where)
                    if cat == "facts":
                        d.facts_read[i].add(where)
                    if cat == "impressions":
                        d.imps_read[i].add(where)
            elif cat in d.her_cats:
                for i in byid:
                    if i not in d.her_cats[cat]:
                        d.rep.err(where, f"mods: unknown {cat} '{i}'")
            else:
                d.rep.err(where, f"mods: unknown category '{cat}'")
        for s in (ch.get("statMods") or {}):
            if s not in d.stats:
                d.rep.err(where, f"statMods: unknown stat '{s}'")
    elif ch.get("dc") is not None or ch.get("mods") is not None:
        d.rep.warn(where, f"dc/mods on a '{t}' choice are ignored")
    if t == "observe":
        obs = card.get("observe") or {}
        parts = obs.get("parts") or d.her.get("observeParts", [])
        if not card.get("observe"):
            d.rep.err(where, "observe choice on a card without 'observe'")
        if ch.get("answer") not in parts:
            d.rep.err(where, f"answer '{ch.get('answer')}' not in observe parts {parts}")
    if t == "minigame":
        check_minigame(d, f"{where}.minigame", ch.get("minigame"))
    if t == "branch":
        br = ch.get("branches") or []
        if not br:
            d.rep.err(where, "branch choice without branches")
        for i, b in enumerate(br):
            check_condition(d, f"{where}.branches[{i}].if", b.get("if"))
            check_effects(d, f"{where}.branches[{i}].effects", b.get("effects"), card)
        if br and "if" in br[-1]:
            d.rep.warn(where, "last branch has an 'if' — no fallback, some players get no outcome")
    check_her_map(d, f"{where}.affectionBy", ch.get("affectionBy"))
    if ch.get("love"):
        if ch["love"] not in d.her_cats.get("love", set()):
            d.rep.err(where, f"unknown love language '{ch['love']}'")
        d.loves_used[ch["love"]] += 1
    if ch.get("mine"):
        if ch["mine"] not in d.her_cats.get("mine", set()):
            d.rep.err(where, f"unknown mine '{ch['mine']}'")
        d.mines_used[ch["mine"]] += 1


def check_card(d, c):
    cid = c.get("id", "?")
    where = f"{c.get('_file')}:{cid}"
    if c.get("schema") not in (None, 1):
        d.rep.err(where, f"schema {c.get('schema')}")
    for k in ("id", "category", "text", "choices"):
        if k not in c:
            d.rep.err(where, f"missing '{k}'")
    check_string(d, cid, c.get("text"))
    check_string(d, cid, f"speaker.{c.get('speaker', 'her')}")
    for i, v in enumerate(c.get("variants") or []):
        check_condition(d, f"{cid}.variants[{i}].if", v.get("if"))
        check_string(d, f"{cid}.variants[{i}]", v.get("text"))
    if c.get("scene") is not None and c["scene"] not in d.place_ids:
        d.rep.err(cid, f"scene '{c['scene']}' is not a place id")
    if c.get("tone", "neutral") not in TONES:
        d.rep.err(cid, f"tone '{c.get('tone')}' not in {sorted(TONES)}")
    for s in c.get("stage") or []:
        if s not in d.stage_ids:
            d.rep.err(cid, f"unknown stage '{s}'")
    trig = c.get("trigger")
    check_condition(d, f"{cid}.trigger", trig, allow_meta=True)
    if trig and "weight" in trig and trig["weight"] <= 0:
        d.rep.err(cid, "weight must be > 0")
    check_effects(d, f"{cid}.onShow", c.get("onShow"), c)
    obs = c.get("observe")
    if obs:
        check_effects(d, f"{cid}.observe.onCorrect", obs.get("onCorrect"), c)
        check_effects(d, f"{cid}.observe.onWrong", obs.get("onWrong"), c)
    choices = c.get("choices") or []
    if not (2 <= len(choices) <= 5):
        d.rep.warn(cid, f"{len(choices)} choices (UI is designed for 2–5)")
    if choices and all("requires" in ch for ch in choices):
        d.rep.err(cid, "every choice has 'requires' — the card can show with nothing to pick")
    for i, ch in enumerate(choices):
        check_choice(d, c, i, ch)
    check_modes(d, c)


def check_modes(d, c):
    """Perspective cards (기획서 0-3): every perspective × choice has an outcome with a tier; a plain perspective exists."""
    cid = c.get("id", "?")
    modes = c.get("modes") or []
    choices = c.get("choices") or []
    for t in c.get("topics") or []:
        if t not in d.topics:
            d.rep.err(cid, f"unknown topic '{t}' (known: {', '.join(sorted(d.topics))})")
    if c.get("tier") not in (None, "", "core"):
        d.rep.err(cid, f"tier '{c.get('tier')}' — only 'core' or empty")
    for i, ch in enumerate(choices):
        if ch.get("stance", "") not in STANCES:
            d.rep.err(f"{cid}.choices[{i}]", f"stance '{ch.get('stance')}' — one of her, keep, own")
        if ch.get("byMode") and not modes:
            d.rep.err(f"{cid}.choices[{i}]", "byMode on a card without perspectives")
    if not modes:
        if c.get("tier") == "core":
            d.rep.err(cid, "tier core needs perspectives (modes)")
        return
    ids = [m.get("id") for m in modes]
    if len(set(ids)) != len(ids):
        d.rep.err(cid, f"duplicate perspective ids {ids}")
    if not any(m.get("plain") for m in modes):
        d.rep.err(cid, "no plain perspective — not every question should be a test (0-3 item 1)")
    for m in modes:
        mw = f"{cid}.modes.{m.get('id')}"
        if m.get("weight", 1) <= 0:
            d.rep.err(mw, "weight must be > 0")
        check_condition(d, f"{mw}.requires", m.get("requires"))
        for j, md in enumerate(m.get("mods") or []):
            check_condition(d, f"{mw}.mods[{j}]", md.get("if"))
            if not isinstance(md.get("x"), (int, float)) or md["x"] < 0:
                d.rep.err(f"{mw}.mods[{j}]", "x must be a number ≥ 0")
    for i, ch in enumerate(choices):
        bm = ch.get("byMode") or {}
        w = f"{cid}.choices[{i}]"
        for mid in ids:
            if mid not in bm:
                d.rep.err(w, f"no outcome for perspective '{mid}'")
        for mid, out in bm.items():
            if mid not in ids:
                d.rep.err(w, f"outcome for unknown perspective '{mid}'")
                continue
            branches = out if isinstance(out, list) else [{"then": out}]
            for k, b in enumerate(branches):
                bw = f"{w}.byMode.{mid}" + (f"[{k}]" if isinstance(out, list) else "")
                if "if" in b:
                    check_condition(d, f"{bw}.if", b["if"])
                elif isinstance(out, list) and k != len(branches) - 1:
                    d.rep.err(bw, "only the last branch may omit 'if'")
                fx = b.get("then") or {}
                if fx.get("tier") not in TIERS:
                    d.rep.err(bw, f"outcome needs a tier ({', '.join(sorted(TIERS))})")
                check_effects(d, bw, fx, c)
    # each choice should be the best answer somewhere (no dominant choice) — reported by the simulator's
    # --modes report with weights; here only the cheap structural check: a choice that is "worse" everywhere.
    for i, ch in enumerate(choices):
        tiers = set()
        for out in (ch.get("byMode") or {}).values():
            for b in (out if isinstance(out, list) else [{"then": out}]):
                tiers.add((b.get("then") or {}).get("tier"))
        if tiers == {"worse"}:
            d.rep.warn(f"{cid}.choices[{i}]", "worse under every perspective — nobody would pick it twice")


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    strict = "--strict" in sys.argv
    here = os.path.dirname(os.path.abspath(__file__))
    root = args[0] if args else os.path.join(here, "..", "unity", "Assets", "StreamingAssets", "data")
    rep = Report()
    d = Data(root, rep)

    if d.config.get("schema") != 1:
        rep.err("config", f"schema {d.config.get('schema')} != 1")

    for kind, lst in (("card", d.cards), ("action", d.actions), ("item", d.items), ("place", d.places),
                      ("ending", d.endings), ("routine", d.routines), ("beat", d.beats)):
        for k, n in Counter(x.get("id") for x in lst).items():
            if n > 1:
                rep.err(kind, f"duplicate id '{k}' ×{n}")

    # Static tables
    for s in d.stats:
        check_string(d, "config.startStats", f"stat.{s}")
    for cat, lst in d.her.get("elements", {}).items():
        for e in lst:
            check_string(d, f"her.{cat}.{e['id']}", e.get("name"))
            check_string(d, f"her.{cat}.{e['id']}", e.get("desc"))
    for f in d.her.get("taste", {}).get("food", {}).get("pool", []):
        check_string(d, "her.taste.food", f"food.{f}")
    for p in d.her.get("taste", {}).get("places", {}).get("pool", []):
        if p not in d.place_ids:
            rep.err("her.taste.places", f"unknown place '{p}'")
    for part in d.her.get("observeParts", []):
        check_string(d, "her.observeParts", f"observe.{part}")
    for r in ("liked", "neutral", "disliked"):
        check_string(d, "date", f"date.react.{r}")
    for a in d.actions:
        w = f"action.{a['id']}"
        check_string(d, w, a.get("name"))
        check_string(d, w, a.get("desc"))
        check_condition(d, f"{w}.requires", a.get("requires"))
        check_effects(d, f"{w}.effects", a.get("effects"))
        if a.get("minigame"):
            check_minigame(d, f"{w}.minigame", a["minigame"])
        for o in a.get("options") or []:
            check_string(d, f"{w}.{o['id']}", o.get("name"))
            check_condition(d, f"{w}.{o['id']}.requires", o.get("requires"))
            check_effects(d, f"{w}.{o['id']}.effects", o.get("effects"))
            if o.get("minigame"):
                check_minigame(d, f"{w}.{o['id']}.minigame", o["minigame"])
        if a.get("optionsFrom") not in (None, "places"):
            rep.err(w, f"optionsFrom '{a.get('optionsFrom')}' not supported")
    for r in d.routines:
        check_string(d, f"routine.{r['id']}", r.get("name"))
        if r.get("default") not in d.routine_opts[r["id"]]:
            rep.err(f"routine.{r['id']}", f"default '{r.get('default')}' is not an option")
        for o in r.get("options", []):
            w = f"routine.{r['id']}.{o['id']}"
            check_string(d, w, o.get("name"))
            check_effects(d, f"{w}.weekly", o.get("weekly"))
            check_effects(d, f"{w}.dateEffects", o.get("dateEffects"))
            check_her_map(d, f"{w}.herMods", o.get("herMods"), value_is_effects=True)
    for p in d.places:
        check_string(d, f"place.{p['id']}", p.get("name"))
        check_effects(d, f"place.{p['id']}.effects", p.get("effects"))
    for it in d.items:
        w = f"item.{it['id']}"
        check_string(d, w, it.get("name"))
        check_string(d, w, it.get("desc"))
        check_effects(d, f"{w}.onBuy", it.get("onBuy"))
        check_effects(d, f"{w}.weekly", it.get("weekly"))
    for e in d.endings:
        w = f"ending.{e['id']}"
        check_string(d, w, e.get("title"))
        check_string(d, w, e.get("text"))
        check_condition(d, f"{w}.when", e.get("when"))
        if e.get("kind") not in ("instant", "final", "triggered"):
            rep.err(w, f"kind '{e.get('kind')}'")
    finals_without_when = [e for e in d.endings if e.get("kind") == "final" and not e.get("when")]
    if not finals_without_when:
        rep.warn("endings", "no unconditional 'final' ending — engine falls back to friend_zone")
    check_effects(d, "config.weekly.effects", d.config.get("weekly", {}).get("effects"))
    # Keys the code builds at run time (no card names them, so check them here).
    for k in ("ui.week", "ui.weather.check", "ui.weather.chance", "ui.weather.umbrella", "ui.weather.packed",
              "ui.scenarios", "ui.scenario.ended", "ui.scenario.again", "ui.scenario.back",
              "ui.record.title", "ui.record.copy", "ui.record.saved"):
        check_string(d, "ui", k)
    for t in TIERS:
        check_string(d, "tier", f"tier.{t}")

    for c in d.cards:
        check_card(d, c)

    # Beats
    for b in d.beats:
        w = f"beat.{b['id']}"
        if b.get("card") not in d.card_ids:
            rep.err(w, f"unknown card '{b.get('card')}'")
            continue
        wk = b.get("weeks")
        if not (isinstance(wk, list) and len(wk) == 2 and wk[0] <= wk[1]):
            rep.err(w, "weeks must be [from, to]")
        card = next(c for c in d.cards if c.get("id") == b["card"])
        if card.get("pool", True):
            rep.warn(w, f"beat card '{card['id']}' is also in the random pool (set pool:false)")
        if json.dumps(card.get("trigger")).find('"her"') >= 0:
            rep.warn(w, "beat trigger depends on her traits — some girls never get this beat")
        free = [ch for ch in card.get("choices", []) if "requires" not in ch]
        if not free:
            rep.err(w, "beat card has no unconditional choice")
        if b.get("doneFlag"):
            d.flags_read[b["doneFlag"]].add(w)
        if b.get("position") not in (None, "last"):
            rep.err(w, f"position '{b.get('position')}'")

    # Designated test scenes: a fixed situation around one card (flags and counters set here are test setup, not
    # content writes, so they do not count as "recorded somewhere").
    seen = set()
    for sc in d.scenarios:
        w = f"scenario.{sc.get('id')}"
        if sc.get("id") in seen:
            rep.err(w, "duplicate id")
        seen.add(sc.get("id"))
        if sc.get("card") not in d.card_ids:
            rep.err(w, f"unknown card '{sc.get('card')}'")
        check_string(d, w, sc.get("title"))
        week = sc.get("week", 1)
        if not (isinstance(week, int) and 1 <= week <= d.config.get("weeks", 4)):
            rep.err(w, f"week {week} outside 1..{d.config.get('weeks', 4)}")
        if sc.get("stage") and sc["stage"] not in d.stage_ids:
            rep.err(w, f"unknown stage '{sc['stage']}'")
        for k, v in (sc.get("stats") or {}).items():
            if k not in d.stats:
                rep.err(w, f"unknown stat '{k}'")
            if not isinstance(v, int):
                rep.err(w, f"stat '{k}' must be an integer")
        for k, v in (sc.get("counters") or {}).items():
            if not isinstance(v, int):
                rep.err(w, f"counter '{k}' must be an integer")
            if k.startswith("fact.") and k[5:] not in d.facts_read:
                rep.warn(w, f"presets {k} but no card reads it")
            if k.startswith("imp.") and k[4:] not in d.imps_read:
                rep.warn(w, f"presets {k} but no card reads it")
        if sc.get("place") and sc["place"] not in d.place_ids:
            rep.err(w, f"unknown place '{sc['place']}'")
        wx = sc.get("weather") or {}
        if wx and not (isinstance(wx.get("chance", 0), int) and 0 <= wx.get("chance", 0) <= 100):
            rep.err(w, "weather.chance must be 0..100")
        for k in wx:
            if k not in ("chance", "rain", "checked", "umbrella"):
                rep.err(w, f"weather.{k} unknown")
        if not sc.get("note"):
            rep.warn(w, "no note — say what the scene tests")

    # Story holes
    beat_cards = {b.get("card") for b in d.beats}
    for c in d.cards:
        if not c.get("pool", True) and c["id"] not in d.scheduled_cards and c["id"] not in beat_cards:
            rep.err(c["id"], "pool:false but nothing schedules it and it is not a beat — unreachable")
    for f, where in sorted(d.flags_read.items()):
        if f not in d.flags_written and f not in ENGINE_FLAGS and not f.startswith(ENGINE_FLAG_PREFIXES):
            rep.err(f"flag '{f}'", f"read at {sorted(where)[0]} but never set")
    for f, where in sorted(d.flags_written.items()):
        if f not in d.flags_read and f not in ENGINE_READ_FLAGS:
            rep.info(f"flag '{f}'", "set but never read (fine for future content)")
    for m, where in sorted(d.mem_read.items()):
        if m not in d.mem_written:
            rep.err(f"memory '{m}'", f"recalled at {sorted(where)[0]} but never remembered")
    for m in sorted(d.mem_written):
        if m not in d.mem_read:
            rep.info(f"memory '{m}'", "remembered but never recalled yet")
    for c, where in sorted(d.counters_read.items()):
        if c not in d.counters_written and not c.startswith("action.") and c not in ENGINE_COUNTERS:
            rep.err(f"counter '{c}'", "read but never written")
    for kind, read, written in (("fact", d.facts_read, d.facts_written), ("impression", d.imps_read, d.imps_written)):
        for f, where in sorted(read.items()):
            if f not in written:
                rep.err(f"{kind} '{f}'", f"read at {sorted(where)[0]} but nothing records it")
        for f in sorted(written):
            if f not in read:
                rep.warn(f"{kind} '{f}'", "recorded but never read — a memory nobody brings back (0-1 rule)")
    for e in d.endings:
        if e.get("kind") == "triggered" and e["id"] not in d.endings_triggered:
            rep.err(f"ending '{e['id']}'", "triggered ending that no effect triggers")

    # Coverage
    for m in sorted(d.her_cats.get("mine", [])):
        if d.mines_used[m] == 0:
            rep.warn(f"mine '{m}'", "no choice can step on it")
    for l in sorted(d.her_cats.get("love", [])):
        if d.loves_used[l] == 0:
            rep.warn(f"love '{l}'", "no choice speaks it")

    # String tokens
    tok_re = re.compile(r"\{([A-Za-z0-9]+)(?::([^}]*))?\}")
    for k, s in d.strings.items():
        for name, part in tok_re.findall(s):
            if not name.isdigit() and name not in TOKENS:
                rep.err(f"string '{k}'", f"unknown token {{{name}}}")
            if part and part not in PARTICLES:
                rep.err(f"string '{k}'", f"unknown particle pair '{part}'")
    unused = [k for k in d.strings if k not in d.strings_used and not k.startswith(("ui.", "intro.", "stage.", "mine.", "love.", "card.observe.", "action.date.locked", "observe."))]
    for k in unused:
        rep.info(f"string '{k}'", "not referenced by data")

    # Art coverage: every look her_gen can roll has sprites (Resources/Art/sprites.json, tools/art/build_art.py)
    art_path = os.path.join(root, "..", "..", "Resources", "Art", "sprites.json")
    if os.path.exists(art_path):
        art = json.load(open(art_path, encoding="utf-8"))
        sprites = art.get("sprites", {})
        looks = d.her.get("looks", {})
        need = []
        for h in looks.get("hair", []):
            need += [f"her_hair_{h}_front", f"her_hair_{h}_back"]
        for st in looks.get("style", []):
            need += [f"bust_{st}", f"bust_{st}_crossed"]
            if st not in art.get("sleeves", {}):
                rep.err("art", f"sleeve color missing for style '{st}'")
        for acc in looks.get("accessory", []):
            if acc != "none":
                need.append(f"acc_{acc}")
        for hc in looks.get("hairColor", []):
            if hc not in art.get("hairColors", {}):
                rep.err("art", f"hair color '{hc}' has no tint in sprites.json")
        for p in d.places:
            need.append(f"bg_{p['id']}")
        need.append("bg_default")
        # The hero: every hairstyle the shop sells, plus the cap and the face layers (StickHero.cs)
        # StageModel: "basic" before any haircut, "disaster" after a failed one, else the haircut option id
        hero_hair = {"basic", "disaster"}
        for a in d.actions:
            if a["id"] == "haircut":
                hero_hair |= {o["id"] for o in a.get("options", [])}
        need += [f"hero_hair_{h}" for h in sorted(hero_hair)]
        need += ["hero_head", "hero_cap", "hero_cap_brim", "hero_blush"]
        for sid in need:
            if sid not in sprites:
                rep.err("art", f"missing sprite '{sid}'")
            elif not os.path.exists(os.path.join(os.path.dirname(art_path), sid + ".png")):
                rep.err("art", f"sprite '{sid}' has no PNG")
    else:
        rep.warn("art", "Resources/Art/sprites.json not found — run tools/art/build_art.py")

    # Font coverage: the subset UI font must contain every character of every string
    charset_path = os.path.join(here, "fonts", "charset.txt")
    if os.path.exists(charset_path):
        covered = set(open(charset_path, encoding="utf-8").read()) | {"\n", "\t"}
        for k, sv in d.strings.items():
            bad = sorted({ch for ch in sv if ch not in covered})
            if bad:
                rep.err(f"string '{k}'", f"characters not in the UI font subset: {''.join(bad)} — rerun tools/fonts/subset_fonts.py")

    # Summary
    print(f"data: {os.path.abspath(root)}")
    cats = Counter(c.get("category") for c in d.cards)
    tones = Counter(c.get("tone", "neutral") for c in d.cards)
    types = Counter(ch.get("type", "safe") for c in d.cards for ch in c.get("choices", []))
    target = 250
    print(f"cards {len(d.cards)}/{target} (launch target) · choices {sum(types.values())} · strings {len(d.strings)}")
    print("  category: " + ", ".join(f"{k} {v}" for k, v in cats.most_common()))
    print("  tone:     " + ", ".join(f"{k} {v}" for k, v in tones.most_common()))
    print("  choice:   " + ", ".join(f"{k} {v}" for k, v in types.most_common()))
    print("  mines:    " + ", ".join(f"{m} {d.mines_used[m]}" for m in sorted(d.her_cats.get("mine", []))))
    print("  love:     " + ", ".join(f"{m} {d.loves_used[m]}" for m in sorted(d.her_cats.get("love", []))))
    for title, lst in (("ERROR", rep.errors), ("WARN", rep.warnings)):
        for line in lst:
            print(f"{title}  {line}")
    if "--verbose" in sys.argv:
        for line in rep.infos:
            print(f"info  {line}")
    print(f"\n{len(rep.errors)} error(s), {len(rep.warnings)} warning(s), {len(rep.infos)} info")
    if rep.errors or (strict and rep.warnings):
        sys.exit(1)


if __name__ == "__main__":
    main()
