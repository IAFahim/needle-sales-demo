import os
import time

name = os.environ["KEEP_NAME"]
run = "/content/run"
log = f"{run}/{name}-train.log"
chain = f"{run}/chain.log"
fetched = f"{run}/{name}.fetched"
began = time.time()
ended_at = None
while True:
    lines = open(chain).read().splitlines() if os.path.exists(chain) else []
    ended = [l for l in lines if l.startswith(f"{name} end")]
    if ended and ended_at is None:
        ended_at = time.time()
        print(time.strftime("%H:%M:%S"), ended[-1], flush=True)
    if ended_at is not None:
        if os.path.exists(fetched) or time.time() - ended_at > 4 * 3600:
            print(time.strftime("%H:%M:%S"), "keeper stops", flush=True)
            break
        print(time.strftime("%H:%M:%S"), "waiting for fetch", flush=True)
    else:
        seen = os.path.getmtime(log) if os.path.exists(log) else began
        if time.time() - seen > 1800:
            print(time.strftime("%H:%M:%S"), "no progress for 30 minutes, keeper stops", flush=True)
            break
        tail = open(log).read().strip().splitlines() if os.path.exists(log) else []
        print(time.strftime("%H:%M:%S"), tail[-1].strip() if tail else "waiting for the run", flush=True)
    time.sleep(30)
