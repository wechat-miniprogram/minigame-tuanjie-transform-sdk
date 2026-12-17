
import moduleHelper from '../module-helper';
import workerManager from '../../shared/worker-manager';
import { SabPool } from '../../shared/sab-pool';
import {
  sabRingPush, sabRingPopHeadData, sabRingSkipHead,
  MAX_DRAIN_PER_TICK, OP,
} from '../../shared/sab-ring';
import { convertInfoToPointer } from '../utils';

const MSG = {
  INIT_CONFIG: 100,

  TCP_CREATE: 110,
  TCP_CONNECT: 111,
  TCP_CLOSE: 113,
  TCP_BIND_WIFI: 114,
  TCP_ON: 115,
  TCP_OFF: 116,

  UDP_CREATE: 130,
  UDP_BIND: 131,
  UDP_CONNECT: 132,
  UDP_CLOSE: 135,
  UDP_SET_TTL: 136,
  UDP_ON: 137,
  UDP_OFF: 138,

  RINGBUFFER_ATTACH: 150,
  RINGBUFFER_DETACH: 151,

  NET_EVENT: 200,
  RING_OVERFLOW: 201,
  DETACH_ACK: 202,
};

const WORKER_PATH = 'workers/net-worker.js';

let handle = null;
let initAttempted = false;
let tcpPool = null;
let udpPool = null;

const sockets = {};

let tcpOnMessageCallback = 0;
let udpOnMessageCallback = 0;
let udpOnMessageCallbackV2 = 0;

function toPositiveInt(v, fallback) {
  const n = Number(v);
  if (!Number.isFinite(n) || n <= 0) return fallback;
  return Math.floor(n);
}


function toNonNegativeInt(v, fallback) {
  const n = Number(v);
  if (!Number.isFinite(n) || n < 0) return fallback;
  return Math.floor(n);
}

function readNetCfg() {
  const cfg = (typeof WXGameKit !== 'undefined' && WXGameKit.multithreadConfig && WXGameKit.multithreadConfig.net) || {};
  return {
    tcp: {
      sendCap: toPositiveInt(cfg.tcp && cfg.tcp.sendRingBytes, 1024 * 1024),
      recvCap: toPositiveInt(cfg.tcp && cfg.tcp.recvRingBytes, 1024 * 1024),
      maxIdle: toNonNegativeInt(cfg.tcp && cfg.tcp.sabMaxIdle, 3),
    },
    udp: {
      sendCap: toPositiveInt(cfg.udp && cfg.udp.sendRingBytes, 256 * 1024),
      recvCap: toPositiveInt(cfg.udp && cfg.udp.recvRingBytes, 256 * 1024),
      maxIdle: toNonNegativeInt(cfg.udp && cfg.udp.sabMaxIdle, 3),
    },
  };
}

function ensureSlot(socketId) {
  let slot = sockets[socketId];
  if (!slot) {
    slot = { kind: null, needInfo: false, recvBuffers: {} };
    sockets[socketId] = slot;
  }
  if (!slot.recvBuffers) slot.recvBuffers = {};
  return slot;
}

function allocateUTF8WithBuffer(str, slot, key) {
  const Module = WXGameKit.loader.module;
  if (str === undefined || str === null) str = '';
  const size = Module.lengthBytesUTF8(str) + 1;
  const buf = slot.recvBuffers[key];
  if (!buf || !buf.ptr || buf.cap < size) {
    if (buf && buf.ptr) Module._free(buf.ptr);
    const ptr = Module._malloc(size);
    if (!ptr) {
      slot.recvBuffers[key] = { ptr: 0, cap: 0 };
      return 0;
    }
    slot.recvBuffers[key] = { ptr, cap: size };
  }
  const nb = slot.recvBuffers[key];
  Module.stringToUTF8(str, nb.ptr, nb.cap);
  return nb.ptr;
}

function allocateDataBuffer(byteLen, slot, key) {
  const Module = WXGameKit.loader.module;
  const buf = slot.recvBuffers[key];
  if (!buf || !buf.ptr || buf.cap < byteLen) {
    if (buf && buf.ptr) Module._free(buf.ptr);
    const cap = byteLen + 32;
    const ptr = Module._malloc(cap);
    if (!ptr) {
      slot.recvBuffers[key] = { ptr: 0, cap: 0 };
      return 0;
    }
    slot.recvBuffers[key] = { ptr, cap };
  }
  return slot.recvBuffers[key].ptr;
}

function allocateAsciiAddrPtr(srcU8, srcOffset, byteLen, slot, key) {
  if (byteLen <= 0) return 0;
  const Module = WXGameKit.loader.module;
  const needCap = byteLen + 1; // 含 \0
  const buf = slot.recvBuffers[key];
  if (!buf || !buf.ptr || buf.cap < needCap) {
    if (buf && buf.ptr) Module._free(buf.ptr);
    const ptr = Module._malloc(needCap);
    if (!ptr) {
      slot.recvBuffers[key] = { ptr: 0, cap: 0 };
      return 0;
    }
    slot.recvBuffers[key] = { ptr, cap: needCap };
  }
  const ptr = slot.recvBuffers[key].ptr;
  Module.HEAPU8.set(srcU8.subarray(srcOffset, srcOffset + byteLen), ptr);
  Module.HEAPU8[ptr + byteLen] = 0;
  return ptr;
}

function releaseRecvBuffers(socketId) {
  const slot = sockets[socketId];
  if (!slot || !slot.recvBuffers) return;
  const Module = (typeof WXGameKit !== 'undefined' && WXGameKit.loader && WXGameKit.loader.module) || null;
  if (!Module) return;
  const keys = Object.keys(slot.recvBuffers);
  for (let i = 0; i < keys.length; i++) {
    const b = slot.recvBuffers[keys[i]];
    if (b && b.ptr) {
      try { Module._free(b.ptr); } catch (e) {
        console.warn('[net-worker-manager] _free failed:', e && e.message);
      }
    }
  }
  slot.recvBuffers = {};
  if (slot.tcpLocalInfoPtr) {
    try { Module._free(slot.tcpLocalInfoPtr); } catch (e) { console.warn('[net-worker-manager] _free failed:', e && e.message); }
    slot.tcpLocalInfoPtr = 0;
  }
  if (slot.tcpRemoteInfoPtr) {
    try { Module._free(slot.tcpRemoteInfoPtr); } catch (e) { console.warn('[net-worker-manager] _free failed:', e && e.message); }
    slot.tcpRemoteInfoPtr = 0;
  }
}

function parseInfoBlockInto(headBuf, offset, headEnd, out) {
  if (headEnd < offset + 4) {
    out.family = 0; out.port = 0; out.addrStart = 0; out.addrLen = 0;
    out.nextOffset = headEnd;
    return false;
  }
  const family = headBuf[offset];
  const port = headBuf[offset + 1] | (headBuf[offset + 2] << 8);
  const addrLen = headBuf[offset + 3];
  const addrStart = offset + 4;
  const addrEnd = addrStart + addrLen;
  if (headEnd < addrEnd) {
    out.family = 0; out.port = 0; out.addrStart = 0; out.addrLen = 0;
    out.nextOffset = headEnd;
    return false;
  }
  out.family = family;
  out.port = port;
  out.addrStart = addrStart;
  out.addrLen = addrLen;
  out.nextOffset = addrEnd;
  return true;
}

const _r1Out = { family: 0, port: 0, addrStart: 0, addrLen: 0, nextOffset: 0 };
const _r2Out = { family: 0, port: 0, addrStart: 0, addrLen: 0, nextOffset: 0 };

function dispatchRecvRecord(kind, socketId, headBuf, totalHeadLen, dataU8, payloadLen) {
  if (totalHeadLen < 3) return;
  const slot = sockets[socketId];
  if (!slot) return;
  const Module = (typeof WXGameKit !== 'undefined' && WXGameKit.loader && WXGameKit.loader.module) || null;
  if (!Module || !Module.HEAPU8) return;

  const op = headBuf[0] | (headBuf[1] << 8);
  const headLen = headBuf[2];
  const headEnd = 3 + headLen;

  if (op === OP.RECV_TCP) {
    if (!tcpOnMessageCallback) return;
    const idPtr = allocateUTF8WithBuffer(socketId, slot, 'id');
    const msgPtr = allocateDataBuffer(payloadLen, slot, 'msg');
    if (msgPtr && payloadLen > 0) Module.HEAPU8.set(dataU8.subarray(0, payloadLen), msgPtr);
    try {
      Module.dynCall_viiiii(
        tcpOnMessageCallback, idPtr, msgPtr, payloadLen,
        slot.tcpLocalInfoPtr || 0,
        slot.tcpRemoteInfoPtr || 0,
      );
    } catch (e) {
      console.error('[net-worker-manager] tcp recv dynCall error:', e && e.message);
    }
    return;
  }

  if (op === OP.RECV_TCP_WITH_INFO) {
    parseInfoBlockInto(headBuf, 3, headEnd, _r1Out);
    parseInfoBlockInto(headBuf, _r1Out.nextOffset, headEnd, _r2Out);

    if (!slot.tcpRemoteInfoPtr && _r1Out.addrLen > 0) {
      const remoteInfo = {
        address: readAsciiString(headBuf, _r1Out.addrStart, _r1Out.addrLen),
        port: _r1Out.port,
        family: _r1Out.family === 2 ? 'IPv6' : (_r1Out.family === 1 ? 'IPv4' : 'UNSPEC'),
      };
      slot.tcpRemoteInfoPtr = convertInfoToPointer(remoteInfo);
    }
    if (!slot.tcpLocalInfoPtr && _r2Out.addrLen > 0) {
      const localInfo = {
        address: readAsciiString(headBuf, _r2Out.addrStart, _r2Out.addrLen),
        port: _r2Out.port,
        family: _r2Out.family === 2 ? 'IPv6' : (_r2Out.family === 1 ? 'IPv4' : 'UNSPEC'),
      };
      slot.tcpLocalInfoPtr = convertInfoToPointer(localInfo);
    }

    if (payloadLen === 0 || !tcpOnMessageCallback) return;
    const idPtr = allocateUTF8WithBuffer(socketId, slot, 'id');
    const msgPtr = allocateDataBuffer(payloadLen, slot, 'msg');
    if (msgPtr) Module.HEAPU8.set(dataU8.subarray(0, payloadLen), msgPtr);
    try {
      Module.dynCall_viiiii(
        tcpOnMessageCallback, idPtr, msgPtr, payloadLen,
        slot.tcpLocalInfoPtr || 0,
        slot.tcpRemoteInfoPtr || 0,
      );
    } catch (e) {
      console.error('[net-worker-manager] tcp recv(withInfo) dynCall error:', e && e.message);
    }
    return;
  }

  if (op === OP.RECV_UDP_WITH_INFO) {
    if (!udpOnMessageCallback && !udpOnMessageCallbackV2) return;
    if (headLen !== 0 && headLen < 8) return;

    parseInfoBlockInto(headBuf, 3, headEnd, _r1Out);
    parseInfoBlockInto(headBuf, _r1Out.nextOffset, headEnd, _r2Out);

    const idPtr = allocateUTF8WithBuffer(socketId, slot, 'id');
    const msgPtr = allocateDataBuffer(payloadLen, slot, 'msg');
    if (msgPtr && payloadLen > 0) Module.HEAPU8.set(dataU8.subarray(0, payloadLen), msgPtr);

    if (udpOnMessageCallbackV2) {
      const family = _r1Out.addrLen > 0 ? _r1Out.family : 0;
      const remoteAddrPtr = _r1Out.addrLen > 0
        ? allocateAsciiAddrPtr(headBuf, _r1Out.addrStart, _r1Out.addrLen, slot, 'remoteAddr')
        : 0;
      const remotePort = _r1Out.port | 0;
      const localAddrPtr = _r2Out.addrLen > 0
        ? allocateAsciiAddrPtr(headBuf, _r2Out.addrStart, _r2Out.addrLen, slot, 'localAddr')
        : 0;
      const localPort = _r2Out.port | 0;
      try {
        Module.dynCall_viiiiiiii(
          udpOnMessageCallbackV2,
          idPtr, msgPtr, payloadLen,
          family,
          remoteAddrPtr, remotePort,
          localAddrPtr, localPort,
        );
      } catch (e) {
        console.error('[net-worker-manager] udp recvV2 dynCall error:', e && e.message);
      }
      return;
    }

    const remoteInfo = _r1Out.addrLen > 0 ? {
      address: readAsciiString(headBuf, _r1Out.addrStart, _r1Out.addrLen),
      port: _r1Out.port,
      family: _r1Out.family === 2 ? 'IPv6' : (_r1Out.family === 1 ? 'IPv4' : 'UNSPEC'),
    } : null;
    const localInfo = _r2Out.addrLen > 0 ? {
      address: readAsciiString(headBuf, _r2Out.addrStart, _r2Out.addrLen),
      port: _r2Out.port,
      family: _r2Out.family === 2 ? 'IPv6' : (_r2Out.family === 1 ? 'IPv4' : 'UNSPEC'),
    } : null;
    const localInfoPtr = localInfo ? convertInfoToPointer(localInfo) : 0;
    const remoteInfoPtr = remoteInfo ? convertInfoToPointer(remoteInfo) : 0;
    try {
      Module.dynCall_viiiii(udpOnMessageCallback, idPtr, msgPtr, payloadLen, localInfoPtr, remoteInfoPtr);
    } catch (e) {
      console.error('[net-worker-manager] udp recvV1 dynCall error:', e && e.message);
    }
    if (localInfoPtr) { try { Module._free(localInfoPtr); } catch (e) { console.warn('[net-worker-manager] _free failed:', e && e.message); } }
    if (remoteInfoPtr) { try { Module._free(remoteInfoPtr); } catch (e) { console.warn('[net-worker-manager] _free failed:', e && e.message); } }
    return;
  }

  if (op === OP.ERROR) {
    
  }
}

function readAsciiString(buf, start, len) {
  let s = '';
  for (let i = 0; i < len; i++) s += String.fromCharCode(buf[start + i]);
  return s;
}

const RECV_HEAD_BUF_SIZE = 256;
const RECV_UDP_DATA_INIT = 1500;
const RECV_TCP_DATA_INIT = 16384;
const RECV_DATA_GROW_EXTRA = 1024;
const TCP_MAX_PACKET = 256 * 1024;
const UDP_MAX_PACKET = 65507;

function ensureRecvPool(slot, kind) {
  if (!slot.recvHeadBuf) slot.recvHeadBuf = new Uint8Array(RECV_HEAD_BUF_SIZE);
  if (!slot.recvDataU8) {
    const initSize = (kind === 'tcp') ? RECV_TCP_DATA_INIT : RECV_UDP_DATA_INIT;
    slot.recvDataU8 = new Uint8Array(initSize);
  }
}

function growRecvDataU8(slot, needLen) {
  const cap = needLen + RECV_DATA_GROW_EXTRA;
  slot.recvDataU8 = new Uint8Array(cap);
}

function drainRecvRing(kind, socketId) {
  const pool = (kind === 'tcp') ? tcpPool : udpPool;
  if (!pool) return;
  const pair = pool.get(socketId);
  if (!pair) return;
  const slot = sockets[socketId];
  if (!slot) return;
  ensureRecvPool(slot, kind);
  const out = {};

  for (let i = 0; i < MAX_DRAIN_PER_TICK; i++) {
    const payloadLen = sabRingPopHeadData(pair.recvRing, slot.recvHeadBuf, slot.recvDataU8, out);
    if (payloadLen === -1) return;
    if (payloadLen === -4) {
      console.warn('[net-worker-manager] invalid record length, recvRing reset. socketId=' + socketId);
      continue;
    }
    if (payloadLen === -2) {
      console.warn('[net-worker-manager] malformed record dropped. socketId=' + socketId);
      continue;
    }
    if (payloadLen === -3) {
      const maxPacket = (kind === 'tcp') ? TCP_MAX_PACKET : UDP_MAX_PACKET;
      if (out.needLen > maxPacket) {
        sabRingSkipHead(pair.recvRing);
        console.error('[net-worker-manager] packet too large, dropped. socketId=' + socketId + ' len=' + out.needLen + ' max=' + maxPacket);
        continue;
      }
      growRecvDataU8(slot, out.needLen);
      console.warn('[net-worker-manager] recvDataU8 overflow, grown to needed length. socketId=' + socketId);
      continue;
    }
    const headLen = slot.recvHeadBuf[2];
    const totalHeadLen = 3 + headLen;
    dispatchRecvRecord(kind, socketId, slot.recvHeadBuf, totalHeadLen, slot.recvDataU8, payloadLen);
  }
}

function handleNetEvent(payload) {
  if (!payload) return;
  const { kind, socketId, key, result } = payload;
  if (kind === 'tcp' && key === 'onClose') {
    const slot = sockets[socketId];
    const Module = (typeof WXGameKit !== 'undefined' && WXGameKit.loader && WXGameKit.loader.module) || null;
    if (slot && Module) {
      if (slot.tcpLocalInfoPtr) {
        try { Module._free(slot.tcpLocalInfoPtr); } catch (e) { console.warn('[net-worker-manager] _free failed:', e && e.message); }
        slot.tcpLocalInfoPtr = 0;
      }
      if (slot.tcpRemoteInfoPtr) {
        try { Module._free(slot.tcpRemoteInfoPtr); } catch (e) { console.warn('[net-worker-manager] _free failed:', e && e.message); }
        slot.tcpRemoteInfoPtr = 0;
      }
    }
  }

  const prefix = kind === 'tcp' ? '_TCPSocket' : '_UDPSocket';
  const suffix = key.charAt(0).toUpperCase() + key.slice(1) + 'Callback';
  const cbName = prefix + suffix;
  const resObj = (result && typeof result === 'object') ? result : {};
  const arg = JSON.stringify({
    callbackId: socketId,
    res: JSON.stringify(resObj),
  });
  try {
    moduleHelper.send(cbName, arg);
  } catch (e) {
    console.error('[net-worker-manager] handleNetEvent send ' + cbName + ' failed:', e && e.message);
  }
}

function reportLocalNetEvent(kind, socketId, key, result) {
  try {
    handleNetEvent({ kind, socketId, key, result });
  } catch (e) {
    console.warn('[net-worker-manager] reportLocalNetEvent failed. key=' + key + ' err=' + (e && e.message));
  }
}

function onChannelMessage(type, payload, raw) {
  if (type === MSG.NET_EVENT) {
    handleNetEvent(payload);
    return;
  }
  if (type === MSG.DETACH_ACK && raw) {
    const { kind, socketId } = raw;
    const pool = kind === 'tcp' ? tcpPool : udpPool;
    if (pool) pool.onDetachAck(socketId);
    return;
  }
  if (type === MSG.RING_OVERFLOW && raw) {
    const { kind, socketId, overflow } = raw;
    if (overflow) {
      console.warn('[net-worker-manager] recvRing overflow (dropped). kind=' + kind + ' socketId=' + socketId);
    }
  }
}

let rafDrainStarted = false;
let rafDrainHandle = 0;        
let rafDrainUseRaf = false;

function scheduleRafDrainTick() {
  const raf = (typeof requestAnimationFrame !== 'undefined')
    ? requestAnimationFrame
    : (typeof window !== 'undefined' && window.requestAnimationFrame)
      ? window.requestAnimationFrame.bind(window)
      : null;

  let myHandle = 0;
  const onTick = function () { rafDrainTick(myHandle); };
  if (raf) {
    rafDrainUseRaf = true;
    myHandle = raf(onTick);
  } else {
    rafDrainUseRaf = false;
    myHandle = setTimeout(onTick, 16);
  }
  rafDrainHandle = myHandle;
}

function stopRafDrain() {
  if (!rafDrainStarted) return;
  rafDrainStarted = false;
  const h = rafDrainHandle;
  rafDrainHandle = 0;
  if (!h) return;   
  try {
    if (rafDrainUseRaf) {
      const caf = (typeof cancelAnimationFrame !== 'undefined')
        ? cancelAnimationFrame
        : (typeof window !== 'undefined' && window.cancelAnimationFrame)
          ? window.cancelAnimationFrame.bind(window)
          : null;
      if (caf) caf(h);
    } else {
      clearTimeout(h);
    }
  } catch (e) {
    console.warn('[net-worker-manager] stopRafDrain cancel failed:', e && e.message);
  }
}

function rafDrainTick(myHandle) {
  if (myHandle !== rafDrainHandle) return;
  rafDrainHandle = 0;
  if (!rafDrainStarted) return;
  const ids = Object.keys(sockets);
  for (let i = 0; i < ids.length; i++) {
    const slot = sockets[ids[i]];
    if (!slot || !slot.kind) continue;
    drainRecvRing(slot.kind, ids[i]);
  }
  if (rafDrainStarted) scheduleRafDrainTick();
}

function ensureRafDrain() {
  if (rafDrainStarted) return;
  rafDrainStarted = true;
  scheduleRafDrainTick();
}

function hasActiveRing() {
  const a = tcpPool ? tcpPool.activeCount() : 0;
  const b = udpPool ? udpPool.activeCount() : 0;
  return (a + b) > 0;
}


function disableNetWorkerSwitches() {
  try {
    if (typeof WXGameKit === 'undefined' || !WXGameKit.multithreadConfig) return;
    const net = WXGameKit.multithreadConfig.net;
    if (!net) return;
    net.enabled = false;
    if (net.tcp) net.tcp.enabled = false;
    if (net.udp) net.udp.enabled = false;
    if (net.ws) net.ws.enabled = false;
  } catch (e) {
    console.warn('[net-worker-manager] disableNetWorkerSwitches failed:', e && e.message);
  }
}

function ensureHandle() {
  if (handle) return handle;
  if (initAttempted) return null;
  initAttempted = true;
  handle = workerManager.create(WORKER_PATH, {
    useExperimentalWorker: true,
    bufferSize: 256 * 1024,
    initPayload: { module: 'net' },
  });

  if (!handle) {
    disableNetWorkerSwitches();
    console.error('[net-worker-manager] worker handle not created, net worker disabled (fallback to main thread)');
    return null;
  }

  handle.channel.onMessage(onChannelMessage);

  const cfg = readNetCfg();
  tcpPool = new SabPool({
    worker: handle.worker,
    kind: 'tcp',
    sendCap: cfg.tcp.sendCap,
    recvCap: cfg.tcp.recvCap,
    maxIdle: cfg.tcp.maxIdle,
    ackTimeoutMs: 1000,
    msgAttach: MSG.RINGBUFFER_ATTACH,
    msgDetach: MSG.RINGBUFFER_DETACH,
  });
  udpPool = new SabPool({
    worker: handle.worker,
    kind: 'udp',
    sendCap: cfg.udp.sendCap,
    recvCap: cfg.udp.recvCap,
    maxIdle: cfg.udp.maxIdle,
    ackTimeoutMs: 1000,
    msgAttach: MSG.RINGBUFFER_ATTACH,
    msgDetach: MSG.RINGBUFFER_DETACH,
  });

  handle.channel.postQueued(MSG.INIT_CONFIG, {});

  console.log('[net-worker-manager] net worker lazy-initialized, cfg=', cfg);
  return handle;
}
function postQueued(type, payload) {
  const h = ensureHandle();
  if (!h || !h.isReady()) return false;
  h.channel.postQueued(type, payload);
  return true;
}

function registerSocket(socketId, kind) {
  ensureHandle();
  const slot = ensureSlot(socketId);
  slot.kind = kind;
  const pool = kind === 'tcp' ? tcpPool : udpPool;
  if (!pool) {
    console.error('[net-worker-manager] pool not available, socket data plane disabled. kind=' + kind + ' id=' + socketId);
    return;
  }
  if (pool.acquire(socketId)) {
    ensureRafDrain();
  } else {
    console.error('[net-worker-manager] ring acquire failed, socket data plane disabled. kind=' + kind + ' id=' + socketId);
  }
}

function unregisterSocket(socketId, opts) {
  const slot = sockets[socketId];
  const notify = !opts || opts.notify !== false;
  if (slot) {
    const pool = slot.kind === 'tcp' ? tcpPool : udpPool;
    if (pool) {
      if (notify) pool.release(socketId);
      else pool.expectAck(socketId);
    }
  }
  releaseRecvBuffers(socketId);
  delete sockets[socketId];
  
  if (!hasActiveRing()) stopRafDrain();
}

function setNeedInfo(socketId, kind, needInfo) {
  const slot = ensureSlot(socketId);
  slot.kind = kind;
  slot.needInfo = !!needInfo;
}

function pushSend(kind, socketId, recordBody) {
  const h = ensureHandle();
  if (!h) return false;
  const pool = kind === 'tcp' ? tcpPool : udpPool;
  if (!pool) return false;
  const pair = pool.get(socketId);
  if (!pair) return false;
  const ok = sabRingPush(pair.sendRing, recordBody);
  if (!ok) {
    console.warn('[net-worker-manager] sendRing full, drop record. kind=' + kind + ' id=' + socketId);
    if (kind === 'tcp') {
      reportLocalNetEvent('tcp', socketId, 'onError', { errMsg: 'sendRing full, record dropped' });
    }
    return false;
  }
  return true;
}

function registerTcpOnMessageCallback(cb) { tcpOnMessageCallback = cb; }
function registerUdpOnMessageCallback(cb) { udpOnMessageCallback = cb; }
function registerUdpOnMessageCallbackV2(cb) { udpOnMessageCallbackV2 = cb; }


function buildControlRecord(op, payloadObj) {
  let json = '{}';
  try {
    json = JSON.stringify(payloadObj === undefined || payloadObj === null ? {} : payloadObj);
    if (typeof json !== 'string') json = '{}';
  } catch (e) {
    json = '{}';
  }
  json = json.replace(/[\u0080-\uffff]/g, (c) => '\\u' + ('0000' + c.charCodeAt(0).toString(16)).slice(-4));
  const len = json.length;
  const u8 = new Uint8Array(3 + len);
  u8[0] = op & 0xff;
  u8[1] = (op >>> 8) & 0xff;
  u8[2] = 0;
  for (let i = 0; i < len; i++) u8[3 + i] = json.charCodeAt(i) & 0xff;
  return u8;
}

function pushControl(kind, socketId, op, payloadObj, fallbackType, fallbackPayload) {
  const h = ensureHandle();
  if (h) {
    const pool = kind === 'tcp' ? tcpPool : udpPool;
    const pair = pool ? pool.get(socketId) : null;
    if (pair) {
      const ok = sabRingPush(pair.sendRing, buildControlRecord(op, payloadObj));
      if (ok) return true;
      console.warn('[net-worker-manager] control record push failed (ring full), fallback to control channel. kind='
        + kind + ' id=' + socketId + ' op=' + op);
    }
  }
  return postQueued(fallbackType, fallbackPayload);
}

export default {
  MSG,
  OP,
  isReady() { return !!(handle && handle.isReady()); },
  postQueued,
  pushSend,
  pushControl,
  registerSocket,
  unregisterSocket,
  setNeedInfo,
  registerTcpOnMessageCallback,
  registerUdpOnMessageCallback,
  registerUdpOnMessageCallbackV2,
};
