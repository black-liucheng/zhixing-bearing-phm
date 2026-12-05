# -*- coding: utf-8 -*-
"""稳定性测试（CP2 要求：连续跑 10 次不崩、单次不超过 3 分钟）。

跑什么：
    每一轮执行完整的批量导出（export_cases.py），这是现场演示最容易被触发的路径。
    额外可选地对每个案例跑一次单案例推理（run_case.py --no-images），检查单案例路径。

判定：
    退出码 0；本轮耗时 < --max-seconds；生成的 cases.json 里案例数不少于 --min-cases。

用法：
    .venv\\Scripts\\python tools/stability_test.py
    .venv\\Scripts\\python tools/stability_test.py --runs 10 --single-case

产物：
    model/stability_report.json
"""
import argparse
import json
import os
import subprocess
import sys
import time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
REPO_ROOT = os.path.dirname(ROOT)
CASES_JSON = os.path.join(REPO_ROOT, "unity-client", "Assets", "StreamingAssets", "cases.json")
REPORT = os.path.join(ROOT, "model", "stability_report.json")


def run_once(args, python_exe):
    t0 = time.perf_counter()
    proc = subprocess.run([python_exe, "export_cases.py"], cwd=ROOT,
                          capture_output=True, text=True, encoding="utf-8", errors="replace")
    batch_s = time.perf_counter() - t0

    cases = -1
    if os.path.exists(CASES_JSON):
        try:
            with open(CASES_JSON, encoding="utf-8") as f:
                cases = len(json.load(f).get("cases", []))
        except Exception:
            cases = -1

    single_fail = []
    single_s = 0.0
    if args.single_case:
        try:
            with open(CASES_JSON, encoding="utf-8") as f:
                ids = [c["case_id"] for c in json.load(f).get("cases", [])]
        except Exception:
            ids = []
        t1 = time.perf_counter()
        for cid in ids:
            p = subprocess.run([python_exe, "run_case.py", "--case", cid, "--no-images"],
                               cwd=ROOT, capture_output=True, text=True,
                               encoding="utf-8", errors="replace")
            if p.returncode != 0:
                single_fail.append({"case": cid, "code": p.returncode,
                                    "stderr": p.stderr[-300:]})
        single_s = time.perf_counter() - t1

    ok = (proc.returncode == 0 and cases >= args.min_cases
          and batch_s <= args.max_seconds and not single_fail)
    return {
        "ok": ok,
        "batch_exit": proc.returncode,
        "batch_seconds": round(batch_s, 2),
        "cases": cases,
        "single_case_seconds": round(single_s, 2),
        "single_case_failures": single_fail,
        "stderr_tail": proc.stderr[-300:] if proc.returncode != 0 else "",
    }, proc.stdout


def main():
    ap = argparse.ArgumentParser(description="连续运行稳定性测试")
    ap.add_argument("--runs", type=int, default=10)
    ap.add_argument("--max-seconds", type=float, default=180.0)
    ap.add_argument("--min-cases", type=int, default=6)
    ap.add_argument("--single-case", action="store_true", help="额外对每个案例跑一次单案例推理")
    ap.add_argument("--out", default=REPORT)
    args = ap.parse_args()

    python_exe = sys.executable
    print("解释器：", python_exe)
    print("轮数：%d  单轮上限：%.0fs  最少案例：%d  单案例检查：%s\n"
          % (args.runs, args.max_seconds, args.min_cases, "开" if args.single_case else "关"))

    results = []
    failures = 0
    t_start = time.perf_counter()
    for i in range(1, args.runs + 1):
        r, out = run_once(args, python_exe)
        results.append(r)
        flag = "OK  " if r["ok"] else "FAIL"
        if not r["ok"]:
            failures += 1
        print("第 %2d 轮  %s  批量 %.1fs  案例 %d  单案例 %.1fs"
              % (i, flag, r["batch_seconds"], r["cases"], r["single_case_seconds"]))
        if not r["ok"]:
            print("    exit=%s stderr=%s" % (r["batch_exit"], r["stderr_tail"][:200]))

    total = time.perf_counter() - t_start
    times = [r["batch_seconds"] for r in results]
    summary = {
        "generated_at": time.strftime("%Y-%m-%d %H:%M:%S"),
        "runs": args.runs,
        "failures": failures,
        "total_seconds": round(total, 1),
        "batch_seconds": {"min": min(times), "max": max(times),
                          "mean": round(sum(times) / len(times), 2)},
        "case_counts": sorted({r["cases"] for r in results}),
        "pass": failures == 0,
        "detail": results,
    }
    with open(args.out, "w", encoding="utf-8", newline="\n") as f:
        json.dump(summary, f, ensure_ascii=False, indent=2)
        f.write("\n")

    print("\n合计 %.1fs，失败 %d/%d，单轮耗时 %.1f~%.1fs（均值 %.1fs），案例数 %s"
          % (total, failures, args.runs, min(times), max(times),
             summary["batch_seconds"]["mean"], summary["case_counts"]))
    print("写出", os.path.relpath(args.out, ROOT))
    return 0 if failures == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
