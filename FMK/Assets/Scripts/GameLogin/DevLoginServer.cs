#if UNITY_EDITOR
using UnityEditor;
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;
using NewFramework.Net;

namespace GameLogin
{
    /// <summary>
    /// 本地开发登录服务器（仅 Editor / Development Build）。
    ///
    /// 用途：没有真实后端时，让登录 UI → NetManager RPC 的完整链路可以跑通与调试。
    /// 协议与 <see cref="LoginProtocol"/> 一致：
    ///   - 账号 "bad"         → RpcError(ErrorAccountNotFound)
    ///   - 空账号             → RpcError(ErrorBadRequest)
    ///   - 其他任意非空账号   → 登录成功（id=10001, Lv=10, 钻石=1000，名字=账号）
    /// </summary>
    public static class DevLoginServer
    {
        private static TcpListener _listener;
        private static Thread _acceptThread;
        private static volatile bool _running;
        private static readonly List<TcpClient> _clients = new List<TcpClient>();
        private static readonly object _clientLock = new object();

        public static int Port { get; private set; }
        public static bool IsRunning => _running;

        /// <summary>启动（已运行且端口一致则复用）。</summary>
        public static bool EnsureStarted(int port = 7777)
        {
            if (_running && Port == port) return true;

            Stop();

            try
            {
                _listener = new TcpListener(IPAddress.Loopback, port);
                _listener.Start();
                Port = port;
                _running = true;

                _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "DevLoginServer" };
                _acceptThread.Start();

                Debug.Log("[DevLoginServer] listening 127.0.0.1:" + port);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DevLoginServer] 启动失败: " + ex.Message);
                _running = false;
                return false;
            }
        }

        public static void Stop()
        {
            _running = false;

            try { _listener?.Stop(); } catch { }
            _listener = null;

            lock (_clientLock)
            {
                for (int i = 0; i < _clients.Count; i++)
                {
                    try { _clients[i].Close(); } catch { }
                }
                _clients.Clear();
            }
        }

        // ============================================================
        //  连接处理
        // ============================================================

        private static void AcceptLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    lock (_clientLock) _clients.Add(client);

                    var thread = new Thread(delegate () { ServeClient(client); })
                    {
                        IsBackground = true,
                        Name = "DevLoginClient",
                    };
                    thread.Start();
                }
                catch (Exception)
                {
                    break;   // listener 已关闭
                }
            }
        }

        private static void ServeClient(TcpClient client)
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
                        for (int guard = 0; guard < 10000; guard++)
                        {
                            NetPacket packet;
                            int consumed;
                            bool ok = NetProtocol.TryParse(buffer, offset, length - offset, out packet, out consumed);
                            if (!ok)
                            {
                                if (consumed > 0) { offset += consumed; continue; }
                                break;
                            }

                            offset += consumed;
                            HandlePacket(socket, packet);
                        }

                        if (offset > 0)
                        {
                            Buffer.BlockCopy(buffer, offset, buffer, 0, length - offset);
                            length -= offset;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // 客户端断开/服务器关闭
            }
            finally
            {
                lock (_clientLock) _clients.Remove(client);
            }
        }

        private static void HandlePacket(Socket socket, NetPacket packet)
        {
            // 心跳：回 ack，客户端据此重置空闲计时
            if (packet.Type == NetProtocol.HeartbeatType)
            {
                socket.Send(NetProtocol.Build(NetProtocol.HeartbeatAckType, NetPacketFlags.Ptc, 0, null));
                return;
            }

            // Ping：原样回 PingAck（同 tagId），客户端据此计算 RTT
            if (packet.Type == NetProtocol.PingType)
            {
                socket.Send(NetProtocol.Build(NetProtocol.PingAckType, NetPacketFlags.Ptc, packet.TagID, null));
                return;
            }

            // 登录请求优先于通用 RPC 回显（否则登录会被回显覆盖，P9-3.3 修复）
            if (packet.Type != LoginProtocol.LoginType)
            {
                // P9-2.4：其余 RPC 请求一律回显（同 tag + 原 payload），供 Lua_Rpc 链路验证
                if (packet.Flags == NetPacketFlags.RpcRequest)
                {
                    socket.Send(NetProtocol.Build(packet.Type, NetPacketFlags.RpcResponse, packet.TagID, packet.Payload));
                    Debug.Log("[DevLoginServer] Echo RPC type=" + packet.Type + " tag=" + packet.TagID
                              + " len=" + packet.PayloadLength);
                    return;
                }
                return;
            }

            string account = LoginProtocol.ParseAccount(packet.Payload);
            if (string.IsNullOrEmpty(account))
            {
                SendError(socket, packet.TagID, LoginProtocol.ErrorBadRequest);
                return;
            }
            if (account == "bad")
            {
                SendError(socket, packet.TagID, LoginProtocol.ErrorAccountNotFound);
                return;
            }

            var info = new PlayerInfo
            {
                PlayerId = 10001,
                Level = 10,
                Diamond = 1000,
                Name = account,
            };
            byte[] response = LoginProtocol.BuildResponse(info);
            socket.Send(NetProtocol.Build(packet.Type, NetPacketFlags.RpcResponse, packet.TagID, response));
            Debug.Log("[DevLoginServer] 登录成功: " + account);
        }

        private static void SendError(Socket socket, uint tag, int errorCode)
        {
            byte[] payload = BitConverter.GetBytes(errorCode);
            socket.Send(NetProtocol.Build(LoginProtocol.LoginType, NetPacketFlags.RpcError, tag, payload));
            Debug.Log("[DevLoginServer] 登录失败 code=" + errorCode);
        }
    }
}
#endif

#if UNITY_EDITOR
namespace GameLogin
{
    /// <summary>编辑器菜单：手动启停本地登录服务器。</summary>
    public static class DevLoginServerMenu
    {
        [MenuItem("Tools/Dev Login Server/Start")]
        public static void StartServer() => DevLoginServer.EnsureStarted(7777);

        [MenuItem("Tools/Dev Login Server/Stop")]
        public static void StopServer() => DevLoginServer.Stop();
    }
}
#endif
