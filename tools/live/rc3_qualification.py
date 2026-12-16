"""Read one HF1 or active-action observation session without exposing player data."""
import argparse
import re
from pathlib import Path


def summarize(lines):
    last = {}
    rows = 0
    marker = "[efp-rc3-qualification] cumulative "
    for number, line in enumerate(lines, 1):
        if marker not in line:
            continue
        fields = line.split(marker, 1)[1].split()
        if any(not re.fullmatch(r"[A-Za-z]+=[0-9]+", field) for field in fields):
            raise ValueError(f"Malformed counter at line {number}")
        row = {key: int(value) for key, value in (f.split("=") for f in fields)}
        required = {"HostUpdate", "OwnerOrQueueMiss", "PathMiss", "StepScope",
                    "MatchedLine", "ScheduledLine", "AiConfirmed", "PredictionInstallInvoked"}
        if len(row) != len(fields) or not required <= row.keys():
            raise ValueError(f"Duplicate or missing counter at line {number}")
        if last and (row.keys() != last.keys() or any(row[k] < last[k] for k in last)):
            raise ValueError(f"Mixed schema or session reset at line {number}")
        last = row
        rows += 1
    if not last:
        raise ValueError("No RC3 cumulative summaries")
    return rows, last


def report(rows, counts):
    print(f"Rows {rows}, final cumulative sample")
    for key, value in counts.items():
        if value or key in ("StepScope", "MatchedLine", "ScheduledLine", "ShadowLine",
                            "AiConfirmed", "PredictionInstallInvoked"):
            print(f"{key}={value}")
    if "ShadowLine" not in counts:
        print("Legacy counters cannot distinguish owner failures from queue failures.")
        return
    if any(counts[k] for k in ("ClientVetoReturned", "LiveVetoReturned", "VetoReceipt",
                               "AiConfirmed", "PredictionInstallInvoked", "PredictionInstallReadback")):
        raise ValueError("Unexpected intervention in observation build")
    # Counters are read individually. A concurrent update can skew a snapshot.
    residual = counts["HostUpdate"] - sum(counts[k] for k in (
        "OwnerOrQueueMiss", "PathMiss", "StepScope", "CaptureFault"))
    print(f"Capture balance residual={residual}")
    if "ReviewStarted" in counts:
        outcomes = ("Missing", "Stale", "DifferentFloor", "DifferentRoot", "MultipleLegs",
                    "StationaryPlan", "Refused", "NoTravel", "MovedOnRefusal", "Endpoint",
                    "Partial", "Beyond", "Redirected", "Invalid", "Interrupted")
        total = sum(counts["Review" + name] for name in outcomes)
        print(f"Prediction comparison balance residual={counts['ReviewStarted'] - total}")
        print(f"Different starting roots={counts['ReviewDifferentRoot']}")
        print(f"Stationary native refusals with predicted travel={counts['ReviewRefused']}")
        print("Comparisons describe individual host updates. Command delivery is unverified.")
    if not counts["ScheduledLine"]:
        print("No scheduled native-clear observation. Inspect first rejection counters.")
    else:
        print("Scheduled line reached. Geometry completeness and authority remain unproven.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path)
    args = parser.parse_args()
    try:
        with args.log.open(encoding="utf-8", errors="replace") as stream:
            report(*summarize(stream))
    except (ValueError, OSError, KeyError) as error:
        parser.error(str(error))
