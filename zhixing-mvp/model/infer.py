# -*- coding: utf-8 -*-
"""推理脚本骨架（F4）。

输入：data/cases/<case_id>/wave.csv（一列振动数据）
输出：data/results/<case_id>.json（前端唯一读取的文件）

用法：python model/infer.py --case normal_01
"""
import argparse
import json
import os

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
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

    out = {
        "case_id": args.case,
        "position": meta.get("position", "1L"),
        "label_true": meta.get("label", "normal"),
        "label_pred": label,
        "confidence": round(conf, 4),
        "probs": {k: round(v, 4) for k, v in probs.items()},
        "features": {
            "rms": round(float(np.sqrt((x ** 2).mean())), 4),
            "kurtosis": round(float(((x - x.mean()) ** 4).mean() / (x.var() ** 2 + 1e-9)), 3),
            "bpfo_amp": 0.0,  # TODO: 包络谱在 BPFO 处的幅值
        },
    }
    dst = os.path.join(ROOT, "data", "results", args.case + ".json")
    json.dump(out, open(dst, "w", encoding="utf-8"), ensure_ascii=False, indent=2)
    print("wrote", dst)


if __name__ == "__main__":
    main()
