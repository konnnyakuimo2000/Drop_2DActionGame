"""Train a small neural network that predicts the player's next action from play logs.

Usage (from the repository root, with the ML venv):
    _ml/venv/Scripts/python.exe Drop2DActionGame/ML/train_player_model.py

Reads  ML/Logs/play_*.csv  (written by Enemy_PlayLogger)
Writes Assets/Scripts/Enemies/Habits/player_model.json  (read by Enemy_PlayerModel / Enemy_Online)

Input  : 20 features (see FEATURES; Enemy_PlayerModel.Features builds the same values in C#)
Output : move class (toward the nearest enemy / away / still), jump start soon, drop-kick start soon
"""
import csv
import glob
import json
import os

import numpy as np
import torch
import torch.nn as nn

HERE = os.path.dirname(os.path.abspath(__file__))
LOGS = os.path.join(HERE, "Logs", "play_*.csv")
OUT = os.path.join(HERE, "..", "Assets", "Scripts", "Enemies", "Habits", "player_model.json")

NEAR = 14.0
JUMP_AHEAD = 7    # rows (0.02 s each): a jump press within 0.14 s counts as "jump soon"
KICK_AHEAD = 15   # a kick start within 0.3 s counts as "kick soon"
GROUND_COLS = ["g-8", "g-6", "g-4", "g-2", "g2", "g4", "g6", "g8"]


def clamp(v, lo, hi):
    return max(lo, min(hi, v))


def features(r):
    """Must match Enemy_PlayerModel.Features in C#."""
    f = [
        clamp(float(r["ex"]) / 10.0, -2, 2),
        clamp(float(r["ey"]) / 5.0, -2, 2),
        clamp(float(r["evx"]) / 10.0, -2, 2),
        clamp(float(r["evy"]) / 15.0, -2, 2),
        clamp(float(r["vx"]) / 10.0, -2, 2),
        clamp(float(r["vy"]) / 15.0, -2, 2),
        float(r["grounded"]),
        float(r["diving"]),
    ]
    for c in GROUND_COLS:
        g = float(r[c])
        f.append(-1.5 if g < -50 else clamp(g / 6.0, -1.5, 1.0))
    f.append(float(r["wallL"]) / 8.0)
    f.append(float(r["wallR"]) / 8.0)
    f.append(float(r["ceil"]) / 12.0)
    f.append(min(float(r["enemiesNear"]), 8.0) / 8.0)
    return f


def load():
    xs, move, jump, kick, split = [], [], [], [], []
    for path in sorted(glob.glob(LOGS)):
        with open(path, newline="", encoding="utf-8") as fh:
            lines = [l for l in fh if not l.startswith("#")]
        rows = list(csv.DictReader(lines))
        if not rows or "ceil" not in rows[0]:
            print("skip (old format):", os.path.basename(path))
            continue
        n = len(rows)
        presses = [int(float(r["jumpPressed"])) for r in rows]
        diving = [int(float(r["diving"])) for r in rows]
        starts = [1 if diving[i] and (i == 0 or not diving[i - 1]) else 0 for i in range(n)]
        for i, r in enumerate(rows):
            if r["enemy"] == "none" or (float(r["px"]) == 0.0 and float(r["py"]) == 0.0):
                continue
            ex = float(r["ex"])
            if abs(ex) > NEAR:
                continue
            m = float(r["move"])
            cls = 2 if abs(m) < 0.1 else (0 if m * ex > 0 else 1)  # 0 toward, 1 away, 2 still
            xs.append(features(r))
            move.append(cls)
            jump.append(1 if any(presses[i:i + JUMP_AHEAD]) else 0)
            kick.append(1 if any(starts[i:i + KICK_AHEAD]) else 0)
            split.append(i >= int(n * 0.8))  # last 20% of each file is validation
    return (np.array(xs, np.float32), np.array(move), np.array(jump, np.float32),
            np.array(kick, np.float32), np.array(split))


def auc(y, p):
    pos, neg = p[y == 1], p[y == 0]
    if len(pos) == 0 or len(neg) == 0:
        return float("nan")
    ranks = np.argsort(np.argsort(np.concatenate([pos, neg]))) + 1
    return (ranks[: len(pos)].sum() - len(pos) * (len(pos) + 1) / 2) / (len(pos) * len(neg))


class Net(nn.Module):
    def __init__(self, n_in):
        super().__init__()
        self.l1 = nn.Linear(n_in, 64)
        self.l2 = nn.Linear(64, 32)
        self.l3 = nn.Linear(32, 5)  # 3 move logits, jump logit, kick logit

    def forward(self, x):
        return self.l3(torch.relu(self.l2(torch.relu(self.l1(x)))))


def main():
    x, move, jump, kick, val = load()
    print("rows:", len(x), " train:", int((~val).sum()), " val:", int(val.sum()))
    print("jump soon: %.1f%%  kick soon: %.1f%%" % (100 * jump.mean(), 100 * kick.mean()))
    dev = "cuda" if torch.cuda.is_available() else "cpu"
    print("device:", dev)
    tr, va = ~val, val
    X = torch.tensor(x, device=dev)
    M = torch.tensor(move, dtype=torch.long, device=dev)
    J = torch.tensor(jump, device=dev)
    K = torch.tensor(kick, device=dev)
    trI = torch.tensor(np.where(tr)[0], device=dev)
    vaI = torch.tensor(np.where(va)[0], device=dev)

    net = Net(x.shape[1]).to(dev)
    opt = torch.optim.Adam(net.parameters(), lr=2e-3, weight_decay=1e-4)
    pw_j = torch.tensor(min(20.0, (1 - jump[tr].mean()) / max(jump[tr].mean(), 1e-3)), device=dev)
    pw_k = torch.tensor(min(20.0, (1 - kick[tr].mean()) / max(kick[tr].mean(), 1e-3)), device=dev)
    ce = nn.CrossEntropyLoss()
    bj = nn.BCEWithLogitsLoss(pos_weight=pw_j)
    bk = nn.BCEWithLogitsLoss(pos_weight=pw_k)

    best, best_state = 1e9, None
    for epoch in range(200):
        net.train()
        perm = trI[torch.randperm(len(trI), device=dev)]
        for i in range(0, len(perm), 512):
            b = perm[i:i + 512]
            out = net(X[b])
            loss = ce(out[:, :3], M[b]) + bj(out[:, 3], J[b]) + bk(out[:, 4], K[b])
            opt.zero_grad()
            loss.backward()
            opt.step()
        net.eval()
        with torch.no_grad():
            o = net(X[vaI])
            vloss = (ce(o[:, :3], M[vaI]) + bj(o[:, 3], J[vaI]) + bk(o[:, 4], K[vaI])).item()
        if vloss < best:
            best = vloss
            best_state = {k: v.clone() for k, v in net.state_dict().items()}
        if epoch % 25 == 0:
            print("epoch %3d  val loss %.4f" % (epoch, vloss))

    net.load_state_dict(best_state)
    net.eval()
    with torch.no_grad():
        o = net(X[vaI]).cpu()
    mp = torch.softmax(o[:, :3], 1).numpy()
    acc = (mp.argmax(1) == move[va]).mean()
    base = max((move[va] == c).mean() for c in range(3))
    print("\nvalidation")
    print("  move accuracy: %.3f   (always-majority baseline: %.3f)" % (acc, base))
    print("  jump AUC: %.3f   kick AUC: %.3f   (0.5 = no better than chance)" % (
        auc(jump[va], torch.sigmoid(o[:, 3]).numpy()), auc(kick[va], torch.sigmoid(o[:, 4]).numpy())))

    sd = {k: v.cpu().numpy() for k, v in net.state_dict().items()}
    data = {
        "inputs": int(x.shape[1]),
        "w1": sd["l1.weight"].flatten().round(5).tolist(), "b1": sd["l1.bias"].round(5).tolist(),
        "w2": sd["l2.weight"].flatten().round(5).tolist(), "b2": sd["l2.bias"].round(5).tolist(),
        "w3": sd["l3.weight"].flatten().round(5).tolist(), "b3": sd["l3.bias"].round(5).tolist(),
        "rows": int(len(x)),
    }
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        json.dump(data, f)
    print("wrote", os.path.relpath(OUT, HERE))


if __name__ == "__main__":
    main()
