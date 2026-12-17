using System;
using System.Text;
using UnityEngine;
using WeChatWASM;

/// <summary>
/// wx-ahp-sdk · WxWebSocket 极简示例（对齐 WebSocket 常用子集）
///
/// 覆盖长连接主要用法：
///   • ConnectAsync           建立连接
///   • SendAsync(string)      发送文本消息
///   • SendAsync(byte[],...)  发送二进制消息
///   • CloseAsync             主动关闭
///   • OnOpen / OnMessage / OnClose / OnError  事件回调（均在 Unity 主线程触发）
///
/// 前置条件：
///   1. 已在 game.json 声明 AHP 插件；game.js 里执行了 installAhp(...)
///   2. 本示例所有 API 均由AHP转换插件提供，在WeChatWASM命名空间下，需按照对应转换插件
///
/// </summary>
public class WebSocketDemo : MonoBehaviour
{
    // 业务侧任意 WebSocket 服务地址（真机推荐 wss://）。示例使用公共 echo 服务
    private const string DEMO_URL = "wss://echo.websocket.events";

    private WxWebSocket _socket;
    private int _seq;

    // ---------------------------------------------------------------------
    // 1) 建立连接：ConnectAsync → OnOpen
    // ---------------------------------------------------------------------
    public void ConnectServer()
    {
        // 若已有连接，先释放
        if (_socket != null) { _socket.Dispose(); _socket = null; }

        Debug.Log("[WSDemo] 建立连接: " + DEMO_URL);
        try
        {
            _socket = WX.CreateWebSocket(DEMO_URL);

            _socket.OnOpen    += OnSocketOpen;
            _socket.OnMessage += OnSocketMessage;
            _socket.OnClose   += OnSocketClose;
            _socket.OnError   += OnSocketError;

            _socket.ConnectAsync();
        }
        catch (PlatformNotSupportedException ex)
        {
            Debug.LogError("[WSDemo] 当前平台不支持 WxWebSocket: " + ex.Message);
        }
        catch (Exception ex)
        {
            Debug.LogError("[WSDemo] ConnectAsync 异常: " + ex.Message);
        }
    }

    // ---------------------------------------------------------------------
    // 2) 发送文本消息
    // ---------------------------------------------------------------------
    public void SendText()
    {
        if (_socket == null || _socket.ReadyState != WxWebSocketState.Open)
        {
            Debug.LogWarning("[WSDemo] 尚未连接，请先调用 ConnectServer()");
            return;
        }
        _seq++;
        string msg = "hello #" + _seq + " @ " + DateTime.Now.ToString("HH:mm:ss.fff");
        Debug.Log("[WSDemo] → 发送文本: " + msg);
        _socket.SendAsync(msg);
    }

    // ---------------------------------------------------------------------
    // 3) 发送二进制消息（支持 SendAsync(byte[]) 或 SendAsync(byte[], offset, len)）
    //
    //    适用：心跳包 / 小型二进制协议帧等短数据（建议几百字节这种）。
    //    底层走 base64 编解码传递，性能不行，后续会优化成共享内存。
    //    大块 buffer 请优先考虑改用文本协议或拆帧发送。
    // ---------------------------------------------------------------------
    public void SendBinary()
    {
        if (_socket == null || _socket.ReadyState != WxWebSocketState.Open)
        {
            Debug.LogWarning("[WSDemo] 尚未连接，请先调用 ConnectServer()");
            return;
        }
        _seq++;
        // 构造 16 字节示例数据
        byte[] raw = new byte[16];
        raw[0] = 0xF0; raw[1] = 0x08;
        for (int i = 2; i < raw.Length; i++) raw[i] = (byte)i;

        Debug.Log("[WSDemo] → 发送二进制: " + raw.Length + " bytes, seq=" + _seq);
        _socket.SendAsync(raw, 0, raw.Length);
    }

    // ---------------------------------------------------------------------
    // 4) 主动关闭：CloseAsync → OnClose
    // ---------------------------------------------------------------------
    public void CloseConnection()
    {
        if (_socket == null)
        {
            Debug.LogWarning("[WSDemo] 无活跃连接");
            return;
        }
        Debug.Log("[WSDemo] 主动关闭连接...");
        _socket.CloseAsync();
    }

    // ---------------------------------------------------------------------
    // 事件回调（均在 Unity 主线程触发）
    // ---------------------------------------------------------------------
    private void OnSocketOpen(object sender, EventArgs e)
    {
        Debug.Log("[WSDemo] ← OnOpen 连接已建立，state=" + _socket.ReadyState);
    }

    private void OnSocketMessage(object sender, WxWebSocketMessageEventArgs e)
    {
        if (e.IsBinary)
        {
            byte[] raw = e.RawData ?? new byte[0];
            Debug.Log("[WSDemo] ← OnMessage[binary] " + raw.Length + " bytes, head=" + BytesPreview(raw, 8));
        }
        else
        {
            string text = e.Data ?? string.Empty;
            Debug.Log("[WSDemo] ← OnMessage[text] " + text);
        }
    }

    private void OnSocketClose(object sender, WxWebSocketCloseEventArgs e)
    {
        Debug.Log("[WSDemo] ← OnClose code=" + e.Code + ", reason=\"" + e.Reason + "\", wasClean=" + e.WasClean);
        // socket 生命周期已结束，释放引用（Dispose 幂等，可安全多调）
        if (_socket != null) { _socket.Dispose(); _socket = null; }
    }

    private void OnSocketError(object sender, WxWebSocketErrorEventArgs e)
    {
        Debug.LogError("[WSDemo] ← OnError: " + (e == null ? "(null)" : e.Message));
    }

    // ---------------------------------------------------------------------
    // 清理
    // ---------------------------------------------------------------------
    private void OnDestroy()
    {
        if (_socket != null)
        {
            try { _socket.Dispose(); } catch { /* ignore */ }
            _socket = null;
        }
    }

    private static string BytesPreview(byte[] raw, int maxCount)
    {
        if (raw == null || raw.Length == 0) return "(empty)";
        int take = Math.Min(raw.Length, maxCount);
        var sb = new StringBuilder(take * 3);
        for (int i = 0; i < take; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(raw[i].ToString("X2"));
        }
        if (raw.Length > take) sb.Append(" ...");
        return sb.ToString();
    }
}
