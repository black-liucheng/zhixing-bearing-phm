# -*- coding: utf-8 -*-
"""健康趋势原型（立项目标 ③：包络谱退化指标 → 健康趋势）。

【重要】数据是**模拟**的，不是实测退化轨迹。
    本机只有 CWRU 的四类静态故障样本（每类 0.007 英寸、四个负载），
    没有"从健康跑到失效"的连续退化数据（XJTU-SY / NASA IMS 那类）。
    所以这里用「正常窗口 ↔ 外圈故障窗口」按比例线性混合，构造一条单调退化序列，
    目的只是把**指标计算 → 趋势拟合 → 分级 → 预计越线步数**这条链路打通，
    让界面和答辩能演示"看趋势"这件事。

    换成真实数据时，只要把 `build_series()` 换成读 XJTU-SY 的按时间排序窗口即可，
    后面的指标、拟合、分级代码一行都不用改。

用法：
    .venv\\Scripts\\python model/health_trend.py

产物：
    data/trend.json            趋势数据（接给网页/Unity 用）
    web/img/trend_demo.png     趋势图
"""
import argparse
import json
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)

from export_cases import RPM_BY_LOAD, features  # 指标实现只保留一份

CASES = os.path.join(ROOT, "data", "cases")
OUT_JSON = os.path.join(ROOT, "data", "trend.json")
OUT_PNG = os.path.join(ROOT, "web", "img", "trend_demo.png")

# 原型阈值（不是行业标准，必须由指导教师审核后才能对外引用）
THRESHOLDS = [
    ("normal", 0.10),
    ("attention", 0.20),
    ("warning", 0.35),
    ("severe", 1.01),
]


def load_window(case_id):
    with open(os.path.join(CASES, case_id, "meta.json"), encoding="utf-8") as f:
        meta = json.load(f)
    x = np.loadtxt(os.path.join(CASES, case_id, "wave.csv"), delimiter=",").ravel()
    return x.astype(np.float64), meta


def level_of(hi):
    for name, th in THRESHOLDS:
        if hi < th:
            return name
    return "severe"


def build_series(steps=40):
    """构造单调退化序列：α 从 0（正常）到 1（外圈故障）。

    真实场景下这里应替换为「按时间排列的真实窗口」。
    """
    healthy, m1 = load_window("normal_01")
    faulty, m2 = load_window("outer_01")
    n = min(len(healthy), len(faulty))
    healthy, faulty = healthy[:n], faulty[:n]

    # 幅值对齐：故障片段整体能量更大，先按 RMS 归一，避免"退化"其实是幅值跳变
    healthy = healthy / (np.sqrt((healthy ** 2).mean()) + 1e-12)
    faulty = faulty / (np.sqrt((faulty ** 2).mean()) + 1e-12)

    rpm = RPM_BY_LOAD.get(int(m1.get("load_hp", 0)), 1797)
    fs = int(m1.get("sampling_rate", 12000))

    points = []
    for i in range(steps):
        a = i / (steps - 1)
        x = (1.0 - a) * healthy + a * faulty
        f = features(x, rpm, fs)
        points.append({
            "step": i,
            "alpha": round(a, 3),
            "hi": f["bpfo_amp"],
            "rms": f["rms"],
            "kurtosis": f["kurtosis"],
            "level": level_of(f["bpfo_amp"]),
        })
    return points


def fit_trend(points):
    """用后半段做线性拟合，估计「还要多少步越过 severe 阈值」。"""
    n = len(points)
    tail = points[n // 2:]
    xs = np.array([p["step"] for p in tail], dtype=float)
    ys = np.array([p["hi"] for p in tail], dtype=float)
    if len(xs) < 2:
        return 0.0, None
    slope, intercept = np.polyfit(xs, ys, 1)
    target = 0.35
    last_fit = slope * xs[-1] + intercept
    if last_fit >= target:
        # 已经越过 severe 阈值：剩余步数就是 0，不要把"已越线"错报成"没趋势"
        return float(slope), 0.0
    if slope <= 1e-9:
        return float(slope), None
    steps_to = (target - last_fit) / slope
    return float(slope), round(float(steps_to), 1)


def plot(points, slope, eta, path):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    plt.rcParams["font.sans-serif"] = ["Microsoft YaHei", "SimHei", "DengXian"]
    plt.rcParams["axes.unicode_minus"] = False

    fig, ax = plt.subplots(figsize=(9, 3), dpi=100)
    xs = [p["step"] for p in points]
    ys = [p["hi"] for p in points]
    colors = {"normal": "#16a34a", "attention": "#eab308", "warning": "#f97316", "severe": "#dc2626"}

    ax.plot(xs, ys, color="#2563eb", linewidth=1.4, label="健康指标 HI（包络谱 BPFO 突出度）")
    for name, th in THRESHOLDS:
        if th <= 1.0:
            ax.axhline(th, color=colors.get(name, "gray"), linestyle="--", linewidth=0.7, alpha=0.8)
            ax.text(0.2, th, name, fontsize=7, va="bottom", color=colors.get(name, "gray"))
    if eta is None:
        ax.set_title("健康趋势（模拟退化序列）  HI 斜率 %.4f/步，未出现明显上升" % slope, fontsize=10)
    elif eta == 0:
        ax.set_title("健康趋势（模拟退化序列）  HI 斜率 %.4f/步，已进入 severe" % slope, fontsize=10)
    else:
        ax.set_title("健康趋势（模拟退化序列）  HI 斜率 %.4f/步，预计 %.1f 步后进入 severe"
                     % (slope, eta), fontsize=10)
    ax.set_xlabel("采样步（模拟）", fontsize=8)
    ax.set_ylabel("HI", fontsize=8)
    ax.tick_params(labelsize=7)
    ax.grid(alpha=0.25, linewidth=0.5)
    ax.legend(fontsize=7, loc="upper left")
    fig.tight_layout()
    fig.savefig(path)
    plt.close(fig)


def main():
    ap = argparse.ArgumentParser(description="健康趋势原型（模拟退化序列）")
    ap.add_argument("--steps", type=int, default=40)
    args = ap.parse_args()

    points = build_series(args.steps)
    slope, eta = fit_trend(points)

    levels = []
    for p in points:
        if not levels or levels[-1] != p["level"]:
            levels.append(p["level"])

    payload = {
        "generated_at": __import__("time").strftime("%Y-%m-%d"),
        "synthetic": True,
        "note": "由 normal_01 与 outer_01 的窗口按比例混合构造的模拟退化序列，"
                "只用于演示『指标→趋势→分级』链路，不是实测退化数据，不能作为 RUL 精度依据。",
        "indicator": "包络谱 BPFO 突出度（0~1，归一化，跨案例可比）",
        "thresholds": {k: v for k, v in THRESHOLDS if v <= 1.0},
        "slope_per_step": round(slope, 5),
        "steps_to_severe": eta,
        "level_sequence": levels,
        "current": points[-1],
        "points": points,
    }
    os.makedirs(os.path.dirname(OUT_JSON), exist_ok=True)
    with open(OUT_JSON, "w", encoding="utf-8", newline="\n") as f:
        json.dump(payload, f, ensure_ascii=False, indent=2)
        f.write("\n")
    plot(points, slope, eta, OUT_PNG)

    print("HI：起点 %.3f → 终点 %.3f，斜率 %.4f/步，预计越线步数 %s"
          % (points[0]["hi"], points[-1]["hi"], slope, eta))
    print("等级序列：", " -> ".join(levels))
    print("写出", os.path.relpath(OUT_JSON, ROOT))
    print("出图", os.path.relpath(OUT_PNG, ROOT))
    return 0


if __name__ == "__main__":
    sys.exit(main())
