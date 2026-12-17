// @ts-nocheck
/* eslint-disable */
const HEADER_SIZE = 12;
const CHUNK_SIZE = 8192;
const POLL_INTERVAL_MS = 8;

function utf8Decode(bytes) {
  const len = bytes.length;
  const codes = new Array(len);
  let ci = 0;
  for (let i = 0; i < len;) {
    const b = bytes[i];
    if (b < 0x80) {
      codes[ci++] = b;
      i++;
    } else if ((b & 0xE0) === 0xC0) {
      codes[ci++] = ((b & 0x1F) << 6) | (bytes[i + 1] & 0x3F);
      i += 2;
    } else if ((b & 0xF0) === 0xE0) {
      codes[ci++] = ((b & 0x0F) << 12) | ((bytes[i + 1] & 0x3F) << 6) | (bytes[i + 2] & 0x3F);
      i += 3;
    } else {
      const cp = ((b & 0x07) << 18) | ((bytes[i + 1] & 0x3F) << 12) | ((bytes[i + 2] & 0x3F) << 6) | (bytes[i + 3] & 0x3F);
      codes[ci++] = 0xD800 + ((cp - 0x10000) >> 10);
      codes[ci++] = 0xDC00 + ((cp - 0x10000) & 0x3FF);
      i += 4;
    }
  }
  if (ci <= CHUNK_SIZE) {
    return String.fromCharCode.apply(null, codes.slice(0, ci));
  }
  let str = '';
  for (let i = 0; i < ci; i += CHUNK_SIZE) {
    str += String.fromCharCode.apply(null, codes.slice(i, Math.min(i + CHUNK_SIZE, ci)));
  }
  return str;
}

class WorkerChannelImpl {
  constructor() {
    this.sab = null;
    this.flagArray = null;
    this.dataView = null;
    this.dispatchFn = null;
    this.polling = false;
  }

  init(dispatchFn) {
    this.dispatchFn = dispatchFn;
    if (typeof worker === 'undefined' || !worker.onMessage) {
      console.warn('[worker-channel] worker.onMessage unavailable');
      return;
    }
    worker.onMessage((res) => this._onMessage(res));
  }

  _onMessage(res) {
    if (!res) return;
    if (res.type === 'WORKER_SAB_INIT') {
      let buffer = res.buffer;
      if (buffer && buffer.constructor && buffer.constructor.name !== 'SharedArrayBuffer') {
        if (buffer.buffer && buffer.buffer.constructor && buffer.buffer.constructor.name === 'SharedArrayBuffer') {
          buffer = buffer.buffer;
        }
      }
      this.sab = buffer;
      try {
        this.flagArray = new Int32Array(buffer, 0, 1);
        this.dataView = new DataView(buffer);
      } catch (e) {
        console.warn('[worker-channel] SAB view construction failed:', e && e.message);
        return;
      }
      if (res.initPayload && this.dispatchFn) {
        try { this.dispatchFn({ type: 'INIT_PAYLOAD', payload: res.initPayload }); } catch (e) {
          console.error('[worker-channel] INIT_PAYLOAD dispatch error:', e && e.message);
        }
      }
      this._startPolling();
      console.log('[worker-channel] SAB ready, polling started');
      return;
    }

    if (typeof res.type === 'number' && res.type >= 100 && this.dispatchFn) {
      try { this.dispatchFn({ type: res.type, payload: res.payload, raw: res }); } catch (e) {
        console.error('[worker-channel] postMessage dispatch error. type=' + res.type + ' err=' + (e && e.message));
      }
    }
  }

  _startPolling() {
    if (this.polling) return;
    this.polling = true;
    setInterval(() => {
      const cmds = this._readCommand();
      if (!cmds) return;
      for (let i = 0; i < cmds.length; i++) {
        const cmd = cmds[i];
        if (cmd && typeof cmd.type === 'number' && this.dispatchFn) {
          try { this.dispatchFn(cmd); } catch (e) {
            console.error('[worker-channel] SAB polling dispatch error. type=' + cmd.type + ' err=' + (e && e.message));
          }
        }
      }
    }, POLL_INTERVAL_MS);
  }

  _readCommand() {
    if (!this.sab || !this.flagArray || !this.dataView) return null;
    if (Atomics.load(this.flagArray, 0) !== 1) return null;

    try {
      const jsonLen = this.dataView.getUint32(4);
      const bufCount = this.dataView.getUint32(8);
      if (jsonLen === 0 || jsonLen > this.sab.byteLength - HEADER_SIZE) {
        console.warn('[worker-channel] invalid jsonLen=' + jsonLen + ', drop batch');
        return null;
      }
      if (bufCount !== 0) {
        // 非 0 说明两端协议版本不一致，整批丢弃
        console.warn('[worker-channel] unexpected bufCount=' + bufCount + ', binary command channel removed, drop batch');
        return null;
      }

      const jsonBytes = new Uint8Array(this.sab, HEADER_SIZE, jsonLen);
      const json = utf8Decode(jsonBytes);
      return JSON.parse(json);
    } catch (e) {
      console.warn('[worker-channel] read command failed:', e && e.message);
      return null;
    } finally {
      Atomics.store(this.flagArray, 0, 0);
    }
  }

  postMessage(type, payload) {
    if (typeof worker === 'undefined' || !worker.postMessage) return;
    try {
      worker.postMessage({ type, payload });
    } catch (e) {
    }
  }
}

const channel = new WorkerChannelImpl();
export default channel;
