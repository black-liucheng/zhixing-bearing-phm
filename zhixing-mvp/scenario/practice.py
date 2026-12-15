"""Optional tool exercise, scoped to one existing inspection. No case or answer access."""
from copy import copy
from dataclasses import dataclass, field, replace
import json
import math
from pathlib import Path
from uuid import uuid4

from .errors import ScenarioError
from .reviews import COMPONENT_STEPS

PARTS = ("outer", "inner", "rollers", "cage")
RETURN = ("cage", "rollers", "inner", "outer", "cover", "bolt")
FIELDS = {"inspection_id", "session_id", "position", "client_id", "expected_version",
          "method", "op", "part", "target", "tool", "x", "y", "z", "piece"}


def require(ok, message):
    if not ok:
        raise ScenarioError("practice_rejected", message, 409)


def validate(body):
    if (not isinstance(body, dict) or body.keys() != FIELDS
            or any(not isinstance(body[k], str) or not 1 <= len(body[k]) <= 96
                   for k in FIELDS - {"expected_version", "x", "y", "z", "piece"})
            or type(body["expected_version"]) is not int
            or body["method"] not in ("drag", "assist")
            or type(body["piece"]) is not int or body["piece"] not in (0, 1)
            or any(type(body[k]) not in (float, int) or not -2 <= body[k] <= 2
                   or not math.isfinite(body[k]) for k in ("x", "y", "z"))):
        raise ScenarioError("invalid_request", "请检查练习请求字段")


@dataclass
class Practice:
    phase: str = "ready"
    tray: tuple = ()
    marks: dict = field(default_factory=dict)
    log: list = field(default_factory=list)

    @property
    def active(self):
        return self.phase not in ("ready", "done", "left")

    def public(self):
        return dict(protocol="tools-v1", version=len(self.log), phase=self.phase, tray=list(self.tray),
                    marks=list(self.marks.values()), assisted=any(e["method"] == "assist" for e in self.log),
                    last_id=self.log[-1]["client_id"] if self.log else "")

    def apply(self, req, review):
        op, part, tool, target = (req[k] for k in ("op", "part", "tool", "target"))
        require(self.phase not in ("done", "left") and review.operator_finding is None,
                "练习已结束，不能改动提交记录。")
        if op == "start":
            require(self.phase == "ready" and review.state == "not_started", "请在开盖前进入工具练习。")
            self.phase = "bolt"
            return
        require(self.active, "请先进入工具练习。")
        if op == "leave":
            self.phase = "left"
            return
        if op == "section":
            require(self.phase == "section", "先把紧固件和外罩放入托盘，再观察剖面。")
            review.advance("inspect_section")
            self.phase = "viewed"
        elif op == "expand":
            require(self.phase == "viewed", "请先完成剖面观察，再展开轴承。")
            review.advance("expose_bearing")
            self.phase = "parts"
        elif op == "take":
            require(part in RETURN and part not in self.tray, "该零件已入盘，请选择其他零件。")
            require(self.phase == part and part in ("bolt", "cover") or
                    self.phase == "parts" and part in PARTS, "请按屏幕提示先完成当前步骤。")
            require(tool == ("socket" if part == "bolt" else "glove"),
                    "紧固件需要虚拟套筒。" if part == "bolt" else "取放零件请选防护手套。")
            require(target == part, "槽位不匹配，请对照同名缩略图。")
            self.tray += (part,)
            if part == "bolt":
                self.phase = "cover"
            elif part == "cover":
                review.advance("open_cover")
                self.phase = "section"
        elif op == "undo":
            require(self.phase == "parts" and part in PARTS and part in self.tray,
                    "仅在记录依据前可撤销轴承分件的放置。")
            self.tray = tuple(p for p in self.tray if p != part)
        elif op in ("inspect", "mark"):
            require(self.phase == "parts" and part in PARTS and part in self.tray,
                    "请将这个分件放入托盘后再查看。")
            step = COMPONENT_STEPS[PARTS.index(part)]
            if op == "inspect":
                require(step not in review.steps_completed, "此件已经检查过了。")
                review.advance(step)
            else:
                require(step in review.steps_completed, "请先查看分件。")
                require(req["piece"] == 0 or part == "rollers", "分件位置不匹配。")
                self.marks[part] = {k: req[k] for k in ("part", "piece", "x", "y", "z")}
        elif op == "record":
            require(self.phase == "parts" and set(self.tray) == set(RETURN), "请把所有零件放入对应槽位。")
            require(all(s in review.steps_completed for s in COMPONENT_STEPS), "请先逐件检查四个分件。")
            review.advance("record_evidence")
            self.phase = "restore"
        elif op == "fit":
            require(self.phase == "restore", "检查并记录四个分件后，才能复装和合盖。")
            expected = next(p for p in RETURN if p in self.tray)
            names = dict(zip(RETURN, ("保持架", "滚子", "内圈", "外圈", "外罩", "紧固件")))
            require(part == expected, "还不能归位这件。下一件是" + names[expected] + "。")
            require(target == "home", "请放到中间的装配位置。")
            require(tool == ("socket" if part == "bolt" else "glove"),
                    "紧固件请选套筒，其余零件请选手套。")
            self.tray = tuple(p for p in self.tray if p != part)
            if not self.tray:
                self.phase = "done"
        else:
            raise ScenarioError("invalid_action", "未知练习操作")


def transact(review, body, order_dir):
    practice = review.practice or Practice()
    for event in practice.log:
        if event["client_id"] == body["client_id"]:
            require(all(event[k] == body[k] for k in FIELDS), "操作编号已使用，请同步进度。")
            return
    if body["expected_version"] != len(practice.log):
        raise ScenarioError("practice_conflict", "进度已变化，请按最新位置继续。", 409)
    # Prepare a private copy first. Even a failed disk write cannot move the live parts.
    new = replace(practice, marks=copy(practice.marks), log=list(practice.log))
    draft = replace(review, steps_completed=list(review.steps_completed))
    new.apply(body, draft)
    event = dict(body, number=len(new.log)+1, phase=new.phase, result="accepted",
                 instance="/".join(body[k] for k in ("session_id", "position", "inspection_id", "part")))
    new.log.append(event)
    if order_dir is not None:
        base = Path(order_dir)
        directory = base.parent / (base.name + "_practice")
        path = directory / (review.inspection_id + ".json")
        tmp = path.with_suffix("." + uuid4().hex + ".tmp")
        try:
            directory.mkdir(parents=True, exist_ok=True)
            tmp.write_text(json.dumps({**new.public(), "actions": new.log}, ensure_ascii=False, indent=2),
                           encoding="utf-8")
            tmp.replace(path)
        except OSError as exc:
            raise ScenarioError("practice_storage", "未能保存练习，检查本机目录后重试。", 503) from exc
        finally:
            try:
                tmp.unlink(missing_ok=True)
            except OSError:
                pass
    review.state, review.steps_completed, review.practice = draft.state, draft.steps_completed, new
