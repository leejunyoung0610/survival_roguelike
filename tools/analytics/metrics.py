#!/usr/bin/env python3
"""
Soft-launch metrics from the analytics event stream (docs/ANALYTICS.md) — the numbers the 기획서 20-3 gates use.

  python3 tools/analytics/metrics.py events.jsonl [more.jsonl …]        # report
  python3 tools/analytics/metrics.py events.jsonl --json out.json       # machine-readable
  python3 tools/analytics/metrics.py events.jsonl --truth events.truth.json   # test against simulator ground truth

Definitions (UTC days):
  Dn retention  = installs active on install_day + n  /  installs whose install_day + n is inside the data window
  completion    = run_end / run_start
  drop-off      = for runs that never ended: the last card shown (where players quit)
  choice split  = share of each choice per card (balance: a choice nobody picks is dead content)
"""
import json
import sys
from collections import Counter, defaultdict
from datetime import date


def day(ts):
    return date.fromisoformat(ts[:10])


def load(paths):
    for p in paths:
        with open(p, encoding="utf-8") as f:
            for line in f:
                line = line.strip()
                if line:
                    yield json.loads(line)


def compute(events):
    installs = {}
    active = defaultdict(set)
    last_day = None
    runs_started = runs_ended = 0
    endings = Counter()
    shown = Counter()
    choices = defaultdict(Counter)
    open_run_last_card = {}        # (install, session) → last card in an unfinished run
    dropped = Counter()
    mines = Counter()
    rolls = Counter()
    sessions = set()
    for e in events:
        inst = e["install"]
        d = day(e["ts"])
        installs.setdefault(inst, date.fromisoformat(e["installDay"]))
        active[inst].add(d)
        last_day = d if last_day is None or d > last_day else last_day
        key = (inst, e.get("session"))
        sessions.add(key)
        ev = e["ev"]
        if ev == "run_start":
            if key in open_run_last_card:
                dropped[open_run_last_card[key]] += 1
            runs_started += 1
            open_run_last_card[key] = "(before first card)"
        elif ev == "card_shown":
            shown[e["card"]] += 1
            if key in open_run_last_card:
                open_run_last_card[key] = e["card"]
        elif ev == "choice":
            choices[e["card"]][e["index"]] += 1
        elif ev == "run_end":
            runs_ended += 1
            endings[e["ending"]] += 1
            open_run_last_card.pop(key, None)
        elif ev == "mine_hit":
            mines[e["mine"]] += 1
        elif ev == "roll":
            rolls[e["outcome"]] += 1
    for k, card in open_run_last_card.items():
        dropped[card] += 1

    def retention(n):
        cohort = [i for i, d0 in installs.items() if (d0.toordinal() + n) <= last_day.toordinal()]
        if not cohort:
            return None
        back = sum(1 for i in cohort if date.fromordinal(installs[i].toordinal() + n) in active[i])
        return back / len(cohort), len(cohort)

    out = {
        "installs": len(installs),
        "sessions": len(sessions),
        "d1": retention(1), "d7": retention(7),
        "runs_started": runs_started, "runs_ended": runs_ended,
        "completion": runs_ended / runs_started if runs_started else None,
        "endings": dict(endings),
        "dropoff": dict(dropped.most_common()),
        "choice_split": {c: {str(i): n for i, n in sorted(cnt.items())} for c, cnt in choices.items()},
        "cards_shown": dict(shown.most_common()),
        "mines": dict(mines),
        "rolls": dict(rolls),
    }
    return out


def report(m):
    pct = lambda v: f"{v * 100:.1f}%" if v is not None else "—"
    print(f"installs {m['installs']} · sessions {m['sessions']}")
    for n in ("d1", "d7"):
        v = m[n]
        print(f"{n.upper()} retention  {pct(v[0]) if v else '—'}  (cohort {v[1] if v else 0})")
    print(f"runs {m['runs_started']} started, {m['runs_ended']} ended → completion {pct(m['completion'])}")
    total = sum(m["endings"].values()) or 1
    print("endings  " + ", ".join(f"{k} {v / total * 100:.1f}%" for k, v in sorted(m["endings"].items(), key=lambda kv: -kv[1])))
    if m["dropoff"]:
        print("quit at  " + ", ".join(f"{k} {v}" for k, v in list(m["dropoff"].items())[:6]))
    dead = []
    for card, split in m["choice_split"].items():
        tot = sum(split.values())
        for i, n in split.items():
            if tot >= 50 and n / tot < 0.03:
                dead.append(f"{card}#{i} {n / tot * 100:.1f}%")
    if dead:
        print("rarely picked (<3%, ≥50 picks): " + ", ".join(dead[:10]))


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    opt = lambda n: sys.argv[sys.argv.index(n) + 1] if n in sys.argv else None
    truth_path, json_path = opt("--truth"), opt("--json")
    paths = [a for a in args if a not in (truth_path, json_path)]
    if not paths:
        print(__doc__)
        return 2
    m = compute(load(paths))
    report(m)
    if json_path:
        json.dump(m, open(json_path, "w"), ensure_ascii=False, indent=1, default=str)
    if truth_path:
        t = json.load(open(truth_path))
        problems = []
        for k in ("installs", "runs_started", "runs_ended"):
            if m[k] != t[k]:
                problems.append(f"{k}: {m[k]} != {t[k]}")
        for k in ("d1", "d7", "completion"):
            got = m[k][0] if isinstance(m[k], tuple) else m[k]
            if abs(got - t[k]) > 1e-5:
                problems.append(f"{k}: {got:.6f} != {t[k]:.6f}")
        if m["endings"] != t["endings"]:
            problems.append(f"endings {m['endings']} != {t['endings']}")
        if problems:
            print("✗ metrics disagree with ground truth: " + "; ".join(problems))
            return 1
        print("✓ metrics match the simulator's ground truth (installs, D1, D7, completion, endings)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
