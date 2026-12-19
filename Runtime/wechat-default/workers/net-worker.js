// @ts-nocheck
/* eslint-disable no-undef */

import channel from './shared/worker-channel';
import {
  attachRing, sabRingPushParts, sabRingPopHeadData, sabRingSkipHead,
  MAX_DRAIN_PER_TICK, OP,
} from './shared/sab-ring';

const HEAD_BUF_SIZE = 256;
const TCP_DATA_INIT = 1500;
const UDP_DATA_INIT = 512;
const DATA_GROW_EXTRA = 256;
const TCP_MAX_PACKET = 256 * 1024;
const UDP_MAX_PACKET = 65507;
const UDP_CLOSE_DEFER_MS = 50;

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

function parseOptObj(opt) {
  if (opt == null) return {};
  if (typeof opt === 'string') {
    try { return JSON.parse(opt); } catch (e) { return {}; }
  }
  if (typeof opt === 'object') return opt;
  return {};
}

function parseCtrlPayload(u8, len) {
  if (!len || len <= 0) return {};
  let str = '';
  for (let i = 0; i < len; i++) str += String.fromCharCode(u8[i]);
  try {
    return JSON.parse(str);
  } catch (e) {
    console.warn('[net-worker] parseCtrlPayload failed. len=' + len + ' err=' + (e && e.message));
    return {};
  }
}

const sockets = {};

// 已关闭的 socketId → 关闭时间戳。用于拒绝"晚于 CLOSE 到达"的 ATTACH，
// 避免把主线程已回收/复用的 SAB 重新绑到一个已关闭的 socket 上。
const closedSockets = new Map();
const CLOSED_SOCKET_TTL_MS = 60000;
const PENDING_OBJ_TTL_MS = 5000;

function markSocketClosed(socketId) {
  closedSockets.set(socketId, Date.now());
  if (closedSockets.size > 256) {
    const now = Date.now();
    closedSockets.forEach((ts, id) => {
      if (now - ts > CLOSED_SOCKET_TTL_MS) closedSockets.delete(id);
    });
  }
}

function isSocketClosed(socketId) {
  const ts = closedSockets.get(socketId);
  if (ts === undefined) return false;
  if (Date.now() - ts > CLOSED_SOCKET_TTL_MS) {
    closedSockets.delete(socketId);
    return false;
  }
  return true;
}

// 通知主线程"worker 已停止读写该 socketId 的 ring"，主线程收到后才把 SAB 放回可复用池。
function postDetachAck(kind, socketId) {
  try {
    worker.postMessage({ type: MSG.DETACH_ACK, kind, socketId });
  } catch (e) {
    console.warn('[net-worker] postDetachAck failed. socketId=' + socketId + ' err=' + (e && e.message));
  }
}

function detachRingBuffers(s) {
  s.sendRing = null;
  s.recvRing = null;
  s.headBuf = null;
  s.dataBuf = null;
  s.dataU8 = null;
  s.recvHeadBuf = null;
}

function postEvent(kind, socketId, key, result) {
  try {
    const payload = { kind, socketId, key };
    if (result !== undefined) payload.result = result;
    channel.postMessage(MSG.NET_EVENT, payload);
  } catch (e) {
    console.warn('[net-worker] postEvent ' + key + ' failed. socketId=' + socketId + ' err=' + (e && e.message));
  }
}


const RECV_HEAD_BUF_SIZE = 256;
const INFO_BLOCK_MAX = 60;
const EMPTY_U8 = new Uint8Array(0);

function fillInfoBlockInto(buf, offset, info) {
  if (!info) {
    buf[offset] = 0;
    buf[offset + 1] = 0;
    buf[offset + 2] = 0;
    buf[offset + 3] = 0;
    return 4;
  }
  const fam = info.family;
  const family = fam === 'IPv6' ? 2 : (fam === 'IPv4' ? 1 : 0);
  const addrStr = info.address || '';
  const addrLen = addrStr.length & 0xff;
  const port = (info.port | 0) & 0xffff;
  buf[offset] = family;
  buf[offset + 1] = port & 0xff;
  buf[offset + 2] = (port >>> 8) & 0xff;
  buf[offset + 3] = addrLen;
  for (let i = 0; i < addrLen; i++) buf[offset + 4 + i] = addrStr.charCodeAt(i) & 0xff;
  return 4 + addrLen;
}

function fillOpHeadInto(headBuf, op, needInfo, remoteInfo, localInfo) {
  headBuf[0] = op & 0xff;
  headBuf[1] = (op >>> 8) & 0xff;

  let headLen = 0;
  if (needInfo) {
    headLen += fillInfoBlockInto(headBuf, 3, remoteInfo);
    headLen += fillInfoBlockInto(headBuf, 3 + headLen, localInfo);
  }
  headBuf[2] = headLen & 0xff;
  return 2 + 1 + headLen;
}

function pushRecvRecord(socketId, op, needInfo, remoteInfo, localInfo, payload) {
  const s = sockets[socketId];
  if (!s || !s.recvRing) return false;

  const opHeadLen = fillOpHeadInto(s.recvHeadBuf, op, needInfo, remoteInfo, localInfo);

  const opHeadView = s.recvHeadBuf.subarray(0, opHeadLen);
  const parts = (payload && payload.length > 0) ? [opHeadView, payload] : [opHeadView];

  const ok = sabRingPushParts(s.recvRing, parts);
  if (!ok) {
    try {
      worker.postMessage({ type: MSG.RING_OVERFLOW, kind: s.kind, socketId, overflow: true });
    } catch (e) {
      console.warn('[net-worker] ring_notify(overflow) postMessage failed. socketId=' + socketId + ' err=' + (e && e.message));
    }
  }
  return ok;
}

function tcpCreate(socketId) {
  if (isSocketClosed(socketId)) {
    // 迟到的 CREATE（该 socket 已被判定关闭 / TTL 清理）：不再创建，避免幽灵 socket
    console.warn('[net-worker] tcp create after close, ignored. socketId=' + socketId);
    return null;
  }
  const existing = sockets[socketId];
  if (existing && existing.obj) return existing;

  if (typeof worker.createTCPSocket !== 'function') {
    console.error('[net-worker] worker.createTCPSocket unavailable');
    postEvent('tcp', socketId, 'onError', { errMsg: 'worker.createTCPSocket unavailable' });
    return null;
  }

  let obj = null;
  try {
    obj = worker.createTCPSocket({ type: 'ipv4' });
  } catch (e) {
    const errMsg = (e && (e.errMsg || e.message)) || String(e);
    console.error('[net-worker] createTCPSocket failed. socketId=' + socketId + ' err=' + errMsg);
    postEvent('tcp', socketId, 'onError', { errMsg: errMsg });
    return null;
  }
  if (!obj) {
    console.error('[net-worker] createTCPSocket returned null. socketId=' + socketId);
    postEvent('tcp', socketId, 'onError', { errMsg: 'worker.createTCPSocket returned null' });
    return null;
  }

  if (existing) {
    existing.obj = obj;
    existing.kind = 'tcp';
    return existing;
  }
  sockets[socketId] = { obj, kind: 'tcp', listeners: new Set(), needInfo: false };
  return sockets[socketId];
}

function cacheTcpInfo(s, remoteInfo, localInfo) {
  if (!remoteInfo || !localInfo) return false;
  s._cachedRemoteInfo = remoteInfo;
  s._cachedLocalInfo = localInfo;
  s._infoCached = true;
  return true;
}

function trySendCachedTcpInfo(socketId, s) {
  if (!s || s._infoSentToMain || !s.needInfo || !s._infoCached) return false;
  if (!s.recvRing) return false;
  const ok = pushRecvRecord(socketId, OP.RECV_TCP_WITH_INFO, true, s._cachedRemoteInfo, s._cachedLocalInfo, EMPTY_U8);
  if (ok) s._infoSentToMain = true;
  return ok;
}

function tcpAttach(socketId, key, needInfo) {
  const s = sockets[socketId];
  if (!s || s.kind !== 'tcp' || !s.obj) return;
  if (s.listeners.has(key)) return;
  s.listeners.add(key);
  if (key === 'onConnect') {
    s.obj.onConnect((res) => {
      if (res && res.remoteInfo && res.localInfo) {
        cacheTcpInfo(s, res.remoteInfo, res.localInfo);
        trySendCachedTcpInfo(socketId, s);
      }
      postEvent('tcp', socketId, 'onConnect', res || {});
    });
  } else if (key === 'onClose') {
    s.obj.onClose((res) => {
      s._infoCached = false;
      s._infoSentToMain = false;
      s._cachedRemoteInfo = null;
      s._cachedLocalInfo = null;
      postEvent('tcp', socketId, 'onClose', res || {});
    });
  } else if (key === 'onError') {
    s.obj.onError((res) => { postEvent('tcp', socketId, 'onError', res || {}); });
  } else if (key === 'onBindWifi') {
    s.obj.onBindWifi((res) => { postEvent('tcp', socketId, 'onBindWifi', res || {}); });
  } else if (key === 'onMessage') {
    s.needInfo = !!needInfo;
    trySendCachedTcpInfo(socketId, s);
    s.obj.onMessage((res) => {
      const msg = res && res.message;
      let payload;
      if (msg instanceof Uint8Array) {
        payload = msg;
      } else if (msg instanceof ArrayBuffer) {
        payload = new Uint8Array(msg);
      } else if (msg && typeof msg.byteLength === 'number') {
        payload = new Uint8Array(msg.buffer, msg.byteOffset || 0, msg.byteLength);
      } else {
        payload = new Uint8Array(0);
      }

      let op;
      let remoteInfo = null;
      let localInfo = null;
      if (!s.needInfo || s._infoSentToMain) {
        op = OP.RECV_TCP;
      } else {
        remoteInfo = res ? (res.remoteInfo || null) : null;
        localInfo = res ? (res.localInfo || null) : null;
        if (!remoteInfo || !localInfo) {
          remoteInfo = s._cachedRemoteInfo;
          localInfo = s._cachedLocalInfo;
        }
        if (cacheTcpInfo(s, remoteInfo, localInfo)) {
          op = OP.RECV_TCP_WITH_INFO;
        } else {
          remoteInfo = null;
          localInfo = null;
          op = OP.RECV_TCP;
        }
      }
      const pushed = pushRecvRecord(socketId, op, op === OP.RECV_TCP_WITH_INFO, remoteInfo, localInfo, payload);
      if (pushed && op === OP.RECV_TCP_WITH_INFO) s._infoSentToMain = true;
    });
  }
}

function tcpDetach(socketId, key) {
  const s = sockets[socketId];
  if (!s || s.kind !== 'tcp' || !s.obj) return;
  s.listeners.delete(key);
  const offKey = key.replace(/^on/, 'off');
  if (typeof s.obj[offKey] === 'function') {
    try { s.obj[offKey](); } catch (e) {
      console.warn('[net-worker] tcp ' + offKey + '() failed. socketId=' + socketId + ' err=' + (e && e.message));
    }
  }
}

function udpCreate(socketId) {
  if (isSocketClosed(socketId)) {
    // 迟到的 CREATE（该 socket 已被判定关闭 / TTL 清理）：不再创建，避免幽灵 socket
    console.warn('[net-worker] udp create after close, ignored. socketId=' + socketId);
    return null;
  }
  const existing = sockets[socketId];
  if (existing && existing.obj) return existing;

  if (typeof worker.createUDPSocket !== 'function') {
    console.error('[net-worker] worker.createUDPSocket unavailable');
    postEvent('udp', socketId, 'onError', { errMsg: 'worker.createUDPSocket unavailable' });
    return null;
  }

  let obj = null;
  try {
    obj = worker.createUDPSocket();
  } catch (e) {
    const errMsg = (e && (e.errMsg || e.message)) || String(e);
    console.error('[net-worker] createUDPSocket failed. socketId=' + socketId + ' err=' + errMsg);
    postEvent('udp', socketId, 'onError', { errMsg: errMsg });
    return null;
  }
  if (!obj) {
    console.error('[net-worker] createUDPSocket returned null. socketId=' + socketId);
    postEvent('udp', socketId, 'onError', { errMsg: 'worker.createUDPSocket returned null' });
    return null;
  }

  if (existing) {
    existing.obj = obj;
    existing.kind = 'udp';
    return existing;
  }
  sockets[socketId] = { obj, kind: 'udp', listeners: new Set(), needInfo: false };
  return sockets[socketId];
}

function udpAttach(socketId, key, needInfo) {
  const s = sockets[socketId];
  if (!s || s.kind !== 'udp' || !s.obj) return;
  if (s.listeners.has(key)) return;
  s.listeners.add(key);
  if (key === 'onClose') {
    s.obj.onClose((res) => { postEvent('udp', socketId, 'onClose', res || {}); });
  } else if (key === 'onError') {
    s.obj.onError((res) => { postEvent('udp', socketId, 'onError', res || {}); });
  } else if (key === 'onListening') {
    s.obj.onListening((res) => { postEvent('udp', socketId, 'onListening', res || {}); });
  } else if (key === 'onMessage') {
    s.needInfo = !!needInfo;
    s.obj.onMessage((res) => {
      const msg = res && res.message;
      let payload;
      if (msg instanceof Uint8Array) {
        payload = msg;
      } else if (msg instanceof ArrayBuffer) {
        payload = new Uint8Array(msg);
      } else if (msg && typeof msg.byteLength === 'number') {
        payload = new Uint8Array(msg.buffer, msg.byteOffset || 0, msg.byteLength);
      } else {
        payload = new Uint8Array(0);
      }

      let remoteInfo = null;
      let localInfo = null;
      if (s.needInfo && res) {
        remoteInfo = res.remoteInfo || null;
        localInfo = res.localInfo || null;
        if (!localInfo && remoteInfo && (remoteInfo.localaddress || remoteInfo.localport)) {
          localInfo = {
            address: remoteInfo.localaddress || '',
            port: remoteInfo.localport || 0,
            family: remoteInfo.family || '',
          };
        }
      }
      pushRecvRecord(socketId, OP.RECV_UDP_WITH_INFO, s.needInfo, remoteInfo, localInfo, payload);
    });
  }
}
function udpDetach(socketId, key) {
  const s = sockets[socketId];
  if (!s || s.kind !== 'udp' || !s.obj) return;
  s.listeners.delete(key);
  const offKey = key.replace(/^on/, 'off');
  if (typeof s.obj[offKey] === 'function') {
    try { s.obj[offKey](); } catch (e) {
      console.warn('[net-worker] udp ' + offKey + '() failed. socketId=' + socketId + ' err=' + (e && e.message));
    }
  }
}

function ensureSendPool(s) {
  if (!s.headBuf) s.headBuf = new Uint8Array(HEAD_BUF_SIZE);
  if (!s.dataBuf) {
    const initSize = (s.kind === 'tcp') ? TCP_DATA_INIT : UDP_DATA_INIT;
    s.dataBuf = new ArrayBuffer(initSize);
    s.dataU8 = new Uint8Array(s.dataBuf);
  }
}

function growDataBuf(s, needLen) {
  const cap = needLen + DATA_GROW_EXTRA;
  s.dataBuf = new ArrayBuffer(cap);
  s.dataU8 = new Uint8Array(s.dataBuf);
}

function drainSendRing(socketId, maxCount) {
  const s = sockets[socketId];
  if (!s || !s.obj || !s.sendRing) return true;
  ensureSendPool(s);
  const out = {};
  const limit = maxCount || MAX_DRAIN_PER_TICK;

  for (let i = 0; i < limit; i++) {
    const payloadLen = sabRingPopHeadData(s.sendRing, s.headBuf, s.dataU8, out);
    if (payloadLen === -1) return true;
    if (payloadLen === -4) {
      console.warn('[net-worker] invalid record length, sendRing reset. socketId=' + socketId);
      continue;
    }
    if (payloadLen === -2) {
      console.warn('[net-worker] malformed record dropped. socketId=' + socketId);
      continue;
    }
    if (payloadLen === -3) {
      const maxPacket = (s.kind === 'tcp') ? TCP_MAX_PACKET : UDP_MAX_PACKET;
      if (out.needLen > maxPacket) {
        sabRingSkipHead(s.sendRing);
        console.error('[net-worker] packet too large, dropped. socketId=' + socketId + ' len=' + out.needLen + ' max=' + maxPacket);
        continue;
      }
      growDataBuf(s, out.needLen);
      console.warn('[net-worker] dataBuf overflow, grown to needed length. socketId=' + socketId);
      continue;
    }
    const op = s.headBuf[0] | (s.headBuf[1] << 8);

    if (op === OP.CTRL_UDP_BIND && s.kind === 'udp') {
      const p = parseCtrlPayload(s.dataU8, payloadLen);
      const port = (p && typeof p === 'object') ? p.port : undefined;
      try {
        const boundPort = s.obj.bind(port) || port || 0;
        s.boundPort = boundPort;
        postEvent('udp', socketId, 'bindResult', { port: boundPort });
      } catch (e) {
        postEvent('udp', socketId, 'onError', { errMsg: (e && e.errMsg) || String(e) });
      }
      continue;
    }

    if (op === OP.CTRL_UDP_CONNECT && s.kind === 'udp') {
      try { s.obj.connect(parseOptObj(parseCtrlPayload(s.dataU8, payloadLen))); } catch (e) {
        postEvent('udp', socketId, 'onError', { errMsg: (e && e.errMsg) || String(e) });
      }
      continue;
    }

    if (op === OP.CTRL_UDP_SET_TTL && s.kind === 'udp') {
      const p = parseCtrlPayload(s.dataU8, payloadLen);
      const ttl = (p && typeof p === 'object') ? p.ttl : undefined;
      try { s.obj.setTTL(ttl); } catch (e) {
        console.warn('[net-worker] udp setTTL(' + ttl + ') failed. socketId=' + socketId + ' err=' + (e && e.message));
      }
      continue;
    }

    if (op === OP.CTRL_UDP_ON && s.kind === 'udp') {
      const p = parseCtrlPayload(s.dataU8, payloadLen);
      if (p && p.key) udpAttach(socketId, p.key, !!p.needInfo);
      continue;
    }

    if (op === OP.CTRL_UDP_OFF && s.kind === 'udp') {
      const p = parseCtrlPayload(s.dataU8, payloadLen);
      if (p && p.key) udpDetach(socketId, p.key);
      continue;
    }

    if (op === OP.CTRL_TCP_CONNECT && s.kind === 'tcp') {
      try { s.obj.connect(parseOptObj(parseCtrlPayload(s.dataU8, payloadLen))); } catch (e) {
        postEvent('tcp', socketId, 'onError', { errMsg: (e && e.errMsg) || String(e) });
      }
      continue;
    }

    if (op === OP.CTRL_TCP_BIND_WIFI && s.kind === 'tcp') {
      try { s.obj.bindWifi(parseOptObj(parseCtrlPayload(s.dataU8, payloadLen))); } catch (e) {
        console.error('[net-worker] tcp bindWifi failed. socketId=' + socketId + ' err=' + (e && e.message));
        postEvent('tcp', socketId, 'onError', { errMsg: (e && e.errMsg) || String(e) });
      }
      continue;
    }

    if (op === OP.CTRL_TCP_ON && s.kind === 'tcp') {
      const p = parseCtrlPayload(s.dataU8, payloadLen);
      if (p && p.key) tcpAttach(socketId, p.key, !!p.needInfo);
      continue;
    }

    if (op === OP.CTRL_TCP_OFF && s.kind === 'tcp') {
      const p = parseCtrlPayload(s.dataU8, payloadLen);
      if (p && p.key) tcpDetach(socketId, p.key);
      continue;
    }

    if (op === OP.SEND_TCP && s.kind === 'tcp') {
      if (payloadLen <= 0) continue;
      try {
        if (payloadLen === s.dataBuf.byteLength) {
          s.obj.write(s.dataBuf);
        } else {
          s.obj.write(s.dataBuf.slice(0, payloadLen));
        }
      } catch (e) {
        console.error('[net-worker] tcp write failed. socketId=' + socketId + ' bodyLen=' + payloadLen + ' err=' + (e && e.message));
        postEvent('tcp', socketId, 'onError', { errMsg: (e && e.errMsg) || String(e) });
      }
      continue;
    }

    if (op === OP.SEND_UDP_WITH_INFO && s.kind === 'udp') {
      const headLen = s.headBuf[2];
      if (headLen < 13) continue;
      const useWrite = s.headBuf[3] === 1;
      const port = s.headBuf[4] | (s.headBuf[5] << 8);
      const setBroadcast = s.headBuf[6] === 1;
      const sendOffset = (s.headBuf[7] | (s.headBuf[8] << 8) | (s.headBuf[9] << 16) | (s.headBuf[10] << 24)) >>> 0;
      const sendLength = (s.headBuf[11] | (s.headBuf[12] << 8) | (s.headBuf[13] << 16) | (s.headBuf[14] << 24)) >>> 0;
      const addrLen = s.headBuf[15];
      if (headLen < 13 + addrLen) continue;
      let addrStr = '';
      for (let j = 0; j < addrLen; j++) addrStr += String.fromCharCode(s.headBuf[16 + j]);
      if (payloadLen <= 0) continue;
      const sendOpt = {
        address: addrStr,
        port,
        message: s.dataBuf,
        offset: sendOffset,
        length: sendLength,
        setBroadcast,
      };
      try {
        if (useWrite && typeof s.obj.write === 'function') {
          s.obj.write(sendOpt);
        } else {
          s.obj.send(sendOpt);
        }
      } catch (e) {
        console.error('[net-worker] udp ' + (useWrite ? 'write' : 'send') + ' failed. socketId=' + socketId + ' addr=' + addrStr + ':' + port + ' payloadLen=' + payloadLen + ' err=' + (e && e.message));
        postEvent('udp', socketId, 'onError', { errMsg: (e && e.errMsg) || String(e) });
      }
      continue;
    }

  }
  return false;
}

function drainSendRingAll(socketId) {
  for (let round = 0; round < 64; round++) {
    if (drainSendRing(socketId, MAX_DRAIN_PER_TICK)) return;
  }
  console.warn('[net-worker] drainSendRingAll hit round limit, tail packets may remain. socketId=' + socketId);
}

const Handlers = {
  [MSG.INIT_CONFIG]() { },

  [MSG.TCP_CREATE](p) {
    if (p && p.socketId) tcpCreate(p.socketId);
  },
  [MSG.TCP_CONNECT](p) {
    const s = sockets[p.socketId];
    if (!s || !s.obj) return;
    try { s.obj.connect(parseOptObj(p.option)); } catch (e) {
      postEvent('tcp', p.socketId, 'onError', { errMsg: (e && e.errMsg) || String(e) });
    }
  },
  [MSG.TCP_CLOSE](p) {
    const s = sockets[p.socketId];
    markSocketClosed(p.socketId);
    if (s) {
      if (s.obj) {
        // close 前把 sendRing 里剩余的尾包发完
        drainSendRingAll(p.socketId);
        try { s.obj.close(); } catch (e) {
          console.warn('[net-worker] tcp close() failed. socketId=' + p.socketId + ' err=' + (e && e.message));
        }
      } else {
        // CREATE 未到达 / 创建失败
        console.warn('[net-worker] tcp close without socket obj, tail packets dropped. socketId=' + p.socketId);
      }
      detachRingBuffers(s);
      delete sockets[p.socketId];
    }
    postDetachAck('tcp', p.socketId);
  },
  [MSG.TCP_BIND_WIFI](p) {
    const s = sockets[p.socketId];
    if (!s || !s.obj) return;
    try { s.obj.bindWifi(parseOptObj(p.option)); } catch (e) {
      console.error('[net-worker] tcp bindWifi failed. socketId=' + p.socketId + ' err=' + (e && e.message));
      postEvent('tcp', p.socketId, 'onError', { errMsg: (e && e.errMsg) || String(e) });
    }
  },
  [MSG.TCP_ON](p) { tcpAttach(p.socketId, p.key, p.needInfo); },
  [MSG.TCP_OFF](p) { tcpDetach(p.socketId, p.key); },

  [MSG.UDP_CREATE](p) {
    if (p && p.socketId) udpCreate(p.socketId);
  },
  [MSG.UDP_BIND](p) {
    const s = sockets[p.socketId];
    if (!s || !s.obj) return;
    try {
      const boundPort = s.obj.bind(p.port) || p.port || 0;
      s.boundPort = boundPort;
      postEvent('udp', p.socketId, 'bindResult', { port: boundPort });
    } catch (e) {
      postEvent('udp', p.socketId, 'onError', { errMsg: (e && e.errMsg) || String(e) });
    }
  },
  [MSG.UDP_CONNECT](p) {
    const s = sockets[p.socketId];
    if (!s || !s.obj) return;
    try { s.obj.connect(parseOptObj(p.option)); } catch (e) {
      postEvent('udp', p.socketId, 'onError', { errMsg: (e && e.errMsg) || String(e) });
    }
  },
  [MSG.UDP_CLOSE](p) {
    const s = sockets[p.socketId];
    markSocketClosed(p.socketId);
    if (s) {
      if (s.obj) {
        drainSendRingAll(p.socketId);
        const obj = s.obj;
        const sid = p.socketId;
        setTimeout(() => {
          try { obj.close(); } catch (e) {
            console.warn('[net-worker] udp close() failed. socketId=' + sid + ' err=' + (e && e.message));
          }
        }, UDP_CLOSE_DEFER_MS);
      } else {
        // CREATE 未到达 / 创建失败
        console.warn('[net-worker] udp close without socket obj, tail packets dropped. socketId=' + p.socketId);
      }
      // 无条件 detach
      detachRingBuffers(s);
      delete sockets[p.socketId];
    }
    postDetachAck('udp', p.socketId);
  },
  [MSG.UDP_SET_TTL](p) {
    const s = sockets[p.socketId];
    if (!s || !s.obj) return;
    try { s.obj.setTTL(p.ttl); } catch (e) {
      console.warn('[net-worker] udp setTTL(' + p.ttl + ') failed. socketId=' + p.socketId + ' err=' + (e && e.message));
    }
  },
  [MSG.UDP_ON](p) { udpAttach(p.socketId, p.key, p.needInfo); },
  [MSG.UDP_OFF](p) { udpDetach(p.socketId, p.key); },
};

function handleAttach(res) {
  const { socketId, kind, sendSab, recvSab, sendCap, recvCap } = res;
  if (isSocketClosed(socketId)) {
    postDetachAck(kind, socketId);
    return;
  }
  let s = sockets[socketId];
  if (!s) {
    s = { obj: null, kind, listeners: new Set(), needInfo: false };
    sockets[socketId] = s;
  }
  s.attachedAt = Date.now();
  s.sendRing = attachRing(sendSab, sendCap);
  s.recvRing = attachRing(recvSab, recvCap);
  if (!s.kind) s.kind = kind;
  s.headBuf = new Uint8Array(HEAD_BUF_SIZE);
  const initSize = (s.kind === 'tcp') ? TCP_DATA_INIT : UDP_DATA_INIT;
  s.dataBuf = new ArrayBuffer(initSize);
  s.dataU8 = new Uint8Array(s.dataBuf);
  s.recvHeadBuf = new Uint8Array(RECV_HEAD_BUF_SIZE);
  ensureTick();
}

// 兜底路径：主线程显式 DETACH。close 路径已改为由 CLOSE 的 ACK 驱动回收，不再发 DETACH。
function handleDetach(res) {
  const s = sockets[res.socketId];
  if (s) {
    if (s.sendRing) {
      if (!s.obj) {
        console.warn('[net-worker] detach before socket created, defer. socketId=' + res.socketId);
        return;
      }
      try {
        drainSendRingAll(res.socketId);
      } catch (e) {
        console.warn('[net-worker] drain before detach failed. socketId=' + res.socketId + ' err=' + (e && e.message));
      }
    }
    detachRingBuffers(s);
  }
  // ACK：worker 已停止读写该 socketId 的 ring，主线程可以安全回收/复用 SAB。
  // DETACH 与 CLOSE 都会 ACK，主线程侧幂等处理。
  postDetachAck(res.kind, res.socketId);
}

function dispatch(cmd) {
  if (!cmd || typeof cmd.type !== 'number') return;
  if (cmd.type === MSG.RINGBUFFER_ATTACH) {
    if (cmd.raw) handleAttach(cmd.raw);
    return;
  }
  if (cmd.type === MSG.RINGBUFFER_DETACH) {
    if (cmd.raw) handleDetach(cmd.raw);
    return;
  }
  const fn = Handlers[cmd.type];
  if (fn) fn(cmd.payload);
}

channel.init((cmd) => {
  if (!cmd) return;
  if (cmd.type === 'INIT_PAYLOAD') return;
  dispatch(cmd);
});

const TICK_MS = 10;
let tickStarted = false;

function tickLoop() {
  const ids = Object.keys(sockets);
  const now = Date.now();
  for (let i = 0; i < ids.length; i++) {
    const id = ids[i];
    const s = sockets[id];
    if (!s) continue;
    if (!s.obj) {
      // CREATE 丢失 / 创建失败：超时仍无 obj → 清理 slot 与 ring，避免泄漏。
      // 同时标记 closed，阻止迟到的 CREATE / ATTACH 复活该 socketId。
      if (s.attachedAt && now - s.attachedAt > PENDING_OBJ_TTL_MS) {
        console.warn('[net-worker] socket obj never created, cleanup. socketId=' + id + ' kind=' + s.kind);
        detachRingBuffers(s);
        delete sockets[id];
        markSocketClosed(id);
        postDetachAck(s.kind, id);
      }
      continue;
    }
    if (s.sendRing) {
      drainSendRing(id);
    }
    if (s.kind === 'tcp' && !s._infoSentToMain && s.needInfo) {
      trySendCachedTcpInfo(id, s);
    }
  }
}

function ensureTick() {
  if (tickStarted) return;
  tickStarted = true;
  setInterval(tickLoop, TICK_MS);
}
