# -*- coding: utf-8 -*-
"""跨划分一致性检查（支撑 CP1 的「换机复现指标 ±1%」）。

为什么需要它：
    指标表如果只有一种划分（留 3 hp），评委完全可以问「是不是刚好挑了容易的那一档」。
    这里用第二种划分（留 0 hp）重训一个模型、重新评估，看两种划分的指标差多少。
    差值就是「换一种划分的波动」，比单点数字可信。

做法：
    - max 划分（留 3 hp）：直接用仓库里的 model/best.pt 评估，不重训；
    - min 划分（留 0 hp）：用同样的网络和超参重新训练一个模型（不覆盖 best.pt）；
    - 两者都调用 model/eval.py 的 compute_metrics，口径一致。

用法：
    .venv\\Scripts\\python model/cross_split.py
    .venv\\Scripts\\python model/cross_split.py --epochs 20

产物：
    model/metrics_crosssplit.json   ← model/eval.py 会自动并进指标表
"""
import argparse
import json
import os
import sys
import time

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)

from model.eval import compute_metrics  # 同一套指标
from model.train import BearingCNN, build_dataset, split_indices, train_model

OUT_PATH = os.path.join(ROOT, "model", "metrics_crosssplit.json")


def evaluate(net, X, y, te):
    import torch
    with torch.no_grad():
        pred = net(torch.from_numpy(X[te])).argmax(1).numpy()
    return compute_metrics(y[te], pred)


def main():
    ap = argparse.ArgumentParser(description="跨划分一致性检查")
    ap.add_argument("--data", default=os.environ.get("CWRU_ROOT", r"D:\data\CWRU"))
    ap.add_argument("--epochs", type=int, default=20)
    ap.add_argument("--out", default=OUT_PATH)
    args = ap.parse_args()

    import torch

    print("读取数据：", args.data)
    X, y, groups = build_dataset(args.data)

    runs = []

    # 1) 主划分：直接评估已入库的 best.pt
    tr_max, te_max, files_max = split_indices(y, groups, "max")
    net = BearingCNN()
    net.load_state_dict(torch.load(os.path.join(ROOT, "model", "best.pt"), map_location="cpu"))
    net.eval()
    m_max = evaluate(net, X, y, te_max)
    print("留 3 hp：测试文件 %s，准确率 %.4f，宏F1 %.4f"
          % (sorted(files_max), m_max["accuracy"], m_max["macro_f1"]))
    runs.append({
        "holdout": "max",
        "holdout_load": "3 hp",
        "model": "model/best.pt（已入库）",
        "test_files": sorted(files_max),
        "test_samples": int(len(te_max)),
        "accuracy": m_max["accuracy"],
        "macro_f1": m_max["macro_f1"],
    })

    # 2) 换成留 0 hp：重新训练，不覆盖 best.pt
    tr_min, te_min, files_min = split_indices(y, groups, "min")
    print("\n留 0 hp：重新训练（%d 轮）…" % args.epochs)
    t0 = time.perf_counter()
    net2 = train_model(X, y, tr_min, args.epochs)
    train_s = time.perf_counter() - t0
    m_min = evaluate(net2, X, y, te_min)
    print("留 0 hp：测试文件 %s，准确率 %.4f，宏F1 %.4f（训练 %.0fs）"
          % (sorted(files_min), m_min["accuracy"], m_min["macro_f1"], train_s))
    runs.append({
        "holdout": "min",
        "holdout_load": "0 hp",
        "model": "本次重新训练（未覆盖 best.pt）",
        "test_files": sorted(files_min),
        "test_samples": int(len(te_min)),
        "accuracy": m_min["accuracy"],
        "macro_f1": m_min["macro_f1"],
        "train_seconds": round(train_s, 1),
    })

    info = {
        "generated_at": time.strftime("%Y-%m-%d"),
        "rule": "每类留一个记录文件做测试；max=3hp，min=0hp。两种划分训练/测试均无重叠窗口。",
        "runs": runs,
        "delta": {
            "accuracy": round(abs(runs[0]["accuracy"] - runs[1]["accuracy"]), 4),
            "macro_f1": round(abs(runs[0]["macro_f1"] - runs[1]["macro_f1"]), 4),
        },
    }
    with open(args.out, "w", encoding="utf-8", newline="\n") as f:
        json.dump(info, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print("\n两种划分的准确率差：%.2f 个百分点" % (info["delta"]["accuracy"] * 100))
    print("写出", os.path.relpath(args.out, ROOT))
    return 0


if __name__ == "__main__":
    sys.exit(main())
