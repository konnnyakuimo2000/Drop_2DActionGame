"""Build the player-habit prior for Enemy_Online from play logs.

Usage (from the repository root, with the ML venv):
    _ml/venv/Scripts/python.exe Drop2DActionGame/ML/make_habits.py

Reads  ML/Logs/play_*.csv  (written by Enemy_PlayLogger)
Writes Assets/Scripts/Enemies/Habits/player_habits.json  (read by Enemy_Online as a starting prior)

State = distance bucket to the nearest enemy (5) x player airborne (2), same as Enemy_Online.StateOf.
move[s] = counts of [toward enemy, away from enemy, stand still]; jump[s] = counts of [no jump start, jump start].
"""
import csv
import glob
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
LOGS = os.path.join(HERE, "Logs", "play_*.csv")
OUT = os.path.join(HERE, "..", "Assets", "Scripts", "Enemies", "Habits", "player_habits.json")

DIST_EDGES = [1.5, 3.0, 5.0, 8.0]
STATES = 5 * 2
STRIDE = 3          # log is 50 Hz; Enemy_Online samples every 0.05 s
MAX_PER_STATE = 40  # cap so that live learning can overwrite the prior quickly
NEAR = 14.0         # only rows where an enemy is close enough to matter


def state_of(dist, vy):
    d = sum(1 for e in DIST_EDGES if dist > e)
    return d * 2 + (1 if abs(vy) > 1.0 else 0)


def main():
    move = [[0.0] * 3 for _ in range(STATES)]
    jump = [[0.0] * 2 for _ in range(STATES)]
    rows = 0
    for path in sorted(glob.glob(LOGS)):
        with open(path, newline="", encoding="utf-8") as f:
            lines = [l for l in f if not l.startswith("#")]
        reader = csv.DictReader(lines)
        prev_rising = False
        prev_state = None
        for i, r in enumerate(reader):
            if i % STRIDE:
                continue
            if r["enemy"] == "none" or float(r["px"]) == 0.0 and float(r["py"]) == 0.0:
                prev_state = None
                continue
            ex, vx, vy = float(r["ex"]), float(r["vx"]), float(r["vy"])
            if abs(ex) > NEAR:
                prev_state = None
                continue
            rising = vy > 3.0
            if prev_state is not None:
                # player - enemy = -ex. toward the enemy means vx has the sign of ex
                m = 2 if abs(vx) < 1.0 else (0 if vx * ex > 0 else 1)
                move[prev_state][m] += 1
                jump[prev_state][1 if rising and not prev_rising else 0] += 1
                rows += 1
            prev_rising = rising
            prev_state = state_of(abs(ex), vy)

    # scale each state to at most MAX_PER_STATE samples
    for table in (move, jump):
        for row in table:
            total = sum(row)
            if total > MAX_PER_STATE:
                k = MAX_PER_STATE / total
                for j in range(len(row)):
                    row[j] = round(row[j] * k, 2)

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    flat = {"move": [v for row in move for v in row], "jump": [v for row in jump for v in row], "samples": rows}
    with open(OUT, "w", encoding="utf-8") as f:
        json.dump(flat, f)
    print("samples:", rows)
    for s in range(STATES):
        print(s, "move", move[s], "jump", jump[s])


if __name__ == "__main__":
    main()
