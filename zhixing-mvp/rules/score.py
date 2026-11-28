# -*- coding: utf-8 -*-
"""结算评分：全项目唯一实现。Unity 端照抄成 Assets/_Project/Scripts/Flow/Score.cs。

分工口径（与 warning_rules.py 一致）：
    四级预警、工单动作、时限档位 -> 本文件 + score.json 唯一决定
    Unity 端不许另写一套，只消费这里算出来的结果

数值全部读 score.json，本文件不写死任何分数。改权重/档位只改 JSON。

一局的结构（见 unity方案/README.md）：
    4 个轴箱，每个轴箱绑定 cases.json 里的一个案例
    玩家对每个轴箱：①标记可疑 ②运行诊断 ③选处置 ④提交工单三字段
    最后结算：诊断 40 + 预警 30 + 工单 20 + 耗时 10 = 100
"""

try:  # 作为包被 import（server.py 的方式）
    from .warning_rules import decide
except ImportError:  # 直接跑脚本/测试时
    from warning_rules import decide

# 顺序即"严重程度档位"，用于 early_warning 的"差几档"判断。
# 必须与 score.json 的 levels / dispositions 保持一致。
LEVEL_ORDER = ["normal", "attention", "warning", "severe"]
DISPOSITION_ORDER = ["continue", "recheck", "plan", "immediate"]


def _ratio(kind, key, cfg):
    """从 score.json 的 scoring.<kind> 里取比例，取不到就报错而不是悄悄给默认值。"""
    try:
        return float(cfg["scoring"][kind][key])
    except KeyError:
        raise KeyError("score.json 缺少 scoring.%s.%s" % (kind, key))


def _time_score(elapsed_sec, cfg):
    """耗时项：限时内满分，每超 penalty_per_sec 秒扣 penalty_points 分，扣完为止。"""
    max_pt = float(cfg["weights"]["time"])
    limit = float(cfg["time_limit_sec"])
    if elapsed_sec <= limit:
        return max_pt
    step_sec = float(cfg["scoring"]["time"]["penalty_per_sec"])
    step_pt = float(cfg["scoring"]["time"]["penalty_points"])
    # 向上取整：超 1 秒也算进入第一个扣分档
    steps = -(-(elapsed_sec - limit) // step_sec)
    return max(0.0, max_pt - steps * step_pt)


def _grade(total, cfg):
    for g in cfg["grades"]:  # grades 已按 min 从高到低排好
        if total >= g["min"]:
            return g["grade"]
    return cfg["grades"][-1]["grade"]


def _score_axle(case, st, cfg, per):
    """单个轴箱的三项得分。per 是每轴的三项满分（总权重 / 轴箱数）。"""
    level = case["level"]
    suspicious = level != "normal"  # 以规则引擎的预警等级为准，不以真实标签为准
    flagged = bool(st.get("flagged"))
    diagnosed = bool(st.get("diagnosed"))
    disposition = st.get("disposition")
    wo = st.get("workorder") or {}
    notes = []

    # ---- 诊断 40：有没有把可疑轴箱找出来并跑上诊断 ----
    if suspicious:
        if flagged and diagnosed:
            d = per["diagnosis"] * _ratio("diagnosis", "hit", cfg)
            notes.append("可疑轴箱已标记并诊断")
        elif flagged:
            d = per["diagnosis"] * _ratio("diagnosis", "flagged_not_diagnosed", cfg)
            notes.append("标记了但没跑诊断，得一半")
        else:
            d = per["diagnosis"] * _ratio("diagnosis", "missed", cfg)
            notes.append("漏报：可疑轴箱未标记")
    else:
        if flagged:
            d = per["diagnosis"] * _ratio("diagnosis", "false_alarm", cfg)
            notes.append("误报：正常轴箱被标为可疑")
        else:
            d = per["diagnosis"] * _ratio("diagnosis", "hit", cfg)
            notes.append("正常轴箱未误报")

    # ---- 预警 30：处置档位与系统预警等级是否一致 ----
    expected = cfg["expected_disposition"][level]
    if not disposition:
        w = per["early_warning"] * _ratio("early_warning", "missing", cfg)
        notes.append("未处置")
    else:
        gap = abs(DISPOSITION_ORDER.index(disposition) - DISPOSITION_ORDER.index(expected))
        if gap == 0:
            w = per["early_warning"] * _ratio("early_warning", "match", cfg)
            notes.append("处置与预警一致")
        elif gap == 1:
            w = per["early_warning"] * _ratio("early_warning", "off_by_one", cfg)
            notes.append("处置差一档，得一半")
        else:
            w = per["early_warning"] * _ratio("early_warning", "off_by_two", cfg)
            notes.append("处置差两档以上，不得分")

    # ---- 工单 20：三个字段各 1/3 ----
    fields = cfg["workorder_fields"]
    expect_wo = {
        "position": case["position"],
        "action": expected,
        "deadline": cfg["deadline_bucket"][level],
    }
    o = 0.0
    per_field = per["workorder"] / float(len(fields))
    for f in fields:
        if wo.get(f) == expect_wo[f]:
            o += per_field
        else:
            notes.append("工单.%s 应为 %r，填的是 %r" % (f, expect_wo[f], wo.get(f)))

    return d, w, o, {
        "case_id": case["case_id"],
        "position": case["position"],
        "level": level,
        "suspicious": suspicious,
        "expected_disposition": expected,
        "expected_workorder": expect_wo,
        "diagnosis": round(d, 2),
        "early_warning": round(w, 2),
        "workorder": round(o, 2),
        "notes": notes,
    }


def prepare(cases):
    """给 cases.json 的原始案例补上 level/reason——规则只在 warning_rules.py 里实现一份。"""
    out = []
    for c in cases:
        c = dict(c)
        c.update(decide(c))
        out.append(c)
    return out


def settle(final_state, cases, cfg):
    """结算一局。

    final_state 形如：
        {
          "elapsed_sec": 152.0,
          "axles": {
            "1L": {"flagged": false, "diagnosed": false,
                   "disposition": "continue",
                   "workorder": {"position": "1L", "action": "continue", "deadline": "none"}},
            ...
          }
        }
    cases 可以是 cases.json 里的原始案例（会自动补 level），也可以已经补过。

    返回 {total, grade, items, axles, elapsed_sec, time_limit_sec}
    """
    cases = [c if "level" in c else e for c, e in zip(cases, prepare(cases))]
    n = float(len(cases))
    if n == 0:
        raise ValueError("cases 为空，无法结算")

    per = {
        "diagnosis": float(cfg["weights"]["diagnosis"]) / n,
        "early_warning": float(cfg["weights"]["early_warning"]) / n,
        "workorder": float(cfg["weights"]["workorder"]) / n,
    }

    axles_in = final_state.get("axles") or {}
    rows = []
    acc = {"diagnosis": 0.0, "early_warning": 0.0, "workorder": 0.0}
    for c in cases:
        d, w, o, row = _score_axle(c, axles_in.get(c["position"]) or {}, cfg, per)
        acc["diagnosis"] += d
        acc["early_warning"] += w
        acc["workorder"] += o
        rows.append(row)

    elapsed = float(final_state.get("elapsed_sec") or 0)
    items = {
        "diagnosis": round(acc["diagnosis"], 2),
        "early_warning": round(acc["early_warning"], 2),
        "workorder": round(acc["workorder"], 2),
        "time": round(_time_score(elapsed, cfg), 2),
    }
    total = int(round(sum(items.values())))

    return {
        "total": total,
        "grade": _grade(total, cfg),
        "items": items,
        "weights": cfg["weights"],
        "axles": rows,
        "elapsed_sec": elapsed,
        "time_limit_sec": cfg["time_limit_sec"],
    }
