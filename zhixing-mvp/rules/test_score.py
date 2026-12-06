# -*- coding: utf-8 -*-
"""四轴箱结算评分的验收自测：两套官方用例 + 边界与异常。

跑法（在 zhixing-mvp 目录下）：
    python rules/test_score.py
或：
    python -m rules.test_score

数据直接读真实的 data/scenario.json 和 data/results/*.json，不再用 fixture。
两套官方用例来自《目前每人任务.docx》涂李康第 2 条：
    用例 A  四箱全对且三分钟内完成 -> 预期 100
    用例 B  只把 2L 的动作和时限都选错，其他条件相同 -> 预期 87.5
"""

import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
MVP = os.path.dirname(HERE)
REPO = os.path.dirname(MVP)
DATA = os.path.join(MVP, "data")
sys.path.insert(0, HERE)

from score import settle, build_cases, _grade  # noqa: E402

SCORE_JSON = os.path.join(REPO, "unity方案", "score.json")
SCENARIO_JSON = os.path.join(DATA, "scenario.json")
RESULTS_DIR = os.path.join(DATA, "results")

# 队伍文档规定的场次等级，用来校验数据与规则是否一致
EXPECT_LEVEL = {"1L": "normal", "1R": "warning", "2L": "attention", "2R": "severe"}


def load_all():
    with open(SCORE_JSON, "r", encoding="utf-8") as f:
        cfg = json.load(f)
    with open(SCENARIO_JSON, "r", encoding="utf-8") as f:
        scenario = json.load(f)
    cases = []
    for b in scenario["bindings"]:
        path = os.path.join(RESULTS_DIR, b["case_id"] + ".json")
        with open(path, "r", encoding="utf-8") as f:
            cases.append(json.load(f))
    return cfg, scenario, cases


def perfect(cfg, scenario, cases, elapsed=170.0):
    """用例 A：四箱全对。"""
    by_pos = build_cases(scenario, cases)
    axles = {}
    for b in scenario["bindings"]:
        pos = b["position"]
        level = by_pos[pos]["level"]
        axles[pos] = {
            "diagnosed": True,
            "diagnosis_case_id": b["case_id"],
            "action": cfg["expected_action"][level],
            "workorder": {
                "position": pos,
                "deadline": cfg["expected_deadline"][level],
            },
        }
    return {"elapsed_sec": elapsed, "axles": axles}


def run(title, state, cfg, scenario, cases, expect_total, expect_grade,
        show_rows=False):
    r = settle(state, scenario, cases, cfg)
    ok = r["total"] == expect_total and r["grade"] == expect_grade
    print("[%s] %-32s 总分 %6.2f  评级 %s  分项 %s"
          % ("PASS" if ok else "FAIL", title, r["total"], r["grade"], r["items"]))
    if not ok:
        print("        期望 %.2f / %s，实际 %.2f / %s"
              % (expect_total, expect_grade, r["total"], r["grade"]))
    if show_rows or not ok:
        for row in r["axles"]:
            print("        %-2s %-9s 诊断%5.2f 处置%5.2f 工单%5.2f  %s"
                  % (row["position"], row["level"], row["diagnosis"],
                     row["disposition"], row["workorder"], row["notes"]))
    return ok, r


def check_levels(scenario, cases):
    """先确认数据落位和队伍文档一致，不一致就不用往下跑了。"""
    by_pos = build_cases(scenario, cases)
    bad = []
    print("【场次与等级核对】")
    for pos, want in EXPECT_LEVEL.items():
        c = by_pos[pos]
        got = c["level"]
        mark = "OK  " if got == want else "差异"
        syn = (c.get("provenance") or {}).get("synthetic")
        print("  %s %-18s pred=%-6s 置信度 %.4f  等级 %-9s 期望 %-9s 加噪=%s"
              % (mark, pos + "/" + c["case_id"], c["label_pred"],
                 c["confidence"], got, want, syn))
        if got != want:
            bad.append((pos, want, got))
    print()
    return not bad, by_pos


def main():
    cfg, scenario, cases = load_all()
    print("score.json v%s  权重 %s  限时 %ss"
          % (cfg["version"], cfg["weights"], cfg["time_limit_sec"]))
    print("场次 %s（%s）" % (scenario.get("id"), scenario.get("name")))
    print()

    ok_levels, _ = check_levels(scenario, cases)
    ok_list = [ok_levels]

    print("【官方验收用例】")
    ok, _ = run("用例A 四箱全对 170s -> 100", perfect(cfg, scenario, cases, 170),
                cfg, scenario, cases, 100, "S")
    ok_list.append(ok)
    print()

    s = perfect(cfg, scenario, cases, 170)
    s["axles"]["2L"]["action"] = "immediate"           # 参考是 recheck（复测）
    s["axles"]["2L"]["workorder"]["deadline"] = "now"  # 参考是 7d
    ok, _ = run("用例B 2L 动作+时限都错 -> 87.5", s,
                cfg, scenario, cases, 87.5, "A", show_rows=True)
    ok_list.append(ok)
    print("\n  用例 B 的 12.5 分拆解：")
    print("    2L 处置  选 immediate，参考 recheck  -> 0 / 7.5   扣 7.5")
    print("    2L 工单  时限选 now，参考 7d          -> 0 / 5     扣 5.0")
    print("    合计 100 - 12.5 = 87.5\n")

    print("【用时档位边界】")
    for sec, exp in [(0, 100), (180, 100), (181, 95), (210, 95), (211, 90), (240, 90)]:
        ok, _ = run("用时 %ds" % sec, perfect(cfg, scenario, cases, sec),
                    cfg, scenario, cases, exp, _grade(exp, cfg))
        ok_list.append(ok)
    print()

    print("【单点异常】")
    for title, mutate, exp in [
        ("2L 诊断绑错箱", lambda a: a["2L"].update(diagnosis_case_id="outer_01"), 90),
        ("2L 漏跑诊断", lambda a: a["2L"].update(diagnosed=False), 90),
        ("2L 只动作错(过度处置)", lambda a: a["2L"].update(action="immediate"), 92.5),
        ("2L 只时限错", lambda a: a["2L"]["workorder"].update(deadline="now"), 95),
        ("1R 工单轴箱填错", lambda a: a["1R"]["workorder"].update(position="1L"), 95),
        ("1L 正常箱过度处置", lambda a: a["1L"].update(action="immediate"), 92.5),
    ]:
        s = perfect(cfg, scenario, cases)
        mutate(s["axles"])
        ok, _ = run(title, s, cfg, scenario, cases, exp, _grade(exp, cfg))
        ok_list.append(ok)
    print()

    print("【极端】")
    ok, _ = run("什么都不做 20s -> 10", {"elapsed_sec": 20, "axles": {}},
                cfg, scenario, cases, 10, "C")
    ok_list.append(ok)
    print()

    print("%d / %d 通过" % (sum(ok_list), len(ok_list)))
    return 0 if all(ok_list) else 1


if __name__ == "__main__":
    sys.exit(main())
