# -*- coding: utf-8 -*-
"""传统机器学习基线（设计方案 §6.4「基线对比」）。

目的：证明 1D-CNN 的收益与代价。用**完全相同**的切窗、完全相同按文件留出的
测试集、完全相同的指标函数（直接复用 model/eval.py 的 compute_metrics），
只把模型换成「手工特征 + SVM」，两者才可比。

用法：
    .venv\\Scripts\\python model/baseline_svm.py
    .venv\\Scripts\\python model/baseline_svm.py --kernel rbf --C 10

产物：
    model/metrics_svm.json    基线指标；model/eval.py 会自动把它并进指标表
"""
import argparse
import glob
import json
import os
import platform
import sys
import time

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)

from model.eval import compute_metrics, noise_sweep  # 与 CNN 共用同一套指标口径与抗噪测法
from model.train import LABELS, build_dataset, split_indices  # 同一套划分

OUT_PATH = os.path.join(ROOT, "model", "metrics_svm.json")
FS = 12000


def featurize(X):
    """把每个 1024 点窗口压成 18 维手工特征。

    时域 6 个（量纲提醒：不同故障的冲击性差异最明显）+ 频域 12 个频带能量占比。
    频带做归一化，避免模型只记住整体幅值（幅值和负载强相关，容易变成捷径）。
    """
    x = X[:, 0, :].astype(np.float64)
    mean = x.mean(1, keepdims=True)
    rms = np.sqrt((x ** 2).mean(1))
    std = x.std(1)
    peak = np.abs(x).max(1)
    kurt = ((x - mean) ** 4).mean(1) / (x.var(1) ** 2 + 1e-12)
    skew = ((x - mean) ** 3).mean(1) / (x.std(1) ** 3 + 1e-12)
    crest = peak / (rms + 1e-12)

    spec = np.abs(np.fft.rfft(x, axis=1))
    freqs = np.fft.rfftfreq(x.shape[1], 1.0 / FS)
    edges = np.linspace(0, FS / 2, 13)
    bands = []
    for i in range(len(edges) - 1):
        m = (freqs >= edges[i]) & (freqs < edges[i + 1])
        bands.append(spec[:, m].mean(1))
    bands = np.stack(bands, 1)
    bands = bands / (bands.sum(1, keepdims=True) + 1e-12)

    return np.column_stack([rms, std, peak, kurt, skew, crest, bands])


def main():
    ap = argparse.ArgumentParser(description="手工特征 + SVM 基线")
    ap.add_argument("--data", default=os.environ.get("CWRU_ROOT", r"D:\data\CWRU"))
    ap.add_argument("--kernel", default="rbf", choices=["rbf", "linear"])
    ap.add_argument("--C", type=float, default=10.0)
    ap.add_argument("--out", default=OUT_PATH)
    args = ap.parse_args()

    mats = glob.glob(os.path.join(args.data, "**", "*.mat"), recursive=True) if os.path.isdir(args.data) else []
    if not mats:
        raise SystemExit("没有找到 CWRU 的 .mat 文件（目录：%s）。\n"
                         "  用 --data 指定，或设置环境变量 CWRU_ROOT。" % args.data)

    from sklearn.pipeline import make_pipeline
    from sklearn.preprocessing import StandardScaler
    from sklearn.svm import SVC

    print("读取数据：", args.data)
    X, y, groups = build_dataset(args.data)
    tr, te, test_files = split_indices(y, groups)
    print("样本 %s，训练 %d / 测试 %d，测试文件 %s" % (X.shape, len(tr), len(te), sorted(test_files)))

    F = featurize(X)
    print("特征维度：", F.shape)

    clf = make_pipeline(StandardScaler(), SVC(kernel=args.kernel, C=args.C, gamma="scale"))

    t0 = time.perf_counter()
    clf.fit(F[tr], y[tr])
    train_s = time.perf_counter() - t0

    t0 = time.perf_counter()
    pred = clf.predict(F[te])
    infer_s = time.perf_counter() - t0

    metrics = compute_metrics(y[te], pred)
    print("SVM 准确率 %.4f  宏F1 %.4f  训练 %.1fs  推理 %.2fs"
          % (metrics["accuracy"], metrics["macro_f1"], train_s, infer_s))

    print("抗噪扫描（与 CNN 用同一批噪声）…")
    noise = noise_sweep(lambda arr: clf.predict(featurize(arr)), X, y, te)
    print("  ", noise)

    latency_ms = infer_s / max(len(te), 1) * 1000.0
    info = {
        "generated_at": time.strftime("%Y-%m-%d"),
        "model": {
            "name": "SVM(%s, C=%g) + 手工特征" % (args.kernel, args.C),
            "features": int(F.shape[1]),
            "support_vectors": int(len(clf[-1].support_)),
            "train_seconds": round(train_s, 2),
            "latency_ms_mean": round(latency_ms, 4),
            "note": "与 CNN 使用同一批窗口、同一按文件划分的测试集；时延为整批平均",
        },
        "split": {
            "test_files": sorted(test_files),
            "train_samples": int(len(tr)),
            "test_samples": int(len(te)),
        },
        "metrics": metrics,
        "noise_robustness": noise,
        "environment": {"python": platform.python_version(), "platform": platform.platform()},
    }

    with open(args.out, "w", encoding="utf-8", newline="\n") as f:
        json.dump(info, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print("写出", os.path.relpath(args.out, ROOT))
    return 0


if __name__ == "__main__":
    sys.exit(main())
