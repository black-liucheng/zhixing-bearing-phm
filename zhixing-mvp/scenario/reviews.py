"""Record each physical inspection step before making simulated evidence public."""
from dataclasses import dataclass, field
import logging
from uuid import uuid4

from model.input_spec import LABELS
from .errors import ScenarioError


REVIEW_VERSION = "simulated-review-v3"
COMPONENT_STEPS = ("inspect_outer", "inspect_inner", "inspect_rollers", "inspect_cage")
SURFACE_CUES = {
    "outer_damage": ("inspect_outer", "local_pits"),
    "inner_damage": ("inspect_inner", "surface_line"),
    "roller_damage": ("inspect_rollers", "scored_surface"),
}
REQUIRED_STEPS = ("open_cover", "inspect_section", "expose_bearing", *COMPONENT_STEPS, "record_evidence")
FINDINGS = (*LABELS, "unknown")
LOG = logging.getLogger("inspection")


@dataclass
class Review:
    diagnosis: dict
    position: str
    inspection_id: str = field(default_factory=lambda: "I-" + uuid4().hex)
    state: str = "not_started"
    steps_completed: list[str] = field(default_factory=list)
    operator_finding: str | None = None
    final_finding: str | None = None
    practice: object = field(default=None, repr=False)

    def change(self, state, event):
        self.state = state
        LOG.info("review %s position=%s diagnosis=%s state=%s event=%s",
                 self.inspection_id, self.position, self.diagnosis["request_id"], state, event)

    def advance(self, step):
        if not isinstance(step, str) or step not in REQUIRED_STEPS:
            raise ScenarioError("invalid_step", "拆检步骤无效")
        if step in self.steps_completed:
            return
        if step == "open_cover" and self.state == "not_started":
            state = "cover_opened"
        elif step == "inspect_section" and self.state == "cover_opened":
            state = "section_inspected"
        elif step == "expose_bearing" and self.state == "section_inspected":
            state = "bearing_exposed"
        elif step in COMPONENT_STEPS and self.state in ("bearing_exposed", "component_inspection"):
            state = "component_inspection"
        elif step == "record_evidence" and all(item in self.steps_completed for item in COMPONENT_STEPS):
            state = "evidence_recorded"
        else:
            raise ScenarioError("review_step_out_of_order", "请按顺序完成此前的拆检步骤", 409)
        self.steps_completed.append(step)
        self.change(state, step)

    def reveal(self, steps, finding):
        if finding not in FINDINGS:
            raise ScenarioError("invalid_finding", "请选择有效的人工判断")
        if (not isinstance(steps, list) or len(steps) != len(REQUIRED_STEPS)
                or any(not isinstance(step, str) for step in steps) or set(steps) != set(REQUIRED_STEPS)):
            raise ScenarioError("review_incomplete", "请完成并记录所有拆检步骤", 409)
        if self.state == "truth_revealed":
            if finding == self.operator_finding:
                return
            raise ScenarioError("review_already_submitted", "本轴箱的人工判断已提交", 409)
        if self.state != "evidence_recorded":
            raise ScenarioError("review_incomplete", "服务端尚未记录所有拆检步骤", 409)
        self.operator_finding = finding
        self.change("review_submitted", "operator_finding=" + finding)
        self.change("truth_revealed", "evidence_revealed")

    def finalize(self, finding):
        if finding not in FINDINGS:
            raise ScenarioError("invalid_finding", "请选择有效的最终结论")
        if self.state != "truth_revealed":
            raise ScenarioError("review_incomplete", "请先完成复核并查看证据", 409)
        if self.final_finding is not None:
            if finding == self.final_finding:
                return
            raise ScenarioError("review_already_finalized", "本轴箱的最终结论已记录", 409)
        self.final_finding = finding
        self.change(self.state, "final_finding=" + finding)

    def response(self, slot):
        affected_step, cue = SURFACE_CUES.get(slot.evidence_key, (None, "even_surface"))
        result = {
            "observations": [
                {"step": step, "surface": cue if step == affected_step else "even_surface"}
                for step in COMPONENT_STEPS if step in self.steps_completed
            ],
            "inspection_id": self.inspection_id,
            "position": self.position,
            "sample_token": slot.sample_token,
            "review_version": REVIEW_VERSION,
            "state": self.state,
            "required_steps": REQUIRED_STEPS,
            "steps_completed": list(self.steps_completed),
            "diagnosis": dict(self.diagnosis),
        }
        if self.practice is not None:
            result["practice"] = self.practice.public()
        if "open_cover" in self.steps_completed:
            result["section"] = {"roller_skew_degrees": 14 if cue == "scored_surface" else 0}
        if self.state == "truth_revealed":
            result.update(
                label_true=slot.case.label,
                fault_part=slot.fault_part,
                evidence_key=slot.evidence_key,
                evidence_kind="simulated_label_mapping",
                source_type=slot.case.dataset,
                operator_finding=self.operator_finding,
                operator_correct=self.operator_finding == slot.case.label,
                final_finding=self.final_finding,
            )
        return result
