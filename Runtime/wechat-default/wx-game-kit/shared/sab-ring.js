// @ts-nocheck
/* eslint-disable */

export const RING_WRITE_IDX = 0;
export const RING_READ_IDX = 1;
export const RING_CAPACITY = 2;
export const RING_RESERVED = 3;
export const RING_HEADER_BYTES = 16;
export const MAX_DRAIN_PER_TICK = 256;

export function attachRing(sab, capacity) {
  return {
    sab,
    head: new Int32Array(sab, 0, 4),
    data: new Uint8Array(sab, RING_HEADER_BYTES, capacity),
    capacity,
  };
}

export function createRing(capacity) {
  if (typeof SharedArrayBuffer === 'undefined') return null;
  if (!Number.isFinite(capacity) || capacity <= 0) return null;
  let sab;
  try {
    sab = new SharedArrayBuffer(RING_HEADER_BYTES + capacity);
  } catch (e) {
    return null;
  }
  const ring = attachRing(sab, capacity);
  Atomics.store(ring.head, RING_WRITE_IDX, 0);
  Atomics.store(ring.head, RING_READ_IDX, 0);
  Atomics.store(ring.head, RING_CAPACITY, capacity);
  Atomics.store(ring.head, RING_RESERVED, 0);
  return ring;
}

export function resetCursors(ring) {
  Atomics.store(ring.head, RING_WRITE_IDX, 0);
  Atomics.store(ring.head, RING_READ_IDX, 0);
}

export function sabRingPush(ring, recordBytes) {
  const w = Atomics.load(ring.head, RING_WRITE_IDX);
  const r = Atomics.load(ring.head, RING_READ_IDX);
  const cap = ring.capacity;
  const free = (r > w) ? (r - w - 1) : (cap - w + r - 1);
  const len = recordBytes.length;
  const need = 4 + len;
  if (need > free) return false;

  const data = ring.data;
  data[w] = len & 0xff;
  data[(w + 1) % cap] = (len >>> 8) & 0xff;
  data[(w + 2) % cap] = (len >>> 16) & 0xff;
  data[(w + 3) % cap] = (len >>> 24) & 0xff;

  const bodyOff = (w + 4) % cap;
  if (bodyOff + len <= cap) {
    data.set(recordBytes, bodyOff);
  } else {
    const first = cap - bodyOff;
    data.set(recordBytes.subarray(0, first), bodyOff);
    data.set(recordBytes.subarray(first), 0);
  }
  Atomics.store(ring.head, RING_WRITE_IDX, (w + need) % cap);
  return true;
}

export function sabRingPushParts(ring, parts) {
  const w = Atomics.load(ring.head, RING_WRITE_IDX);
  const r = Atomics.load(ring.head, RING_READ_IDX);
  const cap = ring.capacity;
  const free = (r > w) ? (r - w - 1) : (cap - w + r - 1);

  let len = 0;
  for (let i = 0; i < parts.length; i++) {
    len += parts[i].length;
  }
  const need = 4 + len;
  if (need > free) return false;

  const data = ring.data;
  data[w] = len & 0xff;
  data[(w + 1) % cap] = (len >>> 8) & 0xff;
  data[(w + 2) % cap] = (len >>> 16) & 0xff;
  data[(w + 3) % cap] = (len >>> 24) & 0xff;

  let cursor = (w + 4) % cap;
  for (let i = 0; i < parts.length; i++) {
    const part = parts[i];
    const partLen = part.length;
    if (partLen === 0) continue;
    if (cursor + partLen <= cap) {
      data.set(part, cursor);
    } else {
      const first = cap - cursor;
      data.set(part.subarray(0, first), cursor);
      data.set(part.subarray(first), 0);
    }
    cursor = (cursor + partLen) % cap;
  }

  Atomics.store(ring.head, RING_WRITE_IDX, (w + need) % cap);
  return true;
}

export function sabRingPopHeadData(ring, headBuf, dataBuf, out) {
  const w = Atomics.load(ring.head, RING_WRITE_IDX);
  const r = Atomics.load(ring.head, RING_READ_IDX);
  if (w === r) return -1;

  const cap = ring.capacity;
  const data = ring.data;
  let len = data[r]
    | (data[(r + 1) % cap] << 8)
    | (data[(r + 2) % cap] << 16)
    | (data[(r + 3) % cap] << 24);
  len >>>= 0;

  if (len === 0 || len > cap - 1) {
    Atomics.store(ring.head, RING_READ_IDX, w);
    return -4;
  }

  const bodyOff = (r + 4) % cap;
  if (len < 3) {
    Atomics.store(ring.head, RING_READ_IDX, (r + 4 + len) % cap);
    return -2;
  }
  const op0 = data[bodyOff];
  const op1 = data[(bodyOff + 1) % cap];
  const headLen = data[(bodyOff + 2) % cap];
  const totalHeadBytes = 3 + headLen;
  if (len < totalHeadBytes) {
    Atomics.store(ring.head, RING_READ_IDX, (r + 4 + len) % cap);
    return -2;
  }
  const payloadLen = len - totalHeadBytes;
  if (payloadLen > dataBuf.byteLength) {
    if (out) out.needLen = payloadLen;
    return -3;
  }

  headBuf[0] = op0;
  headBuf[1] = op1;
  headBuf[2] = headLen;
  if (headLen > 0) {
    const headStart = (bodyOff + 3) % cap;
    if (headStart + headLen <= cap) {
      headBuf.set(data.subarray(headStart, headStart + headLen), 3);
    } else {
      const first = cap - headStart;
      headBuf.set(data.subarray(headStart, cap), 3);
      headBuf.set(data.subarray(0, headLen - first), 3 + first);
    }
  }

  if (payloadLen > 0) {
    const payloadStart = (bodyOff + totalHeadBytes) % cap;
    if (payloadStart + payloadLen <= cap) {
      dataBuf.set(data.subarray(payloadStart, payloadStart + payloadLen), 0);
    } else {
      const first = cap - payloadStart;
      dataBuf.set(data.subarray(payloadStart, cap), 0);
      dataBuf.set(data.subarray(0, payloadLen - first), first);
    }
  }

  Atomics.store(ring.head, RING_READ_IDX, (r + 4 + len) % cap);
  return payloadLen;
}

export function sabRingSkipHead(ring) {
  const w = Atomics.load(ring.head, RING_WRITE_IDX);
  const r = Atomics.load(ring.head, RING_READ_IDX);
  if (w === r) return false;

  const cap = ring.capacity;
  const data = ring.data;
  let len = data[r]
    | (data[(r + 1) % cap] << 8)
    | (data[(r + 2) % cap] << 16)
    | (data[(r + 3) % cap] << 24);
  len >>>= 0;

  if (len === 0 || len > cap - 1) {
    console.error('[sab-ring] skip: invalid record length, reset READ_IDX. len=' + len + ' cap=' + cap);
    Atomics.store(ring.head, RING_READ_IDX, w);
    return true;
  }
  Atomics.store(ring.head, RING_READ_IDX, (r + 4 + len) % cap);
  return true;
}

export function sabRingIsEmpty(ring) {
  const w = Atomics.load(ring.head, RING_WRITE_IDX);
  const r = Atomics.load(ring.head, RING_READ_IDX);
  return w === r;
}

export function sabRingFree(ring) {
  const w = Atomics.load(ring.head, RING_WRITE_IDX);
  const r = Atomics.load(ring.head, RING_READ_IDX);
  const cap = ring.capacity;
  return (r > w) ? (r - w - 1) : (cap - w + r - 1);
}

export const OP = {
  SEND_TCP: 0x01,
  SEND_UDP_WITH_INFO: 0x03,
  RECV_TCP: 0x11,
  RECV_TCP_WITH_INFO: 0x12,
  RECV_UDP_WITH_INFO: 0x13,
  // 控制指令也走 sendRing，与 Send/Write 保序
  CTRL_TCP_CONNECT: 0x21,
  CTRL_TCP_BIND_WIFI: 0x22,
  CTRL_TCP_ON: 0x23,
  CTRL_TCP_OFF: 0x24,
  CTRL_UDP_BIND: 0x31,
  CTRL_UDP_CONNECT: 0x32,
  CTRL_UDP_SET_TTL: 0x33,
  CTRL_UDP_ON: 0x34,
  CTRL_UDP_OFF: 0x35,
  ERROR: 0x80,
};
