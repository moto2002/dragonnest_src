using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;
using NewFramework.Core;
using NewFramework.UnityBridge;

namespace NewFramework.Net
{
    /// <summary>
    /// P9-5.7 网络模块自测（loopback 真实 TCP，不依赖 DevLoginServer / 游戏启动流程）。
    ///
    /// Play 中：
    ///   NewFramework.Net.NetModuleTest.RunAll()    → 协议常量、状态机初值、主动断开、NetManager 代理
    ///   NewFramework.Net.NetModuleTest.RunAsync()  → 连接、RPC 回显/错误/超时、Ptc 推送、Ping RTT、
    ///                                                超限包拒绝、断线自动重连、统计清零
    /// </summary>
    public static class NetModuleTest
    {
        private const string Tag = "[P9-5.7]";

        private const uint EchoType = 0x00010001u;
        private const uint ErrorType = 0x00010002u;
        private const uint SilentType = 0x00010003u;
        private const uint PushRequestType = 0x00010004u;
        private const uint PushType = 0x00010005u;
        private const uint DropType = 0x00010006u;
        private const int ServerErrorCode = 42;

        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        private static int _asyncPass;
        private static int _asyncTotal;
        private static readonly List<string> _asyncFailures = new List<string>();
        private static bool _asyncRunning;

        // ============================================================
        //  同步自测
        // ============================================================

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            TestProtocolConstants();
            TestInitialState();
            TestActiveDisconnect();
            TestManagerProxy();

            bool ok = _pass == _total;
            string summary = Tag + " 网络模块测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog(Tag + " 失败: " + _failures[i]);
            return summary;
        }

        private static void TestProtocolConstants()
        {
            Check(NetProtocol.PingType != NetProtocol.PingAckType, "Ping 请求/应答类型不同");
            Check(NetProtocol.PingType != NetProtocol.HeartbeatType &&
                  NetProtocol.PingType != NetProtocol.HeartbeatAckType, "Ping 类型不与心跳冲突");
            Check(NetProtocol.PingAckType != NetProtocol.HeartbeatType &&
                  NetProtocol.PingAckType != NetProtocol.HeartbeatAckType, "PingAck 类型不与心跳冲突");

            byte[] data = NetProtocol.Build(NetProtocol.PingAckType, NetPacketFlags.Ptc, 7u, null);
            Check(data.Length == NetProtocol.HeaderSize, "PingAck 空负载包长 = 13");

            bool parsed = NetProtocol.TryParse(data, 0, data.Length, out NetPacket packet, out int consumed);
            Check(parsed && consumed == data.Length, "PingAck 可被完整解析");
            Check(packet != null && packet.Type == NetProtocol.PingAckType, "解析出的类型 = PingAck");
            Check(packet != null && packet.TagID == 7u, "解析出的 tag 保持 = 7");
            Check(packet != null && packet.PayloadLength == 0, "解析出的负载为空");
        }

        private static void TestInitialState()
        {
            var client = new XNetClient();
            try
            {
                Check(client.State == NetLinkState.Idle, "新客户端状态 = Idle");
                Check(!client.IsConnected && !client.IsConnecting, "新客户端未连接");
                Check(client.ReconnectAttempt == 0, "重连次数初值 = 0");
                Check(client.LastRttMs == 0f, "RTT 初值 = 0");
                Check(client.SentPackets == 0 && client.SentBytes == 0, "发送统计初值 = 0");
                Check(client.ReceivedPackets == 0 && client.ReceivedBytes == 0, "接收统计初值 = 0");
                Check(!client.Ping(), "未连接时 Ping 返回 false");
                Check(!client.Send(EchoType, NetPacketFlags.Ptc, 0, null), "未连接时 Send 返回 false");

                client.ResetStats();
                Check(client.SentPackets == 0 && client.ReceivedPackets == 0, "ResetStats 后统计仍为 0");
            }
            finally
            {
                client.Dispose();
            }
        }

        private static void TestActiveDisconnect()
        {
            var client = new XNetClient { AutoReconnect = true };
            int disconnectCount = 0;
            int lastCode = 0;
            var states = new List<NetLinkState>();

            client.OnDisconnected += code => { disconnectCount++; lastCode = code; };
            client.OnStateChanged += state => states.Add(state);

            try
            {
                client.Disconnect();
                client.Update(0.016f);

                Check(client.State == NetLinkState.Disconnected, "主动断开后状态 = Disconnected");
                Check(disconnectCount == 1, "主动断开触发一次 OnDisconnected");
                Check(lastCode == NetErrorCode.Disconnected, "主动断开错误码 = Disconnected(-2)");
                Check(states.Contains(NetLinkState.Disconnected), "状态事件包含 Disconnected");

                // 用户主动断开不应自动重连
                for (int i = 0; i < 10; i++) client.Update(0.1f);
                Check(client.State == NetLinkState.Disconnected, "主动断开后不自动重连");
                Check(disconnectCount == 1, "主动断开后无额外断线事件");
            }
            finally
            {
                client.Dispose();
            }
        }

        private static void TestManagerProxy()
        {
            NetManager manager = NetManager.singleton;
            Check(manager.State == manager.Client.State, "NetManager.State 代理 Client.State");
            Check(manager.ReconnectAttempt == manager.Client.ReconnectAttempt, "NetManager.ReconnectAttempt 代理");
            Check(manager.LastRttMs == manager.Client.LastRttMs, "NetManager.LastRttMs 代理");
            Check(manager.SentPackets == manager.Client.SentPackets &&
                  manager.ReceivedPackets == manager.Client.ReceivedPackets, "NetManager 收发统计代理");
        }

        // ============================================================
        //  异步自测（真实 loopback TCP）
        // ============================================================

        public static string RunAsync()
        {
            if (_asyncRunning) return Tag + " ASYNC 已在进行中";

            _asyncPass = 0;
            _asyncTotal = 0;
            _asyncFailures.Clear();
            _asyncRunning = true;

            FrameworkDispatcher.StartCoroutine(RunAsyncRoutine());
            return Tag + " ASYNC 已启动";
        }

        private static IEnumerator RunAsyncRoutine()
        {
            var server = new LoopbackServer();
            var client = new XNetClient
            {
                AutoReconnect = true,
                UseExponentialBackoff = false,   // 固定短延迟，测试更快更稳定
                ReconnectDelay = 0.15f,
                MaxReconnectDelay = 0.5f,
                ReconnectJitter = 0f,
                MaxReconnectAttempts = 3,
                HeartbeatInterval = 30f,          // 测试期内不触发心跳
                IdleTimeout = 60f,
            };
            var dispatcher = new NetDispatcher { RpcTimeout = 1.5f };

            int connectedCount = 0;
            int disconnectedCount = 0;
            int lastDisconnectCode = 0;
            int rttEventCount = 0;
            var stateHistory = new List<NetLinkState>();

            client.OnConnected += () => connectedCount++;
            client.OnDisconnected += code => { disconnectedCount++; lastDisconnectCode = code; };
            client.OnStateChanged += state => stateHistory.Add(state);
            client.OnRttMeasured += _ => rttEventCount++;

            try
            {
                Check(server.Start(), "loopback 服务器启动");

                // —— 1. 连接 ——
                bool requested = client.Connect("127.0.0.1", server.Port, 3f);
                Check(requested, "Connect 请求已提交");
                yield return Pump(client, dispatcher, () => client.IsConnected, 5f);
                Check(client.IsConnected, "客户端已连接");
                Check(client.State == NetLinkState.Connected, "连接后状态 = Connected");
                Check(connectedCount == 1, "OnConnected 触发一次");
                Check(stateHistory.Contains(NetLinkState.Connecting), "状态事件包含 Connecting");

                // —— 2. RPC 回显 ——
                byte[] echoResponse = null;
                int echoLength = 0;
                bool echoDone = false;
                uint echoTag = dispatcher.BeginRpc(EchoType,
                    (buf, len) => { echoResponse = buf; echoLength = len; echoDone = true; },
                    _ => echoDone = true);
                byte[] echoPayload = { 11, 22, 33 };
                Check(client.Send(EchoType, NetPacketFlags.RpcRequest, echoTag, echoPayload), "RPC 请求发送成功");
                yield return Pump(client, dispatcher, () => echoDone, 3f);

                Check(echoDone, "RPC 回显回调已触发");
                Check(echoLength == 3 && echoResponse != null &&
                      echoResponse[0] == 11 && echoResponse[1] == 22 && echoResponse[2] == 33,
                      "RPC 回显负载一致");
                Check(client.SentPackets > 0 && client.SentBytes > 0, "发送统计已累加");
                Check(client.ReceivedPackets > 0 && client.ReceivedBytes > 0, "接收统计已累加");

                // —— 3. RPC 错误 ——
                int errorCode = 0;
                bool errorDone = false;
                uint errorTag = dispatcher.BeginRpc(ErrorType, null,
                    code => { errorCode = code; errorDone = true; });
                client.Send(ErrorType, NetPacketFlags.RpcRequest, errorTag, null);
                yield return Pump(client, dispatcher, () => errorDone, 3f);
                Check(errorDone && errorCode == ServerErrorCode, "RpcError 错误码透传 = 42");

                // —— 4. RPC 超时 ——
                dispatcher.RpcTimeout = 0.3f;
                int timeoutCode = 0;
                bool timeoutDone = false;
                uint silentTag = dispatcher.BeginRpc(SilentType, null,
                    code => { timeoutCode = code; timeoutDone = true; });
                client.Send(SilentType, NetPacketFlags.RpcRequest, silentTag, null);
                yield return Pump(client, dispatcher, () => timeoutDone, 2f);
                Check(timeoutDone && timeoutCode == NetErrorCode.Timeout, "无响应 RPC 超时 = Timeout(-1)");
                dispatcher.RpcTimeout = 1.5f;

                // —— 5. Ptc 推送 ——
                byte[] pushPayload = null;
                bool pushDone = false;
                dispatcher.RegisterPtc(PushType, packet => { pushPayload = packet.Payload; pushDone = true; });
                client.Send(PushRequestType, NetPacketFlags.Ptc, 0, null);
                yield return Pump(client, dispatcher, () => pushDone, 3f);
                Check(pushDone && pushPayload != null && pushPayload.Length == 3 &&
                      pushPayload[0] == 7 && pushPayload[2] == 9, "Ptc 推送路由到业务处理");
                dispatcher.UnregisterPtc(PushType);

                // —— 6. Ping / RTT ——
                float rtt = -1f;
                bool pingDone = false;
                Check(client.Ping(value => { rtt = value; pingDone = true; }), "Ping 发送成功");
                yield return Pump(client, dispatcher, () => pingDone, 3f);
                Check(pingDone && rtt >= 0f && rtt < 5000f, "Ping 往返毫秒数有效");
                Check(Mathf.Abs(client.LastRttMs - rtt) < 0.01f, "LastRttMs 与回调值一致");
                Check(rttEventCount > 0, "OnRttMeasured 事件已触发");

                // —— 7. 超限负载拒绝 ——
                byte[] huge = new byte[NetProtocol.MaxPacketSize - NetProtocol.BodyHeaderSize + 1];
                Check(!client.Send(EchoType, NetPacketFlags.Ptc, 0, huge), "超限负载被拒绝");
                Check(client.IsConnected, "拒绝超限包后连接保持");
                huge = null;

                // —— 8. 断线自动重连 ——
                int acceptBefore = server.AcceptedConnections;
                Check(client.Send(DropType, NetPacketFlags.Ptc, 0, null), "发送断线指令成功");
                yield return Pump(client, dispatcher, () => disconnectedCount >= 1, 3f);
                Check(disconnectedCount >= 1, "断线事件已触发");
                Check(lastDisconnectCode == NetErrorCode.Disconnected, "对端关闭错误码 = Disconnected(-2)");
                Check(stateHistory.Contains(NetLinkState.Reconnecting), "状态事件包含 Reconnecting");

                yield return Pump(client, dispatcher, () => connectedCount >= 2, 6f);
                Check(connectedCount == 2, "重连后再次触发 OnConnected");
                Check(client.IsConnected && client.State == NetLinkState.Connected, "重连后状态 = Connected");
                Check(server.AcceptedConnections > acceptBefore, "服务器接受了新连接");
                Check(client.ReconnectAttempt == 0, "重连成功后尝试次数清零");

                // 重连后链路可用
                bool echo2Done = false;
                uint echo2Tag = dispatcher.BeginRpc(EchoType, (buf, len) => echo2Done = true, _ => echo2Done = true);
                client.Send(EchoType, NetPacketFlags.RpcRequest, echo2Tag, echoPayload);
                yield return Pump(client, dispatcher, () => echo2Done, 3f);
                Check(echo2Done, "重连后 RPC 仍可用");

                // —— 9. 主动断开 ——
                int acceptsBeforeStop = server.AcceptedConnections;
                client.Disconnect();
                yield return Pump(client, dispatcher, () => !client.IsConnected, 2f);
                Check(client.State == NetLinkState.Disconnected, "主动断开后状态 = Disconnected");
                Check(!client.IsConnected, "主动断开后 IsConnected = false");

                for (int i = 0; i < 15; i++) Step(client, dispatcher);
                yield return new WaitForSeconds(0.4f);
                for (int i = 0; i < 5; i++) Step(client, dispatcher);
                Check(client.State == NetLinkState.Disconnected, "主动断开后不自动重连");
                Check(server.AcceptedConnections == acceptsBeforeStop, "主动断开后无新连接");

                // —— 10. 统计清零 ——
                client.ResetStats();
                Check(client.SentPackets == 0 && client.SentBytes == 0, "ResetStats 清零发送统计");
                Check(client.ReceivedPackets == 0 && client.ReceivedBytes == 0, "ResetStats 清零接收统计");
                Check(client.LastRttMs == 0f, "ResetStats 清零 RTT");
            }
            finally
            {
                client.Dispose();
                server.Dispose();

                _asyncRunning = false;

                bool ok = _asyncPass == _asyncTotal;
                string summary = Tag + " ASYNC 网络测试 " + (ok ? "PASS " : "FAIL ")
                                 + _asyncPass + "/" + _asyncTotal;
                XDebug.singleton.AddLog(summary);
                for (int i = 0; i < _asyncFailures.Count; i++)
                    XDebug.singleton.AddErrorLog(Tag + " ASYNC 失败: " + _asyncFailures[i]);
            }
        }

        // ============================================================
        //  驱动与断言
        // ============================================================

        private static IEnumerator Pump(XNetClient client, NetDispatcher dispatcher, Func<bool> done, float timeout)
        {
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < timeout)
            {
                Step(client, dispatcher);
                if (done != null && done()) yield break;
                yield return null;
            }
        }

        private static void Step(XNetClient client, NetDispatcher dispatcher)
        {
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
            client.Update(dt);
            while (client.Poll(out NetPacket packet))
                dispatcher.Dispatch(packet);
            dispatcher.Update(dt);
        }

        private static void Check(bool condition, string label)
        {
            // 异步协程内复用同一断言入口，避免同步/异步计数串台
            if (_asyncRunning)
            {
                AsyncCheck(condition, label);
                return;
            }

            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog(Tag + " PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog(Tag + " FAIL " + label);
            }
        }

        private static void AsyncCheck(bool condition, string label)
        {
            _asyncTotal++;
            if (condition)
            {
                _asyncPass++;
                XDebug.singleton.AddLog(Tag + " ASYNC PASS " + label);
            }
            else
            {
                _asyncFailures.Add(label);
                XDebug.singleton.AddErrorLog(Tag + " ASYNC FAIL " + label);
            }
        }

        // ============================================================
        //  本地回显服务器
        // ============================================================

        private sealed class LoopbackServer : IDisposable
        {
            private TcpListener _listener;
            private Thread _acceptThread;
            private volatile bool _running;
            private readonly List<TcpClient> _clients = new List<TcpClient>();
            private readonly object _lock = new object();
            private int _accepted;

            public int Port { get; private set; }
            public int AcceptedConnections => Volatile.Read(ref _accepted);

            public bool Start()
            {
                try
                {
                    _listener = new TcpListener(IPAddress.Loopback, 0);
                    _listener.Start();
                    Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
                    _running = true;

                    _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "P957LoopbackServer" };
                    _acceptThread.Start();
                    return true;
                }
                catch (Exception ex)
                {
                    XDebug.singleton.AddWarningLog(Tag + " loopback 服务器启动失败: " + ex.Message);
                    return false;
                }
            }

            private void AcceptLoop()
            {
                while (_running)
                {
                    try
                    {
                        TcpClient client = _listener.AcceptTcpClient();
                        Interlocked.Increment(ref _accepted);
                        lock (_lock) _clients.Add(client);

                        var thread = new Thread(() => ServeClient(client))
                        {
                            IsBackground = true,
                            Name = "P957LoopbackClient",
                        };
                        thread.Start();
                    }
                    catch
                    {
                        break;   // listener 已关闭
                    }
                }
            }

            private void ServeClient(TcpClient client)
            {
                try
                {
                    using (client)
                    {
                        Socket socket = client.Client;
                        byte[] buffer = new byte[8192];
                        int length = 0;

                        while (_running)
                        {
                            int received = socket.Receive(buffer, length, buffer.Length - length, SocketFlags.None);
                            if (received <= 0) break;
                            length += received;

                            int offset = 0;
                            bool keep = true;
                            while (keep)
                            {
                                bool ok = NetProtocol.TryParse(buffer, offset, length - offset,
                                                               out NetPacket packet, out int consumed);
                                if (!ok)
                                {
                                    if (consumed > 0) { offset += consumed; continue; }
                                    break;
                                }
                                offset += consumed;
                                keep = HandlePacket(client, socket, packet);
                            }

                            if (!keep) break;

                            if (offset > 0)
                            {
                                Buffer.BlockCopy(buffer, offset, buffer, 0, length - offset);
                                length -= offset;
                            }
                        }
                    }
                }
                catch
                {
                    // 客户端断开 / 服务器关闭
                }
                finally
                {
                    lock (_lock) _clients.Remove(client);
                }
            }

            private static bool HandlePacket(TcpClient client, Socket socket, NetPacket packet)
            {
                switch (packet.Type)
                {
                    case NetProtocol.HeartbeatType:
                        socket.Send(NetProtocol.Build(NetProtocol.HeartbeatAckType, NetPacketFlags.Ptc, 0, null));
                        return true;

                    case NetProtocol.PingType:
                        socket.Send(NetProtocol.Build(NetProtocol.PingAckType, NetPacketFlags.Ptc, packet.TagID, null));
                        return true;

                    case PushRequestType:
                        socket.Send(NetProtocol.Build(PushType, NetPacketFlags.Ptc, 0, new byte[] { 7, 8, 9 }));
                        return true;

                    case DropType:
                        try { client.Close(); } catch { }
                        return false;
                }

                if (packet.Flags == NetPacketFlags.RpcRequest)
                {
                    if (packet.Type == ErrorType)
                    {
                        socket.Send(NetProtocol.Build(packet.Type, NetPacketFlags.RpcError, packet.TagID,
                                                      BitConverter.GetBytes(ServerErrorCode)));
                    }
                    else if (packet.Type == SilentType)
                    {
                        // 故意不应答，制造 RPC 超时
                    }
                    else
                    {
                        socket.Send(NetProtocol.Build(packet.Type, NetPacketFlags.RpcResponse,
                                                      packet.TagID, packet.Payload));
                    }
                }
                return true;
            }

            public void Dispose()
            {
                _running = false;
                try { _listener?.Stop(); } catch { }
                _listener = null;

                lock (_lock)
                {
                    for (int i = 0; i < _clients.Count; i++)
                    {
                        try { _clients[i].Close(); } catch { }
                    }
                    _clients.Clear();
                }
            }
        }
    }
}
