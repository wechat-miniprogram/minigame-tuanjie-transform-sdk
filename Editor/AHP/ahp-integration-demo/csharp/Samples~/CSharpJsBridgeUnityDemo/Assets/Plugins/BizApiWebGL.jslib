// wx-ahp-sdk · 业务扩展 jslib 示例（AHP + WebGL 双模式）
//
// —— 演示如何为业务自建一条 "C# → JS" 通路。5 个桩函数与本工程 Assets/Scripts/BizApi.cs 一一对应。
//
// 【放置位置】业务方拷贝到 Unity 工程后建议放到：
//     Assets/Plugins/WebGL/BizApiWebGL.jslib   （WebGL 模式生效 + AHP 转换器扫描源）
//   如果你希望 AHP / WebGL 分别使用不同实现，也可分放两份（前缀 WebGL_ / AHP_）并按平台配置 .meta。
//
// 【AHP 模式约束】（由 wx-ahp-sdk 转换器扫描本文件抽取到 game.js 的 bizFunctions）
//   1. 函数第一个形参必须是回调句柄 cb（对于回调类函数），后续才是业务参数
//   2. 函数体禁止出现 _malloc / _free / HEAP* / getValue / ccall 等 Emscripten 专属标识符
//   3. Module.dynCall_vi(cb, x) 会被转换器自动改写为 return [x]（异步回推走 sendBizCallback）
//
// 【业务 host 依赖】本示例假定：
//   • GameGlobal.channel_sdk        存在 setListener / dealMessage / getLoginData 三个方法
//   • GameGlobal.DodMiniGameCfgText 是业务预挂的配置 JSON 串
// 业务方按自己的 host 结构改造这些访问路径即可。
var BizApiWebGL = {
  // ============ 通用工具函数（双模式兼容：AHP 无 _malloc / stringToUTF8，直接透传字符串） ============
  //
  // 在 AHP jslib 转换器眼里，本 $bizApiUtil 会被抽取为 biz-jslib 模块顶层的
  //   const bizApiUtil = { readCString, writeCString };
  // 供 biz-bridge.js 分发调用时词法作用域访问。
  //
  //  双模式差异：
  //   • WebGL 模式：C# ↔ JS 通过 Emscripten 堆传字符串，需要 UTF8ToString / _malloc 做指针 <-> string 的转换
  //   • AHP 模式：C# ↔ JS 通过 IPC 直接传 JS 字符串，args[i] 就是 string，返回值直接是 string
  //   两者代码路径通过 typeof 运行时探测自动切换，无需业务方额外配置。
  $bizApiUtil: {
    // 把 C# 传来的 char* 解引用为 JS 字符串
    //   AHP：ptr 已经是 JS 字符串，UTF8ToString 不存在 → 直接返回
    //   WebGL：走 Pointer_stringify / UTF8ToString（老/新 Emscripten 兼容）
    readCString: function (ptr) {
      if (typeof ptr === 'string') return ptr;
      if (typeof Pointer_stringify === 'function') return Pointer_stringify(ptr);
      if (typeof UTF8ToString === 'function') return UTF8ToString(ptr);
      return String(ptr == null ? '' : ptr);
    },
    // 把 JS 字符串"返回给 C#"
    //   AHP：直接 return string，biz-bridge.js 的 BIZ_SyncReturn 会把 string 回传给 C#
    //   WebGL：需要在 Emscripten 堆上分配 buffer 并把字符串写进去，返回 char* 指针
    writeCString: function (str) {
      var s = (str == null) ? '' : String(str);
      if (typeof _malloc !== 'function' || typeof stringToUTF8 !== 'function' ||
        typeof lengthBytesUTF8 !== 'function') {
        // AHP 模式：无堆访问能力，直接返回 JS 字符串
        return s;
      }
      // WebGL 模式：分配堆内存并写入 UTF8
      var bufferSize = lengthBytesUTF8(s) + 1;
      var buffer = _malloc(bufferSize);
      stringToUTF8(s, buffer, bufferSize);
      return buffer;
    },
  },

  // ============ 单向调用：SetListener ============
  // 对应 C#：BizApi.SetListener(goName)
  webgl_setListener__deps: ['$bizApiUtil'],
  webgl_setListener: function (goName) {
    var name = bizApiUtil.readCString(goName);
    var sdk = GameGlobal.channel_sdk;
    if (sdk && typeof sdk.setListener === 'function') sdk.setListener(name);
  },

  // ============ 单向调用：DealMessage ============
  // 对应 C#：BizApi.DealMessage(type, msg)
  webgl_dealMessage__deps: ['$bizApiUtil'],
  webgl_dealMessage: function (type, msg) {
    var text = bizApiUtil.readCString(msg);
    var sdk = GameGlobal.channel_sdk;
    if (sdk && typeof sdk.dealMessage === 'function') sdk.dealMessage(type, text);
  },

  // ============ 同步返回：GetConfigText ============
  // 对应 C#：BizApi.GetConfigText() → string
  webgl_getConfigText__deps: ['$bizApiUtil'],
  webgl_getConfigText: function () {
    var cfg = GameGlobal.DodMiniGameCfgText || '';
    return bizApiUtil.writeCString(cfg);
  },

  // ============ 同步返回：GetOpenId ============
  // 对应 C#：BizApi.GetOpenId() → string
  webgl_getOpenId__deps: ['$bizApiUtil'],
  webgl_getOpenId: function () {
    var openId = '';
    var sdk = GameGlobal.channel_sdk;
    if (sdk && typeof sdk.getLoginData === 'function') {
      var loginData = sdk.getLoginData() || {};
      openId = loginData.openid || '';
    }
    return bizApiUtil.writeCString(openId);
  },

  // ============ 异步回调：CallbackTest ============
  // 对应 C#：BizApi.CallbackTest(cb) —— cb 会被回推 true / false
  // ！！cb 必须是第一个形参（AHP 模式约束）
  webgl_callbackTest: function (cb) {
    // 判断当前是否运行在小游戏环境（有 wx 全局），随便举个能通过的判定
    Module.dynCall_vi(cb, typeof wx !== 'undefined' ? 1 : 0);
  },
};

autoAddDeps(BizApiWebGL, '$bizApiUtil');
mergeInto(LibraryManager.library, BizApiWebGL);
