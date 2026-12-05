# -*- coding: utf-8 -*-
"""训练集白噪声增强对照。使用 CWRU 3 hp 留出划分和独立实验权重。"""
import argparse
import json
import os
from datetime import date
from pathlib import Path

import numpy as np
import torch

from eval import compute_metrics, load_model, noisy_conditions, predict_all
from train import RECORD_LABEL, build_dataset, split_indices, train_model

MODEL_DIR = Path(__file__).resolve().parent
TRAIN_SNRS = (5, 10, 15)
TEST_SNRS = (10, 5)
TEST_NOISE_SEEDS = (0, 1, 2)
METRICS = ("accuracy", "macro_f1", "false_alarm_rate", "miss_rate")


def training_noise(rng):
    def augment(batch):
        selected = rng.random(len(batch)) < 0.5
        clean = batch[selected]
        snr = rng.choice(TRAIN_SNRS, size=(len(clean), 1, 1)).astype(np.float32)
        power = np.mean(np.square(clean), axis=(1, 2), keepdims=True)
        std = np.sqrt(power / np.power(10.0, snr / 10.0))
        batch[selected] = clean + rng.standard_normal(clean.shape, dtype=np.float32) * std
        return batch

    return augment


def measure(net, samples, labels):
    pred = np.concatenate([predict_all(net, samples[i:i + 256])[0]
                           for i in range(0, len(samples), 256)])
    result = compute_metrics(labels, pred)
    return {
        "accuracy": result["accuracy"],
        "macro_f1": result["macro_f1"],
        "false_alarm_rate": result["error_rates"]["false_alarm_rate"],
        "miss_rate": result["error_rates"]["miss_rate"],
    }


def evaluate(net, samples, labels):
    runs = {"clean": [measure(net, samples, labels)]}
    for seed in TEST_NOISE_SEEDS:
        for name, noisy in noisy_conditions(samples, TEST_SNRS, seed):
            runs.setdefault(name, []).append({"noise_seed": seed, **measure(net, noisy, labels)})
    return runs


def summarize(runs):
    return {
        name: {
            metric: round(float(np.mean([r[metric] for run in runs for r in run[name]])), 4)
            for metric in METRICS
        }
        for name in runs[0]
    }


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--data", default=os.environ.get("CWRU_ROOT", r"D:\data\CWRU"))
    ap.add_argument("--epochs", type=int, default=20)
    ap.add_argument("--seeds", type=int, nargs="+", default=[42, 43, 44])
    ap.add_argument("--threads", type=int, default=4)
    args = ap.parse_args()
    if args.epochs < 1 or args.threads < 1 or len(set(args.seeds)) != len(args.seeds) or min(args.seeds) < 0:
        ap.error("epochs、threads 必须为正整数，训练种子必须为不同的非负整数")

    torch.set_num_threads(args.threads)
    X, y, groups = build_dataset(args.data)
    expected = {f"{record}.mat" for record in RECORD_LABEL}
    if set(groups) != expected:
        ap.error("请使用包含 16 个原始 CWRU 记录文件的目录")
    train_idx, test_idx, test_files = split_indices(y, groups)
    train_idx = train_idx[np.argsort(groups[train_idx], kind="stable")]
    test_idx = test_idx[np.argsort(groups[test_idx], kind="stable")]
    samples, labels = X[test_idx], y[test_idx]

    print("训练/测试窗口：%d/%d，测试文件：%s" % (len(train_idx), len(test_idx), sorted(test_files)))
    release = evaluate(load_model(MODEL_DIR / "best.pt"), samples, labels)
    runs = []
    for seed in args.seeds:
        run = {"train_seed": seed}
        for variant in ("clean_training", "noise_augmented"):
            print(f"seed={seed}, {variant}", flush=True)
            torch.manual_seed(seed)
            augment = training_noise(np.random.default_rng(seed)) if variant == "noise_augmented" else None
            net = train_model(X, y, train_idx, args.epochs, augment=augment)
            weight_path = MODEL_DIR / f"noise_experiment_{variant}_{seed}.pt"
            torch.save(net.state_dict(), weight_path)
            run[variant] = {"weights": weight_path.name, "metrics": evaluate(net, samples, labels)}
        runs.append(run)

    summary = {"published_best": summarize([release])}
    for variant in ("clean_training", "noise_augmented"):
        summary[variant] = summarize([run[variant]["metrics"] for run in runs])
    result = {
        "generated_at": date.today().isoformat(),
        "augmentation": {"probability": 0.5, "per_window_snr_db": TRAIN_SNRS},
        "training": {"epochs": args.epochs, "threads": args.threads, "seeds": args.seeds,
                     "files": sorted(set(groups[train_idx])), "windows": len(train_idx)},
        "evaluation": {"files": sorted(test_files), "windows": len(test_idx),
                       "noise_seeds": TEST_NOISE_SEEDS, "noise_snr_db": TEST_SNRS,
                       "noise_power": "按测试集整体信号功率计算；每对模型收到相同噪声"},
        "published_best": release,
        "runs": runs,
        "summary": summary,
    }
    out = MODEL_DIR / "metrics_noise_aug.json"
    with out.open("w", encoding="utf-8", newline="\n") as f:
        json.dump(result, f, ensure_ascii=False, indent=2)
        f.write("\n")
    for variant, metrics in summary.items():
        print(variant, [(name, s["accuracy"], s["macro_f1"]) for name, s in metrics.items()])
    print("写出", out)


if __name__ == "__main__":
    main()
