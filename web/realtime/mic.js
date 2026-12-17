class Microphone extends AudioWorkletProcessor {
  constructor() {
    super();
    this.buffer = new Float32Array(1280);
    this.offset = 0;
    this.port.onmessage = () => {
      const tail = this.buffer.slice(0, this.offset);
      this.port.postMessage(tail.buffer, [tail.buffer]);
      this.port.postMessage('flushed');
      this.offset = 0;
    };
  }

  process(inputs) {
    for (const sample of inputs[0][0] ?? []) {
      this.buffer[this.offset++] = Math.max(-1, Math.min(1, sample));
      if (this.offset === this.buffer.length) {
        this.port.postMessage(this.buffer.buffer, [this.buffer.buffer]);
        this.buffer = new Float32Array(1280);
        this.offset = 0;
      }
    }
    return true;
  }
}

registerProcessor('microphone', Microphone);
