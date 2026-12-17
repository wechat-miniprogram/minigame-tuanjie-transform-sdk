using System;
using System.Runtime.InteropServices;
using UnityEngine;
using WeChatWASM;

/// <summary>
/// 业务扩展 API 封装示例（AHP + WebGL 双模式）。
///
/// —— 演示如何基于 <c>BizBridge</c>（AHP 侧）+ <c>[DllImport("__Internal")]</c>（WebGL 侧）
///    自建一条"C# ↔ JS 双向通路"，覆盖单向调用 / 同步返回 / 异步回调三种典型场景。
///
/// 本文件属于 wx-ahp-sdk 的 <b>Samples~</b>，业务方按需拷贝到自己工程后自行改造，
/// SDK 主体不依赖本类。5 个方法一一对应 <c>BizApiWebGL.jslib</c> 里的桩函数：
///
///   • SetListener(goName)            —— 单向调用，告知 JS 侧 C# 消息接收对象名
///   • DealMessage(type, msg)         —— 单向调用，把业务消息推到 JS 侧
///   • GetConfigText()                —— 同步返回，从 JS 侧取配置 JSON 串
///   • GetOpenId()                    —— 同步返回，从 JS 侧取用户 openid
///   • CallbackTest(cb)               —— 异步回调，注册一个供 JS 侧触发的 C# 回调
///
/// JS → C# 反向调用（host 反向 SendMessage）直接用 SDK 内置的 <c>BizBridge.RegisterSendMessageHandler</c> 即可。
///
/// 与 SDK 内置 <c>WXAhpManage</c> 的区别：
///   • WXAhpManage 是 SDK 内置的 AHP 生命周期门面（Start / ShowUpdatePanel / Fallback / GetStatus）
///   • 本 BizApi 是给业务方看的"自建通路"参考实现，可复制改造成业务专有 API
///
/// 使用前提：
///   • WX SDK 已就绪（放在 <c>WX.InitSDK</c> 回调之后再调用，否则 AHP 模式下会被静默丢弃）
///   • AHP 模式下，JS 侧需提供对应的 bizFunctions 实现（通常由 <c>BizApiWebGL.jslib</c> 通过
///     wx-ahp-sdk 的转换器自动注入到 game.js 的 bizFunctions 路由表）
/// </summary>
public static class BizApi
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void webgl_setListener(string goName);
    [DllImport("__Internal")] private static extern void webgl_dealMessage(int type, string msg);
    [DllImport("__Internal")] private static extern string webgl_getConfigText();
    [DllImport("__Internal")] private static extern string webgl_getOpenId();
    [DllImport("__Internal")] private static extern void webgl_callbackTest(Action<int> cb);

    // 静态字段持有回调，避免函数指针被 GC
    private static Action<bool> s_cbTest;

    [AOT.MonoPInvokeCallback(typeof(Action<int>))]
    private static void OnCbTestFromJs(int flag)
    {
        var cb = s_cbTest; s_cbTest = null;
        cb?.Invoke(flag != 0);
    }
#endif

    /// <summary>告知 JS 侧后续 SendMessage 的 GameObject 名（单向）。</summary>
    public static void SetListener(string goName)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        webgl_setListener(goName);
#elif UNITY_ANDROID && !UNITY_EDITOR
        BizBridge.SendOneWay("webgl_setListener", goName);
#else
        Debug.Log($"[BizApi] SetListener(editor stub): {goName}");
#endif
    }

    /// <summary>把一条业务消息推到 JS 侧（单向）。</summary>
    public static void DealMessage(int type, string msg)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        webgl_dealMessage(type, msg);
#elif UNITY_ANDROID && !UNITY_EDITOR
        BizBridge.SendOneWay("webgl_dealMessage", type, msg);
#else
        Debug.Log($"[BizApi] DealMessage(editor stub): type={type}, msg={msg}");
#endif
    }

    /// <summary>同步从 JS 侧取配置 JSON 串（AHP 模式会阻塞主线程最多 5s，谨慎使用）。</summary>
    public static string GetConfigText()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        return webgl_getConfigText() ?? string.Empty;
#elif UNITY_ANDROID && !UNITY_EDITOR
        return BizBridge.CallSync("webgl_getConfigText") ?? string.Empty;
#else
        return "{\"editor\":\"stub\"}";
#endif
    }

    /// <summary>同步从 JS 侧取当前登录用户 openid（AHP 模式会阻塞主线程最多 5s）。</summary>
    public static string GetOpenId()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        return webgl_getOpenId() ?? string.Empty;
#elif UNITY_ANDROID && !UNITY_EDITOR
        return BizBridge.CallSync("webgl_getOpenId") ?? string.Empty;
#else
        return "editor-stub-openid";
#endif
    }

    /// <summary>
    /// 注册一个 C# 回调，供 JS 侧触发一次（一次性回调，触发后自动移除）。
    /// AHP 侧 JS 需 <c>sendBizCallback(cb, [true/false])</c> 回推布尔值。
    /// </summary>
    public static void CallbackTest(Action<bool> cb)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        s_cbTest = cb;
        webgl_callbackTest(OnCbTestFromJs);
#elif UNITY_ANDROID && !UNITY_EDITOR
        BizBridge.RegisterCallback("webgl_callbackTest", (Action<bool>)(b => cb?.Invoke(b)));
#else
        Debug.Log("[BizApi] CallbackTest(editor stub) → mock true");
        cb?.Invoke(true);
#endif
    }
}
