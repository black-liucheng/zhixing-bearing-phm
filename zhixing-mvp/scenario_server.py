"""Local inspection session API. Run: python scenario_server.py."""
import argparse
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
from pathlib import Path

from scenario.registry import load_registry
from scenario.sessions import ScenarioError, ScenarioSessions


PORT = 8001
MAX_BODY = 4096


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
        self.send_json(404, {"error_code": "not_found", "message": "接口不存在"})

    def do_POST(self):
        if self.path != "/api/v1/scenarios":
            return self.do_GET()
        try:
            payload = self.read_payload()
            session = self.server.sessions.create(payload)
        except ScenarioError as exc:
            self.send_json(exc.status, {"error_code": exc.code, "message": str(exc)})
        except (ValueError, RecursionError):
            self.send_json(400, {"error_code": "invalid_json", "message": "请求需要有效的 UTF-8 JSON"})
        except TimeoutError:
            self.send_json(408, {"error_code": "request_timeout", "message": "请求读取超时"})
        else:
            self.send_json(201, session.public())


class ScenarioHTTPServer(ThreadingHTTPServer):
    def __init__(self, sessions, port=PORT):
        self.sessions = sessions
        super().__init__(("127.0.0.1", port), ScenarioHandler)


def main():
    parser = argparse.ArgumentParser(description="启动本机检修场次服务")
    parser.add_argument("--port", type=int, default=PORT)
    args = parser.parse_args()
    registry = load_registry(Path(__file__).resolve().parent / "data")
    for issue in registry.issues:
        print(f"[case registry] {issue}")
    with ScenarioHTTPServer(ScenarioSessions(registry), args.port) as server:
        print(f"{registry.version}: {len(registry.cases)} cases ready", flush=True)
        print(f"http://127.0.0.1:{server.server_port}/api/v1/scenarios", flush=True)
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            pass


if __name__ == "__main__":
    main()
