# -*- coding: utf-8 -*-
"""训练脚本骨架（F1 + F2）。

数据：CWRU 12kHz 驱动端，正常 + 内圈 + 外圈 + 滚动体，共四类。
用法：python model/train.py --data D:\\data\\CWRU

【注意】下面标 TODO 的地方需要刘晨按实际下载的文件名核对，
        不要直接照抄，CWRU 的通道键名和文件名规则不统一。
"""
import argparse
import glob
import os

import numpy as np
import torch
import torch.nn as nn
from sklearn.metrics import classification_report, confusion_matrix

WIN = 1024
STRIDE = 512
LABELS = ["normal", "inner", "outer", "ball"]

# CWRU 原始文件名是纯数字（97.mat、105.mat……），所以按记录编号查表，而不是猜关键词。
# 编号取自官方 12k 驱动端数据页，四类均为 0.007 英寸故障（正常类为无故障基线）。
RECORD_LABEL = {}
for _n in (97, 98, 99, 100):
    RECORD_LABEL[_n] = "normal"
for _n in (105, 106, 107, 108):
    RECORD_LABEL[_n] = "inner"
for _n in (118, 119, 120, 121):
    RECORD_LABEL[_n] = "ball"
for _n in (130, 131, 132, 133):
    RECORD_LABEL[_n] = "outer"

# 兼容另一套带描述的名字（IR007_1.mat 这种），查表失败时再按关键词猜
KEYWORDS = [("normal", "normal"), ("IR", "inner"), ("OR", "outer"), ("B", "ball")]


def load_mat(path):
    """读一个 .mat，返回驱动端振动序列。

    CWRU 的通道键名是 X<编号>_DE_time，但个别文件里还留着上一条记录的通道
    （例如 99.mat 里同时有 X098_DE_time 和 X099_DE_time）。所以优先取与文件名
    编号一致的那个键，取不到再退回第一个 DE 通道。
    """
    from scipy.io import loadmat

    m = loadmat(path)
    keys = [k for k in m.keys() if k.endswith("_DE_time")]
    if not keys:
        raise KeyError("%s 里没有 DE 通道，实际键名：%s" % (path, [k for k in m if not k.startswith("__")]))

    num = "".join(ch for ch in os.path.basename(path) if ch.isdigit())
    if num:
        for k in keys:
            if ("X" + num) in k:
                return m[k].ravel().astype(np.float32)
    return m[keys[0]].ravel().astype(np.float32)


def windows(x, win=WIN, stride=STRIDE):
    n = (len(x) - win) // stride + 1
    return np.stack([x[i * stride:i * stride + win] for i in range(n)])


def split_indices(y, groups, pick="max"):
    """按记录文件留出测试集：每类取编号最大（或最小）的那个文件。

    CWRU 每类四个文件对应 0/1/2/3 hp，pick="max" 就是留 3 hp（默认），
    pick="min" 留 0 hp。两种划法都能保证测试集四类齐全，用来检查
    「换一种划分后指标是否还在同一水平」，也就是可复现性。
    如果改成随机按窗口切，相邻窗口会同时落进训练和测试，指标会虚高。

    返回 (tr, te, test_files)，train.py / model/eval.py / model/cross_split.py 共用。
    """
    test_files = set()
    for label in sorted(set(y.tolist())):
        files = {g for g, lb in zip(groups, y) if lb == label}
        # 按文件编号的数字排序（字符串排序会把 99 排在 100 后面）
        ordered = sorted(files, key=lambda s: int("".join(c for c in s if c.isdigit()) or 0))
        test_files.add(ordered[-1] if pick == "max" else ordered[0])
    te = np.array([i for i, g in enumerate(groups) if g in test_files])
    tr = np.array([i for i, g in enumerate(groups) if g not in test_files])
    return tr, te, test_files


def build_dataset(root):
    """按文件切窗，按文件分组。返回 (X, y, groups)。"""
    X, y, groups = [], [], []
    for path in glob.glob(os.path.join(root, "**", "*.mat"), recursive=True):
        name = os.path.basename(path)
        num = "".join(ch for ch in name if ch.isdigit())
        label = RECORD_LABEL.get(int(num)) if num.isdigit() else None
        if label is None:
            for kw, lb in KEYWORDS:
                if kw.lower() in name.lower():
                    label = lb
                    break
        if label is None:
            continue
        x = load_mat(path)
        w = windows(x)
        X.append(w)
        y += [LABELS.index(label)] * len(w)
        groups += [name] * len(w)
    X = np.concatenate(X)[:, None, :]  # (N, 1, 1024)
    return X.astype(np.float32), np.array(y), np.array(groups)


class BearingCNN(nn.Module):
    def __init__(self, n_cls=4):
        super().__init__()
        self.net = nn.Sequential(
            nn.Conv1d(1, 16, 15, padding=7), nn.BatchNorm1d(16), nn.ReLU(), nn.MaxPool1d(2),
            nn.Conv1d(16, 32, 9, padding=4), nn.BatchNorm1d(32), nn.ReLU(), nn.MaxPool1d(2),
            nn.Conv1d(32, 64, 5, padding=2), nn.BatchNorm1d(64), nn.ReLU(),
            nn.AdaptiveAvgPool1d(1),
        )
        self.fc = nn.Linear(64, n_cls)

    def forward(self, x):
        return self.fc(self.net(x).squeeze(-1))


def train_model(X, y, tr, epochs=20, augment=None):
    """训练 BearingCNN。可对训练批次应用增强，评估路径使用原有输入。"""
    net = BearingCNN()
    opt = torch.optim.Adam(net.parameters(), lr=1e-3)
    lossf = nn.CrossEntropyLoss()

    for ep in range(epochs):
        net.train()
        perm = np.random.default_rng(ep).permutation(len(tr))
        total = 0.0
        for i in range(0, len(perm), 64):
            b = tr[perm[i:i + 64]]
            batch = X[b]
            if augment is not None:
                batch = augment(batch)
            xb = torch.from_numpy(batch)
            yb = torch.from_numpy(y[b])
            opt.zero_grad()
            out = net(xb)
            loss = lossf(out, yb)
            loss.backward()
            opt.step()
            total += loss.item() * len(b)
        print("epoch %d loss %.4f" % (ep + 1, total / len(tr)))

    net.eval()
    return net


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--data", required=True, help="CWRU 原始 .mat 所在目录")
    ap.add_argument("--out", default="model/best.pt")
    ap.add_argument("--epochs", type=int, default=20)
    ap.add_argument("--holdout", default="max", choices=["max", "min"],
                    help="留哪一端负载做测试：max=3hp（默认），min=0hp（换划分做复现性检查）")
    args = ap.parse_args()

    X, y, groups = build_dataset(args.data)
    print("样本：", X.shape, "类别分布：", np.bincount(y))

    # 按文件分组划分，并且每类留一个文件做测试。
    # 具体规则见 split_indices()，评估脚本 model/eval.py 用的是同一个函数。
    tr, te, test_files = split_indices(y, groups, args.holdout)
    print("测试文件：", sorted(test_files))

    net = train_model(X, y, tr, args.epochs)

    with torch.no_grad():
        pred = net(torch.from_numpy(X[te])).argmax(1).numpy()
    print(confusion_matrix(y[te], pred))
    # 按文件分组划分时，测试集可能缺某一类，必须显式给 labels，否则 target_names 对不上
    print(classification_report(y[te], pred, labels=list(range(len(LABELS))),
                                target_names=LABELS, digits=4, zero_division=0))

    os.makedirs(os.path.dirname(args.out), exist_ok=True)
    torch.save(net.state_dict(), args.out)
    print("saved", args.out)


if __name__ == "__main__":
    main()
