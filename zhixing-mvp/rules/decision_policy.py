"""Training policy for reviewed cases. No operational severity thresholds."""
from dataclasses import dataclass


@dataclass(frozen=True)
class DecisionPolicy:
    policy_version: str = "inspection-training-v1"
    uncertainty_margin: float = 0.20
    # Code, display name, simulated turnaround in hours.
    actions: tuple = (("monitor", "继续监测", 168), ("retest", "安排复测", 24), ("inspect", "专项检查", 48))

    def choices(self):
        return [{"action": key, "name": name, "hours": hours} for key, name, hours in self.actions]

    def evaluate(self, review, slot):
        """Call only after the player has revealed evidence and saved a conclusion."""
        diagnosis = review.diagnosis
        ranked = sorted(diagnosis["probs"].values(), reverse=True)
        finding = review.final_finding
        if finding == "unknown" or finding != slot.case.label:
            level, action, reason = "attention", "retest", "结论未定或与仿真证据不符，建议复测。"
        elif finding != "normal":
            level, action, reason = "warning", "inspect", "复核结论与仿真损伤相符，建议专项检查。"
        elif slot.case.synthetic:
            level, action, reason = "attention", "retest", "未见损伤，样本经过加噪，建议复测。"
        else:
            level, action, reason = "normal", "monitor", "未见仿真损伤，建议按计划监测。"
        return {
            "policy_version": self.policy_version,
            "level": level, "recommended_action": action, "reason": reason,
            "uncertain": ranked[0] - ranked[1] < self.uncertainty_margin,
            "data_quality": "noise_added" if slot.case.synthetic else "validated_input",
            "feature_anomaly": "uncalibrated", "trend": "unavailable",
            "operator_finding": review.operator_finding, "final_finding": finding,
        }


POLICY = DecisionPolicy()
