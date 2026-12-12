import argparse
import asyncio
import base64
import datetime
import io
import json
import os
import pathlib
import subprocess
import sys
import time

import numpy as np
import soundfile as sf
import websockets
from whisper_normalizer.english import EnglishTextNormalizer

LIVE_URL = "wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent"
LIVE_MODEL = "gemini-transcribe-live-1"
BATCH_MODEL = "gemini-transcribe-1"
WHISPER_MODEL = "large-v3-turbo"
CHUNK_SECONDS = 0.1
SETTLE_SECONDS = 1.5
FINAL_TIMEOUT_SECONDS = 15.0
TRAILING_SILENCE_SECONDS = 2.5
HANGOVER_SECONDS = 0.3
SESSION_TRIES = 3
RETRY_WAIT_SECONDS = 20
KEYS_FILE = "~/.config/needle-voice/keys.env"

normalizer = EnglishTextNormalizer()


class Secret:
    def __init__(self, value):
        self.value = value

    def scrub(self, text):
        return str(text).replace(self.value, "<key>") if self.value else str(text)


def load_key():
    value = os.environ.get("GEMINI_API_KEY", "")
    path = pathlib.Path(os.environ.get("NEEDLE_VOICE_KEYS", KEYS_FILE)).expanduser()
    if not value and path.exists():
        for line in path.read_text().splitlines():
            if line.startswith("GEMINI_API_KEY="):
                value = line.split("=", 1)[1].strip()
    if not value:
        sys.exit("GEMINI_API_KEY is not set and the keys file has none")
    return Secret(value)


def read_pcm(path):
    data, rate = sf.read(str(path), dtype="int16")
    if rate != 16000 or data.ndim != 1:
        sys.exit(f"{path.name} is not 16 kHz mono")
    return data.tobytes()


def phone_quality(pcm16k):
    mulaw = subprocess.run(
        ["ffmpeg", "-v", "error", "-f", "s16le", "-ar", "16000", "-ac", "1", "-i", "pipe:0",
         "-af", "highpass=f=300,lowpass=f=3400", "-ar", "8000", "-ac", "1", "-c:a", "pcm_mulaw", "-f", "wav", "pipe:1"],
        input=pcm16k, capture_output=True, check=True,
    ).stdout
    return subprocess.run(
        ["ffmpeg", "-v", "error", "-i", "pipe:0", "-f", "s16le", "-ar", "8000", "-ac", "1", "-c:a", "pcm_s16le", "pipe:1"],
        input=mulaw, capture_output=True, check=True,
    ).stdout


def wav_bytes(pcm, rate):
    buffer = io.BytesIO()
    sf.write(buffer, np.frombuffer(pcm, dtype=np.int16), rate, format="WAV", subtype="PCM_16")
    return buffer.getvalue()


def word_errors(reference, hypothesis):
    ref = normalizer(reference).split()
    hyp = normalizer(hypothesis).split()
    row = list(range(len(hyp) + 1))
    for i, ref_word in enumerate(ref, 1):
        previous, row[0] = row[0], i
        for j, hyp_word in enumerate(hyp, 1):
            current = min(row[j] + 1, row[j - 1] + 1, previous + (ref_word != hyp_word))
            previous, row[j] = row[j], current
    return row[len(hyp)], len(ref)


def text_of(message, field):
    content = message.get("serverContent") or {}
    part = content.get(field) or {}
    return part.get("text")


class LiveSession:
    def __init__(self, socket):
        self.socket = socket
        self.events = []
        self.closed = None

    async def read(self):
        try:
            async for raw in self.socket:
                message = json.loads(raw if isinstance(raw, str) else raw.decode())
                self.events.append((time.monotonic(), message))
        except websockets.ConnectionClosed as error:
            self.closed = f"{error.rcvd.code} {error.rcvd.reason}" if error.rcvd else "closed"

    async def send_audio(self, pcm, rate, started):
        step = int(rate * CHUNK_SECONDS) * 2
        mime = f"audio/pcm;rate={rate}"
        for index, offset in enumerate(range(0, len(pcm), step)):
            chunk = base64.b64encode(pcm[offset:offset + step]).decode()
            await self.socket.send(json.dumps({"realtimeInput": {"audio": {"data": chunk, "mimeType": mime}}}))
            await asyncio.sleep(max(0.0, started + (index + 1) * CHUNK_SECONDS - time.monotonic()))

    async def clip(self, pcm, rate, endpoint):
        first = len(self.events)
        started = time.monotonic()
        await self.send_audio(pcm, rate, started)
        speech_end = time.monotonic()
        if endpoint == "stream-end":
            await self.send_audio(bytes(int(rate * HANGOVER_SECONDS) * 2), rate, time.monotonic())
            await self.socket.send(json.dumps({"realtimeInput": {"audioStreamEnd": True}}))
        else:
            silence = bytes(int(rate * TRAILING_SILENCE_SECONDS) * 2)
            await self.send_audio(silence, rate, time.monotonic())
        while True:
            await asyncio.sleep(0.05)
            now = time.monotonic()
            new = self.events[first:]
            finals = [t for t, m in new if text_of(m, "inputTranscription") is not None]
            last = new[-1][0] if new else speech_end
            if finals and now - last >= SETTLE_SECONDS:
                break
            if now - speech_end >= FINAL_TIMEOUT_SECONDS or self.closed:
                break
        new = self.events[first:]
        interims = [(t, text_of(m, "interimInputTranscription")) for t, m in new if text_of(m, "interimInputTranscription") is not None]
        finals = [(t, text_of(m, "inputTranscription")) for t, m in new if text_of(m, "inputTranscription") is not None]
        other = sorted({key for _, m in new for key in m if key != "serverContent"} |
                       {key for _, m in new for key in (m.get("serverContent") or {})
                        if key not in ("inputTranscription", "interimInputTranscription")})
        return {
            "text": " ".join(text.strip() for _, text in finals if text.strip()),
            "finals": len(finals),
            "interims": len(interims),
            "first_interim_ms": round((interims[0][0] - started) * 1000) if interims else None,
            "final_after_speech_ms": round((finals[-1][0] - speech_end) * 1000) if finals else None,
            "other_messages": other,
            "closed": self.closed,
        }


async def live_run(secret, clips, rate, endpoint, language, notes):
    for attempt in range(1, SESSION_TRIES + 1):
        try:
            results = await live_session(secret, clips, rate, endpoint, language)
        except (websockets.ConnectionClosed, OSError, RuntimeError, asyncio.TimeoutError) as error:
            notes.append(f"live {rate // 1000} kHz {endpoint} try {attempt}: {secret.scrub(error)[:200]}")
            await asyncio.sleep(RETRY_WAIT_SECONDS)
            continue
        closed = next((r["closed"] for r in results.values() if r["closed"]), None)
        if closed and len(results) < len(clips):
            notes.append(f"live {rate // 1000} kHz {endpoint} try {attempt}: closed after {len(results)} clips: {closed[:200]}")
            await asyncio.sleep(RETRY_WAIT_SECONDS)
            continue
        return results
    raise RuntimeError(f"no complete live session in {SESSION_TRIES} tries")


async def live_session(secret, clips, rate, endpoint, language):
    headers = {"x-goog-api-key": secret.value}
    setup = {
        "setup": {
            "model": f"models/{LIVE_MODEL}",
            "generationConfig": {"responseModalities": ["TEXT"]},
            "inputAudioTranscription": {"languageCodes": [language]},
        }
    }
    results = {}
    async with websockets.connect(LIVE_URL, additional_headers=headers, max_size=None, open_timeout=20) as socket:
        await socket.send(json.dumps(setup))
        reply = json.loads(await asyncio.wait_for(socket.recv(), 20))
        if "setupComplete" not in reply:
            raise RuntimeError(f"no setupComplete: {list(reply)}")
        session = LiveSession(socket)
        reader = asyncio.create_task(session.read())
        for clip in clips:
            pcm = clip["pcm"][rate]
            results[clip["id"]] = await session.clip(pcm, rate, endpoint)
            if session.closed:
                break
        reader.cancel()
    return results


def batch_run(secret, clips, rate, language):
    from google import genai
    from google.genai import types

    client = genai.Client(api_key=secret.value, http_options={"api_version": "v1beta"})
    config = types.GenerateContentConfig(
        audio_transcription_config=types.AudioTranscriptionConfig(language_codes=[language])
    )
    results = {}
    for clip in clips:
        audio = types.Part.from_bytes(data=wav_bytes(clip["pcm"][rate], rate), mime_type="audio/wav")
        for attempt in range(5):
            started = time.monotonic()
            try:
                response = client.models.generate_content(model=BATCH_MODEL, contents=[audio], config=config)
                results[clip["id"]] = {"text": (response.text or "").strip(), "ms": round((time.monotonic() - started) * 1000)}
                break
            except Exception as error:
                message = secret.scrub(error)
                if attempt < 4 and ("429" in message or "503" in message or "500" in message):
                    time.sleep(10 * 2 ** attempt)
                    continue
                results[clip["id"]] = {"text": "", "ms": None, "error": message[:300]}
                break
    return results


def whisper_run(clips, rate, threads):
    from faster_whisper import WhisperModel

    model = WhisperModel(WHISPER_MODEL, device="cpu", compute_type="int8", cpu_threads=threads)
    results = {}
    for clip in clips:
        audio = np.frombuffer(clip["pcm"][rate], dtype=np.int16).astype(np.float32) / 32768.0
        if rate != 16000:
            audio = np.interp(np.arange(0, len(audio), rate / 16000), np.arange(len(audio)), audio).astype(np.float32)
        started = time.monotonic()
        segments, _ = model.transcribe(audio, language="en", beam_size=5, vad_filter=False)
        text = " ".join(segment.text.strip() for segment in segments)
        results[clip["id"]] = {"text": text, "ms": round((time.monotonic() - started) * 1000)}
    return results


def boundary_failures(clips, results):
    failed = set()
    for index, clip in enumerate(clips):
        if results.get(clip["id"], {}).get("finals") == 0:
            failed.add(clip["id"])
            if index + 1 < len(clips):
                failed.add(clips[index + 1]["id"])
    return failed


def summary_rows(clips, runs):
    rows = []
    for name, rate, results in runs:
        failed = boundary_failures(clips, results)
        errors = words = clean_errors = clean_words = empty = 0
        for clip in clips:
            result = results.get(clip["id"], {"text": ""})
            if not result.get("text"):
                empty += 1
            e, w = word_errors(clip["text"], result.get("text", ""))
            errors, words = errors + e, words + w
            if clip["id"] not in failed:
                clean_errors, clean_words = clean_errors + e, clean_words + w
        rows.append((name, rate, errors, words, empty, clean_errors, clean_words, len(failed)))
    return rows


def median(values):
    values = sorted(v for v in values if v is not None)
    if not values:
        return None
    middle = len(values) // 2
    return values[middle] if len(values) % 2 else (values[middle - 1] + values[middle]) // 2


def write_report(path, clips, runs, notes):
    lines = [
        f"# ASR check, {datetime.date.today().isoformat()}",
        "",
        "Public clips only (LibriSpeech CC BY 4.0, Earnings-22 CC BY-SA 4.0). 8 kHz is the 16 kHz clip band-passed to 300-3400 Hz and sent through G.711 mu-law, like a phone line.",
        "",
        f"Live runs stream every clip in one session at real-time pace, in 100 ms chunks. With audioStreamEnd, {int(HANGOVER_SECONDS * 1000)} ms of silence follows the speech before audioStreamEnd, as a local VAD would wait. With server VAD, {TRAILING_SILENCE_SECONDS} s of silence follows and no audioStreamEnd is sent. Timings are measured from the end of the speech.",
        "",
        "Turn-boundary failures: a clip whose final never arrived, plus the clip after it, whose final then carried both clips' words. The second WER column leaves those clips out, so it shows recognition alone.",
        "",
        "| System | Rate | WER, all clips | WER without boundary failures | Clips in boundary failures | Empty transcripts | Words |",
        "|---|---|---|---|---|---|---|",
    ]
    for name, rate, errors, words, empty, clean_errors, clean_words, failed in summary_rows(clips, runs):
        lines.append(f"| {name} | {rate // 1000} kHz | {100 * errors / max(words, 1):.1f}% | {100 * clean_errors / max(clean_words, 1):.1f}% | {failed} | {empty} | {words} |")
    lines += ["", "| Live run | Rate | Median final after speech end | Range | Median after audioStreamEnd |", "|---|---|---|---|---|"]
    for name, rate, results in runs:
        if not name.startswith("Gemini Transcribe Live"):
            continue
        finals = [r["final_after_speech_ms"] for r in results.values() if r.get("final_after_speech_ms") is not None]
        if not finals:
            continue
        stream_end = "server VAD" not in name
        after_end = f"{median(finals) - int(HANGOVER_SECONDS * 1000)} ms" if stream_end else "not sent"
        lines.append(f"| {name} | {rate // 1000} kHz | {median(finals)} ms | {min(finals)} to {max(finals)} ms | {after_end} |")
    lines += ["", "## Live timing", "", "| Clip | Rate | Endpoint | First interim | Final after speech end | Finals | Other messages |", "|---|---|---|---|---|---|---|"]
    for name, rate, results in runs:
        if not name.startswith("Gemini Transcribe Live"):
            continue
        endpoint = "server VAD" if "server VAD" in name else "audioStreamEnd"
        for clip in clips:
            r = results.get(clip["id"])
            if r:
                lines.append(f"| {clip['id']} | {rate // 1000} kHz | {endpoint} | {r['first_interim_ms']} ms | {r['final_after_speech_ms']} ms | {r['finals']} | {', '.join(r['other_messages']) or '-'} |")
    lines += ["", "## Per clip", ""]
    for clip in clips:
        lines += [f"### {clip['id']} ({clip['seconds']} s, {clip['kind']})", "", f"- reference: {clip['text']}"]
        for name, rate, results in runs:
            r = results.get(clip["id"], {})
            e, w = word_errors(clip["text"], r.get("text", ""))
            extra = f" (error: {r['error'][:120]})" if r.get("error") else ""
            lines.append(f"- {name}, {rate // 1000} kHz, {e}/{w} errors: {r.get('text', '')}{extra}")
        lines.append("")
    lines += ["## Notes", ""] + [f"- {note}" for note in notes]
    path.write_text("\n".join(lines) + "\n")


def merge_reports(paths, out):
    clips = None
    runs = {}
    notes = []
    for path in paths:
        raw = json.loads(pathlib.Path(path).read_text())
        clips = clips or raw["clips"]
        for run in raw["runs"]:
            runs[(run["system"], run["rate"])] = (run["system"], run["rate"], run["results"])
        notes += [f"{pathlib.Path(path).name}: {note}" for note in raw["notes"]]
    notes.append("Merged from " + ", ".join(pathlib.Path(p).name for p in paths) + "; for each system and rate the last file that has it wins.")
    write_report(pathlib.Path(out), clips, list(runs.values()), notes)
    print("report:", out)


def main():
    if len(sys.argv) > 1 and sys.argv[1] == "merge":
        merge = argparse.ArgumentParser(description="Write one report from several raw JSON results.")
        merge.add_argument("merge")
        merge.add_argument("--out", required=True)
        merge.add_argument("raw", nargs="+")
        args = merge.parse_args()
        merge_reports(args.raw, args.out)
        return
    parser = argparse.ArgumentParser(description="Send public speech clips to Gemini Transcribe Live 1, Gemini Transcribe 1 and Whisper.")
    parser.add_argument("--clips", required=True, help="folder with manifest.json from fetch_clips.py")
    parser.add_argument("--out", required=True, help="folder for the report and raw JSON")
    parser.add_argument("--systems", default="live,live-vad,batch,whisper")
    parser.add_argument("--language", default="en-US")
    parser.add_argument("--whisper-threads", type=int, default=4)
    args = parser.parse_args()
    secret = load_key()
    folder = pathlib.Path(args.clips).expanduser()
    manifest = json.loads((folder / "manifest.json").read_text())
    clips = []
    for clip in manifest["clips"]:
        pcm = read_pcm(folder / clip["file"])
        clips.append({**clip, "pcm": {16000: pcm, 8000: phone_quality(pcm)}})
    systems = set(args.systems.split(","))
    runs = []
    notes = []
    failed = False
    for rate in (16000, 8000):
        if "live" in systems:
            try:
                runs.append(("Gemini Transcribe Live 1", rate, asyncio.run(live_run(secret, clips, rate, "stream-end", args.language, notes))))
            except Exception as error:
                notes.append(f"live {rate}: {secret.scrub(error)[:300]}")
                failed = True
        if "live-vad" in systems and rate == 16000:
            try:
                runs.append(("Gemini Transcribe Live 1, server VAD", rate, asyncio.run(live_run(secret, clips, rate, "server-vad", args.language, notes))))
            except Exception as error:
                notes.append(f"live server VAD {rate}: {secret.scrub(error)[:300]}")
                failed = True
        if "batch" in systems:
            runs.append(("Gemini Transcribe 1", rate, batch_run(secret, clips, rate, args.language)))
        if "whisper" in systems:
            runs.append((f"Whisper {WHISPER_MODEL} (CPU int8)", rate, whisper_run(clips, rate, args.whisper_threads)))
    for name, rate, results in runs:
        if name.startswith("Gemini") and any(not results.get(c["id"], {}).get("text") for c in clips):
            failed = True
            notes.append(f"{name} at {rate // 1000} kHz returned an empty transcript for at least one clip")
    out = pathlib.Path(args.out).expanduser()
    out.mkdir(parents=True, exist_ok=True)
    stamp = datetime.datetime.now().strftime("%Y%m%d-%H%M")
    raw = {"clips": [{k: v for k, v in c.items() if k != "pcm"} for c in clips],
           "runs": [{"system": n, "rate": r, "results": res} for n, r, res in runs], "notes": notes}
    (out / f"asr-check-{stamp}.json").write_text(json.dumps(raw, indent=2) + "\n")
    write_report(out / f"asr-check-{stamp}.md", clips, runs, notes)
    for name, rate, errors, words, empty, clean_errors, clean_words, failed in summary_rows(clips, runs):
        print(f"{name:45} {rate // 1000:2} kHz  WER {100 * errors / max(words, 1):5.1f}%  without boundary failures {100 * clean_errors / max(clean_words, 1):5.1f}%  empty {empty}")
    for note in notes:
        print("note:", note)
    print("report:", out / f"asr-check-{stamp}.md")
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
