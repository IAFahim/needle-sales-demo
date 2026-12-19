#!/usr/bin/env python3
"""Replay local text and WAV fixtures against the Soler HTTP API."""

import argparse
import json
import os
from pathlib import Path
import sys
from urllib.error import HTTPError, URLError
from urllib.parse import urlencode, urlsplit
from urllib.request import HTTPRedirectHandler, Request, build_opener


class ReplayError(Exception):
    pass


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        return None


class Soler:
    def __init__(self, url):
        parts = urlsplit(url)
        local = parts.hostname in {"localhost", "127.0.0.1", "::1"}
        if (not parts.hostname or parts.username is not None or parts.path not in {"", "/"}
                or parts.query or parts.fragment
                or not (parts.scheme == "https" or parts.scheme == "http" and local)):
            raise ReplayError("Use an HTTPS origin or a loopback HTTP origin.")
        self.origin = f"{parts.scheme}://{parts.netloc}"
        self.cookie = None
        self.opener = build_opener(NoRedirect())

    def request(self, method, path, data=None, wav=None):
        headers = {"Origin": self.origin}
        body = None
        if self.cookie:
            headers["Cookie"] = self.cookie
        if wav is not None:
            size = len(wav) if isinstance(wav, bytes) else wav.stat().st_size
            if not 44 <= size <= 16 * 1024 * 1024:
                raise ReplayError("Unsupported WAV size.")
            headers["Content-Type"] = "audio/wav"
            body = wav if isinstance(wav, bytes) else wav.read_bytes()
        elif data is not None:
            headers["Content-Type"] = "application/json"
            body = json.dumps(data).encode()
        req = Request(self.origin + path, method=method, data=body, headers=headers)
        try:
            with self.opener.open(req, timeout=30) as response:
                if path == "/login":
                    cookie = response.headers.get("Set-Cookie")
                    if not cookie or not cookie.startswith("__Host-soler="):
                        raise ReplayError("The server did not issue a Soler session cookie.")
                    self.cookie = cookie.split(";", 1)[0]
                if response.status == 204:
                    return None
                return json.load(response)
        except HTTPError as error:
            raise ReplayError(f"{method} {path}: HTTP {error.code} {error.reason}") from error
        except URLError as error:
            raise ReplayError(f"{method} {path}: {error.reason}") from error


def compare(expect, trace, state):
    actual = {
        "applied": trace["applied"],
        "before": trace["before"],
        "after": trace["after"],
        "fallback": trace["fallback"],
        "label": trace["voice"]["label"],
        "reason": trace["voice"]["reason"],
        "modelPasses": trace["voice"]["modelPasses"],
        "ended": state["ended"],
        "turnCount": len(state["turns"]),
        "corrected": trace["voice"].get("corrected", False),
        "cachedDecision": trace["voice"].get("cachedDecision", False),
        "interpreted": trace["voice"].get("interpreted"),
    }
    failures = []
    for key, wanted in expect.items():
        if key == "replyContains":
            if not isinstance(wanted, str):
                raise ReplayError("replyContains must be a string.")
            if wanted.casefold() not in trace["reply"].casefold():
                failures.append(f"reply does not contain {wanted!r}")
        elif key not in actual:
            raise ReplayError(f"Unknown expected field {key!r}.")
        elif actual[key] != wanted:
            failures.append(f"{key}: expected {wanted!r}, got {actual[key]!r}")
    return failures


def replay(client, case, base):
    name = case["name"]
    state = client.request("POST", "/api/reset")
    if not case["turns"]:
        raise ReplayError(f"{name}: case has no turns.")
    failed = 0
    for number, turn in enumerate(case["turns"], 1):
        try:
            revision = state["revision"]
            if ("text" in turn) == ("wav" in turn):
                raise ReplayError("Each turn needs exactly one text or wav input.")
            if "text" in turn:
                state = client.request("POST", "/api/chat", {"revision": revision, "text": turn["text"],
                                                             "cascade": turn.get("cascade") is True})
            else:
                query = urlencode({"revision": revision})
                state = client.request("POST", f"/api/wav?{query}", wav=base / turn["wav"])
            trace = state["turns"][-1]
            failures = compare(turn.get("expect", {}), trace, state)
            print(json.dumps({"case": name, "step": number, "ended": state["ended"], "trace": trace, "failures": failures}), flush=True)
            failed += len(failures)
        except (ReplayError, OSError, KeyError, TypeError) as error:
            print(json.dumps({"case": name, "step": number, "error": str(error)}), flush=True)
            return failed + 1
    return failed


def main():
    here = Path(__file__).resolve().parent
    state_dir = Path(os.environ.get("XDG_STATE_HOME", Path.home() / ".local" / "state"))
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--url", default="http://localhost:8874", help="Soler origin")
    parser.add_argument("--case", default=str(here / "replay-cases.json"), help="Case JSON file or - for stdin")
    parser.add_argument("--password-file", type=Path, default=Path(os.environ.get(
        "SOLER_PASSWORD_FILE", state_dir / "soler" / "password")))
    args = parser.parse_args()
    try:
        if args.case == "-":
            cases, base = json.load(sys.stdin), Path.cwd()
        else:
            path = Path(args.case)
            cases, base = json.loads(path.read_text(encoding="utf-8")), path.resolve().parent
        if isinstance(cases, dict):
            cases = [cases]
        if not cases or not isinstance(cases, list):
            raise ReplayError("Provide a case object or a nonempty list of cases.")
        client = Soler(args.url)
        client.request("POST", "/login", {"password": args.password_file.read_text(encoding="utf-8").rstrip("\r\n")})
        try:
            failures = sum(replay(client, case, base) for case in cases)
        finally:
            client.request("POST", "/logout")
        print(f"{len(cases)} cases, {failures} failures", file=sys.stderr)
        return int(failures != 0)
    except (OSError, ValueError, ReplayError, KeyError, TypeError) as error:
        print(f"Replay error: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
