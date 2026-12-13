import argparse
import hashlib
import os
import shutil
import subprocess
import sys
from pathlib import Path


TRANSPORT = """
import os
import shutil
import subprocess
import sys
from pathlib import Path

work = Path(os.environ["NEEDLE_LAUNCHER_FIXTURE"])
remote = work / "remote"
scenario = work.name
trace = work / "trace.log"
args = sys.argv[1:]

def event(name):
    with trace.open("a") as stream:
        stream.write(name + "\\n")

tool = Path(sys.argv[0]).name
if tool == "sleep":
    sys.exit(0)
if tool == "colab":
    command = args[0]
    event(command)
    if command == "restart-kernel" and scenario == "reconnect":
        shutil.copytree(work / "step48", remote, dirs_exist_ok=True)
    sys.exit(0)
if "-M" in args:
    event("ssh-connect")
    sys.exit(0)
if "-O" in args:
    event("ssh-disconnect")
    sys.exit(0)
command = args[-1]
if "find fit" in command:
    initial = work / "mirrored/fixture-48/ckpt/step-000024.npz.sha256"
    drop = work / "dropped"
    if initial.exists() and (scenario == "abort" or (scenario == "reconnect" and not drop.exists())):
        drop.touch()
        event("ssh-sync-failed")
        sys.exit(255)
sys.exit(subprocess.run(["bash", "-c", command.replace("/content/run", str(remote))]).returncode)
"""


def place(folder, rel, real_fixture):
    path = folder / "fit" / rel
    path.parent.mkdir(parents=True, exist_ok=True)
    if real_fixture is None:
        path.write_text(f"48-step test artifact {rel}\n")
    else:
        shutil.copyfile(real_fixture / rel, path)
    digest = hashlib.sha256(path.read_bytes()).hexdigest()
    path.with_name(path.name + ".sha256").write_text(f"{digest}  {path.name}\n")


def check_receipts(path, expected):
    found = {str(p.relative_to(path)).removesuffix(".sha256") for p in path.rglob("*.sha256")}
    if found != set(expected):
        raise RuntimeError(f"mirrored receipts differed: {found}")
    for name in found:
        target = path / name
        receipt = target.with_name(target.name + ".sha256")
        digest = hashlib.sha256(target.read_bytes()).hexdigest()
        if receipt.read_text().split()[0] != digest:
            raise RuntimeError(f"bad mirrored digest: {name}")


def exercise(launcher, root, scenario, real_fixture):
    work = root / scenario
    remote, step48, tools = (work / name for name in ("remote", "step48", "bin"))
    for path in (remote, step48, tools):
        path.mkdir(parents=True)
    first = ("adapters/adapter-step-000024.safetensors", "ckpt/step-000024.npz")
    final = ("ckpt/step-000048.npz", "final-lora.safetensors")
    for name in first:
        place(remote, name, real_fixture)
    for name in final:
        place(step48, name, real_fixture)
    log = "fixture-48-train.log"
    (remote / log).write_text("step 24/48\n")
    (step48 / log).write_text("step 48/48\n")
    (step48 / "chain.log").write_text("fixture-48 end rc=0\n")
    if scenario == "fetch":
        shutil.copytree(step48, remote, dirs_exist_ok=True)
    for name in ("ssh", "colab", "sleep"):
        stub = tools / name
        stub.write_text(f"#!{sys.executable}\n" + TRANSPORT)
        stub.chmod(0o700)
    env = dict(
        os.environ, PATH=f"{tools}:{os.environ['PATH']}", COLAB_CLI=str(tools / "colab"),
        CKPT_ROOT=str(work / "mirrored"), NEEDLE_LAUNCHER_FIXTURE=str(work),
    )
    flag = "--fetch-only" if scenario == "fetch" else "--watch-and-release"
    run = subprocess.run(
        ["bash", str(launcher), flag, "fixture-48"], env=env,
        text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=45,
    )
    events = (work / "trace.log").read_text().splitlines()
    (work / "launcher.log").write_text(run.stdout)
    if scenario == "abort":
        if run.returncode == 0 or events.count("ssh-sync-failed") != 5 or events.count("restart-kernel") != 4:
            raise RuntimeError(f"failure limit differed: {run.returncode}, {events}")
        check_receipts(work / "mirrored/fixture-48", first)
    else:
        if run.returncode != 0:
            raise RuntimeError(run.stdout)
        check_receipts(work / "mirrored/fixture-48", first + final)
    if events.count("stop") != int(scenario != "fetch") or "new" in events:
        raise RuntimeError(f"unexpected session lifecycle: {events}")
    if scenario == "reconnect" and events.count("restart-kernel") != 1:
        raise RuntimeError(f"restart was not exercised: {events}")
    if scenario == "fetch" and "restart-kernel" in events:
        raise RuntimeError(f"fetch-only restarted its runtime: {events}")
    print(f"{scenario}: verified 48-step artifact replay and expected runtime lifecycle")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--fixture", type=Path)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=False)
    launcher = Path(__file__).with_name("train_h100_arm.sh")
    for scenario in ("reconnect", "abort", "fetch"):
        exercise(launcher, args.out.resolve(), scenario, args.fixture)


if __name__ == "__main__":
    main()
