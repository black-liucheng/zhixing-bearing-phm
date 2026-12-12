"""Run the actual Windows player against local, deliberately failing test servers."""
import argparse
from contextlib import contextmanager
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
import socket
import subprocess
import sys
from threading import Event, Thread

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from scenario_server import ScenarioHTTPServer, ScenarioSessions, load_registry


class BadResponse(BaseHTTPRequestHandler):
    def do_POST(self):
        self.rfile.read(int(self.headers["Content-Length"]))
        if self.server.mode == "timeout":
            self.server.stop.wait(12)
            return
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.end_headers()
        self.wfile.write(b"{bad json")


@contextmanager
def endpoint(mode):
    if mode in ("unavailable", "replay"):
        with socket.socket() as reserved:
            reserved.bind(("127.0.0.1", 0))
            yield reserved.getsockname()[1]
        return
    if mode == "model":
        server = ScenarioHTTPServer(ScenarioSessions(load_registry(ROOT / "data")), port=0)
    else:
        server = ThreadingHTTPServer(("127.0.0.1", 0), BadResponse)
    with server:
        server.mode, server.stop = mode, Event()
        thread = Thread(target=server.serve_forever, daemon=True)
        thread.start()
        try:
            yield server.server_port
        finally:
            server.stop.set()
            server.shutdown()
            thread.join()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("package", type=Path)
    args = parser.parse_args()
    player = args.package.resolve() / "Player/BearingPHM.exe"
    logs = player.parent.parent / "Logs"
    logs.mkdir(exist_ok=True)
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    startup.wShowWindow = subprocess.SW_HIDE
    failures = []
    for mode in ("replay", "unavailable", "invalid", "timeout", "model"):
        log = logs / (mode + ".log")
        with endpoint(mode) as port:
            proc = subprocess.run([str(player), "-inspection-check", mode, "-inspection-port", str(port),
                                   "-screen-width", "1280", "-screen-height", "720", "-logFile", str(log)],
                                  cwd=player.parent, startupinfo=startup, timeout=60)
        lines = [line for line in log.read_text(encoding="utf-8", errors="replace").splitlines()
                 if line.startswith("[InspectionCheck]")]
        print(*lines, sep="\n", flush=True)
        if proc.returncode or not any(f"PASS mode={mode} errors=0" in line for line in lines):
            failures.append(mode)
    if failures:
        raise SystemExit("Failed: " + ", ".join(failures))


if __name__ == "__main__":
    main()
