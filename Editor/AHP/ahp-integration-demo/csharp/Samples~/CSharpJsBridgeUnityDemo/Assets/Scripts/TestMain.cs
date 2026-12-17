using System;
using UnityEngine;
using WeChatWASM;

/// <summary>
/// C# ↔ JS 双向通路演示（AHP + WebGL 双模式一份代码）。
///
/// 本示例演示 5 种典型交互：
///   1. C# → JS 单向调用：BizApi.SetListener / BizApi.DealMessage
///   2. C# → JS 同步返回：BizApi.GetConfigText / BizApi.GetOpenId
///   3. C# → JS 异步回调：BizApi.CallbackTest（JS 触发 → C# 收到 bool）
///   4. JS → C# 反向调用：BizBridge.RegisterSendMessageHandler / Module.SendMessage
///
/// 【前置条件】
///   • 已安装 AHP 转换插件（含 WeChatWASM.WX / BizBridge / WxUnityWebRequest 等 SDK 内置 API）
///   • JS 侧 game.js 已挂 GameGlobal.channel_sdk / GameGlobal.DodMiniGameCfgText
///     （BizApiWebGL.jslib 中 5 个桩函数依赖这些 host 全局对象，业务方按实际结构改造）
///   • WX SDK 已就绪：BizApi 相关调用必须放在 WX.InitSDK 回调之后
///
/// 【重要：GameObject 名字约束】
///   • WebGL 模式：Module.SendMessage 靠 GameObject 名字反射定位实例方法，
///                 所以本脚本挂载的 GameObject 名字必须与 nameof(TestMain) 一致
///   • AHP 模式  ：走 BizBridge 事件订阅链路，与 GameObject 名字无关；
///                 为保证同一份 C# 代码在两种模式下都跑通，建议 GameObject 名字统一
/// </summary>
public class TestMain : MonoBehaviour
{
    private void Start()
    {
        Debug.Log("[TestMain] Start");

        // 必须先初始化 WX SDK，就绪后再触发 BizApi 调用
        WX.InitSDK(code =>
        {
            Debug.Log($"[TestMain] WX.InitSDK ready, code={code}");
            RunBizSuite();
        });
    }

    private void RunBizSuite()
    {
        // -----------------------------------------------------------------
        // 1) C# → JS 单向调用：告知 JS 侧 SendMessage 的目标 GameObject 名
        //    传入字符串必须与本 GameObject.name 一致（WebGL 模式反射依据）
        // -----------------------------------------------------------------
        Debug.Log("[TestMain] BizApi.SetListener");
        BizApi.SetListener(nameof(TestMain));

        // -----------------------------------------------------------------
        // 2) JS → C# 反向调用：注册一个持久 handler
        //    注册后 JS 侧可通过以下任一姿势触发（Unity AHP 进程启动后）：
        //      WebGL 模式：Module.SendMessage(GameGlobal.unityListenerName, 'JsCallTest', 'hello')
        //      AHP 模式  ：GameGlobal.bizSendMessage('JsCallTest', 'hello')
        //
        //    !!! BizBridge 类只在 UNITY_ANDROID 编译宏下存在（AHP 模式专用），
        //       WebGL/Editor 模式下反向调用靠 Unity 内建的 Module.SendMessage 反射机制，
        //       无需 C# 侧显式注册，因此这里用宏隔离。
        // -----------------------------------------------------------------
#if UNITY_ANDROID && !UNITY_EDITOR
        BizBridge.RegisterSendMessageHandler(nameof(JsCallTest), JsCallTest);
#endif

        // -----------------------------------------------------------------
        // 3) C# → JS 单向调用：把业务消息推到 JS 侧
        // -----------------------------------------------------------------
        Debug.Log("[TestMain] BizApi.DealMessage");
        BizApi.DealMessage(1, "hello from c#");

        // -----------------------------------------------------------------
        // 4) C# → JS 同步返回：从 JS 侧取配置 / openid
        //   !!! AHP 模式下这两个调用会阻塞主线程最多 5s，慎用于每帧调用
        // -----------------------------------------------------------------
        Debug.Log($"[TestMain] BizApi.GetConfigText: {BizApi.GetConfigText()}");
        Debug.Log($"[TestMain] BizApi.GetOpenId: {BizApi.GetOpenId()}");

        // -----------------------------------------------------------------
        // 5) C# → JS 异步回调：注册一次性回调，等待 JS 侧触发
        //    JS 侧 sendBizCallback(cb, [true/false]) 会走到 OnCbTest
        // -----------------------------------------------------------------
        Debug.Log("[TestMain] Start TestCb");
        StartTestCb((bool result) => Debug.Log($"[TestMain] TestCb result: {result}"));
    }

    // ---------------------------------------------------------------------
    // JS → C# 反向调用的接收方法（方法名必须与 RegisterSendMessageHandler 注册名一致）
    // WebGL 模式下 Module.SendMessage 会反射调用挂在本 GameObject 上的 public 实例方法
    // ---------------------------------------------------------------------
    public void JsCallTest(string msg)
    {
        Debug.Log($"[TestMain] JsCallTest: {msg}");
    }

    // ---------------------------------------------------------------------
    // 把 CallbackTest 的回调保存到静态字段，避免 MonoBehaviour 被销毁时回调失效
    // 业务侧可按需改造成 Action / UnityEvent / 协程等风格
    // ---------------------------------------------------------------------
    private static Action<bool> m_cbTest;

    public void StartTestCb(Action<bool> cb)
    {
        m_cbTest = cb;
        BizApi.CallbackTest(OnCbTest);
    }

    private static void OnCbTest(bool ok)
    {
        m_cbTest?.Invoke(ok);
        m_cbTest = null;
    }
}
