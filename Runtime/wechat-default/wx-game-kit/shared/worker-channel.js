// @ts-nocheck
/* eslint-disable */
const HEADER_SIZE = 12;
const DEFAULT_BUFFER_SIZE = 256 * 1024;

function utf8Encode(str) {
  const len = str.length;
  const bytes = new Uint8Array(len * 4);
  let pos = 0;
  for (let i = 0; i < len; i++) {
    let cp = str.charCodeAt(i);
    if (cp >= 0xD800 && cp <= 0xDBFF && i + 1 < len) {
      const lo = str.charCodeAt(i + 1);
      if (lo >= 0xDC00 && lo <= 0xDFFF) {
        cp = 0x10000 + ((cp - 0xD800) << 10) + (lo - 0xDC00);
        i++;
      }
    }
    if (cp < 0x80) {
      bytes[pos++] = cp;
    } else if (cp < 0x800) {
      bytes[pos++] = 0xC0 | (cp >> 6);
      bytes[pos++] = 0x80 | (cp & 0x3F);
    } else if (cp < 0x10000) {
      bytes[pos++] = 0xE0 | (cp >> 12);
      bytes[pos++] = 0x80 | ((cp >> 6) & 0x3F);
      bytes[pos++] = 0x80 | (cp & 0x3F);
    } else {
      bytes[pos++] = 0xF0 | (cp >> 18);
      bytes[pos++] = 0x80 | ((cp >> 12) & 0x3F);
      bytes[pos++] = 0x80 | ((cp >> 6) & 0x3F);
      bytes[pos++] = 0x80 | (cp & 0x3F);
    }
  }
  return bytes.subarray(0, pos);
}

let rafHookInstalled = false;
const flushCallbacks = [];
function installRafHook() {
  if (rafHookInstalled) return;
  rafHookInstalled = true;
  const raf = (typeof window !== 'undefined' && window.requestAnimationFrame)
    || (typeof requestAnimationFrame !== 'undefined' ? requestAnimationFrame : null);
  const schedule = raf
    ? (cb) => raf(cb)
    : (cb) => setTimeout(cb, 16);
  function tick() {
    const list = flushCallbacks.slice();
    for (let i = 0; i < list.length; i++) {
      try { list[i](); } catch (e) {
        console.error('[worker-channel] frame flush callback error:', e && e.message);
      }
    }
    schedule(tick);
  }
  schedule(tick);
}
function registerFrameFlush(cb) {
  flushCallbacks.push(cb);
  installRafHook();
  return function unregister() {
    const idx = flushCallbacks.indexOf(cb);
    if (idx !== -1) flushCallbacks.splice(idx, 1);
  };
}

export class WorkerChannel {
  constructor(worker, options) {
    const opts = options || {};
    this.worker = worker;
    this.bufferSize = opts.bufferSize || DEFAULT_BUFFER_SIZE;
    this.name = opts.name || 'anonymous';

    this.sab = null;
    this.flagArray = null;
    this.dataView = null;
    this.ready = false;
    this.batchQueue = [];
    this.maxBatchQueue = Number.isFinite(opts.maxBatchQueue)
      ? Math.max(1, Math.floor(opts.maxBatchQueue))
      : 4096;
    this.messageHandlers = [];
    this._flushUnregister = null;
    this.terminated = false;

    this._initSab(opts.initPayload);
    this._bindWorkerMessage();

    this._flushUnregister = registerFrameFlush(() => this.flush());
  }

  _initSab(initPayload) {
    if (typeof SharedArrayBuffer === 'undefined') {
      console.warn('[worker-channel:' + this.name + '] SharedArrayBuffer unavailable, worker will degrade to postMessage path');
      return;
    }
    try {
      this.sab = new SharedArrayBuffer(this.bufferSize);
      this.flagArray = new Int32Array(this.sab, 0, 1);
      this.dataView = new DataView(this.sab);
      this.ready = true;
    } catch (e) {
      console.warn('[worker-channel:' + this.name + '] SAB alloc failed:', e && e.message);
      return;
    }
    try {
      this.worker.postMessage({
        type: 'WORKER_SAB_INIT',
        buffer: this.sab,
        initPayload: initPayload || null,
      });
    } catch (e) {
      console.warn('[worker-channel:' + this.name + '] SAB_INIT postMessage failed:', e && e.message);
    }
  }

  _bindWorkerMessage() {
    if (!this.worker || typeof this.worker.onMessage !== 'function') return;
    this.worker.onMessage((res) => {
      if (!res || typeof res.type !== 'number') return;
      if (res.type < 200) return;
      for (let i = 0; i < this.messageHandlers.length; i++) {
        try { this.messageHandlers[i](res.type, res.payload, res); } catch (e) {
          console.error('[worker-channel:' + this.name + '] messageHandler error. type=' + res.type + ' err=' + (e && e.message));
        }
      }
    });
  }

  postQueued(type, payload) {
    if (this.terminated) return;
    if (arguments.length > 2) {
      const extra = arguments[2];
      const hasBinary = !!extra && (extra.byteLength > 0 || (typeof extra.length === 'number' && extra.length > 0));
      if (hasBinary) {
        console.error('[worker-channel:' + this.name + '] postQueued 不再支持 buffers 参数（二进制命令通道已移除），命令已丢弃。type=' + type);
        return;
      }
    }
    this.batchQueue.push({ type, payload });
    this._trimBatchQueue();
  }

  _trimBatchQueue() {
    const len = this.batchQueue.length;
    if (len <= this.maxBatchQueue) return;
    const dropped = len - this.maxBatchQueue;
    this.batchQueue = this.batchQueue.slice(dropped);
    console.error('[worker-channel:' + this.name + '] batchQueue overflow, dropped ' + dropped + ' oldest command(s). cap=' + this.maxBatchQueue);
  }

  flush() {
    if (this.terminated) return;
    if (!this.batchQueue.length) return;
    const msgs = this.batchQueue;
    this.batchQueue = [];

    const cmdArray = new Array(msgs.length);
    for (let i = 0; i < msgs.length; i++) {
      cmdArray[i] = { type: msgs[i].type, payload: msgs[i].payload };
    }

    const result = this.writeCommand(cmdArray);
    if (result === 0) {
      this.batchQueue = msgs.concat(this.batchQueue);
      this._trimBatchQueue();
    }
  }

  onMessage(handler) {
    if (typeof handler === 'function') this.messageHandlers.push(handler);
  }

  postMessage(type, payload) {
    if (this.terminated) return;
    if (!this.worker || typeof this.worker.postMessage !== 'function') return;
    try {
      this.worker.postMessage({ type, payload });
    } catch (e) {
      console.warn('[worker-channel:' + this.name + '] postMessage failed:', e && e.message);
    }
  }

  isReady() {
    return !this.terminated && this.ready;
  }

  terminate() {
    if (this.terminated) return;
    this.terminated = true;
    this.ready = false;

    if (typeof this._flushUnregister === 'function') {
      try { this._flushUnregister(); } catch (e) {
        console.warn('[worker-channel:' + this.name + '] flush unregister failed:', e && e.message);
      }
      this._flushUnregister = null;
    }

    this.batchQueue = [];
    this.messageHandlers = [];
    this.sab = null;
    this.flagArray = null;
    this.dataView = null;
    this.worker = null;
  }

  // 返回值：1 = 已写入 SAB；0 = 通道忙（worker 尚未消费上一批，下一帧重试）；
  //        -1 = 不可重试（无 SAB / 命令超限）
  writeCommand(cmdArray) {
    if (!this.sab || !this.flagArray || !this.dataView) {
      console.warn('[worker-channel:' + this.name + '] SAB unavailable, drop command batch (not retried)');
      return -1;
    }
    if (Atomics.load(this.flagArray, 0) === 1) return 0;

    const json = JSON.stringify(cmdArray);
    const jsonBytes = utf8Encode(json);
    const jsonLen = jsonBytes.byteLength || jsonBytes.length;
    const dataSize = this.bufferSize - HEADER_SIZE;
    if (jsonLen > dataSize) {
      console.error('[worker-channel:' + this.name + '] command too large, drop batch (not retried). size=' + jsonLen + ' limit=' + dataSize);
      return -1;
    }

    this.dataView.setUint32(4, jsonLen);
    this.dataView.setUint32(8, 0);
    const jsonDst = new Uint8Array(this.sab, HEADER_SIZE, jsonLen);
    jsonDst.set(jsonBytes);

    Atomics.store(this.flagArray, 0, 1);
    return 1;
  }
}
