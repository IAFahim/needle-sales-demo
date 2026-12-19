// Run with node --test playback.test.mjs. No microphone or models needed.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { runInNewContext } from 'node:vm';

const html = readFileSync(new URL('./index.html', import.meta.url), 'utf8');
const code = html.slice(html.indexOf('let output, streamRate'), html.indexOf('function send(action'));

function playback() {
  const scheduled = [];
  const device = {
    currentTime: 0,
    createBuffer: (_, size, rate) => ({
      duration: size / rate,
      getChannelData: () => new Float32Array(size),
    }),
    createBufferSource: () => ({
      connect() {},
      start(time) { scheduled.push(time); },
      stop() {},
    }),
  };
  const player = runInNewContext(code + `
    output = device;
    streamRate = 24000;
    ({ stream, interrupt, next: () => playAt });
  `, { device, greetingPending: false, audio: { pause() {} } });
  function frame(level) {
    player.stream(new Int16Array(960).fill(level).buffer);
  }
  return { device, frame, scheduled, player };
}

test('a stall can drain during silence without losing short pauses or soft speech', () => {
  const { device, frame, scheduled, player } = playback();
  // A burst of 400 ms of voice followed by a 400 ms pause stays intact.
  for (let i = 0; i < 10; i++) frame(400);
  for (let i = 0; i < 10; i++) frame(1);
  assert.equal(scheduled.length, 20);
  for (let i = 0; i < 40; i++) {
    frame(1);
    device.currentTime += .04;
  }
  assert.ok(player.next() - device.currentTime <= .101);
  const before = scheduled.length;
  for (let i = 0; i < 30; i++) frame(-5);
  assert.equal(scheduled.length, before + 30);
  player.interrupt();
  assert.equal(player.next(), 0);
});

test('in-order audio retains every frame and stays near real time', () => {
  const { device, frame, scheduled } = playback();
  device.currentTime = .2;
  for (let i = 0; i < 1000; i++) {
    frame(i % 50 ? 0 : 3000);
    device.currentTime += .04;
  }
  assert.equal(scheduled.length, 1000);
  assert.ok(Math.abs(scheduled.at(-1) - (.2 + 999 * .04 + .075)) < 1e-6);
});
