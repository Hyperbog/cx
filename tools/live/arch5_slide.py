"""Read a single ARCH5 session and show consecutive held-input transitions."""
import argparse
from collections import Counter
from pathlib import Path
import re


def observations(lines):
    last = None
    groups = {}
    for line in lines:
        marker = "[arch5-slide] "
        if marker not in line:
            continue
        fields = dict(re.findall(r"(\w+)=(<[^>]*>|\S+)", line.split(marker, 1)[1]))
        serial, tick = int(fields["input"]), int(fields["tick"])
        event = fields["event"]
        if event == "decision":
            if last is not None and serial <= last:
                raise ValueError("Input restart or duplicate decision, supply one session")
            last = serial
            groups[serial] = (tick, fields, [], [], [])
        elif serial in groups:
            slot = {"attempt": 2, "return": 3, "host": 4}[event]
            groups[serial][slot].append(fields)
    return groups


def report(groups):
    if not groups:
        raise ValueError("No ARCH5 slide decisions captured")
    changes = Counter()
    previous = None
    print("input tick wish chosen kind wire(sequence/heading/flags) send-change animation correction prediction host(result/outcome)")
    for serial, (tick, row, attempts, returns, hosts) in groups.items():
        if previous is not None:
            prior, when, old = previous
            if serial == prior + 1 and 0 <= tick - when <= 150 and row["wish"] == old["wish"]:
                if row["chosen"] != old["chosen"]:
                    changes[old["kind"], row["kind"]] += 1
        previous = serial, tick, row
        wire = ",".join(f"{a['sequence']}/{a['heading']}/{a['flags']}" for a in attempts)
        host = ",".join(f"{h['result']}/{h['comparison']}" for h in hosts)
        ret = returns[-1] if returns else {}
        print(serial, tick, row["wish"], row["chosen"], row["kind"], wire or "-",
              ret.get("sent_stamp_changed", "-"), row["anim"], row["correction"],
              ret.get("prediction", "-"), host or "-")
    print("Consecutive axis changes with unchanged keys", sum(changes.values()))
    for (before, after), count in sorted(changes.items()):
        print(before, "->", after, count)
    print("A missing event is unknown. Input association does not establish delivery or causality.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path)
    args = parser.parse_args()
    try:
        with args.log.open(encoding="utf-8", errors="replace") as stream:
            report(observations(stream))
    except (KeyError, ValueError, OSError) as error:
        parser.error(str(error))
