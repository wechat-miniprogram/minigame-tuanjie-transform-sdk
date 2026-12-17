// UnityWebRequest AHP jslib（不被 Emscripten 链接）
//
// 由 transpiler 注入 game.js 的 bizFunctions

var WVA_AHPLib_UnityWebRequest_AHP = {
  // 发起 HTTP 请求
  biz_uwr_send: function (cb, reqId, url, method, headerJson, bodyB64,
    responseType, timeoutMs, useDownloadFile) {
    var host = (typeof GameGlobal !== 'undefined' && GameGlobal.WXAhpKit && GameGlobal.WXAhpKit.uwrHost) || null;
    if (!host || typeof host.send !== 'function') {
      console.warn('[WVA_UWR] WXAhpKit.uwrHost.send not mounted; ensure ahp instance was created before requests.');
      return;
    }
    host.send(cb, reqId, url, method, headerJson, bodyB64,
      responseType, timeoutMs, useDownloadFile);
  },

  // 取消进行中请求
  biz_uwr_abort: function (reqId) {
    var host = (typeof GameGlobal !== 'undefined' && GameGlobal.WXAhpKit && GameGlobal.WXAhpKit.uwrHost) || null;
    if (host && typeof host.abort === 'function') {
      host.abort(reqId);
    }
  },
};

mergeInto(LibraryManager.library, WVA_AHPLib_UnityWebRequest_AHP);
