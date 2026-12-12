from datetime import datetime, timedelta, timezone
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest
from unittest.mock import patch

from rules.decision_policy import POLICY
from rules.game_process_score import classify, complete_order, score
from scenario.reviews import REQUIRED_STEPS
from test_live_diagnosis import (DATA, FIXED, InferenceService, load_registry, request, running_server)


class WorkflowTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.registry = load_registry(DATA)
        cls.inference = InferenceService()
        cls.context = running_server(cls.registry, inference=cls.inference)
        cls.server = cls.context.__enter__()
        cls.addClassCleanup(cls.context.__exit__, None, None, None)

    def setUp(self):
        directory = TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.folder = Path(directory.name)
        self.server.sessions.order_dir = self.folder
        _, session = request(self.server, "scenarios", FIXED)
        self.session = session["session_id"]
        self.route = f"sessions/{self.session}/summary"
        self.query = {"session_id": self.session, "position": "2L"}

    def post(self, route, expected=200, **values):
        status, obj = request(self.server, route, {**self.query, **values})
        self.assertEqual(expected, status, obj)
        return obj

    def summary(self):
        status, result = request(self.server, self.route)
        self.assertEqual(200, status)
        return result

    def review(self, finding="outer", final="outer"):
        self.post("visits")
        diagnosis = self.post("diagnose")
        inspection = self.post("review/start")["inspection_id"]
        for step in REQUIRED_STEPS:
            self.post("review/step", inspection_id=inspection, step=step)
        self.post("review/reveal", inspection_id=inspection,
                  steps_completed=list(REQUIRED_STEPS), operator_finding=finding)
        self.post("review/finalize", inspection_id=inspection, final_finding=final)
        return diagnosis

    def test_summary_does_not_disclose_unsubmitted_labels_or_aggregate_accuracy(self):
        self.assertEqual(404, request(self.server, "sessions/S-missing/summary")[0])
        self.assertEqual(0, self.summary()["score"]["total"])
        self.post("visits")
        self.post("visits")
        self.assertEqual(2, self.summary()["score"]["total"])
        self.post("diagnose")
        iid = self.post("review/start")["inspection_id"]
        for step in REQUIRED_STEPS:
            self.post("review/step", inspection_id=iid, step=step)
        report = self.summary()
        self.assertEqual(5, report["score"]["total"])
        self.assertEqual({"correct": 0, "evaluated": 0}, report["model"])
        for key in ("label_true", "case_id", "evidence_key", "fault_part", "model_error", "operator_correct"):
            self.assertNotIn(key, json.dumps(report))
        self.assertEqual(1, sum(ev["event"] == "read_slot" for ev in report["events"]))

    def test_rejects_skipped_review_conflicts_and_duplicate_orders(self):
        payload = dict(final_finding="outer", reason="查看外圈", action="inspect")
        self.assertEqual("review_required", self.post("decisions", 409, **payload)["error_code"])
        self.review()
        for key, value, code in (("action", "bogus", 400), ("reason", " ", 400), ("reason", "长"*161, 400),
                                 ("final_finding", "inner", 409), ("label_true", "outer", 400)):
            self.post("decisions", code, **{**payload, key: value})
        decision = self.post("decisions", **payload)
        self.assertEqual(decision, self.post("decisions", **payload))
        self.post("decisions", 409, **{**payload, "action": "retest"})
        did = decision["decision_id"]
        self.post("workorders", 404, position="1L", decision_id=did)
        self.post("workorders", 400, decision_id=did, deadline="2025-01-01")
        self.post("workorders", decision_id=did)
        self.assertEqual("order_exists", self.post("workorders", 409, decision_id=did)["error_code"])
        self.assertEqual(1, len(list(self.folder.iterdir())))

    def test_durable_order_frozen_diagnosis_dynamic_deadline_and_failure_recovery(self):
        first = self.review("inner")
        latest = self.post("diagnose")
        self.assertNotEqual(first["request_id"], latest["request_id"])
        decision = self.post("decisions", action="inspect", reason="滚道剥落", final_finding="outer")
        with patch("scenario.workflow.Path.replace", side_effect=OSError):
            self.post("workorders", 500, decision_id=decision["decision_id"])
        self.assertIsNone(self.summary()["rows"][2]["work_order"])
        stamp = datetime(2032, 12, 31, 23, 35, tzinfo=timezone.utc)
        with patch("scenario.workflow.now", return_value=stamp):
            order = self.post("workorders", decision_id=decision["decision_id"])
        self.assertEqual(order, json.loads((self.folder / (order["work_order_id"] + ".json")).read_text("utf8")))
        self.assertTrue(complete_order(order))
        self.assertFalse(complete_order({**order, "evidence": None}))
        self.assertEqual(stamp + timedelta(hours=48), datetime.fromisoformat(order["deadline"]))
        self.assertEqual(first["request_id"], order["ai_result"]["request_id"])
        self.assertEqual(("inner", "outer", "outer_ring", "outer_damage", True),
                         (order["operator_finding"], order["final_decision"], order["fault_part"],
                          order["evidence"]["key"], order["source"]["synthetic"]))
        self.assertEqual(order["policy_version"], first["policy_version"])
        report = self.summary()
        self.assertEqual(18, report["score"]["total"])
        self.assertEqual("wrong_part", report["rows"][2]["operator_error"])

    def test_complete_task_separates_ai_and_player_and_stops_timer(self):
        for position in FIXED["positions"]:
            self.query["position"] = position
            finding = "normal" if position == "1L" else "outer"
            self.review(finding, finding)
            action = "monitor" if position == "1L" else "inspect"
            decision = self.post("decisions", action=action, reason="拆检所见", final_finding=finding)
            self.post("workorders", decision_id=decision["decision_id"])
        report = self.summary()
        self.assertTrue(report["score"]["complete"])
        self.assertEqual(100, report["score"]["total"])
        self.assertEqual({"correct": 3, "evaluated": 4}, report["model"])
        self.assertEqual(("wrong_part", "correct"), (report["rows"][2]["model_error"],
                                                     report["rows"][2]["operator_error"]))
        self.assertEqual(96, score(report["rows"], 5000)[0]["total"])
        with patch("scenario.workflow.monotonic", return_value=1e9):
            self.assertEqual(report["score"], self.summary()["score"])
        _, fresh = request(self.server, "scenarios", FIXED)
        summary = request(self.server, "sessions/" + fresh["session_id"] + "/summary")[1]
        self.assertEqual((0, []), (summary["score"]["total"], summary["events"]))

    def test_unknown_or_conflicting_finding_and_inappropriate_action(self):
        self.review("unknown", "unknown")
        result = self.post("decisions", action="monitor", reason="演示处置不符", final_finding="unknown")
        self.assertEqual("retest", result["policy"]["recommended_action"])
        report = self.summary()
        self.assertFalse(report["rows"][2]["action_correct"])
        self.assertEqual(10, report["score"]["total"])
        self.assertEqual("undecided", report["rows"][2]["operator_error"])
        self.assertEqual(("false_alarm", "missed"), (classify("outer", "normal"), classify("normal", "inner")))

    def test_uncertainty_is_separate_from_level(self):
        slot = self.server.sessions.lookup(self.session, "2L")
        for p, uncertain in ((0.51, True), (0.99, False)):
            review = SimpleNamespace(diagnosis={"probs": {"outer": p, "inner": 1 - p}},
                                     operator_finding="outer", final_finding="outer")
            policy = POLICY.evaluate(review, slot)
            self.assertEqual(("warning", "inspect", uncertain, "uncalibrated", "unavailable"),
                             (policy["level"], policy["recommended_action"], policy["uncertain"],
                              policy["feature_anomaly"], policy["trend"]))
            review.final_finding = "normal"
            self.assertEqual("retest", POLICY.evaluate(review, slot)["recommended_action"])
