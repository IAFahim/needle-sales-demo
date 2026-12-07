import argparse
import json
import subprocess
from pathlib import Path


def event(kind, **fields):
    return dict(type=kind, **fields)


def main():
    args = argparse.ArgumentParser()
    args.add_argument("cli", type=Path)
    args.add_argument("--needle", type=Path, required=True)
    args.add_argument("--dotnet", default="dotnet")
    conf = args.parse_args()
    catalog = Path(__file__).absolute().parent / "plan-scenarios" / "friday-r1.json"
    begin = [event("plan", path=str(catalog)), event("question", id="battery-1", purpose="battery_inspection")]

    def play(steps, show=False):
        cmd = [conf.dotnet, str(conf.cli), "run", "--case", "-", "--needle", str(conf.needle)]
        if show:
            cmd.append("--show-input")
        r = subprocess.run(cmd, input=json.dumps(dict(start="Decision", context={"callerDate":"2026-12-07"}, steps=steps)),
                           text=True, capture_output=True, check=True, timeout=30)
        report = json.loads(r.stdout)
        assert report["mode"] == "offline" and report["effects"] == []
        assert not report.get("plan", {}).get("authorized", False)
        return report

    out = {}
    inner = play(begin + [event("text", text="I want that Friday. I have two EVs and five rooms. I have a second garage.")])
    step = inner["trace"][-1]
    assert step["plan"]["offered"] and all(s["purpose"] == "BatteryInspection" for s in step["plan"]["offered"])
    expected = {"ElectricVehicles": 2, "Rooms": 5, "SecondGarage": None}
    assert {f["topic"]: f.get("count") for f in step["inquiry"]["facts"]} == expected
    assert "input" not in step and all("evidence" not in f for f in step["inquiry"]["facts"])
    out["composite"] = step

    inner = play(begin + [event("text", text="Will my house burn down?")])
    step = inner["trace"][-1]
    assert not step["inquiry"]["urgent"] and any(f["topic"] == "FireSafety" for f in step["inquiry"]["facts"])
    out["hypothetical"] = step

    inner = play(begin + [event("text", text="My battery is on fire.")])
    step = inner["trace"][-1]
    assert step["route"] == "urgent_inquiry" and step["inquiry"]["urgent"]
    assert step["plan"]["stage"] == "ReviewHold" and not step["after"]["callBack"]
    out["active_hazard"] = step

    inner = play(begin + [event("text", text="Friday"),
                 event("text", text="I have five, I have two EVs and five rooms. I have a second garage.")], show=True)
    step = inner["trace"][-1]
    assert {f["topic"]: f.get("count") for f in step["inquiry"]["facts"]} == expected
    assert all("evidence" in f for f in step["inquiry"]["facts"])
    assert inner["outcome"]["path"] == "Decision"
    out["counts"] = step
    print(json.dumps(out, indent=2))


if __name__ == "__main__":
    main()
