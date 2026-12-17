// 多线程配置：构建期由 WXConvertCore 写入默认值，运行时可 setMultithreadConfig 覆盖。
// 必须早于 wx-wasm-sdk 的 audio/net 模块加载。

(function initMultithreadConfig() {
  if (typeof WXGameKit === 'undefined') {
    console.warn('[multithread-config] WXGameKit not ready, skip init');
    return;
  }

  // 保留已有配置，避免覆盖 setMultithreadConfig 的先行设置
  if (!WXGameKit.multithreadConfig) {
    WXGameKit.multithreadConfig = {
      audio: { enabled: false },
      net: {
        enabled: false,
        tcp: { enabled: false, sabMaxIdle: 3, sendRingBytes: 1048576, recvRingBytes: 1048576 },
        udp: { enabled: false, sabMaxIdle: 3, sendRingBytes: 262144, recvRingBytes: 262144 },
        ws: { enabled: false, sabMaxIdle: 3, sendRingBytes: 524288, recvRingBytes: 524288 },
      },
    };
  }

  // 基础库是否支持标准 Worker，不支持则整体降级主线程
  function isSupportStandardWorker() {
    try {
      if (typeof wx === 'undefined') return false;
      if (!wx.env) return false;
      if (typeof wx.env.isSupportStandardWorker === 'undefined') return false;
      return !!wx.env.isSupportStandardWorker;
    } catch (e) {
      return false;
    }
  }

  WXGameKit.isSupportStandardWorker = isSupportStandardWorker;

  // 不支持标准 Worker 时强制关闭所有开关
  if (!isSupportStandardWorker()) {
    const cfg = WXGameKit.multithreadConfig;
    const hadEnabled = (cfg.audio && cfg.audio.enabled) || (cfg.net && cfg.net.enabled);
    if (cfg.audio) cfg.audio.enabled = false;
    if (cfg.net) {
      cfg.net.enabled = false;
      if (cfg.net.tcp) cfg.net.tcp.enabled = false;
      if (cfg.net.udp) cfg.net.udp.enabled = false;
      if (cfg.net.ws) cfg.net.ws.enabled = false;
    }
    if (hadEnabled) {
      console.warn('[multithread-config] wx.env.isSupportStandardWorker is not supported, all worker switches forced to false (fallback to main thread)');
    }
  }

  function deepAssign(target, source) {
    if (!source || typeof source !== 'object') return target;
    for (const key of Object.keys(source)) {
      const sv = source[key];
      if (sv && typeof sv === 'object' && !Array.isArray(sv)) {
        if (!target[key] || typeof target[key] !== 'object') target[key] = {};
        deepAssign(target[key], sv);
      } else {
        target[key] = sv;
      }
    }
    return target;
  }

  // 运行时覆盖配置（部分覆盖）。只对后续新建实例生效，建议启动前调用。
  if (typeof WXGameKit.setMultithreadConfig !== 'function') {
    WXGameKit.setMultithreadConfig = function (partial) {
      if (!partial || typeof partial !== 'object') return WXGameKit.multithreadConfig;
      deepAssign(WXGameKit.multithreadConfig, partial);
      return WXGameKit.multithreadConfig;
    };
  }
})();
