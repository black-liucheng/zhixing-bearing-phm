# -*- coding: utf-8 -*-
"""本地演示服务：只用 Python 标准库，不需要 Flask。

接口：
    GET  /api/cases            案例列表
    GET  /api/case/<id>        单个案例的结果（用 ?demo=1 读取发布的巡检结果）
    GET  /api/review/<id>      发布案例的真值与详细来源，供结算页调用
    POST /api/diagnose/<id>    模拟一次诊断（1.2 秒延迟）
"""
import json
import os
import sys
import time
from http.server import ThreadingHTTPServer, SimpleHTTPRequestHandler
from urllib.parse import parse_qs, urlparse, unquote

ROOT = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, ROOT)
WEB = os.path.join(ROOT, "web")
RESULTS = os.path.join(ROOT, "data", "results")
DEMO_CASES = os.path.join(ROOT, "data", "demo_cases.json")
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


def read_demo():
    with open(DEMO_CASES, encoding="utf-8") as f:
        return json.load(f)


def published_case(cid):
    for case in read_demo()["cases"]:
        if case["case_id"] == cid:
            return case
    raise FileNotFoundError(cid)


def build_demo(cid):
    case = published_case(cid)
    case.pop("label_true", None)
    source = case.get("provenance")
    if source:
        case["provenance"] = {"dataset": source["dataset"], "synthetic": source["synthetic"]}
    case["images"] = {key: "/" + path for key, path in case["images"].items()}
    return case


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

    def _case(self, url):
        cid = unquote(url.path.rsplit("/", 1)[-1])
        demo = parse_qs(url.query).get("demo") == ["1"]
        try:
            return self._json(build_demo(cid) if demo else build(cid))
        except FileNotFoundError:
            return self._json({"error": "not found: " + cid}, 404)

    def do_GET(self):
        url = urlparse(self.path)
        p = url.path
        if p == "/api/cases":
            try:
                demo = read_demo()
            except FileNotFoundError:
                demo = None
            if demo and demo.get("scenario"):
                return self._json({"cases": [c["case_id"] for c in demo["cases"]],
                                   "scenario": demo["scenario"]})
            ids = sorted(f[:-5] for f in os.listdir(RESULTS) if f.endswith(".json"))
            return self._json({"cases": ids})
        if p.startswith("/api/case/"):
            return self._case(url)
        if p.startswith("/api/review/"):
            cid = unquote(p.rsplit("/", 1)[-1])
            try:
                case = published_case(cid)
            except FileNotFoundError:
                return self._json({"error": "not found: " + cid}, 404)
            return self._json({key: case[key] for key in ("case_id", "label_true", "provenance") if key in case})
        if p == "/":
            self.path = "/index.html"
        return super().do_GET()

    def do_POST(self):
        url = urlparse(self.path)
        if url.path.startswith("/api/diagnose/"):
            time.sleep(1.2)  # 模拟推理耗时，等 F4 接上真实模型后删掉
            return self._case(url)
        self.send_error(404)


if __name__ == "__main__":
    print("serving http://127.0.0.1:%d" % PORT)
    print("Ctrl+C 停止")
    ThreadingHTTPServer(("127.0.0.1", PORT), Handler).serve_forever()
