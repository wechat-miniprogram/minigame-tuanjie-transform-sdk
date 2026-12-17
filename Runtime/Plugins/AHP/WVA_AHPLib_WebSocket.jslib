// WebSocket AHP jslib（不被 Emscripten 链接）
//
// 由 transpiler 注入 game.js 的 bizFunctions

var WVA_AHPLib_WebSocket_AHP = {
  // 发起 WebSocket 连接
  biz_ws_connect: function (cb, socketId, url, headerJson, protocolsCsv, extraJson) {
    var host = (typeof GameGlobal !== 'undefined' && GameGlobal.WXAhpKit && GameGlobal.WXAhpKit.wsHost) || null;
    if (!host || typeof host.connect !== 'function') {
      console.warn('[WVA_WS] WXAhpKit.wsHost.connect not mounted; ensure ahp instance was created before opening a socket.');
      return;
    }
    host.connect(cb, socketId, url, headerJson, protocolsCsv, extraJson);
  },

  // 发送数据
  biz_ws_send: function (socketId, bodyType, body) {
    var host = (typeof GameGlobal !== 'undefined' && GameGlobal.WXAhpKit && GameGlobal.WXAhpKit.wsHost) || null;
    if (host && typeof host.send === 'function') {
      host.send(socketId, bodyType, body);
    }
  },

  // 主动关闭连接
  biz_ws_close: function (socketId, code, reason) {
    var host = (typeof GameGlobal !== 'undefined' && GameGlobal.WXAhpKit && GameGlobal.WXAhpKit.wsHost) || null;
    if (host && typeof host.close === 'function') {
      host.close(socketId, typeof code === 'number' ? code : parseInt(code || '1000', 10) || 1000, reason);
    }
  },
};

mergeInto(LibraryManager.library, WVA_AHPLib_WebSocket_AHP);
