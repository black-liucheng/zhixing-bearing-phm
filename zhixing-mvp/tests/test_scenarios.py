from http.client import HTTPConnection
import json
from pathlib import Path
import shutil
from tempfile import TemporaryDirectory
from threading import Thread
import unittest

from scenario.registry import LABELS, POSITIONS, load_registry
from scenario.sessions import MAX_SEED, MIN_SEED, ScenarioError, ScenarioSessions
from scenario_server import ScenarioHTTPServer


DATA = Path(__file__).resolve().parents[1] / "data"
SEED = 20261211
SESSION_FIELDS = {"session_id", "mode", "seed", "case_library_version", "slots"}
SLOT_FIELDS = {"position", "sample_token", "data_status", "source_type", "synthetic", "sampling_rate"}


def payload(mode="balanced", seed=SEED):
    return {"mode": mode, "seed": seed, "positions": list(POSITIONS)}


def assignment(session):
    return tuple((slot.position, slot.case.case_id) for slot in session.slots)


class ScenarioTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.registry = load_registry(DATA)

    def setUp(self):
        self.sessions = ScenarioSessions(self.registry)

    def test_library_validates_all_current_case_pairs(self):
        self.assertEqual((), self.registry.issues)
        self.assertGreaterEqual(len(self.registry.cases), 4)
        for case in self.registry.cases:
            self.assertGreaterEqual(case.input_length, 1024)
            self.assertEqual(12000, case.sampling_rate)

    def test_same_seed_repeats_all_three_modes_and_keeps_session_tokens_fresh(self):
        for mode in ("balanced", "random", "fixed_demo"):
            with self.subTest(mode=mode):
                request = payload(mode)
                first = self.sessions.create(request)
                request["positions"].reverse()
                second = ScenarioSessions(load_registry(DATA)).create(request)
                self.assertEqual(first.case_library_version, second.case_library_version)
                self.assertEqual(assignment(first), assignment(second))
                self.assertNotEqual(first.session_id, second.session_id)
                self.assertTrue({s.sample_token for s in first.slots}.isdisjoint(s.sample_token for s in second.slots))

    def test_random_and_balanced_have_unique_positions_and_vary_across_seeds(self):
        for mode in ("balanced", "random"):
            outcomes = []
            for seed in range(10):
                session = self.sessions.create(payload(mode, seed))
                self.assertEqual(POSITIONS, tuple(slot.position for slot in session.slots))
                self.assertEqual(4, len({slot.case.case_id for slot in session.slots}))
                self.assertEqual(4, len({slot.sample_token for slot in session.slots}))
                outcomes.append(assignment(session))
                if mode == "balanced":
                    self.assertEqual(set(LABELS), {slot.case.label for slot in session.slots})
            self.assertGreater(len(set(outcomes)), 1)

    def test_fixed_demo_uses_verified_config_and_keeps_truth_private(self):
        session = self.sessions.create(payload("fixed_demo"))
        self.assertEqual(self.registry.fixed_case_ids, tuple(slot.case.case_id for slot in session.slots))
        public = session.public()
        self.assertEqual(SESSION_FIELDS, set(public))
        for binding, slot in zip(public["slots"], session.slots):
            self.assertEqual(SLOT_FIELDS, set(binding))
            self.assertEqual(slot.case.dataset, binding["source_type"])
            self.assertIs(slot.case.synthetic, binding["synthetic"])
            self.assertEqual(slot, self.sessions.lookup(session.session_id, binding["position"]))
        self.assertTrue(any(s["synthetic"] for s in public["slots"]))
        with self.assertRaisesRegex(ScenarioError, "场次不存在") as error:
            self.sessions.lookup("S-missing", "1L")
        self.assertEqual(404, error.exception.status)
        with self.assertRaisesRegex(ScenarioError, "位置必须"):
            self.sessions.lookup(session.session_id, "0R")

    def test_invalid_requests(self):
        inputs = (
            ({"mode": "bad"}, "invalid_mode"),
            ({"seed": True}, "invalid_seed"),
            ({"seed": None}, "invalid_seed"),
            ({"seed": MAX_SEED + 1}, "invalid_seed"),
            ({"seed": MIN_SEED - 1}, "invalid_seed"),
            ({"positions": ["1L", "1L", "2L", "2R"]}, "invalid_positions"),
            ({"positions": ["1L", "1R", "2L", "9R"]}, "invalid_positions"),
            ({"positions": [["1L"], "1R", "2L", "2R"]}, "invalid_positions"),
            ({"wave_path": "wave.csv"}, "invalid_request"),
        )
        for fields, code in inputs:
            with self.subTest(code=code, fields=fields), self.assertRaises(ScenarioError) as error:
                self.sessions.create({**payload(), **fields})
            self.assertEqual(code, error.exception.code)
        request = payload()
        del request["seed"]
        self.assertTrue(0 <= self.sessions.create(request).seed <= MAX_SEED)

    def test_case_library_rejects_missing_bad_label_rate_and_short_wave(self):
        with TemporaryDirectory() as temp:
            directory = Path(temp) / "data"
            shutil.copytree(DATA / "cases", directory / "cases")
            shutil.copyfile(DATA / "scenario.json", directory / "scenario.json")
            cases = directory / "cases"
            (cases / "normal_01" / "wave.csv").unlink()
            (cases / "warning_01" / "wave.csv").write_text("0\n")
            for cid, field, value in (("inner_01", "label", "cage"), ("ball_01", "sampling_rate", 24000)):
                meta = cases / cid / "meta.json"
                data = json.loads(meta.read_text(encoding="utf-8"))
                data[field] = value
                meta.write_text(json.dumps(data), encoding="utf-8")
            registry = load_registry(directory)
            self.assertEqual({"outer_01", "uncertain_01"}, {case.case_id for case in registry.cases})
            for case in ("normal_01", "warning_01", "inner_01", "ball_01"):
                self.assertTrue(any(issue.startswith(case + ":") for issue in registry.issues))
            self.assertNotEqual(self.registry.version, registry.version)
            for mode in ("random", "balanced", "fixed_demo"):
                with self.subTest(mode=mode), self.assertRaises(ScenarioError) as error:
                    ScenarioSessions(registry).create(payload(mode))
                self.assertEqual(503, error.exception.status)


class ScenarioHTTPTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.server = ScenarioHTTPServer(ScenarioSessions(load_registry(DATA)), port=0)
        cls.worker = Thread(target=cls.server.serve_forever, daemon=True)
        cls.worker.start()

    @classmethod
    def tearDownClass(cls):
        cls.server.shutdown()
        cls.server.server_close()
        cls.worker.join()

    def request(self, body=None, method="POST", path="/api/v1/scenarios"):
        connection = HTTPConnection("127.0.0.1", self.server.server_port, timeout=8)
        try:
            connection.request(method, path, body, {"Content-Type": "application/json"})
            response = connection.getresponse()
            return response.status, json.load(response)
        finally:
            connection.close()

    def test_create_response_and_legacy_routes_are_absent(self):
        status, public = self.request(json.dumps(payload("fixed_demo")))
        self.assertEqual(201, status)
        self.assertEqual(SESSION_FIELDS, set(public))
        self.assertEqual(list(POSITIONS), [slot["position"] for slot in public["slots"]])
        for binding in public["slots"]:
            self.assertEqual(SLOT_FIELDS, set(binding))
            private = self.server.sessions.lookup(public["session_id"], binding["position"])
            self.assertEqual(private.sample_token, binding["sample_token"])
        status, response = self.request(method="GET", path="/api/review/outer_01")
        self.assertEqual(404, status)
        self.assertEqual("not_found", response["error_code"])

    def test_bad_json_oversize_and_duplicate_position(self):
        for body, expected, code in (
            ("{", 400, "invalid_json"),
            (" " * 4097, 413, "body_too_large"),
            (json.dumps({**payload(), "positions": ["1L"] * 4}), 400, "invalid_positions"),
        ):
            with self.subTest(code=code):
                status, response = self.request(body)
                self.assertEqual(expected, status)
                self.assertEqual(code, response["error_code"])


if __name__ == "__main__":
    unittest.main()
