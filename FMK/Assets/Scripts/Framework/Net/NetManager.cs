using System;
using NewFramework.Core;

namespace NewFramework.Net
{
    /// <summary>
    /// 发送门面（对应原版 ILuaNetSender）。
    /// </summary>
    public interface INetSender
    {
        bool Send(uint type, bool isRpc, uint tagId, byte[] reqBuff);
    }

    /// <summary>
    /// 网络总入口（单例）：把 <see cref="XNetClient"/>（传输）与
    /// <see cref="NetDispatcher"/>（路由）拼成对业务/脚本可用的 API。
    ///
    /// 生命周期：
    ///   GameShell 每帧调用 Update(deltaTime) —— 心跳、超时、包分发都在这里推进；
    ///   Bootstrap.OnDestroy 调用 Shutdown() 断开连接。
    /// </summary>
    public sealed class NetManager : Singleton<NetManager>, INetSender
    {
        public XNetClient Client { get; } = new XNetClient();
        public NetDispatcher Dispatcher { get; } = new NetDispatcher();

        public bool IsConnected => Client.IsConnected;
        public bool IsConnecting => Client.IsConnecting;

        /// <summary>连接状态机（Idle/Connecting/Connected/Reconnecting/Disconnected/Failed）。</summary>
        public NetLinkState State => Client.State;

        /// <summary>已重连次数（连接成功后清零）。</summary>
        public int ReconnectAttempt => Client.ReconnectAttempt;

        /// <summary>最近一次 Ping 往返毫秒数。</summary>
        public float LastRttMs => Client.LastRttMs;

        public long SentPackets => Client.SentPackets;
        public long SentBytes => Client.SentBytes;
        public long ReceivedPackets => Client.ReceivedPackets;
        public long ReceivedBytes => Client.ReceivedBytes;

        /// <summary>距上次收到数据的时间（秒），供 HUD/诊断显示连接健康度。</summary>
        public float IdleSeconds => Client.IdleSeconds;

        private bool _wired;

        /// <summary>连接建立（主线程）。</summary>
        public event Action OnConnected;
        /// <summary>连接断开（主线程），参数为 NetErrorCode。</summary>
        public event Action<int> OnDisconnected;
        /// <summary>连接状态变化（主线程）。</summary>
        public event Action<NetLinkState> OnStateChanged;
        /// <summary>Ping 往返测量完成（主线程），参数为毫秒。</summary>
        public event Action<float> OnRttMeasured;

        public override bool Init()
        {
            if (_wired) return true;
            _wired = true;

            Client.OnConnected += () => OnConnected?.Invoke();

            Client.OnDisconnected += code =>
            {
                // 断线时把所有等待中的 RPC 以断线码结束，避免上层永久等待
                Dispatcher.FailAll(code);
                OnDisconnected?.Invoke(code);
            };

            Client.OnStateChanged += state => OnStateChanged?.Invoke(state);
            Client.OnRttMeasured += ms => OnRttMeasured?.Invoke(ms);

            Client.OnError += (code, message) =>
                XDebug.singleton.AddWarningLog("[NetManager] 错误 code=", code.ToString(), " ", message);

            return true;
        }

        public override void Uninit() => Shutdown();

        // ============================================================
        //  连接
        // ============================================================

        public bool Connect(string host, int port, float timeout = 5f)
        {
            Init();
            return Client.Connect(host, port, timeout);
        }

        public void Disconnect()
        {
            Client.Disconnect();
            Dispatcher.FailAll(NetErrorCode.Disconnected);
        }

        /// <summary>发送 Ping 测往返延迟（回调在 Update 中触发，失败为 -1）。</summary>
        public bool Ping(Action<float> callback = null) => Client.Ping(callback);

        /// <summary>重置收发统计与 RTT 记录。</summary>
        public void ResetNetStats() => Client.ResetStats();

        /// <summary>退场清理：断线 + 清空路由（不销毁单例，便于再次进入游戏）。</summary>
        public void Shutdown()
        {
            Disconnect();
            Client.ClearInbox();
            Dispatcher.Clear();
        }

        // ============================================================
        //  发送
        // ============================================================

        /// <summary>单向通知（原版 LuaSendPtc）。</summary>
        public bool SendPtc(uint type, byte[] payload)
        {
            return Client.Send(type, NetPacketFlags.Ptc, 0, payload);
        }

        /// <summary>RPC 请求（原版 LuaSendRPC）：响应/错误回调按 tagId 配对。</summary>
        public bool SendRpc(uint type, byte[] reqBuff, NetRespond onRespond, NetError onError)
        {
            uint tag = Dispatcher.BeginRpc(type, onRespond, onError);
            if (!Client.Send(type, NetPacketFlags.RpcRequest, tag, reqBuff))
            {
                Dispatcher.CancelRpc(tag, NetErrorCode.SendFailed);
                return false;
            }
            return true;
        }

        /// <summary>原版 ILuaNetSender：脚本层已自行分配 tag 的发送方式。</summary>
        public bool Send(uint type, bool isRpc, uint tagId, byte[] reqBuff)
        {
            return Client.Send(type, isRpc ? NetPacketFlags.RpcRequest : NetPacketFlags.Ptc, tagId, reqBuff);
        }

        // ============================================================
        //  每帧驱动
        // ============================================================

        public void Update(float deltaTime)
        {
            Client.Update(deltaTime);

            while (Client.Poll(out NetPacket packet))
            {
                if (!Dispatcher.Dispatch(packet))
                    XDebug.singleton.AddLog("[NetManager] 未处理的包: ", packet.ToString());
            }

            Dispatcher.Update(deltaTime);
        }
    }
}
