# -*- coding: utf-8 -*-
"""本地演示服务：只用 Python 标准库，不需要 Flask。

接口：
    GET  /api/cases            案例列表
    GET  /api/case/<id>        单个案例的完整结果（含预警与工单）
    POST /api/diagnose/<id>    模拟一次诊断（1.2 秒延迟）
"""
import json
import os
import sys
import time
from http.server import ThreadingHTTPServer, SimpleHTTPRequestHandler
from urllib.parse import urlparse, unquote

ROOT = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, ROOT)
WEB = os.path.join(ROOT, "web")
RESULTS = os.path.join(ROOT, "data", "results")
PORT = int(os.environ.get("PORT", "8000"))

from rules.warning_rules import decide
from rules.workorder import make_order


def build(cid):
    path = os.path.join(RESULTS, cid + ".json")
    with open(path, "r", encoding="utf-8") as f:
        d = json.load(f)
    d.update(decide(d))
    d["workorder"] = make_order(d, d["level"])
    d["images"] = {k: "/img/%s_%s.png" % (cid, k) for k in ("wave", "cwt", "envelope")}
    return d


class Handler(SimpleHTTPRequestHandler):
    def __init__(self, *a, **kw):
        super().__init__(*a, directory=WEB, **kw)

    def log_message(self, fmt, *args):
        pass

    def _json(self, obj, code=200):
        body = json.dumps(obj, ensure_ascii=False).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        p = urlparse(self.path).path
        if p == "/api/cases":
            ids = sorted(f[:-5] for f in os.listdir(RESULTS) if f.endswith(".json"))
            return self._json({"cases": ids})
        if p.startswith("/api/case/"):
            cid = unquote(p.split("/")[-1])
            try:
                return self._json(build(cid))
            except FileNotFoundError:
                return self._json({"error": "not found: " + cid}, 404)
        if p == "/":
            self.path = "/index.html"
        return super().do_GET()

    def do_POST(self):
        p = urlparse(self.path).path
        if p.startswith("/api/diagnose/"):
            cid = unquote(p.split("/")[-1])
            time.sleep(1.2)  # 模拟推理耗时，等 F4 接上真实模型后删掉
            try:
                return self._json(build(cid))
            except FileNotFoundError:
                return self._json({"error": "not found: " + cid}, 404)
        self.send_error(404)


if __name__ == "__main__":
    print("serving http://127.0.0.1:%d" % PORT)
    print("Ctrl+C 停止")
    ThreadingHTTPServer(("127.0.0.1", PORT), Handler).serve_forever()
