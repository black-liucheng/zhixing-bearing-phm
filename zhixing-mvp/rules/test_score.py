# -*- coding: utf-8 -*-
"""四轴箱结算评分的验收自测：两套官方用例 + 边界与异常。

跑法（在 zhixing-mvp 目录下）：
    python rules/test_score.py
或：
    python -m rules.test_score

两套官方用例来自《目前每人任务.docx》涂李康第 2 条：
    用例 A  四箱全对且三分钟内完成 -> 预期 100
    用例 B  只把 2L 的动作和时限都选错，其他条件相同 -> 预期 87.5

注意：刘晨的 scenario.json 尚未交付，这里用与队伍文档一致的内置 fixture。
他交付后把 FIXTURE_* 换成读真实文件即可，预期分数不变。
"""

import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
MVP = os.path.dirname(HERE)
REPO = os.path.dirname(MVP)
sys.path.insert(0, HERE)

from score import settle, build_cases  # noqa: E402

SCORE_JSON = os.path.join(REPO, "unity方案", "score.json")


# ------------------------------------------------------------------ fixture
# 与《目前每人任务.docx》的固定场次完全一致：
#   1L normal_01 正常 / 1R warning_01 预警 / 2L uncertain_01 关注 / 2R outer_01 严重
# 2L 是加噪演示样本：模型判"内圈 58.01%"，真值是外圈，等级落在关注。
FIXTURE_SCENARIO = {
    "bindings": [
        {"position": "1L", "case_id": "normal_01"},
        {"position": "1R", "case_id": "warning_01"},
        {"position": "2L", "case_id": "uncertain_01"},
        {"position": "2R", "case_id": "outer_01"},
    ]
}

FIXTURE_CASES = [
    {"case_id": "normal_01", "position": "1L", "label_true": "normal",
     "label_pred": "normal", "confidence": 0.96},
    {"case_id": "warning_01", "position": "1R", "label_true": "outer",
     "label_pred": "outer", "confidence": 0.79},
    {"case_id": "uncertain_01", "position": "2L", "label_true": "outer",
     "label_pred": "inner", "confidence": 0.5801},
    {"case_id": "outer_01", "position": "2R", "label_true": "outer",
     "label_pred": "outer", "confidence": 0.94},
]


def load_cfg():
    with open(SCORE_JSON, "r", encoding="utf-8") as f:
        return json.load(f)


def perfect(cfg, elapsed=170.0):
    """用例 A：四箱全对。"""
    axles = {}
    for b in FIXTURE_SCENARIO["bindings"]:
        pos = b["position"]
        case = next(c for c in FIXTURE_CASES if c["case_id"] == b["case_id"])
        # 用规则引擎定等级，避免手写等级与 warning_rules 不一致
        level = build_cases({"bindings": [b]}, [case])[pos]["level"]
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


# ------------------------------------------------------------------ 跑测

def run(title, state, cfg, expect_total, expect_grade, show_rows=False):
    r = settle(state, FIXTURE_SCENARIO, FIXTURE_CASES, cfg)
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


def main():
    cfg = load_cfg()
    print("score.json v%s  权重 %s  限时 %ss"
          % (cfg["version"], cfg["weights"], cfg["time_limit_sec"]))
    print("场次：" + " / ".join("%s=%s" % (b["position"], b["case_id"])
                              for b in FIXTURE_SCENARIO["bindings"]))
    print()

    ok_list = []

    # ---- 两套官方用例 ----
    print("【官方验收用例】")
    ok, _ = run("用例A 四箱全对 170s -> 100", perfect(cfg, 170), cfg, 100, "S")
    ok_list.append(ok)
    print()

    # 用例 B：只把 2L 的动作和时限都选错
    s = perfect(cfg, 170)
    s["axles"]["2L"]["action"] = "immediate"          # 应为 recheck（复测）
    s["axles"]["2L"]["workorder"]["deadline"] = "now"  # 应为 7d
    ok, b = run("用例B 2L 动作+时限都错 -> 87.5", s, cfg, 87.5, "A", show_rows=True)
    ok_list.append(ok)

    # 用例 B 的扣分明细（结算页要逐项说明）
    print("\n  用例 B 的 12.5 分拆解：")
    print("    2L 处置  选 immediate，参考 recheck  -> 0 / 7.5   扣 7.5")
    print("    2L 工单  时限选 now，参考 7d          -> 0 / 5     扣 5.0")
    print("    其余三箱与诊断、用时全部满分         -> 87.5")
    print("    合计扣分 7.5 + 5.0 = 12.5，100 - 12.5 = 87.5 ✓")
    print()

    # ---- 用时边界（文档：180 内 10 / 181-210 半 / >210 无） ----
    print("【用时档位边界】")
    for sec, exp in [(0, 100), (180, 100), (181, 95), (210, 95), (211, 90), (240, 90)]:
        ok, _ = run("用时 %ds" % sec, perfect(cfg, sec), cfg, exp,
                    "S" if exp >= 90 else "A" if exp >= 75 else "B" if exp >= 60 else "C")
        ok_list.append(ok)
    print()

    # ---- 单点异常 ----
    print("【单点异常】")
    s = perfect(cfg)
    s["axles"]["2L"]["diagnosis_case_id"] = "outer_01"   # 诊断结果绑错箱
    ok, _ = run("2L 诊断绑错箱 -> 90", s, cfg, 90, "S")
    ok_list.append(ok)

    s = perfect(cfg)
    s["axles"]["2L"]["diagnosed"] = False                  # 漏跑诊断
    ok, _ = run("2L 漏跑诊断 -> 90", s, cfg, 90, "S")
    ok_list.append(ok)

    s = perfect(cfg)
    s["axles"]["2L"]["action"] = "immediate"               # 只动作错
    ok, _ = run("2L 只动作错(过度处置) -> 92.5", s, cfg, 92.5, "S")
    ok_list.append(ok)

    s = perfect(cfg)
    s["axles"]["2L"]["workorder"]["deadline"] = "now"      # 只时限错
    ok, _ = run("2L 只时限错 -> 95", s, cfg, 95, "S")
    ok_list.append(ok)

    s = perfect(cfg)
    s["axles"]["1R"]["workorder"]["position"] = "1L"       # 工单轴箱填错
    ok, _ = run("1R 工单轴箱填错 -> 95", s, cfg, 95, "S")
    ok_list.append(ok)

    s = perfect(cfg)
    s["axles"]["1L"]["action"] = "immediate"               # 正常箱过度处置
    ok, _ = run("1L 正常箱过度处置 -> 92.5", s, cfg, 92.5, "S")
    ok_list.append(ok)
    print()

    # ---- 极端 ----
    print("【极端】")
    ok, _ = run("什么都不做 20s -> 10", {"elapsed_sec": 20, "axles": {}}, cfg, 10, "C")
    ok_list.append(ok)
    print()

    print("%d / %d 通过" % (sum(ok_list), len(ok_list)))
    return 0 if all(ok_list) else 1


if __name__ == "__main__":
    sys.exit(main())
