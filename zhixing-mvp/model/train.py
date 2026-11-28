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
# CWRU 文件名里的故障代号：IR 内圈、OR 外圈、B 滚动体、Normal 正常
KEYWORDS = [("normal", "normal"), ("IR", "inner"), ("OR", "outer"), ("B", "ball")]


def load_mat(path):
    """读一个 .mat，返回驱动端振动序列。

    TODO: 通道键名类似 X118_DE_time / X097_DE_time，按文件名里的编号拼，
          找不到就打印所有键名，人工确认。
    """
    from scipy.io import loadmat

    m = loadmat(path)
    keys = [k for k in m.keys() if k.endswith("_DE_time")]
    if not keys:
        raise KeyError("%s 里没有 DE 通道，实际键名：%s" % (path, [k for k in m if not k.startswith("__")]))
    return m[keys[0]].ravel().astype(np.float32)


def windows(x, win=WIN, stride=STRIDE):
    n = (len(x) - win) // stride + 1
    return np.stack([x[i * stride:i * stride + win] for i in range(n)])


def build_dataset(root):
    """按文件名分文件、按文件切窗、按负载划分。TODO: 负载划分先按文件随机分，再改成按 hp 分。"""
    X, y, groups = [], [], []
    for path in glob.glob(os.path.join(root, "**", "*.mat"), recursive=True):
        name = os.path.basename(path)
        label = None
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


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--data", required=True, help="CWRU 原始 .mat 所在目录")
    ap.add_argument("--out", default="model/best.pt")
    ap.add_argument("--epochs", type=int, default=20)
    args = ap.parse_args()

    X, y, groups = build_dataset(args.data)
    print("样本：", X.shape, "类别分布：", np.bincount(y))

    # TODO: 按负载/文件分组划分，别随机切窗，否则会数据泄漏
    idx = np.random.default_rng(0).permutation(len(X))
    cut = int(len(X) * 0.8)
    tr, te = idx[:cut], idx[cut:]

    net = BearingCNN()
    opt = torch.optim.Adam(net.parameters(), lr=1e-3)
    lossf = nn.CrossEntropyLoss()

    for ep in range(args.epochs):
        net.train()
        perm = np.random.default_rng(ep).permutation(len(tr))
        total = 0.0
        for i in range(0, len(perm), 64):
            b = tr[perm[i:i + 64]]
            xb = torch.from_numpy(X[b])
            yb = torch.from_numpy(y[b])
            opt.zero_grad()
            out = net(xb)
            loss = lossf(out, yb)
            loss.backward()
            opt.step()
            total += loss.item() * len(b)
        print("epoch %d loss %.4f" % (ep + 1, total / len(tr)))

    net.eval()
    with torch.no_grad():
        pred = net(torch.from_numpy(X[te])).argmax(1).numpy()
    print(confusion_matrix(y[te], pred))
    print(classification_report(y[te], pred, target_names=LABELS, digits=4))

    os.makedirs(os.path.dirname(args.out), exist_ok=True)
    torch.save(net.state_dict(), args.out)
    print("saved", args.out)


if __name__ == "__main__":
    main()
