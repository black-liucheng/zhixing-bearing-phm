"""Portable startup. Serve the player in this process on a private loopback port."""
import argparse
from contextlib import redirect_stderr
import hashlib
from http.client import HTTPConnection
import json
import logging
import os
from pathlib import Path
import subprocess
from threading import Thread
import time

APP = Path(__file__).resolve().parent
ROOT = APP.parent


def check_files():
    manifest = json.loads((APP / "manifest.json").read_text(encoding="utf-8"))
    for name, expected in manifest.items():
        file = (APP / name).resolve()
        if not file.is_relative_to(APP) or not file.is_file() or hashlib.sha256(file.read_bytes()).hexdigest() != expected:
            raise RuntimeError(f"模型或数据缺失、已变更，请重新解压原包。文件 {name}")


def launch():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--acceptance", action="store_true")
    args = parser.parse_args()
    start = time.perf_counter()
    print("正在校验案例并加载本机 CNN，请稍候。游戏关闭后此窗口会自动退出。", flush=True)
    check_files()
    from scenario_server import ScenarioSessions, ScenarioHTTPServer, load_registry, load_inference
    data = APP / "data"
    registry = load_registry(data)
    if registry.issues or len(registry.cases) < 4 or not registry.fixed_case_ids:
        raise RuntimeError("案例库未通过启动检查，请重新解压。")
    model, error = load_inference()
    if error:
        raise RuntimeError(error)
    rehearsal = args.acceptance
    folder = data / "results" / ("acceptance" if rehearsal else "inspection_orders")
    folder.mkdir(parents=True, exist_ok=True)
    sessions = ScenarioSessions(registry, order_dir=folder)
    with ScenarioHTTPServer(sessions, port=0, inference=model) as server:
        worker = Thread(target=server.serve_forever, daemon=True)
        worker.start()
        try:
            conn = HTTPConnection("127.0.0.1", server.server_port, timeout=5)
            try:
                conn.request("GET", "/api/v1/health")
                reply = conn.getresponse()
                state = json.load(reply)
            finally:
                conn.close()
            if reply.status != 200 or not all(state[key] for key in ("service_ready", "model_ready", "data_ready")):
                raise RuntimeError("本机诊断服务自检失败。")
            print(f"启动自检通过 · {len(registry.cases)} 个案例 · {time.perf_counter()-start:.2f} 秒", flush=True)
            logging.info("READY %s port=%s", state, server.server_port)
            if args.check:
                print(json.dumps(state))
                return 0
            exe = ROOT / "Player/BearingPHM.exe"
            if not exe.is_file():
                raise RuntimeError("缺少游戏主程序，请完整解压。")
            cmd = [str(exe), "-inspection-port", str(server.server_port), "-logFile", str(ROOT / "Logs/player.log")]
            startup = None
            if rehearsal:
                cmd.extend(["-inspection-check", "live",
                            "-screen-width", "1280", "-screen-height", "720"])
                startup = subprocess.STARTUPINFO()
                startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
                startup.wShowWindow = subprocess.SW_HIDE
            game_env = dict(os.environ, NO_PROXY="127.0.0.1,localhost")
            result = subprocess.run(cmd, cwd=exe.parent, startupinfo=startup, env=game_env,
                                    timeout=360 if rehearsal else None)
            logging.info("Player exit code %d", result.returncode)
            return result.returncode
        finally:
            server.shutdown()
            worker.join()


if __name__ == "__main__":
    try:
        logs = ROOT / "Logs"
        logs.mkdir(exist_ok=True)
        logging.basicConfig(filename=logs / "service.log", format="%(asctime)s %(message)s",
                            filemode="w", level=logging.INFO, encoding="utf-8")
        with (logs / "requests.log").open("w", encoding="utf-8") as stream, redirect_stderr(stream):
            raise SystemExit(launch())
    except Exception as exc:
        logging.exception("Launch failed")
        print(f"启动失败。{exc}\n请确认已解压到可写目录。详细信息请查看 Logs/service.log。")
        raise SystemExit(1)
