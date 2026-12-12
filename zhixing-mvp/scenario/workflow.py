"""Session-local decision history, durable training orders and a reveal-safe summary."""
from dataclasses import dataclass, field
from datetime import datetime, timedelta, timezone
import json
import logging
from pathlib import Path
from time import monotonic
from uuid import uuid4

from rules.decision_policy import POLICY
from rules.game_process_score import classify, score
from .errors import ScenarioError


LOG = logging.getLogger("inspection")
PARTS = {"normal": "none", "unknown": "undetermined", "inner": "inner_ring",
         "outer": "outer_ring", "ball": "rolling_element"}


def now():
    return datetime.now(timezone.utc).replace(microsecond=0)


@dataclass
class Workflow:
    started: float = field(default_factory=monotonic)
    finished: float | None = None
    visits: set = field(default_factory=set)
    events: list = field(default_factory=list)
    decisions: dict = field(default_factory=dict)
    orders: dict = field(default_factory=dict)

    def event(self, position, name, ref):
        self.events.append({"position": position, "event": name, "ref": ref, "at": now().isoformat()})
        LOG.info("workflow position=%s event=%s ref=%s", position, name, ref)

    def visit(self, slot):
        if slot.position not in self.visits:
            self.visits.add(slot.position)
            self.event(slot.position, "read_slot", slot.sample_token)
        return slot.public()

    def decide(self, session, slot, payload):
        position = slot.position
        review = session.reviews.get(position)
        if not review or not review.final_finding:
            raise ScenarioError("review_required", "请完成拆检并保存复核后结论", 409)
        if position not in self.visits:
            raise ScenarioError("visit_required", "请先打开该轴箱终端读取数据", 409)
        if payload["final_finding"] != review.final_finding:
            raise ScenarioError("finding_conflict", "与已保存的复核后结论不符", 409)
        action, reason = payload["action"], payload["reason"]
        if action not in [item[0] for item in POLICY.actions]:
            raise ScenarioError("invalid_action", "请选择有效处置方式")
        if not isinstance(reason, str) or not 1 <= len(reason.strip()) <= 160 or not reason.strip().isprintable():
            raise ScenarioError("invalid_reason", "请填写 1 至 160 字的单行处置依据")
        previous = self.decisions.get(position)
        if previous:
            if (previous["action"], previous["reason"]) == (action, reason.strip()):
                return previous
            raise ScenarioError("decision_conflict", "该轴箱的处置已确认", 409)
        decision = {
            "saved": True, "decision_id": "DC-" + uuid4().hex, "position": position,
            "session_id": session.session_id, "final_finding": review.final_finding,
            "action": action, "reason": reason.strip(), "created_at": now().isoformat(),
            "policy": POLICY.evaluate(review, slot),
        }
        self.decisions[position] = decision
        self.event(position, "decided", decision["decision_id"])
        return decision

    def issue(self, session, slot, decision_id, order_dir: Path | None):
        position = slot.position
        decision = self.decisions.get(position)
        if not decision or decision["decision_id"] != decision_id:
            raise ScenarioError("decision_not_found", "该轴箱没有匹配的处置记录", 404)
        if position in self.orders:
            raise ScenarioError("order_exists", "本轴箱已开单，请在复盘中查看", 409)
        review = session.reviews[position]
        created = now()
        hours = next(hours for key, _, hours in POLICY.actions if key == decision["action"])
        order = {
            "work_order_id": "WO-" + uuid4().hex[:16].upper(), "session_id": session.session_id,
            "position": position, "decision_id": decision_id, "ai_result": review.diagnosis,
            "operator_finding": review.operator_finding, "final_decision": review.final_finding,
            "fault_part": PARTS[review.final_finding], "action": decision["action"],
            "reason": decision["reason"], "created_at": created.isoformat(),
            "deadline": (created + timedelta(hours=hours)).isoformat(), "status": "open",
            "policy_version": POLICY.policy_version, "policy": decision["policy"],
            "evidence": {"inspection_id": review.inspection_id, "kind": "simulated_label_mapping",
                         "key": slot.evidence_key, "steps": list(review.steps_completed)},
            "source": {**slot.public(), "case_library_version": session.case_library_version},
        }
        if order_dir is not None:
            try:
                order_dir.mkdir(parents=True, exist_ok=True)
                target = order_dir / (order["work_order_id"] + ".json")
                temp = target.with_suffix(".tmp")
                temp.write_text(json.dumps(order, ensure_ascii=False, indent=2), encoding="utf-8")
                temp.replace(target)
            except OSError as exc:
                raise ScenarioError("order_write_failed", "工单写入失败，请检查数据目录后重试", 500) from exc
        self.orders[position] = order
        self.event(position, "order_issued", order["work_order_id"])
        if len(self.orders) == len(session.slots):
            self.finished = monotonic()
        return order

    def row(self, session, slot):
        position = slot.position
        review = session.reviews.get(position)
        row = {
            "position": position, "sample_token": slot.sample_token, "visited": position in self.visits,
            "diagnosis": review.diagnosis if review else session.diagnoses.get(position),
            "review": review.response(slot) if review else None,
            "decision": self.decisions.get(position), "work_order": self.orders.get(position),
        }
        if review and review.state == "truth_revealed":
            truth = slot.case.label
            row["model_error"] = classify(review.diagnosis["label_pred"], truth)
            row["operator_error"] = classify(review.operator_finding, truth)
            if review.final_finding:
                row["final_error"] = classify(review.final_finding, truth)
                row["policy"] = POLICY.evaluate(review, slot)
                if row["decision"]:
                    row["action_correct"] = row["decision"]["action"] == row["policy"]["recommended_action"]
        return row

    def summary(self, session):
        rows = [self.row(session, slot) for slot in session.slots]
        elapsed = int((self.finished or monotonic()) - self.started)
        player, model = score(rows, elapsed)
        return {
            "summary_version": "inspection-summary-v1", "policy_version": POLICY.policy_version,
            "session_id": session.session_id, "seed": session.seed, "mode": session.mode,
            "case_library_version": session.case_library_version, "rows": rows,
            "events": list(self.events), "actions": POLICY.choices(), "score": player, "model": model,
        }
