# -*- coding: utf-8 -*-
"""单例 CNN 推理命令行。

输入：data/cases/<case_id>/wave.csv（一列振动数据）
输出：data/results/<case_id>.json（旧版回放格式）

用法：python model/infer.py --case normal_01
"""
import argparse
import json
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)  # 让 `python model/infer.py` 也能 import model.train / export_cases
from model.inference_service import DEFAULT_WEIGHTS, load_model_once, predict_with_model
from model.input_spec import LABELS as MODEL_LABELS

LABELS = list(MODEL_LABELS)


def load_wave(case_id):
    path = os.path.join(ROOT, "data", "cases", case_id, "wave.csv")
    if not os.path.exists(path):
        raise FileNotFoundError("缺 %s，先放一段 1024 点以上的振动数据" % path)
    return np.loadtxt(path, delimiter=",").ravel().astype(np.float32)


def predict(x, weights=None):
    """Load weights for one CLI call. Pass a path or an existing file buffer."""
    net = load_model_once(DEFAULT_WEIGHTS if weights is None else weights)
    return predict_with_model(net, x)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--case", required=True)
    args = ap.parse_args()

    meta_path = os.path.join(ROOT, "data", "cases", args.case, "meta.json")
    meta = json.load(open(meta_path, encoding="utf-8"))

    x = load_wave(args.case)
    label, conf, probs = predict(x)

    # 与 export_cases.py 共用同一份特征实现，避免两处各算一遍、bpfo_amp 被写成 0
    from export_cases import RPM_BY_LOAD, case_provenance, features as compute_features

    rpm = RPM_BY_LOAD.get(int(meta.get("load_hp", 0)), 1797)
    fs = int(meta.get("sampling_rate", 12000))

    out = {
        "case_id": args.case,
        "position": meta.get("position", "1L"),
        "label_true": meta.get("label", "normal"),
        "label_pred": label,
        "confidence": round(conf, 4),
        "probs": {k: round(v, 4) for k, v in probs.items()},
        "features": compute_features(x, rpm, fs),
        "provenance": case_provenance(meta),
    }
    dst = os.path.join(ROOT, "data", "results", args.case + ".json")
    with open(dst, "w", encoding="utf-8", newline="\n") as f:
        json.dump(out, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print("wrote", dst)


if __name__ == "__main__":
    main()
