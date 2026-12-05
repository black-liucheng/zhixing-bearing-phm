# -*- coding: utf-8 -*-
"""推理脚本骨架（F4）。

输入：data/cases/<case_id>/wave.csv（一列振动数据）
输出：data/results/<case_id>.json（前端唯一读取的文件）

用法：python model/infer.py --case normal_01
"""
import argparse
import json
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)  # 让 `python model/infer.py` 也能 import model.train / export_cases
LABELS = ["normal", "inner", "outer", "ball"]


def load_wave(case_id):
    path = os.path.join(ROOT, "data", "cases", case_id, "wave.csv")
    if not os.path.exists(path):
        raise FileNotFoundError("缺 %s，先放一段 1024 点以上的振动数据" % path)
    return np.loadtxt(path, delimiter=",").ravel().astype(np.float32)


def predict(x):
    """TODO: 加载 model/best.pt，取最后 1024 点，输出 (label, confidence, probs)。"""
    import torch

    from model.train import WIN, BearingCNN

    net = BearingCNN()
    net.load_state_dict(torch.load(os.path.join(ROOT, "model", "best.pt"), map_location="cpu"))
    net.eval()
    seg = x[-WIN:] if len(x) >= WIN else np.pad(x, (WIN - len(x), 0))
    with torch.no_grad():
        logit = net(torch.from_numpy(seg[None, None, :]))
        prob = torch.softmax(logit, 1)[0].numpy()
    i = int(prob.argmax())
    return LABELS[i], float(prob[i]), {LABELS[k]: float(prob[k]) for k in range(4)}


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
