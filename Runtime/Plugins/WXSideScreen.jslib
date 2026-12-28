// PC 微信小游戏侧屏桥接（wxweb/design#13422）
// 所有能力走 wx.createSideScreen() 实例；jslib 只做纹理下标→WebGLTexture 与事件出参转换。
// GL / HEAPF32 / stringToUTF8 是 Emscripten 模块作用域变量，只有 jslib 能拿到。
//
// 本构建链不保留 jslib 顶层函数/变量，也不注入 $ 库符号：状态与 helper 挂在 window
// 全局对象上，由 WX_SideScreen_Create 懒初始化，导出函数统一从该对象取用。
// 事件由实例订阅后入队，C# 每帧轮询取出；IL2CPP 下 delegate 不能封送为 JS 回调。
// bindRenderTexture 首次调用内部完成 SideCanvas 创建，默认 inline，需游戏主动 Open/Show 展开。

var WXSideScreenLibrary = {

  // 能力探测：wx.env.isSupportSideScreen 是基础库在 WXConfig.onReady 时算好的权威能力位
  // （PC 看 NativeGlobal.splitScreen 桥，iOS 调试链路恒 true）；createSideScreen 全平台无条件挂载，
  // 第二项仅兼容没有该 API 的极老基础库。
  WX_SideScreen_IsSupported: function () {
    return (typeof wx !== 'undefined' &&
      !!wx.env && wx.env.isSupportSideScreen === true &&
      typeof wx.createSideScreen === 'function') ? 1 : 0;
  },

  // 创建实例（一次性）并懒初始化共享状态；w/h 为 RT 像素尺寸，供后续 bind 传 options
  WX_SideScreen_Create: function (w, h) {
    var S = window.__wxSideScreenState;
    if (!S) {
      S = {
        ss: null,
        rt: { width: 0, height: 0 },
        queue: [],
        keyQueue: [],
        ready: null,
        bound: false,

        enqueue: function (type, a, b, c, d) {
          var item = [type, a, b, c, d];
          var q = S.queue;
          // 连续 touchMove / hover 合并，避免高频事件撑爆队列
          if ((type === 1 || type === 6) && q.length > 0 && q[q.length - 1][0] === type) {
            q[q.length - 1] = item;
            return;
          }
          if (q.length >= 24) {
            var dropped = q.shift();
            if (dropped && (dropped[0] === 7 || dropped[0] === 8)) S.keyQueue.shift();
          }
          q.push(item);
        },

        enqueueKey: function (type, e) {
          S.keyQueue.push({ key: e.key || '', code: e.code || '' });
          S.enqueue(type, 0, 0, 0, 0);
        },

        get: function () {
          if (S.ss) return S.ss;
          if (!(typeof wx !== 'undefined' &&
            !!wx.env && wx.env.isSupportSideScreen === true &&
            typeof wx.createSideScreen === 'function')) return null;
          try {
            var ss = wx.createSideScreen();
            ss.on('touchStart', function (e) { S.enqueue(0, e.x, e.y, 0, 0); });
            ss.on('touchMove', function (e) { S.enqueue(1, e.x, e.y, 0, 0); });
            ss.on('touchEnd', function (e) { S.enqueue(2, e.x, e.y, 0, 0); });
            ss.on('sizeChange', function (e) { S.enqueue(3, e.width, e.height, 0, 0); });
            ss.on('modeChange', function (e) { S.enqueue(4, e.mode === 'external' ? 1 : 0, 0, 0, 0); });
            ss.on('wheel', function (e) { S.enqueue(5, e.x, e.y, e.deltaX, e.deltaY); });
            ss.on('hover', function (e) { S.enqueue(6, e.x, e.y, 0, 0); });
            ss.on('keyDown', function (e) { S.enqueueKey(7, e); });
            ss.on('keyUp', function (e) { S.enqueueKey(8, e); });
            S.ss = ss;
            return ss;
          } catch (e) {
            console.error('[WXSideScreen] createSideScreen failed:', e);
            return null;
          }
        },

        reset: function () {
          try {
            if (S.ss) S.ss.destroy();
          } catch (e) {
            console.error('[WXSideScreen] destroy failed:', e);
          }
          S.ss = null;
          S.ready = null;
          S.bound = false;
          S.queue.length = 0;
          S.keyQueue.length = 0;
        },
      };
      window.__wxSideScreenState = S;
    }
    var ss = S.get();
    if (!ss) {
      console.warn('[WXSideScreen] wx.createSideScreen 不可用：需要 PC 端基础库（wxweb/design#13422）');
      return;
    }
    S.rt.width = w;
    S.rt.height = h;
    S.ready = Promise.resolve();
  },

  // 读取平台建议 RT 尺寸写入 int[2]：width、height；实例未创建返回 0
  WX_SideScreen_GetSize: function (outPtr) {
    var S = window.__wxSideScreenState;
    if (!S || !S.ss) return 0;
    var w = S.ss.width | 0;
    var h = S.ss.height | 0;
    if (w <= 0 || h <= 0) return 0;
    HEAP32[outPtr >> 2] = w;
    HEAP32[(outPtr + 4) >> 2] = h;
    return 1;
  },

  // 换尺寸档：实例 resize 会清空纹理绑定，C# 侧随后重新 bind
  WX_SideScreen_Resize: function (w, h) {
    var S = window.__wxSideScreenState;
    if (!S || !S.ss) return;
    S.rt.width = w;
    S.rt.height = h;
    // 首次 bind 前基础库拒绝 resize，仅更新待 bind 尺寸
    if (!S.bound) return;
    var ss = S.ss;
    S.ready = Promise.resolve(S.ready)
      .then(function () { return ss.resize(w, h); })
      .catch(function (e) { console.error('[WXSideScreen] resize failed:', e); });
  },

  // 绑定引擎 RT 纹理。texId = Emscripten GL.textures 下标（GetNativeTexturePtr 的返回值）
  WX_SideScreen_Bind: function (texId, flipY, premultipliedAlpha, opaque, clearOnUnbind) {
    var S = window.__wxSideScreenState;
    if (!S || !S.ss) return;
    var tex = GL.textures[texId];
    if (!tex) {
      console.error('[WXSideScreen] GL.textures[' + texId + '] 不存在');
      return;
    }
    var ss = S.ss;
    var bindWidth = S.rt.width;
    var bindHeight = S.rt.height;
    S.ready = Promise.resolve(S.ready)
      .then(function () {
        return ss.bindRenderTexture(tex, {
          width: bindWidth,
          height: bindHeight,
          // 显式传全四个属性：flipY 缺省 true，兼容旧基础库 false 缺省
          attributes: {
            flipY: flipY !== 0,
            premultipliedAlpha: premultipliedAlpha === 1,
            opaque: opaque === 1,
            clearOnUnbind: clearOnUnbind === 1,
          },
        });
      })
      .then(function () {
        S.bound = true;
      })
      .catch(function (e) { console.error('[WXSideScreen] bind failed:', e); });
  },

  // 展开副屏：排到 bind 之后执行，保证同步紧跟 Bind 调用也能生效
  WX_SideScreen_Show: function () {
    var S = window.__wxSideScreenState;
    if (!S || !S.ss) return;
    var ss = S.ss;
    S.ready = Promise.resolve(S.ready)
      .then(function () {
        // 旧基础库无 show/hide，且未绑定成功时基础库会 no-op
        if (S.bound && typeof ss.show === 'function') ss.show();
      })
      .catch(function (e) { console.error('[WXSideScreen] show failed:', e); });
  },

  WX_SideScreen_Hide: function () {
    var S = window.__wxSideScreenState;
    if (!S || !S.ss) return;
    var ss = S.ss;
    S.ready = Promise.resolve(S.ready)
      .then(function () {
        if (S.bound && typeof ss.hide === 'function') ss.hide();
      })
      .catch(function (e) { console.error('[WXSideScreen] hide failed:', e); });
  },

  // 停拷但保留最后一帧
  WX_SideScreen_Unbind: function () {
    var S = window.__wxSideScreenState;
    if (S && S.ss && S.ss.unbind) S.ss.unbind();
  },

  WX_SideScreen_Destroy: function () {
    var S = window.__wxSideScreenState;
    if (S) S.reset();
  },

  // 出队一条写入 float[5]：[type, a, b, c, d]；0/1/2=touch，3=size，4=mode，5=wheel，6=hover，7/8=keyDown/keyUp
  WX_SideScreen_PollEvent: function (outPtr) {
    var S = window.__wxSideScreenState;
    if (!S) return 0;
    var item = S.queue.shift();
    if (!item) return 0;
    for (var i = 0; i < 5; i++) HEAPF32[(outPtr + i * 4) >> 2] = item[i];
    return 1;
  },

  // 出队一条按键的 key/code（UTF-8，\0 分隔）写入 byte[capacity]，返回字节数
  WX_SideScreen_PollKey: function (outPtr, capacity) {
    var S = window.__wxSideScreenState;
    if (!S || capacity < 2) return 0;
    var item = S.keyQueue.shift();
    if (!item) return 0;
    var key = item.key || '';
    var code = item.code || '';
    if (lengthBytesUTF8(key) + 1 + lengthBytesUTF8(code) + 1 > capacity) return 0;
    var n = stringToUTF8(key, outPtr, capacity);
    var m = stringToUTF8(code, outPtr + n + 1, capacity - n - 1);
    return n + 1 + m + 1;
  },
};

mergeInto(LibraryManager.library, WXSideScreenLibrary);
