import json
import os
import threading
import time
from concurrent.futures import ThreadPoolExecutor, as_completed


def emit(obj):
    print("@@" + json.dumps(obj), flush=True)


def beat(stop):
    while not stop.wait(60):
        emit({"beat": time.strftime("%H:%M:%S")})


def call(ai, secret, job):
    codes = []
    while True:
        began = time.time()
        try:
            text = ai.generate_text(job["prompt"], model_name=job["model"])
            return {"id": job["id"], "ok": True, "text": text, "ms": round((time.time() - began) * 1000), "codes": codes}
        except Exception as e:
            code = getattr(e, "status_code", None)
            codes.append(code)
            if code in (429, 500, 502, 503, 504) and len(codes) < 6:
                time.sleep(min(120, 10 * 2 ** (len(codes) - 1)))
                continue
            return {"id": job["id"], "ok": False, "code": code, "error": str(e).replace(secret, "***")[:300], "codes": codes}


def main():
    if os.path.exists("/content/.mpk"):
        os.environ["MODEL_PROXY_API_KEY"] = open("/content/.mpk").read().strip()
    if not os.environ.get("MODEL_PROXY_API_KEY"):
        emit({"fatal": "no key file /content/.mpk on the runtime"})
        return
    from google.colab import ai
    secret = os.environ["MODEL_PROXY_API_KEY"]
    if MODE == "models":
        try:
            emit({"models": ai.list_models()})
        except Exception as e:
            emit({"fatal": str(e).replace(secret, "***")[:300]})
        return
    stop = threading.Event()
    threading.Thread(target=beat, args=(stop,), daemon=True).start()
    with ThreadPoolExecutor(CONCURRENCY) as pool:
        for done in as_completed([pool.submit(call, ai, secret, job) for job in JOBS]):
            emit(done.result())
    stop.set()


main()
