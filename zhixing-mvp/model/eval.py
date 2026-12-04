# -*- coding: utf-8 -*-
"""指标表 v1（F3 交付物）：在测试集上评估 model/best.pt，并把结果落成文件。

为什么要这个脚本：
    设计方案表 7 要求交付 Accuracy、各类 Precision/Recall/F1、混淆矩阵、
    误报与漏报、模型参数量与单窗口推理时延。train.py 只在屏幕上打印，
    换台电脑无法核对，CP1 的验收标准是「换机按 README 复现指标 ±1%」，
    所以必须把口径和结果固化成文件。

用法：
    .venv\\Scripts\\python model/eval.py
    .venv\\Scripts\\python model/eval.py --data D:\\data\\CWRU --out model/metrics.json

产物：
    model/metrics.json          机器可读，给报告/PPT/Unity 直接引
    model/指标表.md             人可读，可直接贴进报告
    model/confusion_matrix.png  混淆矩阵图

口径（写死在代码里，改口径必须改版本号）：
    训练/测试划分与 train.py 完全一致，调用同一个 split_indices()：
    按记录文件留出，每类取编号最大的记录（3 hp）作测试集，训练测试无重叠窗口。
    误报率 FAR = 真实正常被判成故障的比例
    漏报率 Miss = 真实故障被判成正常的比例
"""
import argparse
import json
import os
import platform
import sys
import time
from datetime import date

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)

from model.train import LABELS, WIN, BearingCNN, build_dataset, split_indices  # noqa: E402

METRICS_PATH = os.path.join(ROOT, "model", "metrics.json")
TABLE_PATH = os.path.join(ROOT, "model", "指标表.md")
PNG_PATH = os.path.join(ROOT, "model", "confusion_matrix.png")


def setup_font():
    """matplotlib 默认字体没有中文，会显示成方块。"""
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    plt.rcParams["font.sans-serif"] = ["Microsoft YaHei", "SimHei", "DengXian", "Arial Unicode MS"]
    plt.rcParams["axes.unicode_minus"] = False
    return plt


def load_model(path):
    import torch
    net = BearingCNN()
    net.load_state_dict(torch.load(path, map_location="cpu"))
    net.eval()
    return net


def predict_all(net, X):
    import torch
    with torch.no_grad():
        logits = net(torch.from_numpy(X))
        probs = torch.softmax(logits, 1).numpy()
    return probs.argmax(1), probs


def measure_latency(net, x, warmup=10, runs=100):
    """单窗口推理耗时（毫秒）。先热身，避免把首次的初始化算进去。

    x 可以是 (1024,) 或 (1, 1024)，内部统一补成 (1, 1, 1024)。
    """
    import torch
    arr = np.asarray(x, dtype=np.float32)
    if arr.ndim == 1:
        arr = arr[None, None, :]
    elif arr.ndim == 2:
        arr = arr[None, :, :]
    one = torch.from_numpy(arr)
    with torch.no_grad():
        for _ in range(warmup):
            net(one)
        samples = []
        for _ in range(runs):
            t0 = time.perf_counter()
            net(one)
            samples.append((time.perf_counter() - t0) * 1000.0)
    s = np.array(samples)
    return {
        "runs": runs,
        "warmup": warmup,
        "mean_ms": round(float(s.mean()), 3),
        "median_ms": round(float(np.median(s)), 3),
        "p95_ms": round(float(np.percentile(s, 95)), 3),
        "min_ms": round(float(s.min()), 3),
        "max_ms": round(float(s.max()), 3),
        "note": "单进程、CPU、同一台机器上测；含前向计算，不含读文件与绘图",
    }


def compute_metrics(y_true, y_pred):
    from sklearn.metrics import accuracy_score, confusion_matrix, precision_recall_fscore_support

    labels_idx = list(range(len(LABELS)))
    cm = confusion_matrix(y_true, y_pred, labels=labels_idx)
    p, r, f1, support = precision_recall_fscore_support(
        y_true, y_pred, labels=labels_idx, zero_division=0)

    per_class = []
    for i, name in enumerate(LABELS):
        per_class.append({
            "label": name,
            "precision": round(float(p[i]), 4),
            "recall": round(float(r[i]), 4),
            "f1": round(float(f1[i]), 4),
            "support": int(support[i]),
        })

    macro_f1 = round(float(np.mean(f1)), 4)
    normal = LABELS.index("normal")

    # 工程口径：把 normal 当"健康"，其余三类当"故障"
    true_fault = y_true != normal
    pred_fault = y_pred != normal
    n_fault = int(true_fault.sum())
    n_normal = int((~true_fault).sum())
    miss = int((true_fault & (y_pred == normal)).sum())
    far = int((~true_fault & pred_fault).sum())

    return {
        "accuracy": round(float(accuracy_score(y_true, y_pred)), 4),
        "macro_f1": macro_f1,
        "per_class": per_class,
        "confusion_matrix": cm.tolist(),
        "confusion_labels": LABELS,
        "error_rates": {
            "misclassification": round(1.0 - float(accuracy_score(y_true, y_pred)), 4),
            "miss_rate": round(miss / n_fault, 4) if n_fault else None,
            "miss_count": miss,
            "fault_samples": n_fault,
            "false_alarm_rate": round(far / n_normal, 4) if n_normal else None,
            "false_alarm_count": far,
            "normal_samples": n_normal,
            "definitions": {
                "miss_rate": "真实为故障、被判为正常的比例（漏报）",
                "false_alarm_rate": "真实为正常、被判为故障的比例（误报）",
            },
        },
    }


def plot_confusion(cm, path, title):
    plt = setup_font()
    fig, ax = plt.subplots(figsize=(5.2, 4.4), dpi=140)
    im = ax.imshow(cm, cmap="Blues")
    ax.set_xticks(range(len(LABELS)))
    ax.set_yticks(range(len(LABELS)))
    ax.set_xticklabels(LABELS)
    ax.set_yticklabels(LABELS)
    ax.set_xlabel("预测类别")
    ax.set_ylabel("真实类别")
    ax.set_title(title)
    vmax = cm.max() if cm.size else 1
    for i in range(cm.shape[0]):
        for j in range(cm.shape[1]):
            ax.text(j, i, str(int(cm[i, j])), ha="center", va="center",
                    color="white" if cm[i, j] > vmax * 0.5 else "#1f2937", fontsize=11)
    fig.colorbar(im, ax=ax, fraction=0.046, pad=0.04)
    fig.tight_layout()
    fig.savefig(path)
    plt.close(fig)


def to_markdown(m):
    lines = []
    lines.append("# 指标表 v1（模型评估）\n")
    lines.append("> 由 `zhixing-mvp/model/eval.py` 自动生成，请勿手改；改口径请改脚本并升版本号。\n")
    lines.append("")
    lines.append("## 1. 总体指标\n")
    lines.append("| 指标 | 数值 |")
    lines.append("| --- | --- |")
    lines.append("| 测试集准确率 Accuracy | %.2f%% |" % (m["metrics"]["accuracy"] * 100))
    lines.append("| 宏平均 F1（macro-F1） | %.4f |" % m["metrics"]["macro_f1"])
    er = m["metrics"]["error_rates"]
    lines.append("| 误报率 FAR（正常→故障） | %s |" % fmt_rate(er["false_alarm_rate"], er["false_alarm_count"], er["normal_samples"]))
    lines.append("| 漏报率 Miss（故障→正常） | %s |" % fmt_rate(er["miss_rate"], er["miss_count"], er["fault_samples"]))
    lines.append("")
    lines.append("## 2. 各类别表现\n")
    lines.append("| 类别 | Precision | Recall | F1 | 测试样本数 |")
    lines.append("| --- | --- | --- | --- | --- |")
    for c in m["metrics"]["per_class"]:
        lines.append("| %s | %.4f | %.4f | %.4f | %d |"
                     % (c["label"], c["precision"], c["recall"], c["f1"], c["support"]))
    lines.append("")
    lines.append("## 3. 混淆矩阵\n")
    lines.append("行=真实类别，列=预测类别。对应图片：`model/confusion_matrix.png`。\n")
    labels = m["metrics"]["confusion_labels"]
    lines.append("| 真实 \\ 预测 | " + " | ".join(labels) + " |")
    lines.append("| --- | " + " | ".join(["---"] * len(labels)) + " |")
    for i, name in enumerate(labels):
        row = m["metrics"]["confusion_matrix"][i]
        lines.append("| %s | %s |" % (name, " | ".join(str(v) for v in row)))
    lines.append("")
    lines.append("## 4. 测试集划分（可复现的关键）\n")
    lines.append("- 数据：CWRU 12 kHz 驱动端，4 类，共 %d 个记录文件" % len(m["dataset"]["files"]))
    lines.append("- 规则：%s" % m["split"]["rule"])
    lines.append("- 测试文件：%s" % "、".join(m["split"]["test_files"]))
    lines.append("- 样本：训练 %d 窗，测试 %d 窗，窗口长 %d 点"
                 % (m["split"]["train_samples"], m["split"]["test_samples"], m["split"]["window"]))
    lines.append("- 说明：随机切窗会让相邻窗口同时落进训练与测试，指标虚高，故不采用。\n")
    lines.append("## 5. 模型效率\n")
    lines.append("| 项 | 数值 |")
    lines.append("| --- | --- |")
    lines.append("| 参数量 | %s |" % format(m["model"]["params"], ","))
    lines.append("| 模型文件大小 | %.3f MB |" % m["model"]["size_mb"])
    lines.append("| 单窗口推理均值 | %.3f ms |" % m["model"]["latency_ms"]["mean_ms"])
    lines.append("| 单窗口推理中位数 | %.3f ms |" % m["model"]["latency_ms"]["median_ms"])
    lines.append("| 单窗口推理 P95 | %.3f ms |" % m["model"]["latency_ms"]["p95_ms"])
    lines.append("")
    lines.append("## 6. 运行环境\n")
    lines.append("| 项 | 值 |")
    lines.append("| --- | --- |")
    for k, v in m["environment"].items():
        lines.append("| %s | %s |" % (k, v))
    lines.append("")
    return "\n".join(lines)


def fmt_rate(rate, count, total):
    if rate is None:
        return "不适用（测试集无该类样本）"
    return "%.2f%%（%d/%d）" % (rate * 100, count, total)


def main():
    ap = argparse.ArgumentParser(description="在测试集上评估 best.pt，生成指标表")
    ap.add_argument("--data", default=os.environ.get("CWRU_ROOT", r"D:\data\CWRU"),
                    help="CWRU 原始 .mat 目录，默认取 CWRU_ROOT 环境变量")
    ap.add_argument("--model", default=os.path.join(ROOT, "model", "best.pt"))
    ap.add_argument("--out", default=METRICS_PATH)
    ap.add_argument("--skip-plot", action="store_true", help="只出 JSON/Markdown，不画混淆矩阵")
    args = ap.parse_args()

    import torch

    if not os.path.exists(args.model):
        raise SystemExit("缺 %s。先训练：\n    .venv\\Scripts\\python model/train.py --data %s"
                         % (args.model, args.data))

    print("读取数据：", args.data)
    X, y, groups = build_dataset(args.data)
    print("样本：", X.shape, "类别分布：", np.bincount(y).tolist())

    tr, te, test_files = split_indices(y, groups)
    print("测试文件：", sorted(test_files), " 训练 %d / 测试 %d" % (len(tr), len(te)))

    net = load_model(args.model)
    y_pred, probs = predict_all(net, X[te])
    metrics = compute_metrics(y[te], y_pred)
    print("准确率 %.4f  宏F1 %.4f" % (metrics["accuracy"], metrics["macro_f1"]))

    latency = measure_latency(net, X[te][0])
    params = int(sum(p.numel() for p in net.parameters()))

    info = {
        "generated_at": date.today().isoformat(),
        "model": {
            "path": os.path.relpath(args.model, ROOT).replace("\\", "/"),
            "params": params,
            "size_mb": round(os.path.getsize(args.model) / 1024 / 1024, 3),
            "latency_ms": latency,
        },
        "dataset": {
            "name": "CWRU 12kHz drive end",
            "files": sorted({g for g in groups}),
            "classes": LABELS,
        },
        "split": {
            "rule": "按记录文件留出，每类取编号最大的记录作测试集（等价于留 3 hp 负载做泛化验证）",
            "test_files": sorted(test_files),
            "train_samples": int(len(tr)),
            "test_samples": int(len(te)),
            "window": WIN,
        },
        "metrics": metrics,
        "environment": {
            "python": platform.python_version(),
            "torch": torch.__version__,
            "numpy": np.__version__,
            "platform": platform.platform(),
            "processor": platform.processor() or platform.machine(),
            "torch_threads": int(torch.get_num_threads()),
        },
    }

    os.makedirs(os.path.dirname(args.out), exist_ok=True)
    with open(args.out, "w", encoding="utf-8", newline="\n") as f:
        json.dump(info, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print("写出", os.path.relpath(args.out, ROOT))

    with open(TABLE_PATH, "w", encoding="utf-8", newline="\n") as f:
        f.write(to_markdown(info))
    print("写出", os.path.relpath(TABLE_PATH, ROOT))

    if not args.skip_plot:
        plot_confusion(np.array(metrics["confusion_matrix"]), PNG_PATH,
                       "CWRU 测试集混淆矩阵（Accuracy %.2f%%，宏F1 %.4f）"
                       % (metrics["accuracy"] * 100, metrics["macro_f1"]))
        print("写出", os.path.relpath(PNG_PATH, ROOT))

    return 0


if __name__ == "__main__":
    sys.exit(main())
