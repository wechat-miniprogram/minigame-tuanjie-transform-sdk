/* eslint-disable @typescript-eslint/naming-convention */
import { uid } from '../utils';
import netWorker from '../net/net-worker-manager';
import sendRecordPool from '../net/send-record-pool';
import mainImpl from './main';

const MSG = netWorker.MSG;
const OP = netWorker.OP;

const MAX_UDP_ADDR_LEN = 240;

function parseOption(param) {
  if (!param) return {};
  if (typeof param === 'string') {
    try { return JSON.parse(param); } catch (e) { return {}; }
  }
  if (typeof param === 'object') return param;
  return {};
}

function utf8ToBytes(str) {
  const Module = (typeof WXGameKit !== 'undefined' && WXGameKit.loader && WXGameKit.loader.module) || null;
  if (Module && typeof Module.lengthBytesUTF8 === 'function') {
    const len = Module.lengthBytesUTF8(str);
    const ptr = Module._malloc(len + 1);
    Module.stringToUTF8(str, ptr, len + 1);
    const bytes = new Uint8Array(len);
    bytes.set(Module.HEAPU8.subarray(ptr, ptr + len));
    Module._free(ptr);
    return bytes;
  }
  const bytes = new Uint8Array(str.length * 4);
  let pos = 0;
  for (let i = 0; i < str.length; i++) {
    let cp = str.charCodeAt(i);
    
    if (cp >= 0xD800 && cp <= 0xDBFF && i + 1 < str.length) {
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

function buildAndPushUdpSend(socketId, opt, useWrite, payloadLen, payloadWriter) {
  const addrStr = (opt && opt.address) ? String(opt.address) : '';
  const port = ((opt && opt.port) | 0) & 0xffff;
  const useWriteFlag = useWrite ? 1 : 0;
  const setBroadcast = (opt && opt.setBroadcast) ? 1 : 0;
  const sendOffset = ((opt && opt.offset) | 0) >>> 0;
  const sendLength = (opt && opt.length != null) ? ((opt.length | 0) >>> 0) : (payloadLen >>> 0);
  if (addrStr.length > MAX_UDP_ADDR_LEN) {
    console.error('[UDPSocket] address too long, dropped. len=' + addrStr.length + ' max=' + MAX_UDP_ADDR_LEN);
    return;
  }
  const addrLen = addrStr.length;
  const headLen = 13 + addrLen;
  const protoHeaderLen = 3 + headLen;
  const totalLen = protoHeaderLen + payloadLen;
  const u8 = sendRecordPool.borrow(socketId, totalLen);
  u8[0] = OP.SEND_UDP_WITH_INFO & 0xff;
  u8[1] = (OP.SEND_UDP_WITH_INFO >>> 8) & 0xff;
  u8[2] = headLen & 0xff;
  u8[3] = useWriteFlag;
  u8[4] = port & 0xff;
  u8[5] = (port >>> 8) & 0xff;
  u8[6] = setBroadcast;
  u8[7] = sendOffset & 0xff;
  u8[8] = (sendOffset >>> 8) & 0xff;
  u8[9] = (sendOffset >>> 16) & 0xff;
  u8[10] = (sendOffset >>> 24) & 0xff;
  u8[11] = sendLength & 0xff;
  u8[12] = (sendLength >>> 8) & 0xff;
  u8[13] = (sendLength >>> 16) & 0xff;
  u8[14] = (sendLength >>> 24) & 0xff;
  u8[15] = addrLen;
  for (let i = 0; i < addrLen; i++) u8[16 + i] = addrStr.charCodeAt(i) & 0xff;
  if (payloadLen > 0) payloadWriter(u8, protoHeaderLen);
  netWorker.pushSend('udp', socketId, u8.subarray(0, totalLen));
}

function u8Writer(src) {
  return function (u8, payloadOffset) {
    u8.set(src, payloadOffset);
  };
}

function heapWriter(dataPtr, dataLength) {
  return function (u8, payloadOffset) {
    const Module = (typeof WXGameKit !== 'undefined' && WXGameKit.loader && WXGameKit.loader.module) || null;
    if (!Module || !Module.HEAPU8) return;
    u8.set(Module.HEAPU8.subarray(dataPtr, dataPtr + dataLength), payloadOffset);
  };
}

function normalizeSendOpt(opt, payloadLen) {
  return {
    address: opt && opt.address,
    port: opt && opt.port,
    setBroadcast: opt && opt.setBroadcast,
    offset: 0,
    length: payloadLen,
  };
}

function resolveSubRange(dataLength, opt) {
  const offset = opt && opt.offset != null ? (opt.offset | 0) : 0;
  const length = opt && opt.length != null ? (opt.length | 0) : (dataLength - offset);
  return { offset, length };
}

export default {
  WX_CreateUDPSocket() {
    const id = uid();
    netWorker.registerSocket(id, 'udp');
    netWorker.postQueued(MSG.UDP_CREATE, { socketId: id });
    return id;
  },

  WX_UDPSocketClose(id) {
    netWorker.postQueued(MSG.UDP_CLOSE, { socketId: id });
    netWorker.unregisterSocket(id, { notify: false });
    sendRecordPool.release(id);
  },

  WX_UDPSocketConnect(id, option) {
    netWorker.pushControl('udp', id, OP.CTRL_UDP_CONNECT, option || {}, MSG.UDP_CONNECT, { socketId: id, option });
  },

  WX_UDPSocketBind(id, param) {
    const opt = parseOption(param);
    netWorker.pushControl('udp', id, OP.CTRL_UDP_BIND, { port: opt.port }, MSG.UDP_BIND, { socketId: id, port: opt.port });
    
    
    
    
    
    
    
    
    
    
    return 0;
  },

  WX_UDPSocketSetTTL(id, ttl) {
    netWorker.pushControl('udp', id, OP.CTRL_UDP_SET_TTL, { ttl }, MSG.UDP_SET_TTL, { socketId: id, ttl });
  },

  WX_UDPSocketSendString(id, data, param) {
    if (!data) return;
    const payload = utf8ToBytes(String(data));
    const opt = parseOption(param);
    buildAndPushUdpSend(id, normalizeSendOpt(opt, payload.length), false, payload.length, u8Writer(payload));
  },

  WX_UDPSocketSendBuffer(id, dataPtr, dataLength, param) {
    if (dataLength <= 0) return;
    const opt = parseOption(param);
    const range = resolveSubRange(dataLength, opt);
    buildAndPushUdpSend(id, {
      address: opt.address,
      port: opt.port,
      setBroadcast: opt.setBroadcast,
      offset: 0,
      length: range.length,
    }, false, range.length, heapWriter(dataPtr + range.offset, range.length));
  },

  WX_UDPSocketWriteString(id, data, param) {
    if (!data) return;
    const payload = utf8ToBytes(String(data));
    const opt = parseOption(param);
    buildAndPushUdpSend(id, normalizeSendOpt(opt, payload.length), true, payload.length, u8Writer(payload));
  },

  WX_UDPSocketWriteBuffer(id, dataPtr, dataLength, param) {
    if (dataLength <= 0) return;
    const opt = parseOption(param);
    const range = resolveSubRange(dataLength, opt);
    buildAndPushUdpSend(id, {
      address: opt.address,
      port: opt.port,
      setBroadcast: opt.setBroadcast,
      offset: 0,
      length: range.length,
    }, true, range.length, heapWriter(dataPtr + range.offset, range.length));
  },

  WX_UDPSocketOnClose(id) { netWorker.pushControl('udp', id, OP.CTRL_UDP_ON, { key: 'onClose' }, MSG.UDP_ON, { socketId: id, key: 'onClose' }); },
  WX_UDPSocketOnError(id) { netWorker.pushControl('udp', id, OP.CTRL_UDP_ON, { key: 'onError' }, MSG.UDP_ON, { socketId: id, key: 'onError' }); },
  WX_UDPSocketOnListening(id) { netWorker.pushControl('udp', id, OP.CTRL_UDP_ON, { key: 'onListening' }, MSG.UDP_ON, { socketId: id, key: 'onListening' }); },
  WX_UDPSocketOnMessage(id, needInfo) {
    netWorker.setNeedInfo(id, 'udp', !!needInfo);
    netWorker.pushControl('udp', id, OP.CTRL_UDP_ON, { key: 'onMessage', needInfo: !!needInfo }, MSG.UDP_ON, { socketId: id, key: 'onMessage', needInfo: !!needInfo });
  },

  WX_UDPSocketOffClose(id) { netWorker.pushControl('udp', id, OP.CTRL_UDP_OFF, { key: 'onClose' }, MSG.UDP_OFF, { socketId: id, key: 'onClose' }); },
  WX_UDPSocketOffError(id) { netWorker.pushControl('udp', id, OP.CTRL_UDP_OFF, { key: 'onError' }, MSG.UDP_OFF, { socketId: id, key: 'onError' }); },
  WX_UDPSocketOffListening(id) { netWorker.pushControl('udp', id, OP.CTRL_UDP_OFF, { key: 'onListening' }, MSG.UDP_OFF, { socketId: id, key: 'onListening' }); },
  WX_UDPSocketOffMessage(id) { netWorker.pushControl('udp', id, OP.CTRL_UDP_OFF, { key: 'onMessage' }, MSG.UDP_OFF, { socketId: id, key: 'onMessage' }); },

  WX_RegisterUDPSocketOnMessageCallback(callback) {
    netWorker.registerUdpOnMessageCallback(callback);
    
    mainImpl.WX_RegisterUDPSocketOnMessageCallback(callback);
  },
  WX_RegisterUDPSocketOnMessageCallbackV2(callback) {
    netWorker.registerUdpOnMessageCallbackV2(callback);
    
    mainImpl.WX_RegisterUDPSocketOnMessageCallbackV2(callback);
  },
};
