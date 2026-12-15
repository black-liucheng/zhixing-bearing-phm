"""Local inspection session API. Run: python scenario_server.py."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import logging
import re
from pathlib import Path
from threading import Lock
from uuid import uuid4

from model.inference_service import DEFAULT_WEIGHTS, InferenceService, WaveformError
from model.input_spec import PREPROCESS_VERSION
from rules.decision_policy import POLICY

from scenario.registry import load_registry
from scenario.sessions import ScenarioError, ScenarioSessions
from scenario.signal_view import build_signal_view


PORT = 8001
MAX_BODY = 4096
REVIEW_ROUTES = {f"/api/v1/review/{action}": action for action in ("start", "step", "reveal", "finalize", "signal", "practice")}
WORKFLOW_ROUTES = {f"/api/v1/{name}": name for name in ("visits", "decisions", "workorders")}
POLICY_VERSION = POLICY.policy_version
LOG = logging.getLogger("inspection")


class ScenarioHandler(BaseHTTPRequestHandler):
    def setup(self):
        self.request.settimeout(5)
        super().setup()

    def send_json(self, status, payload):
        data = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def read_payload(self):
        if self.headers.get_content_type() != "application/json":
            raise ScenarioError("invalid_content_type", "请求体应为 application/json", 415)
        length = int(self.headers.get("Content-Length", "0"))
        if length > MAX_BODY:
            raise ScenarioError("body_too_large", "请求体超过大小上限", 413)
        if length <= 0:
            raise ValueError("missing request body")
        return json.loads(self.rfile.read(length).decode("utf-8"))

    def do_GET(self):
        if self.path == "/api/v1/health":
            return self.send_json(200, self.server.health())
        match = re.fullmatch(r"/api/v1/sessions/([a-zA-Z0-9_-]+)/summary", self.path)
        if match:
            try:
                return self.send_json(200, self.server.sessions.summary(match.group(1)))
            except ScenarioError as exc:
                return self.send_json(exc.status, {"error_code": exc.code, "message": str(exc)})
        self.send_json(404, {"error_code": "not_found", "message": "接口不存在"})

    def do_POST(self):
        action = REVIEW_ROUTES.get(self.path)
        workflow = WORKFLOW_ROUTES.get(self.path)
        if not action and not workflow and self.path not in ("/api/v1/scenarios", "/api/v1/diagnose"):
            return self.send_json(404, {"error_code": "not_found", "message": "接口不存在"})
        try:
            try:
                payload = self.read_payload()
            except (ValueError, RecursionError) as exc:
                if isinstance(exc, ScenarioError):
                    raise
                raise ScenarioError("invalid_json", "请求需要有效的 UTF-8 JSON") from exc
            if self.path == "/api/v1/scenarios":
                status, response = 201, self.server.sessions.create(payload).public()
            elif workflow:
                status, response = 200, self.server.sessions.workflow(workflow, payload)
            elif action == "signal":
                case = self.server.sessions.review_signal_case(payload)
                status, response = 200, build_signal_view(case, payload["part"])
                response.update(position=payload["position"], inspection_id=payload["inspection_id"])
            elif action:
                status, response = 200, self.server.sessions.review(action, payload)
            else:
                status, response = 200, self.server.diagnose(payload)
        except (ScenarioError, WaveformError) as exc:
            status, response = exc.status, {"error_code": exc.code, "message": str(exc)}
        except TimeoutError:
            status, response = 408, {"error_code": "request_timeout", "message": "请求读取超时"}
        self.send_json(status, response)


class ScenarioHTTPServer(ThreadingHTTPServer):
    def __init__(self, sessions, port=PORT, *, inference=None, model_error=None, inference_timeout=5):
        self.sessions = sessions
        self.inference = inference
        self.model_error = model_error or "模型未加载"
        self.inference_timeout = inference_timeout
        self._inference_lock = Lock()
        self._worker = ThreadPoolExecutor(max_workers=1, thread_name_prefix="diagnosis")
        super().__init__(("127.0.0.1", port), ScenarioHandler)

    def server_close(self):
        super().server_close()
        self._worker.shutdown(wait=False, cancel_futures=True)

    def health(self):
        registry = self.sessions.registry
        return {
            "service_ready": True,
            "model_ready": self.inference is not None,
            "model_version": self.inference.model_version if self.inference else None,
            "model_error": self.model_error if self.inference is None else None,
            "data_ready": len(registry.cases) >= 4,
            "case_library_version": registry.version,
            "preprocess_version": PREPROCESS_VERSION,
            "policy_version": POLICY_VERSION,
        }

    def diagnose(self, payload):
        if not isinstance(payload, dict) or payload.keys() != {"session_id", "position"}:
            raise ScenarioError("invalid_request", "仅接受 session_id 和 position")
        session_id, position = payload["session_id"], payload["position"]
        if not isinstance(session_id, str) or not session_id:
            raise ScenarioError("invalid_session", "缺少有效的场次编号")
        slot = self.sessions.lookup(session_id, position)
        if self.inference is None:
            raise ScenarioError("model_unavailable", self.model_error, 503)

        request_id = "D-" + uuid4().hex
        if not self._inference_lock.acquire(blocking=False):
            raise ScenarioError("model_busy", "模型正在处理其他诊断，请稍后重试", 503)
        try:
            future = self._worker.submit(self.inference.diagnose, slot.case)
        except RuntimeError:
            self._inference_lock.release()
            raise ScenarioError("model_unavailable", "模型服务正在关闭", 503) from None
        future.add_done_callback(lambda _: self._inference_lock.release())
        try:
            result = future.result(timeout=self.inference_timeout)
        except TimeoutError:
            future.cancel()
            LOG.warning("inference_timeout request_id=%s position=%s", request_id, position)
            raise ScenarioError("inference_timeout", "CNN 推理超时，请稍后重试", 504) from None
        except WaveformError:
            raise
        except Exception:
            LOG.exception("inference_failed request_id=%s position=%s", request_id, position)
            raise ScenarioError("inference_failed", "CNN 推理失败，请查看本地服务日志", 500) from None

        response = {
            **result,
            "request_id": request_id,
            "session_id": session_id,
            "position": position,
            "sample_token": slot.sample_token,
            "status": "ok",
            "case_library_version": self.sessions.registry.version,
            "policy_version": POLICY_VERSION,
        }
        # The terminal gets the exact CNN window, without duplicating it in session logs or summaries.
        samples = response.pop("window_samples", None)
        self.sessions.record_diagnosis(session_id, position, response)
        LOG.info("diagnosis %s", json.dumps({
            **response, "case_id": slot.case.case_id, "wave_sha256": slot.case.wave_sha256,
            "model_sha256": self.inference.model_sha256,
        }, ensure_ascii=False))
        return response if samples is None else {**response, "window_samples": samples}


def load_inference(model_path=DEFAULT_WEIGHTS):
    try:
        return InferenceService(model_path), None
    except FileNotFoundError as exc:
        LOG.error("Model startup: %s", exc)
        return None, "模型权重文件缺失"
    except ImportError as exc:
        LOG.error("Model startup: %s", exc)
        return None, "模型依赖缺失或加载失败"
    except Exception:
        LOG.exception("Model startup failed")
        return None, "模型初始化失败，请查看本地服务日志"


def main():
    parser = argparse.ArgumentParser(description="启动本机检修场次服务")
    parser.add_argument("--port", type=int, default=PORT)
    args = parser.parse_args()
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(message)s")
    data = Path(__file__).resolve().parent / "data"
    registry = load_registry(data)
    for issue in registry.issues:
        print(f"[case registry] {issue}")
    print(f"{registry.version}: {len(registry.cases)} cases ready", flush=True)
    print("Loading CNN on CPU...", flush=True)
    inference, model_error = load_inference()
    with ScenarioHTTPServer(ScenarioSessions(registry, order_dir=data / "results" / "inspection_orders"), args.port,
                            inference=inference, model_error=model_error) as server:
        print(f"model_ready={inference is not None} {inference.model_version if inference else model_error}", flush=True)
        print(f"http://127.0.0.1:{server.server_port}/api/v1/health", flush=True)
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            pass


if __name__ == "__main__":
    main()
