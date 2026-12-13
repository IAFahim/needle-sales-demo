import json
import subprocess
import sys
from pathlib import Path


ROOT = Path(__file__).resolve().parent.parent
CLI = ROOT / "voice/bin/Release/net10.0/SalesVoice.dll"


def check_utf8_stdin(needle):
    text = "“Stop calling me”"
    row = dict(id="quoted", turn=0, text=text, final=True, quality=1, q="bill")
    for mode in ("text", "batch", "experiment"):
        cmd = ["dotnet", str(CLI), mode, needle]
        if mode == "experiment":
            cmd.extend(["C1+r", str(ROOT / "voice/Experiment/designs/v10.json")])
        line = text if mode == "text" else json.dumps(row, ensure_ascii=False)
        result = subprocess.run(cmd, input=(line + "\n").encode("utf-8"), stdout=subprocess.PIPE, check=True, timeout=60)
        reply = json.loads(result.stdout)
        if mode == "experiment":
            decision = reply["result"]
            actual = decision["outcome"], decision["reason"], decision["passes"]
            expected = "review", "ambiguous_context", 0
        else:
            actual = reply["event"], reply["reason"], reply["globalCalls"] + reply["localCalls"]
            expected = "Unclear", "ambiguous_context", 0
        if actual != expected:
            raise AssertionError(f"{mode}: expected {expected}, got {actual}")
        print(f"{mode} UTF-8 stdin passed")


if __name__ == "__main__":
    check_utf8_stdin(sys.argv[1])
