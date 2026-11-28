# -*- coding: utf-8 -*-
"""四级预警规则：全项目唯一实现，前端只读结果。

阈值是原型假设，答辩时要说清楚"未经验证、需指导教师确认"。
"""
LEVEL_NAME = {"normal": "正常", "attention": "关注", "warning": "预警", "severe": "严重"}


def decide(d):
    """输入诊断字段，输出 {level, reason}。"""
    pred = d.get("label_pred", "normal")
    conf = float(d.get("confidence", 0))

    if pred == "normal" and conf >= 0.80:
        return {"level": "normal", "reason": "判为正常，置信度 %.2f 不低于 0.80" % conf}
    if pred == "normal":
        return {"level": "attention", "reason": "判为正常但置信度仅 %.2f，建议复测" % conf}
    if conf < 0.60:
        return {"level": "attention", "reason": "判为故障但置信度仅 %.2f，低于 0.60，转人工复核" % conf}
    if conf >= 0.90:
        return {"level": "severe", "reason": "判为故障且置信度 %.2f 不低于 0.90，建议立即处置" % conf}
    return {"level": "warning", "reason": "判为故障，置信度 %.2f，建议专项检查" % conf}
