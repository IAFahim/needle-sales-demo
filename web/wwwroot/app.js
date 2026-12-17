"use strict";

const get = id => document.getElementById(id);
const transcript = get("transcript");
const trace = get("trace");
const message = get("message");
const audio = get("audio");
const record = get("record");
const discard = get("discard-recording");
const canSpeak = "speechSynthesis" in window && "SpeechSynthesisUtterance" in window;
const canRecord = Boolean(navigator.mediaDevices?.getUserMedia && window.MediaRecorder && window.OfflineAudioContext);
let current;
let selected = -1;
let busy = false;
let openingMicrophone = false;
let recording;

function speak(text) {
  if (!canSpeak || recording || openingMicrophone) return;
  window.speechSynthesis.cancel();
  const utterance = new SpeechSynthesisUtterance(text);
  utterance.lang = "en-US";
  window.speechSynthesis.speak(utterance);
}

function showTurn(index) {
  selected = index;
  trace.replaceChildren();
  const turn = current.turns[index];
  get("empty-trace").hidden = Boolean(turn);
  if (!turn) return;
  const voice = turn.voice;
  const rows = [
    ["Input", voice.input + (voice.language ? " · " + voice.language : "")],
    ["Whistle confidence", voice.asrQuality?.toFixed(2)],
    ["Question slot", turn.slot],
    ["Voice boundary", voice.label + " · " + voice.reason],
    ["Needle model", voice.modelPasses === 0 ? "No model pass" : `${voice.modelPasses} pass${voice.modelPasses === 1 ? "" : "es"}`],
    ["Voice latency", voice.milliseconds + " ms"],
    ["Global pass", voice.globalResult && voice.globalResult + score(voice.globalConfidence)],
    ["Answer / local pass", voice.localResult && voice.localResult + score(voice.localConfidence)],
    ["Parsed number", voice.number ?? null],
    ["MiniCPM fallback", turn.fallback],
    ["Applied", turn.applied],
    ["From", turn.before],
    ["To", turn.after],
    ["Reply", turn.replySource]
  ];
  for (const [label, value] of rows) {
    if (value === null || value === undefined) continue;
    const title = document.createElement("dt");
    title.textContent = label;
    const detail = document.createElement("dd");
    detail.textContent = value;
    trace.append(title, detail);
  }
  for (const button of transcript.querySelectorAll("[data-turn]")) {
    button.setAttribute("aria-pressed", String(Number(button.dataset.turn) === index));
  }
}

function score(value) {
  return typeof value === "number" ? " · " + value.toFixed(2) : "";
}

function addMessage(role, text, index) {
  const row = document.createElement("article");
  row.className = "turn " + (role === "You" ? "caller" : "agent");
  const meta = document.createElement("div");
  meta.className = "turn-meta";
  const label = document.createElement("strong");
  label.textContent = role;
  meta.append(label);
  if (role !== "You" && canSpeak) {
    const play = document.createElement("button");
    play.className = "text-button";
    play.textContent = "Listen";
    play.addEventListener("click", () => speak(text));
    meta.append(play);
  }
  if (index >= 0 && role !== "You") {
    const inspect = document.createElement("button");
    inspect.className = "text-button";
    inspect.dataset.turn = index;
    inspect.textContent = "Trace";
    inspect.addEventListener("click", () => showTurn(index));
    meta.append(inspect);
  }
  const body = document.createElement("p");
  body.textContent = text;
  row.append(meta, body);
  transcript.append(row);
}

function render(data, reset = false) {
  const oldCount = reset ? 0 : current?.turns.length ?? 0;
  current = data;
  if (reset || oldCount === 0 && !transcript.childElementCount) {
    transcript.replaceChildren();
    addMessage("Emma", data.opening, -1);
  }
  for (let i = oldCount; i < data.turns.length; i++) {
    const turn = data.turns[i];
    addMessage("You", turn.caller, i);
    if (turn.reply) addMessage("Emma", turn.reply, i);
  }
  get("state").textContent = data.ended ? "Call complete" : data.state.split(".")[0];
  get("capabilities").textContent = [
    "Needle", "StateSmith", data.audio ? "Whistle" : "Text input", data.llm ? "MiniCPM configured" : "Scripted replies"
  ].join(" · ");
  get("audio-label").hidden = !data.audio;
  showTurn(reset || data.turns.length !== oldCount ? data.turns.length - 1 : selected);
  transcript.scrollTop = transcript.scrollHeight;
  updateControls();
}

function updateControls() {
  const blocked = busy || openingMicrophone || !current || current.ended;
  message.disabled = blocked || Boolean(recording);
  get("send").disabled = message.disabled;
  audio.disabled = message.disabled;
  if (record && discard) {
    record.hidden = !current?.audio || !canRecord;
    record.disabled = blocked || Boolean(recording && recording.recorder.state !== "recording");
    record.textContent = recording ? "Stop & send" : "Record voice";
    discard.hidden = !recording;
  }
  get("reset").disabled = busy || openingMicrophone || Boolean(recording) || !current;
  get("logout").disabled = busy || openingMicrophone || Boolean(recording);
}

async function request(path, options) {
  const response = await fetch(path, options);
  if (response.status === 401) {
    location.reload();
    throw new Error("Session expired.");
  }
  if (response.status === 409) {
    const problem = await response.json();
    const state = await request("/api/session");
    render(state, true);
    throw new Error(problem.error);
  }
  if (!response.ok) {
    const problem = await response.json().catch(() => ({}));
    throw new Error(problem.error || "The simulator could not process that request.");
  }
  return response.status === 204 ? null : response.json();
}

async function run(work, pending) {
  busy = true;
  updateControls();
  get("status").textContent = pending;
  try {
    await work();
    get("status").textContent = current?.ended ? "Start a new call to try another path." : "";
  } catch (error) {
    get("status").textContent = error.message;
  } finally {
    busy = false;
    updateControls();
  }
}

get("composer").addEventListener("submit", async event => {
  event.preventDefault();
  const text = message.value.trim();
  if (!text || message.disabled) return;
  await run(async () => {
    const result = await request("/api/chat", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ revision: current.revision, text })
    });
    message.value = "";
    render(result);
  }, "Reading reply…");
  if (!message.disabled) message.focus();
});

message.addEventListener("keydown", event => {
  if (event.key !== "Enter" || event.shiftKey || event.isComposing || !message.value.trim()) return;
  event.preventDefault();
  get("composer").requestSubmit();
});

audio.addEventListener("change", async () => {
  const file = audio.files[0];
  audio.value = "";
  if (!file || audio.disabled) return;
  await sendAudio(file, current.revision);
});

async function sendAudio(wav, revision) {
  await run(async () => render(await request("/api/wav?revision=" + revision, {
    method: "POST", headers: { "Content-Type": "audio/wav" }, body: wav
  })), "Transcribing voice reply…");
}

function release(capture) {
  clearTimeout(capture.limit);
  if (capture.recorder?.state === "recording") capture.recorder.stop();
  capture.stream?.getTracks().forEach(track => track.stop());
}

function cancelRecording(notice = "") {
  if (!recording) return;
  const capture = recording;
  recording = undefined;
  release(capture);
  get("status").textContent = notice;
  updateControls();
}

function stopRecording(capture) {
  if (capture !== recording || capture.recorder.state !== "recording") return;
  capture.recorder.stop();
  capture.stream.getTracks().forEach(track => track.stop());
  get("status").textContent = "Preparing voice reply…";
  updateControls();
}

async function startRecording() {
  const capture = { revision: current.revision };
  openingMicrophone = true;
  updateControls();
  get("status").textContent = "Waiting for microphone access…";
  if (canSpeak) window.speechSynthesis.cancel();
  try {
    capture.stream = await navigator.mediaDevices.getUserMedia({ audio: { channelCount: 1 } });
    capture.recorder = new MediaRecorder(capture.stream);
    const chunks = [];
    capture.recorder.ondataavailable = ({ data }) => {
      if (capture === recording && data.size) chunks.push(data);
    };
    capture.recorder.onstop = async () => {
      if (capture !== recording) return;
      release(capture);
      updateControls();
      try {
        if (!chunks.length) throw new Error("Empty audio.");
        const encoded = await new Blob(chunks, { type: capture.recorder.mimeType }).arrayBuffer();
        const decoder = new OfflineAudioContext(1, 1, 16000);
        const decoded = await decoder.decodeAudioData(encoded);
        if (capture !== recording) return;
        recording = undefined;
        await sendAudio(toWav(decoded.getChannelData(0).subarray(0, 30 * decoder.sampleRate), decoder.sampleRate), capture.revision);
      } catch {
        if (capture === recording) cancelRecording("The recording could not be read. Try again or upload a WAV.");
      }
    };
    capture.recorder.onerror = () => {
      if (recording === capture) cancelRecording("The microphone recorder stopped. Start a new recording.");
    };
    recording = capture;
    capture.recorder.start();
    capture.limit = setTimeout(() => stopRecording(capture), 30000);
    get("status").textContent = "Recording… Speak now, then select Stop & send.";
  } catch (error) {
    if (recording === capture) recording = undefined;
    release(capture);
    if (error.name === "NotAllowedError") get("status").textContent = "Allow microphone access in your browser to record a reply.";
    else if (error.name === "NotFoundError") get("status").textContent = "Connect a microphone to record a reply.";
    else get("status").textContent = "The microphone could not start. You can upload a WAV or type your reply.";
  } finally {
    openingMicrophone = false;
    updateControls();
  }
}

function toWav(samples, rate) {
  const header = new DataView(new ArrayBuffer(44));
  const bytes = new DataView(new ArrayBuffer(samples.length * 2));
  const tag = (offset, value) => {
    for (let i = 0; i < value.length; i++) header.setUint8(offset + i, value.charCodeAt(i));
  };
  tag(0, "RIFF");
  header.setUint32(4, 36 + bytes.byteLength, true);
  tag(8, "WAVE");
  tag(12, "fmt ");
  header.setUint32(16, 16, true);
  header.setUint16(20, 1, true);
  header.setUint16(22, 1, true);
  header.setUint32(24, rate, true);
  header.setUint32(28, rate * 2, true);
  header.setUint16(32, 2, true);
  header.setUint16(34, 16, true);
  tag(36, "data");
  header.setUint32(40, bytes.byteLength, true);
  for (let i = 0; i < samples.length; i++) {
    const sample = Math.max(-1, Math.min(1, samples[i]));
    bytes.setInt16(i * 2, sample < 0 ? sample * 32768 : sample * 32767, true);
  }
  return new Blob([header.buffer, bytes.buffer], { type: "audio/wav" });
}

record?.addEventListener("click", () => {
  if (record.disabled) return;
  if (recording) stopRecording(recording);
  else startRecording();
});
discard?.addEventListener("click", () => cancelRecording("Recording discarded."));
window.addEventListener("pagehide", () => cancelRecording());

get("reset").addEventListener("click", () => run(async () => {
  if (canSpeak) window.speechSynthesis.cancel();
  render(await request("/api/reset", { method: "POST" }), true);
  message.value = "";
}, "Starting a new call…"));

get("logout").addEventListener("click", () => run(async () => {
  if (canSpeak) window.speechSynthesis.cancel();
  await request("/logout", { method: "POST" });
  location.reload();
}, "Signing out…"));

run(async () => render(await request("/api/session")), "Loading call…");
