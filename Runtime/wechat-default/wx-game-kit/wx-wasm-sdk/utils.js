/* eslint-disable no-param-reassign */
import moduleHelper from './module-helper';
import { ResType } from './resType';
import { ResTypeOther } from './resTypeOther';
Object.assign(ResType, ResTypeOther);
function realUid(length = 20, char = true) {
  const soup = `${char ? '' : '!#%()*+,-./:;=?@[]^_`{|}~'}ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789`;
  const soupLength = soup.length;
  const id = [];
  for (let i = 0; i < length; i++) {
    id[i] = soup.charAt(Math.random() * soupLength);
  }
  return id.join('');
}
// 用于调试js代码
const isDebug = false;
const identifierCache = [];
const clearIdTicker = {};
const tempCacheObj = {};
const typeMap = {
  array: [],
  arrayBuffer: [],
  string: '',
  number: 0,
  long: 0,
  bool: false,
  object: {},
}; // 类型默认值映射
const interfaceTypeMap = {
  array: 'object',
  arrayBuffer: 'object',
  string: 'string',
  number: 'number',
  bool: 'boolean',
  object: 'object',
};

const dropInt64ToNumber = true;


const warnedFields = {};
function warnDropField(type, key, value, reason) {
  const tag = `${type}.${key}`;
  if (warnedFields[tag]) {
    return;
  }
  warnedFields[tag] = true;
  let valueText;
  try {
    valueText = JSON.stringify(value);
  }
  catch (e) {
    valueText = `${value}`;
  }
  console.warn(`[WXSDK] 已丢弃字段 ${tag}：${reason}，实际值 ${valueText}（${typeof value}）`);
}

function parseBool(value) {
  if (typeof value === 'boolean') {
    return value;
  }
  if (typeof value === 'number') {
    return value !== 0;
  }
  if (typeof value === 'string') {
    const text = value.trim().toLowerCase();
    if (text === 'true' || text === '1') {
      return true;
    }
    if (text === 'false' || text === '0' || text === '') {
      return false;
    }
  }
  return undefined;
}

/**
 * C# 侧 long 只接受整数，浮点和科学计数法都会让 LitJson 抛异常
 * 返回 undefined 表示无法转换
 */
function parseLong(value) {
  let num;
  if (typeof value === 'number') {
    num = value;
  } else if (typeof value === 'string' && value.trim() !== '') {
    num = Number(value);
  } else {
    return undefined;
  }
  // 超出 JS 安全整数范围的值精度已经不可信，不下发
  if (!Number.isFinite(num) || Math.abs(num) > 9007199254740991) {
    return undefined;
  }
  return Math.trunc(num);
}

/**
 * C# 侧 number 是 double，NaN/Infinity 会被序列化成 null，非可空类型会抛异常
 * 返回 undefined 表示无法转换
 */
function parseNumber(value) {
  let num;
  if (typeof value === 'number') {
    num = value;
  } else if (typeof value === 'string' && value.trim() !== '') {
    num = Number(value);
  } else {
    return undefined;
  }
  return Number.isFinite(num) ? num : undefined;
}

/**
 * C# 侧 IAnyObject 映射成 Dictionary<string, string>，值只能是字符串或 null，
 * 数字/布尔/对象都会让 LitJson 抛异常
 */
function stringifyDictValues(dict) {
  Object.keys(dict).forEach((key) => {
    if (dict[key] === null || typeof dict[key] === 'undefined') {
      delete dict[key];
    } else if (typeof dict[key] === 'object') {
      dict[key] = JSON.stringify(dict[key]);
    } else if (typeof dict[key] !== 'string') {
      dict[key] = `${dict[key]}`;
    }
  });
  return dict;
}

export const uid = () => realUid(20, true);
export function formatIdentifier(identifier, eventType, changed) {
  if (changed && clearIdTicker[identifier]) {
    clearTimeout(clearIdTicker[identifier]);
    delete clearIdTicker[identifier];
  }
  let id = identifierCache.indexOf(identifier);
  if (id <= -1) {
    for (let key = 0; key < identifierCache.length; key++) {
      if (identifierCache[key] === null) {
        identifierCache[key] = identifier;
        id = key;
        break;
      }
    }
  }
  if (id <= -1) {
    identifierCache.push(identifier);
    id = identifierCache.length - 1;
  }
  if (changed && (eventType === 'touchend' || eventType === 'touchcancel')) {
    clearIdTicker[identifier] = setTimeout(() => {
      identifierCache[id] = null;
      delete clearIdTicker[identifier];
    }, 50);
  }
  return id;
}
export function formatTouchEvent(v, type, changed) {
  return {
    clientX: v.clientX * window.devicePixelRatio,
    clientY: (window.innerHeight - v.clientY) * window.devicePixelRatio,
    force: v.force,
    identifier: formatIdentifier(v.identifier, type, changed),
    pageX: v.pageX * window.devicePixelRatio,
    pageY: (window.innerHeight - v.pageY) * window.devicePixelRatio,
  };
}
export function formatResponse(type, data, id) {
  if (!data) {
    data = {};
  }
  if (typeof data !== 'object') {
    return {};
  }
  const conf = ResType[type];
  if (!conf) {
    return data;
  }

  Object.keys(conf).forEach((key) => {
    const target = conf[key];
    const value = data[key];

    
    if (value === null || typeof value === 'undefined') {
      if (typeof typeMap[target] === 'undefined') {
        if (target.indexOf('[]') > -1) {
          data[key] = [];
        }
        else {
          data[key] = {};
          if (ResType[target]) {
            formatResponse(target, data[key]);
          }
        }
      }
      else {
        data[key] = typeMap[target];
      }
      return;
    }

    
    if (target === 'long') {
      const num = parseLong(value);
      if (typeof num === 'undefined') {
        delete data[key];
        warnDropField(type, key, value, '无法转换成整数');
      }
      else {
        data[key] = num;
      }
      return;
    }

    
    if (target === 'number') {
      const num = parseNumber(value);
      if (typeof num === 'undefined') {
        delete data[key];
        warnDropField(type, key, value, '无法转换成数值');
        return;
      }
      if (dropInt64ToNumber && Number.isInteger(num) && (num > 2147483647 || num < -2147483648)) {
        delete data[key];
        warnDropField(type, key, value, 'int64 无法下发到 double 字段');
        return;
      }
      data[key] = num;
      return;
    }

    
    if (target === 'bool') {
      const bool = parseBool(value);
      if (typeof bool === 'undefined') {
        delete data[key];
        warnDropField(type, key, value, '无法转换成布尔值');
      }
      else {
        data[key] = bool;
      }
      return;
    }

    
    if (target === 'string') {
      if (typeof value === 'number' || typeof value === 'boolean') {
        data[key] = `${value}`;
      }
      else if (typeof value === 'object') {
        data[key] = JSON.stringify(value);
      }
      return;
    }

    
    if (target === 'arrayBuffer') {
      if (id && value instanceof ArrayBuffer) {
        cacheArrayBuffer(id, value);
        data.arrayBufferLength = value.byteLength;
        data[key] = [];
      }
      else if (value instanceof ArrayBuffer) {
        data[key] = Array.from(new Uint8Array(value));
      }
      else {
        data[key] = [];
      }
      return;
    }

    
    if (target === 'object') {
      if (typeof value !== 'object') {
        delete data[key];
        warnDropField(type, key, value, '无法转换成字典');
        return;
      }
      data[key] = stringifyDictValues(value);
      return;
    }

    
    const array = target.match(/(.+)\[\]/);
    if (array) {
      const itemType = array[1];
      if (!Array.isArray(value)) {
        delete data[key];
        warnDropField(type, key, value, `无法转换成 ${target}`);
        return;
      }
      const items = [];
      for (const item of value) {
        if (itemType === 'string') {
          if (item === null || typeof item === 'undefined') {
            items.push('');
          }
          else if (typeof item === 'object') {
            items.push(JSON.stringify(item));
          }
          else {
            items.push(`${item}`);
          }
        }
        else if (itemType === 'number') {
          const num = parseNumber(item);
          if (typeof num === 'undefined'
            || (dropInt64ToNumber && Number.isInteger(num) && (num > 2147483647 || num < -2147483648))) {
            delete data[key];
            warnDropField(type, key, value, `${target} 中存在无法下发的元素`);
            return;
          }
          items.push(num);
        }
        else if (itemType === 'bool') {
          const bool = parseBool(item);
          if (typeof bool === 'undefined') {
            delete data[key];
            warnDropField(type, key, value, `${target} 中存在无法下发的元素`);
            return;
          }
          items.push(bool);
        }
        else if (ResType[itemType]) {
          if (typeof item !== 'object' || item === null) {
            delete data[key];
            warnDropField(type, key, value, `${target} 的声明是对象，实际不是`);
            return;
          }
          formatResponse(itemType, item);
          items.push(item);
        }
        else {
          
          if (typeof item !== 'object' || item === null) {
            delete data[key];
            warnDropField(type, key, value, `${target} 的声明是对象，实际不是`);
            return;
          }
          items.push(stringifyDictValues(item));
        }
      }
      data[key] = items;
      return;
    }

    
    if (ResType[target]) {
      if (typeof value !== 'object') {
        delete data[key];
        warnDropField(type, key, value, `无法转换成 ${target}`);
        return;
      }
      formatResponse(target, value);
    }
    
  });

  if (conf.anyKeyWord) {
    return data;
  }

  Object.keys(data).forEach((key) => {
    if (typeof conf[key] === 'undefined') {
      delete data[key];
    }
    else {
      const getType = interfaceTypeMap[conf[key]];
      if (getType && getType !== typeof data[key]) {
        data[key] = typeMap[conf[key]];
      }
    }
  });
  if ((type === 'SystemInfo' || type === 'WindowInfo') && data.pixelRatio) {
    data.pixelRatio = window.devicePixelRatio;
  }
  return data;
}
export function formatJsonStr(str, type) {
  if (!str) {
    return {};
  }
  if (type === 'string|arrayBuffer') {
    return convertBase64ToData(str);
  }
  try {
    const data = JSON.parse(str);
    Object.keys(data).forEach((v) => {
      if (data[v] === null) {
        delete data[v];
      }
    });
    if (type) {
      const conf = ResType[type];
      if (!conf) {
        return data;
      }
      Object.keys(conf).forEach((key) => {
        if (data[key]) {
          if (conf[key] === 'arrayBuffer') {
            data[key] = new Uint8Array(data[key]).buffer;
          }
          else if (conf[key] === 'string|arrayBuffer') {
            data[key] = convertBase64ToData(data[key]);
          }
        }
      });
    }
    return data;
  }
  catch (e) {
    return str;
  }
}
function isBase64(str) {
  const base64Pattern = /^(?:[A-Za-z0-9+/]{4})*(?:[A-Za-z0-9+/]{2}==|[A-Za-z0-9+/]{3}=)?$/;
  return base64Pattern.test(str);
}
function base64ToArrayBuffer(base64) {
  const binaryString = atob(base64);
  const len = binaryString.length;
  const bytes = new Uint8Array(len);
  for (let i = 0; i < len; i++) {
    bytes[i] = binaryString.charCodeAt(i);
  }
  return bytes.buffer;
}
function convertBase64ToData(input) {
  if (isBase64(input)) {
    return base64ToArrayBuffer(input);
  }
  return input;
}
export function cacheArrayBuffer(callbackId, data) {
  if (!callbackId || !data) {
    return;
  }
  tempCacheObj[callbackId] = data;
}
export function setArrayBuffer(buffer, offset, callbackId) {
  buffer.set(new Uint8Array(tempCacheObj[callbackId]), offset);
  delete tempCacheObj[callbackId];
}
export function getListObject(list, name) {
  return (id) => {
    if (!list) {
      list = {};
    }
    const obj = list[id];
    if (!obj) {
      console.error(`${name} 不存在:`, id);
    }
    return obj;
  };
}
export function onEventCallback(list, eventName, id, callbackId) {
  if (!list[id]) {
    list[id] = [];
  }
  const callback = (res) => {
    const resStr = JSON.stringify({
      callbackId: callbackId || id,
      res: JSON.stringify(res),
    });
    moduleHelper.send(eventName, resStr);
  };
  list[id].push(callback);
  return callback;
}
export function offEventCallback(list, callback, id) {
  if (!list || !list[id]) {
    return;
  }
  list[id].forEach(callback);
  delete list[id];
}
function allocateAndSet(byteArray) {
  const ptr = WXGameKit.loader.module._malloc(byteArray.length);
  WXGameKit.loader.module.HEAPU8.set(byteArray, ptr);
  return ptr;
}

function convertNumberToPointer(num, ArrayType = Float64Array) {
  const byteArray = numberToUint8Array(num, ArrayType);
  return allocateAndSet(byteArray);
}
function convertArrayBufferToPointer(arrayBuffer) {
  const byteArray = new Uint8Array(arrayBuffer);
  return allocateAndSet(byteArray);
}
function convertStringToPointer(str) {
  const byteArray = WXGameKit.loader.module.lengthBytesUTF8(str) + 1;
  const ptr = WXGameKit.loader.module._malloc(byteArray);
  WXGameKit.loader.module.stringToUTF8(str, ptr, byteArray);
  return ptr;
}
export function convertDataToPointer(data) {
  if (typeof data === 'number') {
    return convertNumberToPointer(data);
  }
  if (typeof data === 'string') {
    return convertStringToPointer(data);
  }
  if (data instanceof ArrayBuffer || typeof data === 'object') {
    return convertArrayBufferToPointer(data);
  }
  return 0;
}

function numberToUint8Array(num, ArrayType = Float64Array) {
  return new Uint8Array(new ArrayType([num]).buffer);
}
function stringToUint8ArrayWithLength(str) {
  const strPtr = convertStringToPointer(str);
  const strBytesLength = WXGameKit.loader.module.lengthBytesUTF8(str);
  const strBytes = new Uint8Array(WXGameKit.loader.module.HEAPU8.buffer, strPtr, strBytesLength);
  const lengthBytes = new Uint8Array(4);
  new DataView(lengthBytes.buffer).setUint32(0, strBytes.length, true);
  const result = new Uint8Array(4 + strBytes.length);
  result.set(lengthBytes);
  result.set(strBytes, 4);
  WXGameKit.loader.module._free(strPtr);
  return result;
}
function createUint8ArrayFromByteArrays(byteArrays) {
  const totalLength = byteArrays.reduce((sum, byteArray) => sum + byteArray.length, 0);
  const result = new Uint8Array(totalLength);
  let offset = 0;
  byteArrays.forEach((byteArray) => {
    result.set(byteArray, offset);
    offset += byteArray.length;
  });
  return result;
}

function touchToUint8Array(touch) {
  return createUint8ArrayFromByteArrays([
    numberToUint8Array(touch.clientX, Float32Array),
    numberToUint8Array(touch.clientY, Float32Array),
    numberToUint8Array(touch.force),
    numberToUint8Array(touch.identifier, Uint32Array),
    numberToUint8Array(touch.pageX, Float32Array),
    numberToUint8Array(touch.pageY, Float32Array),
  ]);
}
function touchesToUint8Array(touches) {
  return createUint8ArrayFromByteArrays(touches.map(touchToUint8Array));
}
function onTouchStartListenerResultToUint8Array(result) {
  return createUint8ArrayFromByteArrays([
    touchesToUint8Array(result.touches),
    touchesToUint8Array(result.changedTouches),
    numberToUint8Array(result.timeStamp, Uint32Array),
  ]);
}
export function convertOnTouchStartListenerResultToPointer(result) {
  return allocateAndSet(onTouchStartListenerResultToUint8Array(result));
}

function infoToUint8Array(info) {
  return createUint8ArrayFromByteArrays([
    stringToUint8ArrayWithLength(info.address),
    stringToUint8ArrayWithLength(info.family),
    numberToUint8Array(info.port, Uint32Array)
  ]);
}
export function convertInfoToPointer(info) {
  return allocateAndSet(infoToUint8Array(info));
}
export function stringifyRes(obj) {
  if (!obj) {
    return '{}';
  }
  return JSON.stringify(obj);
}
export function getDefaultData(canvas, conf) {
  const config = formatJsonStr(conf);
  if (typeof config.x === 'undefined') {
    config.x = 0;
  }
  if (typeof config.y === 'undefined') {
    config.y = 0;
  }
  if (typeof config.width === 'undefined' || config.width === 0) {
    config.width = canvas.width;
  }
  if (typeof config.height === 'undefined' || config.height === 0) {
    config.height = canvas.height;
  }
  if (typeof config.destWidth === 'undefined' || config.destWidth === 0) {
    config.destWidth = canvas.width;
  }
  if (typeof config.destHeight === 'undefined' || config.destHeight === 0) {
    config.destHeight = canvas.height;
  }
  return config;
}
export function debugLog(...args) {
  if (isDebug) {
    console.log('[debug]', ...args);
  }
}
export function heapBufferSlice(heap, offset, length) {
  if (heap.buffer.constructor.name === 'SharedArrayBuffer') {
    return new Uint8Array(heap.subarray(offset, offset + length)).buffer;
  }
  return heap.buffer.slice(offset, offset + length);
}
