"""Сводка прогонов Verify из каталогов ИГРОКИ-СЕКУНДЫ-МЕТКА."""
import csv
import json
import math
from pathlib import Path
import re
import sys


def measure(directory):
    players, seconds, _ = directory.name.split("-", 2)
    report = json.loads((directory / "report.json").read_text())
    row = {"Run": directory.name, **report}
    log = (directory / "server.log").read_text()
    for kind in ("snapshot", "journal"):
        times = sorted(int(us) / 1000 for us in re.findall(rf"storage {kind} (\d+)", log))
        if not times:
            raise ValueError(f"{directory}: нет замеров {kind}")
        row[kind + "Count"] = len(times)
        for percentile in (50, 95, 99, 100):
            row[kind + str(percentile)] = times[math.ceil(percentile * len(times) / 100) - 1]
    coverage = 100 * row["Accepted"] / row["Slots"]
    row["AcceptedPct"] = round(coverage, 2)
    row["Pass"] = (
        int(players) == row["Clients"] == row["Controlled"] == row["Finished"] == row["ResultsRechecked"]
        and coverage >= 95 and row["ActP95Ms"] <= 200 and row["MatchSeconds"] <= 1.05 * int(seconds)
    )
    return row


if __name__ == "__main__":
    runs = [measure(Path(arg)) for arg in sys.argv[1:]]
    if not runs:
        sys.exit("measure.py ИГРОКИ-СЕКУНДЫ-МЕТКА [...]")
    writer = csv.DictWriter(sys.stdout, fieldnames=runs[0], lineterminator="\n")
    writer.writeheader()
    writer.writerows(runs)
