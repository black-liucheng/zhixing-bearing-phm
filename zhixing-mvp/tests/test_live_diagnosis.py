from contextlib import contextmanager
from dataclasses import replace
from http.client import HTTPConnection
from io import BytesIO
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from threading import Event, Thread
import unittest
from unittest.mock import patch

from model.inference_service import DEFAULT_WEIGHTS, InferenceService, WaveformError, read_registered_wave
from model.input_spec import LABELS, PREPROCESS_VERSION
from scenario.registry import POSITIONS, load_registry
from scenario.reviews import REQUIRED_STEPS
from scenario.sessions import ScenarioSessions
from scenario_server import ScenarioHTTPServer, load_inference


DATA = Path(__file__).resolve().parents[1] / "data"
FIXED = {"mode": "fixed_demo", "seed": 20261211, "positions": list(POSITIONS)}
PRIVATE_KEYS = {"label_true", "case_id", "fault_part", "evidence_key", "wave_path", "wave_sha256", "record"}


@contextmanager
def running_server(registry, **options):
    with ScenarioHTTPServer(ScenarioSessions(registry), port=0, **options) as server:
        thread = Thread(target=server.serve_forever, daemon=True)
        thread.start()
        try:
            yield server
        finally:
            server.shutdown()
            thread.join()


def request(server, route, body=None):
    connection = HTTPConnection("127.0.0.1", server.server_port, timeout=8)
    try:
        connection.request("GET" if body is None else "POST", "/api/v1/" + route,
                           json.dumps(body) if body is not None else None,
                           {"Content-Type": "application/json"})
        response = connection.getresponse()
        return response.status, json.load(response)
    finally:
        connection.close()


class LiveDiagnosisTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.registry = load_registry(DATA)
        cls.inference = InferenceService()

    def create_request(self, server, position="1L"):
        status, session = request(server, "scenarios", FIXED)
        self.assertEqual(201, status)
        return {"session_id": session["session_id"], "position": position}, session

    def test_live_http_matches_baseline_probabilities_without_truth(self):
        with running_server(self.registry, inference=self.inference) as server:
            status, health = request(server, "health")
            self.assertEqual(200, status)
            self.assertTrue(health["service_ready"] and health["model_ready"] and health["data_ready"])
            self.assertEqual(self.inference.model_version, health["model_version"])
            query, session = self.create_request(server)
            req_ids = set()
            for position, predicted, confidence in (
                ("1L", "normal", 0.9994189739227295), ("2L", "inner", 0.5801128149032593)
            ):
                with self.subTest(position=position):
                    status, result = request(server, "diagnose", {**query, "position": position})
                    self.assertEqual(200, status)
                    self.assertEqual(predicted, result["label_pred"])
                    self.assertAlmostEqual(confidence, result["confidence"], places=5)
                    self.assertEqual(LABELS, tuple(result["probs"]))
                    self.assertAlmostEqual(1, sum(result["probs"].values()), places=6)
                    self.assertEqual(result["confidence"], max(result["probs"].values()))
                    self.assertEqual(PREPROCESS_VERSION, result["preprocess_version"])
                    self.assertEqual(session["case_library_version"], result["case_library_version"])
                    slot = next(slot for slot in session["slots"] if slot["position"] == position)
                    self.assertEqual(slot["sample_token"], result["sample_token"])
                    self.assertEqual(slot["synthetic"], result["provenance"]["synthetic"])
                    self.assertEqual({"dataset", "synthetic"}, set(result["provenance"]))
                    self.assertEqual({"rms", "kurtosis", "bpfo_amp"}, set(result["features"]))
                    self.assertGreaterEqual(result["inference_ms"], 0)
                    self.assertEqual((1024, 12000), (result["input_length"], result["sampling_rate"]))
                    self.assertEqual(1024, len(result["window_samples"]))
                    case = server.sessions.lookup(session["session_id"], position).case
                    self.assertEqual(read_registered_wave(case)[-1024:].tolist(), result["window_samples"])
                    self.assertTrue(PRIVATE_KEYS.isdisjoint(result))
                    req_ids.add(result["request_id"])
            self.assertEqual(2, len(req_ids))

    def test_load_once_and_backward_compatible_file_buffer_cli(self):
        import torch
        from model.infer import load_wave, predict

        case = next(c for c in self.registry.cases if c.case_id == "normal_01")
        with patch.object(torch, "load", wraps=torch.load) as loads:
            service = InferenceService()
            one = service.diagnose(case)
            two = service.diagnose(case)
            self.assertEqual(1, loads.call_count)
        from_cli = predict(load_wave(case.case_id), BytesIO(DEFAULT_WEIGHTS.read_bytes()))
        self.assertEqual(one["label_pred"], from_cli[0])
        self.assertEqual(one["probs"], from_cli[2])
        self.assertEqual(one["probs"], two["probs"])

    def test_bad_request_wrong_position_missing_session_and_model(self):
        with TemporaryDirectory() as temp:
            with self.assertLogs("inspection", level="ERROR"):
                inference, error = load_inference(Path(temp) / "missing.pt")
        self.assertIsNone(inference)
        with running_server(self.registry, model_error=error) as server:
            _, health = request(server, "health")
            self.assertFalse(health["model_ready"])
            self.assertTrue(health["data_ready"])
            query, _ = self.create_request(server)
            for body, status, code in (
                ({**query, "wave_path": "wave.csv"}, 400, "invalid_request"),
                ({**query, "position": "9L"}, 400, "invalid_position"),
                ({**query, "session_id": "S-missing"}, 404, "session_not_found"),
                (query, 503, "model_unavailable"),
            ):
                with self.subTest(code=code):
                    actual, result = request(server, "diagnose", body)
                    self.assertEqual(status, actual)
                    self.assertEqual(code, result["error_code"])

    def test_invalid_checkpoint_is_not_ready(self):
        with TemporaryDirectory() as temp:
            path = Path(temp) / "bad.pt"
            path.write_bytes(b"invalid state_dict")
            with self.assertLogs("inspection", level="ERROR"):
                service, error = load_inference(path)
        self.assertIsNone(service)
        self.assertIn("初始化失败", error)

    def test_waveform_read_errors_are_explicit(self):
        case = self.registry.cases[0]
        with TemporaryDirectory() as temp:
            missing = Path(temp) / "wave.csv"
            for data, status, code in (
                (replace(case, sampling_rate=24000), 422, "invalid_sampling_rate"),
                (replace(case, wave_path=missing), 404, "wave_missing"),
                (replace(case, wave_sha256="changed"), 409, "wave_changed"),
            ):
                with self.subTest(code=code):
                    with self.assertRaises(WaveformError) as error:
                        self.inference.diagnose(data)
                    self.assertEqual(status, error.exception.status)
                    self.assertEqual(code, error.exception.code)

    def test_review_enforces_steps_and_keeps_model_operator_and_final_distinct(self):
        with running_server(self.registry, inference=self.inference) as server:
            query, _ = self.create_request(server, "2L")
            status, error = request(server, "review/start", query)
            self.assertEqual((409, "diagnosis_required"), (status, error["error_code"]))
            status, diagnosis = request(server, "diagnose", query)
            self.assertEqual((200, "inner"), (status, diagnosis["label_pred"]))
            status, review = request(server, "review/start", query)
            self.assertEqual((200, "not_started"), (status, review["state"]))
            self.assertTrue(PRIVATE_KEYS.isdisjoint(review))
            details = {**query, "inspection_id": review["inspection_id"]}
            full_answer = {**details, "steps_completed": list(REQUIRED_STEPS), "operator_finding": "outer"}

            status, error = request(server, "review/reveal", full_answer)
            self.assertEqual((409, "review_incomplete"), (status, error["error_code"]))
            status, error = request(server, "review/finalize", {**details, "final_finding": "outer"})
            self.assertEqual((409, "review_incomplete"), (status, error["error_code"]))
            status, error = request(server, "review/step", {**details, "step": "inspect_outer"})
            self.assertEqual((409, "review_step_out_of_order"), (status, error["error_code"]))

            for step in REQUIRED_STEPS:
                status, review = request(server, "review/step", {**details, "step": step})
                self.assertEqual(200, status)
                self.assertTrue(PRIVATE_KEYS.isdisjoint(review))
            status, resumed = request(server, "review/start", query)
            self.assertEqual((200, review), (status, resumed))
            status, newer = request(server, "diagnose", query)
            self.assertEqual(200, status)
            self.assertNotEqual(diagnosis["request_id"], newer["request_id"])
            status, result = request(server, "review/reveal", full_answer)
            self.assertEqual((200, "outer", "outer_ring", "outer_damage", True), (
                status, result["label_true"], result["fault_part"], result["evidence_key"], result["operator_correct"]
            ))
            self.assertEqual(diagnosis["request_id"], result["diagnosis"]["request_id"])
            self.assertEqual((200, result), request(server, "review/reveal", full_answer))
            status, error = request(server, "review/reveal", {**full_answer, "operator_finding": "inner"})
            self.assertEqual((409, "review_already_submitted"), (status, error["error_code"]))

            status, final = request(server, "review/finalize", {**details, "final_finding": "outer"})
            self.assertEqual(200, status)
            self.assertEqual(("inner", "outer", "outer"),
                             (final["diagnosis"]["label_pred"], final["operator_finding"], final["final_finding"]))

    def test_review_evidence_mapping_and_box_isolation(self):
        expected = {
            "normal": ("normal", None), "inner": ("inner_damage", "inner_ring"),
            "outer": ("outer_damage", "outer_ring"), "ball": ("roller_damage", "rolling_element"),
        }
        with running_server(self.registry, inference=self.inference) as server:
            _, session = request(server, "scenarios", {**FIXED, "mode": "balanced"})
            for position in POSITIONS:
                query = {"session_id": session["session_id"], "position": position}
                status, _ = request(server, "diagnose", query)
                self.assertEqual(200, status)
                status, review = request(server, "review/start", query)
                self.assertEqual(200, status)
                details = {**query, "inspection_id": review["inspection_id"]}
                other = "1R" if position == "1L" else "1L"
                status, error = request(server, "review/step", {**details, "position": other, "step": "open_cover"})
                self.assertEqual((404, "inspection_not_found"), (status, error["error_code"]))
                for step in REQUIRED_STEPS:
                    status, _ = request(server, "review/step", {**details, "step": step})
                    self.assertEqual(200, status)
                status, result = request(server, "review/reveal", {
                    **details, "steps_completed": list(REQUIRED_STEPS), "operator_finding": "unknown",
                })
                self.assertEqual(200, status)
                self.assertFalse(result["operator_correct"])
                self.assertEqual(expected[result["label_true"]], (result["evidence_key"], result["fault_part"]))

    def test_assembly_section_precedes_disassembly_and_preserves_blind_review(self):
        with running_server(self.registry, inference=self.inference) as server:
            _, session = request(server, "scenarios", {**FIXED, "mode": "balanced"})
            for position, degrees in (("1L", 0), ("2L", 14)):
                query = {"session_id": session["session_id"], "position": position}
                self.assertEqual(200, request(server, "diagnose", query)[0])
                _, review = request(server, "review/start", query)
                self.assertNotIn("section", review)
                details = {**query, "inspection_id": review["inspection_id"]}

                status, error = request(server, "review/step", {**details, "step": "inspect_section"})
                self.assertEqual((409, "review_step_out_of_order"), (status, error["error_code"]))
                status, section = request(server, "review/step", {**details, "step": "open_cover"})
                self.assertEqual((200, "cover_opened", {"roller_skew_degrees": degrees}),
                                 (status, section["state"], section["section"]))
                self.assertEqual([], section["observations"])
                self.assertTrue(PRIVATE_KEYS.isdisjoint(section))
                status, error = request(server, "review/step", {**details, "step": "expose_bearing"})
                self.assertEqual((409, "review_step_out_of_order"), (status, error["error_code"]))

                step = {**details, "step": "inspect_section"}
                status, inspected = request(server, "review/step", step)
                self.assertEqual((200, "section_inspected"), (status, inspected["state"]))
                self.assertEqual((200, inspected), request(server, "review/step", step))
                self.assertEqual((200, inspected), request(server, "review/start", query))
                status, exposed = request(server, "review/step", {**details, "step": "expose_bearing"})
                self.assertEqual((200, "bearing_exposed", section["section"]),
                                 (status, exposed["state"], exposed["section"]))

    def test_review_charts_use_session_waveform_and_only_return_observed_surface_cues(self):
        with running_server(self.registry, inference=self.inference) as server:
            query, _ = self.create_request(server, "2L")
            self.assertEqual(200, request(server, "diagnose", query)[0])
            _, review = request(server, "review/start", query)
            details = {**query, "inspection_id": review["inspection_id"]}
            self.assertEqual([], review["observations"])
            status, error = request(server, "review/signal", {**details, "part": "outer"})
            self.assertEqual((409, "review_part_required"), (status, error["error_code"]))
            for step in ("open_cover", "inspect_section", "expose_bearing", "inspect_inner"):
                self.assertEqual(200, request(server, "review/step", {**details, "step": step})[0])
            _, review = request(server, "review/step", {**details, "step": "inspect_outer"})
            self.assertEqual({"inspect_outer": "local_pits", "inspect_inner": "even_surface"},
                             {cue["step"]: cue["surface"] for cue in review["observations"]})
            self.assertTrue(PRIVATE_KEYS.isdisjoint(review))

            _, case_chart = request(server, "review/signal", {**details, "part": "outer"})
            _, inner_chart = request(server, "review/signal", {**details, "part": "inner"})
            self.assertEqual(("BPFO", "BPFI"), (case_chart["reference_code"], inner_chart["reference_code"]))
            self.assertAlmostEqual(1750 / 60 * 3.5848, case_chart["reference_hz"], places=2)
            self.assertEqual(case_chart["stft_colors"], inner_chart["stft_colors"])
            self.assertEqual(case_chart["envelope_amplitude"], inner_chart["envelope_amplitude"])
            self.assertEqual(len(case_chart["time_ms"]) * len(case_chart["frequency_hz"]), len(case_chart["stft_colors"]))
            self.assertTrue(PRIVATE_KEYS.isdisjoint(case_chart))
            self.assertTrue(case_chart["synthetic"])
            self.assertGreater(max(case_chart["envelope_amplitude"]), 0)
            self.assertEqual(11.72, case_chart["resolution_hz"])

            normal_query = {**query, "position": "1L"}
            self.assertEqual(200, request(server, "diagnose", normal_query)[0])
            _, normal = request(server, "review/start", normal_query)
            normal_details = {**normal_query, "inspection_id": normal["inspection_id"]}
            for step in ("open_cover", "inspect_section", "expose_bearing", "inspect_outer"):
                _, normal = request(server, "review/step", {**normal_details, "step": step})
            self.assertEqual([{"step": "inspect_outer", "surface": "even_surface"}], normal["observations"])
            _, normal_chart = request(server, "review/signal", {**normal_details, "part": "outer"})
            self.assertNotEqual(case_chart["stft_colors"], normal_chart["stft_colors"])
            self.assertNotEqual(case_chart["envelope_amplitude"], normal_chart["envelope_amplitude"])

    def test_timeout_leaves_health_available_and_does_not_queue_another_job(self):
        release = Event()
        original = self.inference.diagnose

        def delayed(case):
            release.wait(2)
            return original(case)

        with patch.object(self.inference, "diagnose", side_effect=delayed) as worker:
            with running_server(self.registry, inference=self.inference, inference_timeout=0.03) as server:
                query, _ = self.create_request(server)
                try:
                    with self.assertLogs("inspection", level="WARNING"):
                        status, result = request(server, "diagnose", query)
                    self.assertEqual(504, status)
                    self.assertEqual("inference_timeout", result["error_code"])
                    self.assertTrue(request(server, "health")[1]["model_ready"])
                    status, result = request(server, "diagnose", query)
                    self.assertEqual(503, status)
                    self.assertEqual("model_busy", result["error_code"])
                    self.assertEqual(1, worker.call_count)
                finally:
                    release.set()


if __name__ == "__main__":
    unittest.main()
