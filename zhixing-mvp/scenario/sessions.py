"""Seeded assignments and private in-memory session state."""
from collections import OrderedDict
from dataclasses import dataclass, field
import random
import secrets
from threading import Lock

from .errors import ScenarioError
from .registry import Case, LABELS, POSITIONS, Registry
from .reviews import Review
from . import practice
from .signal_view import REFERENCES
from .workflow import Workflow


MODES = ("balanced", "random", "fixed_demo")
MIN_SEED, MAX_SEED = -(2**31), 2**31 - 1
EVIDENCE = {
    "normal": (None, "normal"),
    "inner": ("inner_ring", "inner_damage"),
    "outer": ("outer_ring", "outer_damage"),
    "ball": ("rolling_element", "roller_damage"),
}


@dataclass(frozen=True)
class Slot:
    position: str
    sample_token: str
    case: Case
    fault_part: str | None
    evidence_key: str

    def public(self):
        return {
            "position": self.position,
            "sample_token": self.sample_token,
            "data_status": "ready",
            "source_type": self.case.dataset,
            "synthetic": self.case.synthetic,
            "sampling_rate": self.case.sampling_rate,
        }


@dataclass(frozen=True)
class Session:
    session_id: str
    seed: int
    mode: str
    case_library_version: str
    slots: tuple[Slot, ...]
    diagnoses: dict[str, dict] = field(default_factory=dict, repr=False, compare=False)
    reviews: dict[str, Review] = field(default_factory=dict, repr=False, compare=False)
    workflow: Workflow = field(default_factory=Workflow, repr=False, compare=False)

    def public(self):
        return {
            "session_id": self.session_id,
            "mode": self.mode,
            "seed": self.seed,
            "case_library_version": self.case_library_version,
            "slots": [slot.public() for slot in self.slots],
        }


class ScenarioSessions:
    def __init__(self, registry: Registry, *, order_dir=None):
        self.registry = registry
        self.order_dir = order_dir
        self.by_id = {case.case_id: case for case in registry.cases}
        self.by_label = {label: tuple(c for c in registry.cases if c.label == label) for label in LABELS}
        self._sessions = OrderedDict()
        self._lock = Lock()

    def create(self, payload: dict) -> Session:
        if not isinstance(payload, dict) or payload.keys() - {"mode", "seed", "positions"}:
            raise ScenarioError("invalid_request", "仅接受 mode、seed 和 positions")
        mode, seed, positions = payload.get("mode"), payload.get("seed"), payload.get("positions")
        if mode not in MODES:
            raise ScenarioError("invalid_mode", "模式必须为 balanced、random 或 fixed_demo")
        if "seed" in payload and (type(seed) is not int or not MIN_SEED <= seed <= MAX_SEED):
            raise ScenarioError("invalid_seed", "种子必须是 32 位整数")
        if (not isinstance(positions, list) or len(positions) != len(POSITIONS)
                or any(not isinstance(p, str) or p not in POSITIONS for p in positions)
                or len(set(positions)) != len(POSITIONS)):
            raise ScenarioError("invalid_positions", "需要四个互不重复的位置 1L、1R、2L、2R")
        seed = seed if seed is not None else secrets.randbits(31)
        cases = self._assign(mode, seed)
        slots = tuple(Slot(position, "T-" + secrets.token_urlsafe(16), case, *EVIDENCE[case.label])
                      for position, case in zip(POSITIONS, cases))
        session = Session("S-" + secrets.token_urlsafe(16), seed, mode, self.registry.version, slots)
        with self._lock:
            self._sessions[session.session_id] = session
            if len(self._sessions) > 256:
                self._sessions.popitem(last=False)
        return session

    def _resolve(self, session_id: str, position: str) -> tuple[Session, Slot]:
        if not isinstance(session_id, str) or not session_id:
            raise ScenarioError("invalid_session", "缺少有效的场次编号")
        if position not in POSITIONS:
            raise ScenarioError("invalid_position", "位置必须为 1L、1R、2L 或 2R")
        session = self._sessions.get(session_id)
        if session is None:
            raise ScenarioError("session_not_found", "场次不存在或已过期", 404)
        return session, session.slots[POSITIONS.index(position)]

    def lookup(self, session_id: str, position: str) -> Slot:
        with self._lock:
            return self._resolve(session_id, position)[1]

    def record_diagnosis(self, session_id, position, result):
        with self._lock:
            session, _ = self._resolve(session_id, position)
            session.diagnoses[position] = {key: result[key] for key in (
                "request_id", "label_pred", "confidence", "probs", "features", "model_version",
                "preprocess_version", "case_library_version", "policy_version"
            )}
            session.workflow.event(position, "diagnosed", result["request_id"])

    def workflow(self, action, payload):
        fields = {"visits": set(), "decisions": {"final_finding", "action", "reason"},
                  "workorders": {"decision_id"}}
        if not isinstance(payload, dict) or payload.keys() != {"session_id", "position"} | fields[action]:
            raise ScenarioError("invalid_request", "处置请求字段不完整或不受支持")
        with self._lock:
            session, slot = self._resolve(payload["session_id"], payload["position"])
            if action == "visits":
                return session.workflow.visit(slot)
            if action == "decisions":
                return session.workflow.decide(session, slot, payload)
            return session.workflow.issue(session, slot, payload["decision_id"], self.order_dir)

    def summary(self, session_id):
        with self._lock:
            session, _ = self._resolve(session_id, POSITIONS[0])
            return session.workflow.summary(session)

    def review(self, action, payload):
        fields = {
            "start": set(),
            "step": {"inspection_id", "step"},
            "reveal": {"inspection_id", "steps_completed", "operator_finding"},
            "finalize": {"inspection_id", "final_finding"},
        }
        if action == "practice":
            practice.validate(payload)
        elif not isinstance(payload, dict) or payload.keys() != {"session_id", "position"} | fields[action]:
            raise ScenarioError("invalid_request", "拆检请求字段不完整或不受支持")
        position = payload["position"]
        with self._lock:
            session, slot = self._resolve(payload["session_id"], position)
            review = session.reviews.get(position)
            previous = (review.state, len(review.steps_completed), review.final_finding) if review else None
            if action == "start":
                if review is None:
                    diagnosis = session.diagnoses.get(position)
                    if diagnosis is None:
                        raise ScenarioError("diagnosis_required", "请先完成本轴箱的实时 CNN 诊断", 409)
                    review = Review(dict(diagnosis), position)
                    session.reviews[position] = review
                    review.change("not_started", "start")
            elif review is None or payload["inspection_id"] != review.inspection_id:
                raise ScenarioError("inspection_not_found", "当前轴箱没有匹配的拆检记录", 404)
            elif action == "practice":
                practice.transact(review, payload, self.order_dir)
            elif review.practice is not None and review.practice.active:
                raise ScenarioError("practice_active", "请先完成复装或明确退出工具练习。", 409)
            elif action == "step":
                review.advance(payload["step"])
            elif action == "reveal":
                review.reveal(payload["steps_completed"], payload["operator_finding"])
            else:
                review.finalize(payload["final_finding"])
            if previous != (review.state, len(review.steps_completed), review.final_finding):
                name = review.steps_completed[-1] if action == "practice" else payload.get("step", action)
                session.workflow.event(position, name, review.inspection_id)
            return review.response(slot)

    def review_signal_case(self, payload):
        if not isinstance(payload, dict) or payload.keys() != {"session_id", "position", "inspection_id", "part"}:
            raise ScenarioError("invalid_request", "图谱请求需要场次、轴箱、拆检编号和零件")
        part = payload["part"]
        if not isinstance(part, str) or part not in REFERENCES:
            raise ScenarioError("invalid_part", "请选择可用的轴承分件")
        position = payload["position"]
        with self._lock:
            session, slot = self._resolve(payload["session_id"], position)
            review = session.reviews.get(position)
            if review is None or payload["inspection_id"] != review.inspection_id:
                raise ScenarioError("inspection_not_found", "当前轴箱没有匹配的拆检记录", 404)
            if f"inspect_{part}" not in review.steps_completed:
                raise ScenarioError("review_part_required", "请先选择并查看这个零件", 409)
            return slot.case

    def _assign(self, mode: str, seed: int):
        rng = random.Random(seed)
        if mode == "fixed_demo" and self.registry.fixed_case_ids:
            return [self.by_id[cid] for cid in self.registry.fixed_case_ids]
        if mode == "random" and len(self.registry.cases) >= len(POSITIONS):
            return rng.sample(self.registry.cases, len(POSITIONS))
        if mode == "balanced" and all(self.by_label.values()):
            cases = [rng.choice(self.by_label[label]) for label in LABELS]
            rng.shuffle(cases)
            return cases
        raise ScenarioError("case_library_unavailable", "可用案例不足，无法创建所选场次", 503)
