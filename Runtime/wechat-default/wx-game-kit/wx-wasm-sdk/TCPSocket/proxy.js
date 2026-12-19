/* eslint-disable @typescript-eslint/naming-convention */
import { uid } from '../utils';
import netWorker from '../net/net-worker-manager';
import sendRecordPool from '../net/send-record-pool';
import mainImpl from './main';

const MSG = netWorker.MSG;
const OP = netWorker.OP;

function buildAndPushTcpSend(socketId, payloadLen, payloadWriter) {
  const protoHeaderLen = 3;
  const totalLen = protoHeaderLen + payloadLen;
  const u8 = sendRecordPool.borrow(socketId, totalLen);
  u8[0] = OP.SEND_TCP & 0xff;
  u8[1] = (OP.SEND_TCP >>> 8) & 0xff;
  u8[2] = 0;
  if (payloadLen > 0) payloadWriter(u8, protoHeaderLen);
  netWorker.pushSend('tcp', socketId, u8.subarray(0, totalLen));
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

export default {
  WX_CreateTCPSocket() {
    const id = uid();
    netWorker.registerSocket(id, 'tcp');
    netWorker.postQueued(MSG.TCP_CREATE, { socketId: id });
    return id;
  },

  WX_TCPSocketConnect(id, option) {
    netWorker.pushControl('tcp', id, OP.CTRL_TCP_CONNECT, option || {}, MSG.TCP_CONNECT, { socketId: id, option });
  },

  WX_TCPSocketClose(id) {
    netWorker.postQueued(MSG.TCP_CLOSE, { socketId: id });
    netWorker.unregisterSocket(id, { notify: false });
    sendRecordPool.release(id);
  },

  WX_TCPSocketBindWifi(id, option) {
    netWorker.pushControl('tcp', id, OP.CTRL_TCP_BIND_WIFI, option || {}, MSG.TCP_BIND_WIFI, { socketId: id, option });
  },

  WX_TCPSocketWriteString(id, data) {
    if (!data) return;
    const payload = utf8ToBytes(String(data));
    buildAndPushTcpSend(id, payload.length, u8Writer(payload));
  },

  WX_TCPSocketWriteBuffer(id, dataPtr, dataLength) {
    if (dataLength <= 0) return;
    buildAndPushTcpSend(id, dataLength, heapWriter(dataPtr, dataLength));
  },

  WX_TCPSocketOnConnect(id) { netWorker.pushControl('tcp', id, OP.CTRL_TCP_ON, { key: 'onConnect' }, MSG.TCP_ON, { socketId: id, key: 'onConnect' }); },
  WX_TCPSocketOnClose(id) { netWorker.pushControl('tcp', id, OP.CTRL_TCP_ON, { key: 'onClose' }, MSG.TCP_ON, { socketId: id, key: 'onClose' }); },
  WX_TCPSocketOnError(id) { netWorker.pushControl('tcp', id, OP.CTRL_TCP_ON, { key: 'onError' }, MSG.TCP_ON, { socketId: id, key: 'onError' }); },
  WX_TCPSocketOnBindWifi(id) { netWorker.pushControl('tcp', id, OP.CTRL_TCP_ON, { key: 'onBindWifi' }, MSG.TCP_ON, { socketId: id, key: 'onBindWifi' }); },
  WX_TCPSocketOnMessage(id, needInfo) {
    netWorker.setNeedInfo(id, 'tcp', !!needInfo);
    netWorker.pushControl('tcp', id, OP.CTRL_TCP_ON, { key: 'onMessage', needInfo: !!needInfo }, MSG.TCP_ON, { socketId: id, key: 'onMessage', needInfo: !!needInfo });
  },

  WX_TCPSocketOffConnect(id) { netWorker.pushControl('tcp', id, OP.CTRL_TCP_OFF, { key: 'onConnect' }, MSG.TCP_OFF, { socketId: id, key: 'onConnect' }); },
  WX_TCPSocketOffClose(id) { netWorker.pushControl('tcp', id, OP.CTRL_TCP_OFF, { key: 'onClose' }, MSG.TCP_OFF, { socketId: id, key: 'onClose' }); },
  WX_TCPSocketOffError(id) { netWorker.pushControl('tcp', id, OP.CTRL_TCP_OFF, { key: 'onError' }, MSG.TCP_OFF, { socketId: id, key: 'onError' }); },
  WX_TCPSocketOffBindWifi(id) { netWorker.pushControl('tcp', id, OP.CTRL_TCP_OFF, { key: 'onBindWifi' }, MSG.TCP_OFF, { socketId: id, key: 'onBindWifi' }); },
  WX_TCPSocketOffMessage(id) { netWorker.pushControl('tcp', id, OP.CTRL_TCP_OFF, { key: 'onMessage' }, MSG.TCP_OFF, { socketId: id, key: 'onMessage' }); },

  WX_RegisterTCPSocketOnMessageCallback(callback) {
    netWorker.registerTcpOnMessageCallback(callback);
    mainImpl.WX_RegisterTCPSocketOnMessageCallback(callback);
  },
};
