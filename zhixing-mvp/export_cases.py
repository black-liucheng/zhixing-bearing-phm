# -*- coding: utf-8 -*-
"""导出 Unity 端读取的 cases.json（F4 最后一环）。

一次导出网页和 Unity 共用的场次，同时保留单例结果：

    zhixing-mvp/data/results/<case>.json            契约里的单例结果（server.py 读它）
    zhixing-mvp/data/demo_cases.json                 网页巡检场次
    unity方案/cases.json                            方案目录留档
    unity-client/Assets/StreamingAssets/cases.json   Unity 实际读的那份

数据来源是真实的：CWRU 原始振动 -> 1024 点窗口 -> 1D-CNN 推理 -> 四级规则 -> 工单。
不再手写 confidence。演示前重跑一次即可，日期自动更新。

用法：
    python export_cases.py                       # 导出 data/cases 下全部案例
    python export_cases.py --cases normal_01     # 仅更新指定单例，不发布场次
    python export_cases.py --data D:\\data\\CWRU  # 指定数据集目录

前置：先训练出 model/best.pt
    python model/train.py --data D:\\data\\CWRU --out model/best.pt
"""
import argparse
import json
import os
import shutil
import sys
import tempfile
from datetime import date

import numpy as np

ROOT = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, ROOT)

from model.train import BearingCNN, LABELS, WIN, load_mat, windows  # noqa: E402
from rules.warning_rules import decide  # noqa: E402
from rules.workorder import make_order  # noqa: E402

CASES_DIR = os.path.join(ROOT, "data", "cases")
RESULTS_DIR = os.path.join(ROOT, "data", "results")
SCENARIO_PATH = os.path.join(ROOT, "data", "scenario.json")
IMG_DIR = os.path.join(ROOT, "web", "img")
MODEL_PATH = os.path.join(ROOT, "model", "best.pt")

REPO_ROOT = os.path.dirname(ROOT)
OUT_CASES = [
    os.path.join(ROOT, "data", "demo_cases.json"),
    os.path.join(REPO_ROOT, "unity方案", "cases.json"),
    os.path.join(REPO_ROOT, "unity-client", "Assets", "StreamingAssets", "cases.json"),
]
UNITY_STREAMING = os.path.join(REPO_ROOT, "unity-client", "Assets", "StreamingAssets")

# CWRU 12k 驱动端每类记录号：0/1/2/3 hp 依次 +0/+1/+2/+3
BASE_RECORD = {"normal": 97, "inner": 105, "ball": 118, "outer": 130}
# 各负载下的轴转速（rpm），取自 CWRU 官方说明
RPM_BY_LOAD = {0: 1797, 1: 1772, 2: 1750, 3: 1730}
# 驱动端 6205-2RS 轴承的外圈通过频率倍频（BPFO / 转频）
BPFO_RATIO = 3.5848
POSITIONS = ("1L", "1R", "2L", "2R")
IMAGE_KINDS = ("wave", "cwt", "envelope")


def case_ids():
    return sorted(d for d in os.listdir(CASES_DIR) if os.path.isdir(os.path.join(CASES_DIR, d)))


def load_meta(cid):
    with open(os.path.join(CASES_DIR, cid, "meta.json"), encoding="utf-8") as f:
        return json.load(f)


def record_of(meta):
    """案例对应的 CWRU 记录号。meta 里写死 record 优先，否则按 标签+负载 推。"""
    if "record" in meta:
        return int(meta["record"])
    base = BASE_RECORD[meta["label"]]
    return base + int(meta.get("load_hp", 0))


def case_provenance(meta):
    synthetic = bool(meta.get("synthetic", False))
    record = record_of(meta)
    return {
        "dataset": meta.get("dataset", "CWRU"),
        "record": record,
        "synthetic": synthetic,
        "description": meta.get("source") or "CWRU %d.mat 驱动端振动窗口" % record,
    }


def load_wave(cid, meta, data_root):
    """取该案例的 1024 点振动窗口。

    优先用 data/cases/<id>/wave.csv（导出过一次就固化下来，之后不依赖数据集）；
    没有就从 CWRU 原始 .mat 里截一段，并写回 wave.csv。
    """
    wave_path = os.path.join(CASES_DIR, cid, "wave.csv")
    if os.path.exists(wave_path):
        x = np.loadtxt(wave_path, delimiter=",").ravel().astype(np.float32)
        return x, wave_path

    if meta.get("synthetic"):
        raise FileNotFoundError("缺少固定加噪波形 %s，需恢复该案例的 wave.csv" % wave_path)
    mat = os.path.join(data_root, "%d.mat" % record_of(meta))
    if not os.path.exists(mat):
        raise FileNotFoundError(
            "找不到 %s。要么用 --data 指定 CWRU 目录，要么手动提供 %s" % (mat, wave_path)
        )
    w = windows(load_mat(mat))          # (N, 1024)
    x = w[len(w) // 2]                  # 取中间窗，避免开头可能有过渡段
    np.savetxt(wave_path, x, delimiter=",", fmt="%.6g")
    return x, wave_path


def load_model():
    import torch

    if not os.path.exists(MODEL_PATH):
        raise SystemExit(
            "缺 %s。先训练：\n    python model/train.py --data D:\\data\\CWRU --out model/best.pt"
            % MODEL_PATH
        )
    net = BearingCNN()
    net.load_state_dict(__import__("torch").load(MODEL_PATH, map_location="cpu"))
    net.eval()
    return net


def predict(net, x):
    import torch

    seg = x[-WIN:] if len(x) >= WIN else np.pad(x, (WIN - len(x), 0))
    with torch.no_grad():
        prob = torch.softmax(net(torch.from_numpy(seg[None, None, :].astype(np.float32))), 1)[0].numpy()
    i = int(prob.argmax())
    return LABELS[i], float(prob[i]), {LABELS[k]: round(float(prob[k]), 4) for k in range(len(LABELS))}


def features(x, rpm, fs):
    """rms / 峰度 / 包络谱在 BPFO 附近的相对突出度。

    bpfo_amp 是归一化量：包络谱在 BPFO±3% 带内的峰值 ÷ 全谱峰值，0~1。
    不用绝对值是因为幅值跟传感器和量纲有关，跨案例不可比；相邻对比才有意义。
    """
    from scipy.signal import hilbert

    x = x.astype(np.float64)
    rms = float(np.sqrt((x ** 2).mean()))
    var = x.var()
    kurt = float(((x - x.mean()) ** 4).mean() / (var ** 2 + 1e-12))

    env = np.abs(hilbert(x - x.mean()))
    spec = np.abs(np.fft.rfft(env))
    freqs = np.fft.rfftfreq(len(env), 1.0 / fs)
    f_bpfo = BPFO_RATIO * rpm / 60.0
    band = (freqs >= f_bpfo * 0.97) & (freqs <= f_bpfo * 1.03)
    bpfo_amp = float(spec[band].max() / (spec.max() + 1e-12)) if band.any() else 0.0

    return {"rms": round(rms, 4), "kurtosis": round(kurt, 3), "bpfo_amp": round(bpfo_amp, 4)}


def case_images(cid):
    images = {kind: "img/%s_%s.png" % (cid, kind) for kind in IMAGE_KINDS}
    for relative in images.values():
        path = os.path.join(IMG_DIR, os.path.basename(relative))
        with open(path, "rb") as f:
            if f.read(8) != b"\x89PNG\r\n\x1a\n":
                raise ValueError("图片不是 PNG：%s" % path)
    return images


def load_scenario(cases):
    with open(SCENARIO_PATH, encoding="utf-8") as f:
        scenario = json.load(f)
    if not isinstance(scenario, dict) or not scenario.get("id") or not scenario.get("name"):
        raise ValueError("场次缺少 id 或 name")
    bindings = scenario.get("bindings")
    if not isinstance(bindings, list) or not all(isinstance(b, dict) for b in bindings):
        raise ValueError("场次 bindings 必须是轴箱绑定列表")
    positions = [b.get("position") for b in bindings]
    if len(positions) != len(POSITIONS) or any(positions.count(p) != 1 for p in POSITIONS):
        raise ValueError("场次必须各绑定一次 1L、1R、2L、2R")
    by_id = {c["case_id"]: c for c in cases}
    for b in bindings:
        case = by_id.get(b.get("case_id"))
        if case is None:
            raise ValueError("轴箱 %s 引用了不存在的案例 %s" % (b["position"], b.get("case_id")))
        if case["position"] != b["position"]:
            raise ValueError("案例 %s 的位置为 %s，不能绑定到 %s"
                             % (case["case_id"], case["position"], b["position"]))
    return scenario


def build_case(net, cid, data_root):
    meta = load_meta(cid)
    label_true = meta.get("label", "normal")
    position = meta.get("position", "1L")
    rpm = RPM_BY_LOAD.get(int(meta.get("load_hp", 0)), 1797)
    fs = int(meta.get("sampling_rate", 12000))

    x, _ = load_wave(cid, meta, data_root)
    label_pred, conf, probs = predict(net, x)

    core = {
        "case_id": cid,
        "position": position,
        "label_true": label_true,
        "label_pred": label_pred,
        "confidence": round(conf, 4),
        "probs": probs,
        "features": features(x, rpm, fs),
        "provenance": case_provenance(meta),
    }
    full = dict(core)
    full.update(decide(core))
    full["workorder"] = make_order(full, full["level"])
    full["images"] = case_images(cid)
    return core, full


def write_json(path, obj):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    fd, temporary = tempfile.mkstemp(dir=os.path.dirname(path), suffix=".tmp")
    try:
        with os.fdopen(fd, "w", encoding="utf-8", newline="\n") as f:
            json.dump(obj, f, ensure_ascii=False, indent=2)
            f.write("\n")
        os.replace(temporary, path)
    finally:
        if os.path.exists(temporary):
            os.unlink(temporary)


def main():
    ap = argparse.ArgumentParser(description="导出 cases.json（真实推理结果）")
    ap.add_argument("--data", default=os.environ.get("CWRU_ROOT", r"D:\data\CWRU"),
                    help="CWRU 原始 .mat 目录，默认取 CWRU_ROOT 环境变量")
    ap.add_argument("--cases", nargs="+", help="只更新指定单例，保留已发布场次")
    args = ap.parse_args()

    available = case_ids()
    ids = list(dict.fromkeys(args.cases)) if args.cases else available
    unknown = [cid for cid in ids if cid not in available]
    if unknown:
        ap.error("未知案例：" + "、".join(unknown))
    net = load_model()

    cores, fulls, failed = [], [], []
    for cid in ids:
        # 单个案例出错（缺文件、图片缺失、数据异常）不应让整批中断，
        # 记下来继续跑，最后统一汇报；返回码非 0 便于脚本化检测。
        try:
            core, full = build_case(net, cid, args.data)
        except Exception as e:
            failed.append((cid, "%s: %s" % (type(e).__name__, e)))
            print("%-10s 失败：%s: %s" % (cid, type(e).__name__, e))
            continue
        cores.append(core)
        fulls.append(full)
        mark = "" if core["label_pred"] == core["label_true"] else "  <- 判错"
        print("%-10s 预测 %-6s 置信度 %.3f  等级 %-9s 工单 %s%s"
              % (cid, core["label_pred"], core["confidence"], full["level"],
                 full["workorder"]["action"], mark))

    if failed:
        print("\n失败 %d 个，已保留上次发布结果：" % len(failed))
        for cid, err in failed:
            print("  %s -> %s" % (cid, err))
        return 1
    if not cores:
        print("\n没有案例可导出")
        return 1

    if args.cases is None:
        try:
            scenario = load_scenario(fulls)
        except (OSError, ValueError, TypeError) as e:
            print("\n场次校验失败，已保留上次发布结果：%s" % e)
            return 1
        payload = {
            "generated_at": date.today().isoformat(),
            "note": "由 zhixing-mvp/export_cases.py 导出。包含 CWRU 记录和基于记录构造的加噪案例。",
            "scenario": scenario,
            "cases": fulls,
        }
        dst_dir = os.path.join(UNITY_STREAMING, "img")
        os.makedirs(dst_dir, exist_ok=True)
        for case in fulls:
            for relative in case["images"].values():
                name = os.path.basename(relative)
                shutil.copy2(os.path.join(IMG_DIR, name), os.path.join(dst_dir, name))
        for path in OUT_CASES:
            write_json(path, payload)

    written = []
    for c in cores:
        path = os.path.join(RESULTS_DIR, c["case_id"] + ".json")
        write_json(path, c)
        written.append(path)
    print("\n写出：")
    for path in written + (OUT_CASES if args.cases is None else []):
        print("  ", os.path.relpath(path, REPO_ROOT))
    hit = sum(1 for c in cores if c["label_pred"] == c["label_true"])
    print("\n%d/%d 案例预测正确" % (hit, len(cores)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
