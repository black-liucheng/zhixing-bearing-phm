# -*- coding: utf-8 -*-
"""四轴箱巡检·结算评分：全项目唯一实现。

口径来源：《目前每人任务.docx》涂李康第 1、2 条 + unity方案/score.json v1.1。
Unity 端照抄成 Assets/_Project/Scripts/Flow/Score.cs，不许另写一套。

一局 = 4 个轴箱，每箱：
    ① 诊断（结果必须绑到本箱）
    ② 选处置动作
    ③ 提交工单（轴箱 + 时限）
四箱都完成后一次提交结算。

四项分值（总计 100）：
    诊断 40  每箱 10   完成诊断且结果正确绑到本箱
    处置 30  每箱 7.5  动作与参考动作一致
    工单 20  每箱 5    轴箱与时限两项都对才给分（据用例 B 的 87.5 反推）
    用时 10  全局      <=180s 满，181-210s 半，>210s 无

重要口径：
    * 评分不读 label_true。真值只在结算页复盘时揭示（2L 就是这个设计）。
    * 参考动作由该箱的预警等级决定，不由真值决定。
      2L 等级=关注 -> 参考=复测，玩家选复测即满分，即使真值是外圈。
    * 模型误判（2L 判成内圈 58.01%）不计入玩家得分，在复盘解释。
"""

try:  # 作为包被 import（server.py 的方式）
    from .warning_rules import decide
except ImportError:  # 直接跑脚本/测试时
    from warning_rules import decide


# ---------------------------------------------------------------- 配置校验

def _cfg_check(cfg):
    for path in (
        ("weights",), ("time_limit_sec",), ("expected_action",),
        ("expected_deadline",), ("scoring",), ("grades",),
    ):
        cur = cfg
        for k in path:
            if k not in cur:
                raise KeyError("score.json 缺少字段 %s" % ".".join(path))
            cur = cur[k]


def _time_credit(elapsed_sec, cfg):
    """用时按档位表取比例，不写死 180/210。"""
    for band in cfg["scoring"]["time"]:
        if band.get("max_sec") is None or elapsed_sec <= band["max_sec"]:
            return float(band["credit"])
    return 0.0


def _grade(total, cfg):
    for g in cfg["grades"]:  # 已按 min 从高到低排好
        if total >= g["min"]:
            return g["grade"]
    return cfg["grades"][-1]["grade"]


# ---------------------------------------------------------------- 案例准备

def build_cases(scenario, raw_cases):
    """把 scenario.bindings 和导出的案例配成 {position: case}。

    scenario:   {"bindings": [{"position": "1L", "case_id": "normal_01"}, ...]}
    raw_cases:  cases.json 的 cases 数组
    返回        {position: 已补 level/reason 的案例 dict}
    """
    by_id = {c["case_id"]: c for c in raw_cases}
    out = {}
    for b in scenario["bindings"]:
        cid = b["case_id"]
        if cid not in by_id:
            raise KeyError("scenario 里绑定的案例 %r 不在案例包里" % cid)
        c = dict(by_id[cid])
        c.setdefault("position", b["position"])
        if "level" not in c:
            c.update(decide(c))
        out[b["position"]] = c
    return out


# ---------------------------------------------------------------- 单箱评分

def _score_one(position, case, st, cfg, per):
    notes = []
    level = case["level"]
    exp_action = cfg["expected_action"][level]
    exp_deadline = cfg["expected_deadline"][level]
    wo = st.get("workorder") or {}

    # ---- 诊断 10：完成诊断 + 结果绑到本箱 ----
    diag = 0.0
    if not st.get("diagnosed"):
        notes.append("未完成诊断")
    elif st.get("diagnosis_case_id") != case["case_id"]:
        notes.append("诊断结果绑错箱：绑到 %r，应为 %r"
                     % (st.get("diagnosis_case_id"), case["case_id"]))
    else:
        diag = per["diagnosis"] * cfg["scoring"]["diagnosis"]["credit"]
        notes.append("诊断完成且绑定正确")

    # ---- 处置 7.5：动作与参考动作一致 ----
    disp = 0.0
    if st.get("action") == exp_action:
        disp = per["disposition"] * cfg["scoring"]["disposition"]["match"]
        notes.append("处置与参考动作一致")
    else:
        notes.append("处置选 %r，参考是 %r（%s）"
                     % (st.get("action"), exp_action, level))

    # ---- 工单 5：轴箱与时限两项都对才给 ----
    order = 0.0
    pos_ok = wo.get("position") == position
    dl_ok = wo.get("deadline") == exp_deadline
    if pos_ok and dl_ok:
        order = per["workorder"] * cfg["scoring"]["workorder"]["both_match"]
        notes.append("工单轴箱与时限均正确")
    else:
        if not pos_ok:
            notes.append("工单轴箱填 %r，应为 %r" % (wo.get("position"), position))
        if not dl_ok:
            notes.append("工单时限填 %r，应为 %r" % (wo.get("deadline"), exp_deadline))

    return diag, disp, order, {
        "position": position,
        "case_id": case["case_id"],
        "level": level,
        "label_pred": case.get("label_pred"),
        "confidence": case.get("confidence"),
        "label_true": case.get("label_true"),   # 只给复盘展示，不参与计分
        "expected_action": exp_action,
        "expected_deadline": exp_deadline,
        "got_action": st.get("action"),
        "got_workorder": wo,
        "diagnosis": round(diag, 2),
        "disposition": round(disp, 2),
        "workorder": round(order, 2),
        "notes": notes,
    }


# ---------------------------------------------------------------- 入口

def settle(final_state, scenario, raw_cases, cfg):
    """结算一局，返回可直接渲染结算表的字典。

    final_state:
        {
          "elapsed_sec": 170,
          "axles": {
            "2L": {"diagnosed": True, "diagnosis_case_id": "uncertain_01",
                   "action": "recheck",
                   "workorder": {"position": "2L", "deadline": "7d"}},
            ...
          }
        }
    """
    _cfg_check(cfg)
    cases = build_cases(scenario, raw_cases)
    n = float(len(cases))
    if n == 0:
        raise ValueError("场次里没有绑定任何轴箱")

    per = {
        "diagnosis": float(cfg["weights"]["diagnosis"]) / n,
        "disposition": float(cfg["weights"]["disposition"]) / n,
        "workorder": float(cfg["weights"]["workorder"]) / n,
    }

    axles_in = final_state.get("axles") or {}
    rows, acc = [], {"diagnosis": 0.0, "disposition": 0.0, "workorder": 0.0}
    for pos in [b["position"] for b in scenario["bindings"]]:
        d, p, o, row = _score_one(pos, cases[pos], axles_in.get(pos) or {}, cfg, per)
        acc["diagnosis"] += d
        acc["disposition"] += p
        acc["workorder"] += o
        rows.append(row)

    elapsed = float(final_state.get("elapsed_sec") or 0)
    items = {
        "diagnosis": round(acc["diagnosis"], 2),
        "disposition": round(acc["disposition"], 2),
        "workorder": round(acc["workorder"], 2),
        "time": round(float(cfg["weights"]["time"]) * _time_credit(elapsed, cfg), 2),
    }
    total = round(sum(items.values()), 2)

    return {
        "total": total,
        "grade": _grade(total, cfg),
        "items": items,
        "weights": cfg["weights"],
        "elapsed_sec": elapsed,
        "time_limit_sec": cfg["time_limit_sec"],
        "axles": rows,
    }
