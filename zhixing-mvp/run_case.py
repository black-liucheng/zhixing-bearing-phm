# -*- coding: utf-8 -*-
"""一键跑单案例（F4 收尾）：读数据 → 推理 → 出三张图 → 写结果 JSON。

计划里 12/03 的「run_case.py 一键跑单案例」就是它。和 export_cases.py 的区别：
    export_cases.py  批量导出全部案例，并生成两份 cases.json（给网页和 Unity 读）
    run_case.py      只处理一个案例，调试和现场救场用（某个案例坏了不影响别人）

用法：
    .venv\\Scripts\\python run_case.py --case normal_01
    .venv\\Scripts\\python run_case.py --case outer_01 --no-images   # 只算结果不重画

产物：
    data/results/<case>.json          单例结果（server.py 读它）
    web/img/<case>_{wave,cwt,envelope}.png（同步到 Unity StreamingAssets）
"""
import argparse
import json
import os
import sys

ROOT = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, ROOT)

from model.infer import load_wave, predict  # noqa: E402
from export_cases import RPM_BY_LOAD, case_provenance, features  # noqa: E402


def run_case(case_id, with_images=True, sync_unity=True):
    meta_path = os.path.join(ROOT, "data", "cases", case_id, "meta.json")
    if not os.path.exists(meta_path):
        raise FileNotFoundError("没有这个案例：%s（缺 %s）" % (case_id, meta_path))
    with open(meta_path, encoding="utf-8") as f:
        meta = json.load(f)

    x = load_wave(case_id)
    label, conf, probs = predict(x)

    rpm = RPM_BY_LOAD.get(int(meta.get("load_hp", 0)), 1797)
    fs = int(meta.get("sampling_rate", 12000))
    core = {
        "case_id": case_id,
        "position": meta.get("position", "1L"),
        "label_true": meta.get("label", "normal"),
        "label_pred": label,
        "confidence": round(conf, 4),
        "probs": {k: round(v, 4) for k, v in probs.items()},
        "features": features(x, rpm, fs),
        "provenance": case_provenance(meta),
    }

    dst = os.path.join(ROOT, "data", "results", case_id + ".json")
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    with open(dst, "w", encoding="utf-8", newline="\n") as f:
        json.dump(core, f, ensure_ascii=False, indent=2)
        f.write("\n")

    images = []
    if with_images:
        from model.plots import plot_case
        images = plot_case(case_id, sync_unity=sync_unity)

    return core, dst, images


def main():
    ap = argparse.ArgumentParser(description="一键跑单案例")
    ap.add_argument("--case", required=True, help="案例 id，如 normal_01")
    ap.add_argument("--no-images", action="store_true", help="不重新出图")
    ap.add_argument("--no-sync", action="store_true", help="不同步图片到 Unity")
    args = ap.parse_args()

    try:
        core, dst, images = run_case(args.case, not args.no_images, not args.no_sync)
    except Exception as e:
        print("失败：%s: %s" % (type(e).__name__, e))
        return 1

    ok = core["label_pred"] == core["label_true"]
    print("%-10s 预测 %-6s 置信度 %.3f  %s  特征 rms=%.4f 峭度=%.3f BPFO=%.4f"
          % (core["case_id"], core["label_pred"], core["confidence"],
             "判对" if ok else "判错", core["features"]["rms"],
             core["features"]["kurtosis"], core["features"]["bpfo_amp"]))
    print("写出", os.path.relpath(dst, ROOT))
    for p in images:
        print("出图", os.path.relpath(p, ROOT))
    return 0 if ok else 2


if __name__ == "__main__":
    sys.exit(main())
