"""Score recorded player actions. Model accuracy is a separate statistic."""
from datetime import datetime


VERSION = "inspection-process-v1"
WEIGHTS = {"visit": 8, "diagnosis": 12, "review": 20, "finding": 24,
           "decision": 20, "order": 12, "time": 4}


def classify(prediction, truth):
    if prediction == truth:
        return "correct"
    if prediction == "unknown":
        return "undecided"
    if prediction == "normal":
        return "missed"
    return "false_alarm" if truth == "normal" else "wrong_part"


def complete_order(order):
    required = ("work_order_id", "position", "ai_result", "operator_finding", "final_decision",
                "fault_part", "action", "deadline", "evidence", "source", "policy_version",
                "created_at", "status", "decision_id", "reason")
    if not order or not all(order.get(key) for key in required):
        return False
    return datetime.fromisoformat(order["deadline"]) > datetime.fromisoformat(order["created_at"])


def score(rows, elapsed):
    points = dict.fromkeys(WEIGHTS, 0)
    evaluated = correct = 0
    for row in rows:
        points["visit"] += 2 * row["visited"]
        points["diagnosis"] += 3 * bool(row["diagnosis"])
        if not row.get("model_error"):
            continue
        evaluated += 1
        correct += row["model_error"] == "correct"
        points["review"] += 5
        points["finding"] += 6 * (row["operator_error"] == "correct")
        if row["decision"]:
            points["decision"] += 2 * (row["final_error"] == "correct") + 3 * row["action_correct"]
        points["order"] += 3 * complete_order(row["work_order"])
    complete = points["order"] == WEIGHTS["order"] and points["visit"] == WEIGHTS["visit"]
    if complete:
        points["time"] = max(0, 4 - (max(0, elapsed - 720) + 179) // 180)
    return {
        "score_version": VERSION, "total": sum(points.values()), "complete": complete,
        "elapsed_seconds": elapsed,
        "breakdown": [{"item": k, "earned": value, "maximum": WEIGHTS[k]} for k, value in points.items()],
    }, {"evaluated": evaluated, "correct": correct}
