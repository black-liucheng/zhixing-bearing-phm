# -*- coding: utf-8 -*-
"""score.py 的自测：把几种典型打法跑一遍，看分数和评级对不对。

跑法（在 zhixing-mvp 目录下）：
    python rules/test_score.py
或：
    python -m rules.test_score
"""

import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
MVP = os.path.dirname(HERE)
REPO = os.path.dirname(MVP)
sys.path.insert(0, HERE)

from score import settle  # noqa: E402

SCORE_JSON = os.path.join(REPO, "unity方案", "score_v1.1_draft.json")
CASES_JSON = os.path.join(REPO, "unity方案", "cases.json")


def load():
    with open(SCORE_JSON, "r", encoding="utf-8") as f:
        cfg = json.load(f)
    with open(CASES_JSON, "r", encoding="utf-8") as f:
        cases = json.load(f)["cases"]
    return cfg, cases


def perfect(cases, cfg, elapsed=150.0):
    """一局全对：可疑轴箱都标了、都诊断了、处置和工单字段全对。"""
    axles = {}
    for c in cases:
        exp = cfg["expected_disposition"][c["level"]]
        suspicious = c["level"] != "normal"
        axles[c["position"]] = {
            "flagged": suspicious,
            "diagnosed": suspicious,
            "disposition": exp,
            "workorder": {
                "position": c["position"],
                "action": exp,
                "deadline": cfg["deadline_bucket"][c["level"]],
            },
        }
    return {"elapsed_sec": elapsed, "axles": axles}


def run(title, state, cases, cfg, expect_total, expect_grade):
    r = settle(state, cases, cfg)
    ok = r["total"] == expect_total and r["grade"] == expect_grade
    mark = "PASS" if ok else "FAIL"
    print("[%s] %-34s 总分 %3d  评级 %s   分项 %s"
          % (mark, title, r["total"], r["grade"], r["items"]))
    if not ok:
        print("        期望 %d / %s，实际 %d / %s"
              % (expect_total, expect_grade, r["total"], r["grade"]))
        for row in r["axles"]:
            print("        %s %s -> %s" % (row["position"], row["level"], row["notes"]))
    return ok


def main():
    cfg, cases = load()
    print("案例数 %d，权重 %s，限时 %ss\n"
          % (len(cases), cfg["weights"], cfg["time_limit_sec"]))

    results = []

    # 1. 全对，2 分 30 秒完成
    results.append(run("全对 / 150s", perfect(cases, cfg, 150.0),
                       cases, cfg, 100, "S"))

    # 2. 全对但刚好卡在 3 分钟
    results.append(run("全对 / 180s 卡线", perfect(cases, cfg, 180.0),
                       cases, cfg, 100, "S"))

    # 3. 全对但超 30 秒
    results.append(run("全对 / 210s 超 30s", perfect(cases, cfg, 210.0),
                       cases, cfg, 95, "S"))

    # 4. 全对但超 60 秒，耗时项扣光
    results.append(run("全对 / 240s 超 60s", perfect(cases, cfg, 240.0),
                       cases, cfg, 90, "S"))

    # 5. 漏掉 1R（滚动体，关注级）整个轴箱没处理
    s = perfect(cases, cfg)
    s["axles"]["1R"] = {"flagged": False, "diagnosed": False,
                        "disposition": None, "workorder": {}}
    results.append(run("漏报 1R 整轴箱", s, cases, cfg, 78, "A"))

    # 6. 所有处置都欠一档（该立即扣修的选成计划修）
    s = perfect(cases, cfg)
    order = cfg["dispositions"]
    ids = [d["id"] for d in order]
    for pos, st in s["axles"].items():
        i = ids.index(st["disposition"])
        st["disposition"] = ids[max(0, i - 1)]
        st["workorder"]["action"] = st["disposition"]
    # 40 + (7.5 一致的 1L + 3.75×3) + (20 - 3×5/3) + 10 = 83.75 -> 84
    results.append(run("全部处置欠一档", s, cases, cfg, 84, "A"))

    # 7. 正常轴箱 1L 误报（但处置仍选对）
    s = perfect(cases, cfg)
    s["axles"]["1L"]["flagged"] = True
    results.append(run("1L 误报 / 处置仍对", s, cases, cfg, 90, "S"))

    # 8. 正常轴箱 1L 误报且过度处置
    s = perfect(cases, cfg)
    s["axles"]["1L"]["flagged"] = True
    s["axles"]["1L"]["diagnosed"] = True
    s["axles"]["1L"]["disposition"] = "immediate"
    s["axles"]["1L"]["workorder"]["action"] = "immediate"
    s["axles"]["1L"]["workorder"]["deadline"] = "now"
    # 30 + 22.5 + (5/3 + 15) + 10 = 79.17 -> 79
    results.append(run("1L 误报 + 过度处置", s, cases, cfg, 79, "A"))

    # 9. 什么都不做（只按了提交）
    results.append(run("什么都不做", {"elapsed_sec": 20.0, "axles": {}},
                       cases, cfg, 20, "C"))

    # 10. 降级到 2 案例时权重自动均分（对应检查点 CP3 的砍案例预案）
    two = [c for c in cases if c["level"] in ("normal", "severe")]
    results.append(run("只有 2 案例 / 全对", perfect(two, cfg),
                       two, cfg, 100, "S"))

    print("\n%d / %d 通过" % (sum(results), len(results)))
    return 0 if all(results) else 1


if __name__ == "__main__":
    sys.exit(main())
