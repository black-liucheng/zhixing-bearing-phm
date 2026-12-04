# -*- coding: utf-8 -*-
"""真实图表（F3 交付物）：为每个案例生成波形 / CWT 时频图 / 包络谱三张图。

为什么要有它：
    web/img 下原来的 12 张图是占位图，图上写着「待 F3 用真实数据替换」。
    设计方案 4.2 要求用 CWT 观察时频能量分布、用包络谱观察故障特征频率，
    所以这里按真实振动数据出图，并同步到 Unity 的 StreamingAssets。

用法：
    .venv\\Scripts\\python model/plots.py
    .venv\\Scripts\\python model/plots.py --cases normal_01 outer_01
    .venv\\Scripts\\python model/plots.py --no-sync      # 只写到 web/img，不同步 Unity

产物（每个案例三张，尺寸 900x300，和页面占位图一致）：
    web/img/<case>_wave.png       原始波形
    web/img/<case>_cwt.png        CWT 时频图
    web/img/<case>_envelope.png   包络谱（标出 BPFO 及其倍频）
"""
import argparse
import json
import os
import shutil
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
REPO_ROOT = os.path.dirname(ROOT)
CASES_DIR = os.path.join(ROOT, "data", "cases")
IMG_DIR = os.path.join(ROOT, "web", "img")
UNITY_IMG_DIR = os.path.join(REPO_ROOT, "unity-client", "Assets", "StreamingAssets", "img")

sys.path.insert(0, ROOT)
from export_cases import BPFO_RATIO, RPM_BY_LOAD  # noqa: E402

KINDS = ("wave", "cwt", "envelope")


def setup_font():
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    plt.rcParams["font.sans-serif"] = ["Microsoft YaHei", "SimHei", "DengXian", "Arial Unicode MS"]
    plt.rcParams["axes.unicode_minus"] = False
    return plt


def load_case(case_id):
    with open(os.path.join(CASES_DIR, case_id, "meta.json"), encoding="utf-8") as f:
        meta = json.load(f)
    path = os.path.join(CASES_DIR, case_id, "wave.csv")
    x = np.loadtxt(path, delimiter=",").ravel().astype(np.float64)
    fs = int(meta.get("sampling_rate", 12000))
    rpm = RPM_BY_LOAD.get(int(meta.get("load_hp", 0)), 1797)
    return meta, x, fs, rpm


def style(ax, title, xlabel, ylabel):
    ax.set_title(title, fontsize=10)
    ax.set_xlabel(xlabel, fontsize=8)
    ax.set_ylabel(ylabel, fontsize=8)
    ax.tick_params(labelsize=7)
    ax.grid(alpha=0.25, linewidth=0.5)


def draw_wave(ax, x, fs, case_id, meta):
    t = np.arange(len(x)) / fs * 1000.0
    ax.plot(t, x, color="#2563eb", linewidth=0.7)
    style(ax, "%s 原始波形（%s）" % (case_id, meta.get("label", "")), "时间 / ms", "幅值")


def draw_cwt(ax, x, fs, case_id):
    import pywt

    xc = (x - x.mean()) / (x.std() + 1e-12)
    periods = np.logspace(np.log10(1.0 / 3000.0), np.log10(1.0 / 20.0), 64)  # 20~3000 Hz
    scales = periods * fs
    coef, freqs = pywt.cwt(xc, scales, "cmor1.5-1.0", sampling_period=1.0 / fs)
    mag = np.abs(coef)
    t_end = len(x) / fs * 1000.0
    ax.imshow(mag, aspect="auto", cmap="jet", origin="lower",
              extent=[0, t_end, freqs.min(), freqs.max()])
    ax.set_yscale("log")
    style(ax, "%s CWT 时频图" % case_id, "时间 / ms", "频率 / Hz")


def draw_envelope(ax, x, fs, case_id, rpm):
    from scipy.signal import hilbert

    env = np.abs(hilbert(x - x.mean()))
    spec = np.abs(np.fft.rfft(env))
    freqs = np.fft.rfftfreq(len(env), 1.0 / fs)
    band = freqs <= 500
    ax.plot(freqs[band], spec[band], color="#dc2626", linewidth=0.8, label="包络谱")

    f_bpfo = BPFO_RATIO * rpm / 60.0
    for k, alpha in ((1, 0.9), (2, 0.5)):
        fk = f_bpfo * k
        if fk <= 500:
            ax.axvline(fk, color="#111827", linestyle="--", linewidth=0.7, alpha=alpha,
                       label="BPFO" if k == 1 else "2×BPFO")
    ax.legend(fontsize=7, loc="upper right")
    style(ax, "%s 包络谱（BPFO≈%.1f Hz，转速 %d rpm）" % (case_id, f_bpfo, rpm),
          "频率 / Hz", "幅值")


def plot_case(case_id, sync_unity=True):
    plt = setup_font()
    meta, x, fs, rpm = load_case(case_id)
    out = []

    for kind in KINDS:
        fig, ax = plt.subplots(figsize=(9, 3), dpi=100)
        if kind == "wave":
            draw_wave(ax, x, fs, case_id, meta)
        elif kind == "cwt":
            draw_cwt(ax, x, fs, case_id)
        else:
            draw_envelope(ax, x, fs, case_id, rpm)
        fig.tight_layout()
        path = os.path.join(IMG_DIR, "%s_%s.png" % (case_id, kind))
        fig.savefig(path)
        plt.close(fig)
        out.append(path)

    if sync_unity:
        os.makedirs(UNITY_IMG_DIR, exist_ok=True)
        for p in out:
            shutil.copy2(p, os.path.join(UNITY_IMG_DIR, os.path.basename(p)))

    return out


def main():
    ap = argparse.ArgumentParser(description="按真实振动数据出三张图")
    ap.add_argument("--cases", nargs="*", default=None, help="只处理指定案例")
    ap.add_argument("--no-sync", action="store_true", help="不同步到 Unity StreamingAssets")
    args = ap.parse_args()

    ids = args.cases or sorted(d for d in os.listdir(CASES_DIR)
                               if os.path.isdir(os.path.join(CASES_DIR, d)))
    if not ids:
        raise SystemExit("data/cases 下没有案例")

    os.makedirs(IMG_DIR, exist_ok=True)
    ok, failed = 0, []
    for cid in ids:
        try:
            paths = plot_case(cid, sync_unity=not args.no_sync)
            ok += 1
            print("%-10s 出图 3 张：%s" % (cid, ", ".join(os.path.basename(p) for p in paths)))
        except Exception as e:  # 单个案例失败不影响其他案例
            failed.append((cid, "%s: %s" % (type(e).__name__, e)))
            print("%-10s 失败：%s: %s" % (cid, type(e).__name__, e))

    print("\n成功 %d/%d" % (ok, len(ids)))
    for cid, err in failed:
        print("  失败 %s -> %s" % (cid, err))
    return 0 if not failed else 1


if __name__ == "__main__":
    sys.exit(main())
