"""Seeded assignments and private in-memory session state."""
from collections import OrderedDict
from dataclasses import dataclass
import random
import secrets
from threading import Lock

from .registry import Case, LABELS, POSITIONS, Registry


MODES = ("balanced", "random", "fixed_demo")
MIN_SEED, MAX_SEED = -(2**31), 2**31 - 1
EVIDENCE = {
    "normal": (None, "normal"),
    "inner": ("inner_ring", "inner_damage"),
    "outer": ("outer_ring", "outer_damage"),
    "ball": ("rolling_element", "roller_damage"),
}


class ScenarioError(ValueError):
    def __init__(self, code, message, status=400):
        super().__init__(message)
        self.code = code
        self.status = status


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

    def public(self):
        return {
            "session_id": self.session_id,
            "mode": self.mode,
            "seed": self.seed,
            "case_library_version": self.case_library_version,
            "slots": [slot.public() for slot in self.slots],
        }


class ScenarioSessions:
    def __init__(self, registry: Registry):
        self.registry = registry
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

    def lookup(self, session_id: str, position: str) -> Slot:
        if position not in POSITIONS:
            raise ScenarioError("invalid_position", "位置必须为 1L、1R、2L 或 2R")
        with self._lock:
            session = self._sessions.get(session_id)
        if session is None:
            raise ScenarioError("session_not_found", "场次不存在或已过期", 404)
        return session.slots[POSITIONS.index(position)]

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
