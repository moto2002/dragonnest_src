using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using NewFramework.Core;

namespace NewFramework.Net
{
    /// <summary>连接状态（主线程事件，供 UI/会话守护显示）。</summary>
    public enum NetLinkState
    {
        Idle = 0,
        Connecting,
        Connected,
        Reconnecting,
        Disconnected,
        Failed,
    }

    /// <summary>
    /// TCP 长连接客户端（对应原版 XMainClient 内的网络连接层，框架化重写）。
    ///
    /// 职责：
    ///   1. 异步连接 / 断线检测 / 自动重连（指数退避 + 抖动）
    ///   2. 按 <see cref="NetProtocol"/> 拆包，包进线程安全队列，主线程 Poll 消费
    ///   3. 心跳：定时发 HeartbeatType；超过 IdleTimeout 未收到任何数据判定超时
    ///   4. Ping/RTT 测量与收发统计（P9-5.7）
    ///
    /// 线程模型：
    ///   Socket 回调运行在线程池，只做「入队 + 置标志 + 关 socket」，绝不触碰 Unity API；
    ///   事件（OnConnected/OnDisconnected/OnStateChanged/OnRttMeasured）只在主线程触发。
    /// </summary>
    public sealed class XNetClient : IDisposable
    {
        // —— 可配置 ——
        /// <summary>心跳发送间隔（秒），&lt;=0 关闭心跳。</summary>
        public float HeartbeatInterval = 10f;

        /// <summary>空闲超时（秒），超过则判定断线。&lt;=0 关闭。</summary>
        public float IdleTimeout = 30f;

        /// <summary>是否自动重连（用户主动 Disconnect 不重连）。</summary>
        public bool AutoReconnect = true;

        /// <summary>首次重连间隔（秒），指数退避的基数。</summary>
        public float ReconnectDelay = 2f;

        /// <summary>指数退避的间隔上限（秒）。</summary>
        public float MaxReconnectDelay = 30f;

        /// <summary>重连抖动比例（0=无抖动；0.2 表示 ±20%）。</summary>
        public float ReconnectJitter = 0.2f;

        /// <summary>true：按 2^attempt 指数退避；false：固定 ReconnectDelay。</summary>
        public bool UseExponentialBackoff = true;

        /// <summary>最大重连次数。</summary>
        public int MaxReconnectAttempts = 3;

        // —— 状态 ——
        private Socket _socket;
        private string _host;
        private int _port;
        private volatile bool _running;
        private volatile bool _userClosed;

        private byte[] _recvBuffer = new byte[8192];
        private int _recvLen;
        private readonly object _recvLock = new object();
        private readonly object _sendLock = new object();

        private readonly ConcurrentQueue<NetPacket> _inbox = new ConcurrentQueue<NetPacket>();

        private int _connecting;              // 1 = 连接中
        private float _connectTimer;
        private float _connectTimeout = 5f;

        private int _connectedFlag;
        private int _disconnectedFlag;
        private int _lastDisconnectCode;

        private int _lastRecvTicks;
        private float _heartbeatTimer;

        private bool _reconnectPending;
        private float _reconnectTimer;
        private float _reconnectTargetDelay;
        private int _reconnectAttempts;
        private readonly Random _jitter = new Random();

        private long _sentPackets;
        private long _sentBytes;
        private long _receivedPackets;
        private long _receivedBytes;

        private readonly ConcurrentDictionary<uint, PingRequest> _pendingPings =
            new ConcurrentDictionary<uint, PingRequest>();
        private readonly ConcurrentQueue<PingResult> _pingResults = new ConcurrentQueue<PingResult>();
        private uint _pingSeq;

        private readonly AsyncCallback _connectCallback;
        private readonly AsyncCallback _recvCallback;

        private sealed class PingRequest
        {
            public long SentTimestamp;
            public Action<float> Callback;
        }

        private sealed class PingResult
        {
            public float RttMs;
            public Action<float> Callback;
        }

        public XNetClient()
        {
            _connectCallback = OnConnect;
            _recvCallback = OnReceive;
        }

        public bool IsConnected { get; private set; }
        public bool IsConnecting => _connecting == 1;
        public string Host => _host;
        public int Port => _port;

        /// <summary>连接状态机当前状态（主线程）。</summary>
        public NetLinkState State { get; private set; } = NetLinkState.Idle;

        /// <summary>重连尝试次数（成功连接后清零）。</summary>
        public int ReconnectAttempt => _reconnectAttempts;

        /// <summary>最近一次 Ping 的往返毫秒数。</summary>
        public float LastRttMs { get; private set; }

        public long SentPackets => Interlocked.Read(ref _sentPackets);
        public long SentBytes => Interlocked.Read(ref _sentBytes);
        public long ReceivedPackets => Interlocked.Read(ref _receivedPackets);
        public long ReceivedBytes => Interlocked.Read(ref _receivedBytes);

        /// <summary>距上次收到数据的时间（秒），供心跳/连接健康诊断。</summary>
        public float IdleSeconds => _lastRecvTicks == 0 ? 0f : (Environment.TickCount - _lastRecvTicks) / 1000f;

        public event Action OnConnected;
        public event Action<int> OnDisconnected;
        public event Action<int, string> OnError;
        public event Action<NetLinkState> OnStateChanged;
        public event Action<float> OnRttMeasured;

        // ============================================================
        //  连接
        // ============================================================

        /// <summary>异步连接。返回 false 表示立即失败（参数/建 socket 失败）。</summary>
        public bool Connect(string host, int port, float timeout = 5f)
        {
            return ConnectInternal(host, port, timeout, false);
        }

        private bool ConnectInternal(string host, int port, float timeout, bool reconnecting)
        {
            if (string.IsNullOrEmpty(host) || port <= 0) return false;

            CloseSocket();
            _host = host;
            _port = port;
            _connectTimeout = timeout > 0 ? timeout : 5f;
            _userClosed = false;
            _reconnectPending = false;
            if (!reconnecting) _reconnectAttempts = 0;
            SetState(reconnecting ? NetLinkState.Reconnecting : NetLinkState.Connecting);

            AddressFamily family = AddressFamily.InterNetwork;
            try
            {
                IPAddress[] addresses = Dns.GetHostAddresses(host);
                if (addresses.Length > 0) family = addresses[0].AddressFamily;
            }
            catch (Exception ex)
            {
                XDebug.singleton.AddWarningLog("[XNetClient] DNS 解析失败，按 IPv4 连接: ", ex.Message);
            }

            try
            {
                _socket = new Socket(family, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                _running = true;
                _connecting = 1;
                _connectTimer = 0f;
                _recvLen = 0;
                _socket.BeginConnect(host, port, _connectCallback, _socket);
                return true;
            }
            catch (Exception ex)
            {
                _running = false;
                _connecting = 0;
                SignalDisconnect(NetErrorCode.ConnectFailed, "[XNetClient] 建立连接失败: " + ex.Message);
                return false;
            }
        }

        /// <summary>主动断开（不会触发自动重连）。</summary>
        public void Disconnect()
        {
            _userClosed = true;
            _running = false;
            _connecting = 0;
            _reconnectPending = false;
            CloseSocket();
            SignalDisconnect(NetErrorCode.Disconnected, null);
        }

        public void Dispose() => Disconnect();

        private void OnConnect(IAsyncResult ar)
        {
            var socket = (Socket)ar.AsyncState;
            if (!_running || !ReferenceEquals(socket, _socket)) return;
            try
            {
                socket.EndConnect(ar);
            }
            catch (Exception ex)
            {
                SignalDisconnect(NetErrorCode.ConnectFailed, "[XNetClient] 连接回调异常: " + ex.Message);
                return;
            }

            _connecting = 0;
            _lastRecvTicks = Environment.TickCount;
            _heartbeatTimer = 0f;
            _connectedFlag = 1;
            StartReceive();
        }

        // ============================================================
        //  发送
        // ============================================================

        /// <summary>组包并发送。未连接、负载超限或发送异常返回 false。</summary>
        public bool Send(uint type, NetPacketFlags flags, uint tagId, byte[] payload)
        {
            if (!IsConnected || _socket == null) return false;

            int payloadLength = payload != null ? payload.Length : 0;
            if (payloadLength > NetProtocol.MaxPacketSize - NetProtocol.BodyHeaderSize)
            {
                XDebug.singleton.AddWarningLog("[XNetClient] 负载超限，拒绝发送 len=", payloadLength.ToString(),
                                              " type=", type.ToString());
                return false;
            }

            byte[] data = NetProtocol.Build(type, flags, tagId, payload);
            try
            {
                lock (_sendLock)
                {
                    int sent = 0;
                    while (sent < data.Length)
                        sent += _socket.Send(data, sent, data.Length - sent, SocketFlags.None);
                }
                Interlocked.Increment(ref _sentPackets);
                Interlocked.Add(ref _sentBytes, data.Length);
                return true;
            }
            catch (Exception ex)
            {
                SignalDisconnect(NetErrorCode.SendFailed, "[XNetClient] 发送失败: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// 发送一次 Ping 并测量往返毫秒数（主线程）。回调在 Update 中触发；
        /// 断线导致未收到应答时回调得到 -1。未连接返回 false。
        /// </summary>
        public bool Ping(Action<float> callback = null)
        {
            if (!IsConnected || _socket == null) return false;

            uint seq = ++_pingSeq;
            if (seq == 0) seq = ++_pingSeq;   // 0 保留
            _pendingPings[seq] = new PingRequest
            {
                SentTimestamp = Stopwatch.GetTimestamp(),
                Callback = callback,
            };

            if (!Send(NetProtocol.PingType, NetPacketFlags.Ptc, seq, null))
            {
                _pendingPings.TryRemove(seq, out _);
                return false;
            }
            return true;
        }

        // ============================================================
        //  接收（线程池）
        // ============================================================

        private void StartReceive()
        {
            Socket socket = _socket;
            if (!_running || socket == null) return;

            try
            {
                lock (_recvLock)
                {
                    if (_recvLen >= _recvBuffer.Length)
                    {
                        if (_recvBuffer.Length >= NetProtocol.MaxPacketSize + NetProtocol.HeaderSize)
                        {
                            SignalDisconnect(NetErrorCode.ProtocolError, "[XNetClient] 接收缓冲区超过上限");
                            return;
                        }
                        Array.Resize(ref _recvBuffer, _recvBuffer.Length * 2);
                    }
                    socket.BeginReceive(_recvBuffer, _recvLen, _recvBuffer.Length - _recvLen,
                                        SocketFlags.None, _recvCallback, socket);
                }
            }
            catch (ObjectDisposedException)
            {
                // 已主动关闭
            }
            catch (Exception ex)
            {
                SignalDisconnect(NetErrorCode.Disconnected, "[XNetClient] BeginReceive 异常: " + ex.Message);
            }
        }

        private void OnReceive(IAsyncResult ar)
        {
            var socket = (Socket)ar.AsyncState;
            if (!_running || !ReferenceEquals(socket, _socket)) return;

            int received;
            try
            {
                received = socket.EndReceive(ar);
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (Exception ex)
            {
                SignalDisconnect(NetErrorCode.Disconnected, "[XNetClient] 接收异常: " + ex.Message);
                return;
            }

            if (received <= 0)
            {
                SignalDisconnect(NetErrorCode.Disconnected, "[XNetClient] 对端关闭连接");
                return;
            }

            _lastRecvTicks = Environment.TickCount;

            lock (_recvLock)
            {
                _recvLen += received;
                if (!ParseBuffer())
                {
                    SignalDisconnect(NetErrorCode.ProtocolError, "[XNetClient] 包长度非法，丢弃连接");
                    return;
                }
            }

            StartReceive();
        }

        /// <summary>解析缓冲区中的完整包；返回 false 表示协议错位。</summary>
        private bool ParseBuffer()
        {
            int offset = 0;
            while (offset < _recvLen)
            {
                bool ok = NetProtocol.TryParse(_recvBuffer, offset, _recvLen - offset,
                                               out NetPacket packet, out int consumed);
                if (ok)
                {
                    Interlocked.Increment(ref _receivedPackets);
                    Interlocked.Add(ref _receivedBytes, consumed);

                    // PingAck 在传输层直接消费，不进业务队列（避免业务层看到内部包）
                    if (packet.Type == NetProtocol.PingAckType)
                        HandlePingAck(packet);
                    else
                        _inbox.Enqueue(packet);

                    offset += consumed;
                    continue;
                }

                if (consumed > 0) return false;   // 长度头非法
                break;                            // 半包，等下一次接收
            }

            if (offset > 0)
            {
                int remain = _recvLen - offset;
                if (remain > 0) Buffer.BlockCopy(_recvBuffer, offset, _recvBuffer, 0, remain);
                _recvLen = remain;
            }
            return true;
        }

        // ============================================================
        //  主线程 Update：事件、心跳、超时、重连
        // ============================================================

        public void Update(float deltaTime)
        {
            if (deltaTime < 0f) deltaTime = 0f;

            // Ping 结果（接收线程入队，主线程触发回调与事件）
            DrainPingResults();

            // 连接成功事件
            if (_connectedFlag == 1)
            {
                _connectedFlag = 0;
                IsConnected = true;
                _reconnectAttempts = 0;
                _heartbeatTimer = 0f;
                SetState(NetLinkState.Connected);
                XDebug.singleton.AddLog("[XNetClient] 已连接 " , _host, ":", _port.ToString());
                OnConnected?.Invoke();
            }

            // 连接超时
            if (_connecting == 1)
            {
                _connectTimer += deltaTime;
                if (_connectTimer >= _connectTimeout)
                {
                    _connecting = 0;
                    SignalDisconnect(NetErrorCode.ConnectFailed, "[XNetClient] 连接超时 " + _host + ":" + _port);
                }
            }

            // 断线事件
            if (_disconnectedFlag == 1)
            {
                _disconnectedFlag = 0;
                bool wasConnected = IsConnected;
                IsConnected = false;
                _connecting = 0;
                int code = _lastDisconnectCode;
                FailPendingPings();
                SetState(NetLinkState.Disconnected);

                if (wasConnected) XDebug.singleton.AddWarningLog("[XNetClient] 连接断开 code=", code.ToString());
                OnDisconnected?.Invoke(code);

                ScheduleReconnect();
            }

            if (IsConnected)
            {
                // 心跳
                if (HeartbeatInterval > 0f)
                {
                    _heartbeatTimer += deltaTime;
                    if (_heartbeatTimer >= HeartbeatInterval)
                    {
                        _heartbeatTimer = 0f;
                        Send(NetProtocol.HeartbeatType, NetPacketFlags.Ptc, 0, null);
                    }
                }

                // 空闲超时
                if (IdleTimeout > 0f)
                {
                    float idle = (Environment.TickCount - _lastRecvTicks) / 1000f;
                    if (idle >= IdleTimeout)
                        SignalDisconnect(NetErrorCode.Timeout, "[XNetClient] 空闲超时 " + idle.ToString("F1") + "s");
                }
            }

            // 自动重连（按 _reconnectTargetDelay 退避）
            if (_reconnectPending)
            {
                _reconnectTimer += deltaTime;
                if (_reconnectTimer >= _reconnectTargetDelay)
                {
                    _reconnectPending = false;
                    _reconnectAttempts++;
                    XDebug.singleton.AddLog("[XNetClient] 重连 #", _reconnectAttempts.ToString(),
                                            " → ", _host, ":", _port.ToString(),
                                            "（上次失败后等待 ", _reconnectTargetDelay.ToString("F2"), "s）");
                    ConnectInternal(_host, _port, _connectTimeout, true);
                }
            }
        }

        /// <summary>重置收发统计与 RTT 记录（不会影响连接状态）。</summary>
        public void ResetStats()
        {
            Interlocked.Exchange(ref _sentPackets, 0);
            Interlocked.Exchange(ref _sentBytes, 0);
            Interlocked.Exchange(ref _receivedPackets, 0);
            Interlocked.Exchange(ref _receivedBytes, 0);
            _pendingPings.Clear();
            while (_pingResults.TryDequeue(out _)) { }
            LastRttMs = 0f;
        }

        /// <summary>取出一个已收到的包（主线程）。</summary>
        public bool Poll(out NetPacket packet) => _inbox.TryDequeue(out packet);

        /// <summary>清空未消费的接收队列（重连前调用）。</summary>
        public void ClearInbox()
        {
            while (_inbox.TryDequeue(out _)) { }
        }

        // ============================================================
        //  内部
        // ============================================================

        private void ScheduleReconnect()
        {
            if (_userClosed || !AutoReconnect) return;
            if (_reconnectAttempts >= MaxReconnectAttempts)
            {
                XDebug.singleton.AddWarningLog("[XNetClient] 重连次数已达上限，停止重连");
                SetState(NetLinkState.Failed);
                return;
            }

            _reconnectPending = true;
            _reconnectTimer = 0f;
            _reconnectTargetDelay = ComputeReconnectDelay(_reconnectAttempts);
            SetState(NetLinkState.Reconnecting);
            XDebug.singleton.AddLog("[XNetClient] 将在 ", _reconnectTargetDelay.ToString("F2"),
                                    "s 后进行第 ", (_reconnectAttempts + 1).ToString(), " 次重连");
        }

        /// <summary>计算退避延迟：2^attempt × ReconnectDelay，封顶 MaxReconnectDelay，叠加 ±Jitter。</summary>
        private float ComputeReconnectDelay(int attempt)
        {
            double delay = UseExponentialBackoff
                ? ReconnectDelay * Math.Pow(2.0, attempt)
                : ReconnectDelay;

            if (MaxReconnectDelay > 0f && delay > MaxReconnectDelay)
                delay = MaxReconnectDelay;

            if (ReconnectJitter > 0f)
            {
                double factor = 1.0 + (_jitter.NextDouble() * 2.0 - 1.0) * ReconnectJitter;
                delay *= factor;
            }

            return delay < 0.05 ? 0.05f : (float)delay;
        }

        private void SetState(NetLinkState next)
        {
            if (State == next) return;
            State = next;
            OnStateChanged?.Invoke(next);
        }

        /// <summary>接收线程调用：计算 RTT 并放入主线程结果队列。</summary>
        private void HandlePingAck(NetPacket packet)
        {
            if (!_pendingPings.TryRemove(packet.TagID, out PingRequest request)) return;

            double ms = (Stopwatch.GetTimestamp() - request.SentTimestamp) * 1000.0 / Stopwatch.Frequency;
            _pingResults.Enqueue(new PingResult { RttMs = (float)ms, Callback = request.Callback });
        }

        private void DrainPingResults()
        {
            while (_pingResults.TryDequeue(out PingResult result))
            {
                if (result.RttMs >= 0f)
                {
                    LastRttMs = result.RttMs;
                    OnRttMeasured?.Invoke(result.RttMs);
                }
                result.Callback?.Invoke(result.RttMs);
            }
        }

        /// <summary>断线时以 -1 结束所有未应答的 Ping。</summary>
        private void FailPendingPings()
        {
            if (_pendingPings.IsEmpty) return;
            foreach (var kv in _pendingPings)
            {
                if (!_pendingPings.TryRemove(kv.Key, out PingRequest request)) continue;
                _pingResults.Enqueue(new PingResult { RttMs = -1f, Callback = request.Callback });
            }
        }

        private void SignalDisconnect(int code, string message)
        {
            if (message != null)
                XDebug.singleton.AddWarningLog("[XNetClient] ", message);

            _lastDisconnectCode = code;
            if (System.Threading.Interlocked.Exchange(ref _disconnectedFlag, 1) == 1) return;
            _running = false;
            CloseSocket();
        }

        private void CloseSocket()
        {
            Socket socket = _socket;
            _socket = null;
            if (socket == null) return;
            try { socket.Close(); }
            catch (Exception ex) { XDebug.singleton.AddWarningLog("[XNetClient] 关闭 socket: ", ex.Message); }
        }
    }
}
