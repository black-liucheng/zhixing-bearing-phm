# -*- coding: utf-8 -*-
"""工单生成：把等级翻译成动作和时限。"""
from datetime import date, timedelta

ACTIONS = {
    "normal": ("按计划继续监测", None),
    "attention": ("7 天内复测并核对传感器", 7),
    "warning": ("48 小时内专项检查", 2),
    "severe": ("立即扣修并人工复核", 0),
}


def make_order(d, level):
    action, days = ACTIONS.get(level, ACTIONS["attention"])
    due = ""
    if days is not None:
        due = (date.today() + timedelta(days=days)).isoformat()
    return {
        "id": "WO-%s-%s" % (date.today().strftime("%m%d"), d.get("position", "")),
        "position": d.get("position", ""),
        "action": action,
        "deadline": due,
        "status": "open" if level != "normal" else "closed",
    }
