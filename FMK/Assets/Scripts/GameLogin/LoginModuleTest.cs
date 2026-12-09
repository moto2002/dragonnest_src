using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Net;
using NewFramework.UnityBridge;

namespace GameLogin
{
    /// <summary>
    /// P9-5.8 登录模块自测（本地 loopback 登录服务器，不写入 PlayerSession）。
    ///
    /// Play 中：
    ///   GameLogin.LoginModuleTest.RunAll()    → 账号校验、登录协议编解码、错误码文案
    ///   GameLogin.LoginModuleTest.RunAsync()  → 登录成功、账号不存在、传输失败自动重试、
    ///                                            登录超时、主动取消、并发保护
    /// </summary>
    public static class LoginModuleTest
    {
        private const string Tag = "[P9-5.8]";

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

            TestValidation();
            TestProtocol();
            TestDefaults();

            bool ok = _pass == _total;
            string summary = Tag + " 登录模块测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog(Tag + " 失败: " + _failures[i]);
            return summary;
        }

        private static void TestValidation()
        {
            Check(!LoginService.ValidateAccount(null, out string e1) && e1 == "请输入账号", "空账号被拒绝");
            Check(!LoginService.ValidateAccount(string.Empty, out string e2) && e2 == "请输入账号", "空字符串账号被拒绝");
            Check(!LoginService.ValidateAccount("a b", out string e3) && e3.Contains("空格"), "含空格账号被拒绝");
            Check(!LoginService.ValidateAccount("a\tb", out string e4) && e4.Contains("空格"), "含制表符账号被拒绝");
            Check(!LoginService.ValidateAccount("abc\n", out string e5) && e5.Contains("空格"), "含换行账号被拒绝");
            Check(!LoginService.ValidateAccount(new string('a', 129), out string e6) && e6.Contains("128"), "超长账号被拒绝");

            Check(LoginService.ValidateAccount("guest10001", out _), "普通账号通过校验");
            Check(LoginService.ValidateAccount("游客10001", out _), "中文账号通过校验");
            Check(LoginService.ValidateAccount(new string('t', 128), out _), "128 长度边界通过");
        }

        private static void TestProtocol()
        {
            byte[] request = LoginProtocol.BuildRequest("guest10001");
            Check(LoginProtocol.ParseAccount(request) == "guest10001", "登录请求可往返解析");

            var info = new PlayerInfo { PlayerId = 20001, Level = 12, Diamond = 500, Name = "游客甲" };
            byte[] response = LoginProtocol.BuildResponse(info);
            PlayerInfo parsed = LoginProtocol.ParseResponse(response);
            Check(parsed.PlayerId == 20001 && parsed.Level == 12 && parsed.Diamond == 500, "登录响应数值字段往返一致");
            Check(parsed.Name == "游客甲", "登录响应中文名字往返一致");

            Check(LoginProtocol.DescribeError(LoginProtocol.ErrorAccountNotFound) == "账号不存在", "错误码 1001 文案");
            Check(LoginProtocol.DescribeError(LoginProtocol.ErrorServerMaintenance) == "服务器维护中", "错误码 1002 文案");
            Check(LoginProtocol.DescribeError(LoginProtocol.ErrorBadRequest) == "请求参数错误", "错误码 1003 文案");
            Check(LoginProtocol.DescribeError(9999).Contains("9999"), "未知错误码带原始码");
        }

        private static void TestDefaults()
        {
            LoginService login = LoginService.singleton;
            Check(!login.IsBusy, "空闲时 IsBusy = false");
            Check(login.State == LoginState.Idle || login.State == LoginState.Failed ||
                  login.State == LoginState.Cancelled || login.State == LoginState.Succeeded,
                  "状态为已结算态之一（无残留进行中）");
            Check(login.AutoRetry, "默认开启自动重试");
            Check(login.MaxRetries >= 1, "默认至少 1 次重试");
            Check(login.RetryDelay > 0f, "默认重试间隔 > 0");
            Check(login.Player.PlayerId >= 0, "Player 可安全读取");
        }

        // ============================================================
        //  异步自测（真实 loopback 登录服务器）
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
            var server = new LoopbackLoginServer();
            LoginService login = LoginService.singleton;
            SessionKeeper.singleton.Disarm();

            string oldHost = login.Host;
            int oldPort = login.Port;
            float oldTimeout = login.Timeout;
            bool oldAutoRetry = login.AutoRetry;
            int oldMaxRetries = login.MaxRetries;
            float oldRetryDelay = login.RetryDelay;
            bool oldPersist = login.PersistSession;
            bool oldArm = login.ArmSession;
            bool autoReconnectBefore = NetManager.singleton.Client.AutoReconnect;

            var stateHistory = new List<LoginState>();
            Action<LoginState> stateHandler = state => stateHistory.Add(state);

            try
            {
                if (login.IsBusy) login.Cancel();
                NetManager.singleton.Disconnect();
                yield return null;
                yield return null;

                Check(server.Start(), "loopback 登录服务器启动");

                login.Host = "127.0.0.1";
                login.Port = server.Port;
                login.Timeout = 1.5f;
                login.AutoRetry = true;
                login.MaxRetries = 1;
                login.RetryDelay = 0.15f;
                login.PersistSession = false;   // 测试不污染真实登录态
                login.ArmSession = false;
                login.OnStateChanged += stateHandler;

                // —— 1. 登录成功 + 并发保护 ——
                bool done = false;
                PlayerInfo info = default;
                string fail = null;
                login.Login("guest10001",
                    result => { info = result; done = true; },
                    error => { fail = error; done = true; });

                AsyncCheck(login.IsBusy, "登录开始后 IsBusy = true");
                AsyncCheck(login.RetryCount == 0, "首次登录重试次数 = 0");

                string busyError = null;
                login.Login("guest10001", _ => { }, error => busyError = error);
                AsyncCheck(busyError == "正在登录中，请稍候", "并发登录被拒绝");

                yield return WaitUntil(() => done, 8f);

                AsyncCheck(done, "登录回调已触发");
                AsyncCheck(string.IsNullOrEmpty(fail) && info.PlayerId == 20001, "登录成功返回 PlayerId=20001");
                AsyncCheck(info.Name == "guest10001" && info.Diamond == 500, "登录成功返回账号与钻石");
                AsyncCheck(login.State == LoginState.Succeeded, "登录后状态 = Succeeded");
                AsyncCheck(login.LastError == null, "成功后 LastError 为空");
                AsyncCheck(!login.IsBusy, "成功后 IsBusy = false");
                AsyncCheck(stateHistory.Contains(LoginState.Connecting), "状态包含 Connecting");
                AsyncCheck(stateHistory.Contains(LoginState.Authenticating), "状态包含 Authenticating");

                // —— 2. 账号不存在（业务错误不重试） ——
                done = false; fail = null;
                login.Login("bad", _ => done = true, error => { fail = error; done = true; });
                yield return WaitUntil(() => done, 6f);

                AsyncCheck(done && fail == "账号不存在", "账号不存在返回业务文案");
                AsyncCheck(login.State == LoginState.Failed, "业务失败状态 = Failed");
                AsyncCheck(login.RetryCount == 0, "业务错误不重试");
                AsyncCheck(login.LastError == "账号不存在", "LastError 记录业务错误");

                // —— 3. 传输失败自动重试（首连被服务端掐断） ——
                done = false; fail = null; info = default;
                login.Login("droponce",
                    result => { info = result; done = true; },
                    error => { fail = error; done = true; });
                yield return WaitUntil(() => done, 10f);

                AsyncCheck(done && string.IsNullOrEmpty(fail), "重试后登录成功");
                AsyncCheck(info.Name == "droponce", "重试成功后账号正确");
                AsyncCheck(login.RetryCount == 1, "记录到 1 次重试");
                AsyncCheck(login.State == LoginState.Succeeded, "重试成功状态 = Succeeded");

                // —— 4. 登录超时（重试后仍失败） ——
                login.Timeout = 0.4f;
                login.RetryDelay = 0.1f;
                done = false; fail = null;
                login.Login("timeout", _ => done = true, error => { fail = error; done = true; });
                yield return WaitUntil(() => done, 8f);

                AsyncCheck(done && fail == "登录超时", "超时失败返回登录超时");
                AsyncCheck(login.RetryCount == 1, "超时按配置重试 1 次");
                AsyncCheck(login.State == LoginState.Failed, "超时状态 = Failed");

                // —— 5. 主动取消 ——
                login.Timeout = 3f;
                login.MaxRetries = 0;
                done = false; fail = null;
                login.Login("timeout", _ => done = true, error => { fail = error; done = true; });
                yield return null;
                login.Cancel();
                yield return WaitUntil(() => done, 3f);

                AsyncCheck(done && fail == "已取消", "取消返回已取消");
                AsyncCheck(login.State == LoginState.Cancelled, "取消状态 = Cancelled");
                AsyncCheck(!login.IsBusy, "取消后 IsBusy = false");

                // —— 6. 网络配置复原 ——
                AsyncCheck(NetManager.singleton.Client.AutoReconnect == autoReconnectBefore,
                           "登录结束后恢复 AutoReconnect 原值");
            }
            finally
            {
                login.OnStateChanged -= stateHandler;
                if (login.IsBusy) login.Cancel();

                login.Host = oldHost;
                login.Port = oldPort;
                login.Timeout = oldTimeout;
                login.AutoRetry = oldAutoRetry;
                login.MaxRetries = oldMaxRetries;
                login.RetryDelay = oldRetryDelay;
                login.PersistSession = oldPersist;
                login.ArmSession = oldArm;
                NetManager.singleton.Client.AutoReconnect = autoReconnectBefore;

                server.Dispose();

                _asyncRunning = false;

                bool ok = _asyncPass == _asyncTotal;
                string summary = Tag + " ASYNC 登录测试 " + (ok ? "PASS " : "FAIL ")
                                 + _asyncPass + "/" + _asyncTotal;
                XDebug.singleton.AddLog(summary);
                for (int i = 0; i < _asyncFailures.Count; i++)
                    XDebug.singleton.AddErrorLog(Tag + " ASYNC 失败: " + _asyncFailures[i]);
            }
        }

        // ============================================================
        //  断言与等待
        // ============================================================

        private static IEnumerator WaitUntil(Func<bool> condition, float timeout)
        {
            float start = Time.realtimeSinceStartup;
            while (!condition() && Time.realtimeSinceStartup - start < timeout)
                yield return null;
        }

        private static void Check(bool condition, string label)
        {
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
        //  本地登录服务器（成功 / bad / timeout / droponce）
        // ============================================================

        private sealed class LoopbackLoginServer : IDisposable
        {
            private const string DropOnceAccount = "droponce";
            private const string TimeoutAccount = "timeout";

            private TcpListener _listener;
            private Thread _acceptThread;
            private volatile bool _running;
            private readonly List<TcpClient> _clients = new List<TcpClient>();
            private readonly object _lock = new object();
            private int _dropOnceServiced;

            public int Port { get; private set; }

            public bool Start()
            {
                try
                {
                    _listener = new TcpListener(IPAddress.Loopback, 0);
                    _listener.Start();
                    Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
                    _running = true;

                    _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "P958LoginServer" };
                    _acceptThread.Start();
                    return true;
                }
                catch (Exception ex)
                {
                    XDebug.singleton.AddWarningLog(Tag + " 登录服务器启动失败: " + ex.Message);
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
                        lock (_lock) _clients.Add(client);

                        var thread = new Thread(() => ServeClient(client))
                        {
                            IsBackground = true,
                            Name = "P958LoginClient",
                        };
                        thread.Start();
                    }
                    catch
                    {
                        break;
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

            private bool HandlePacket(TcpClient client, Socket socket, NetPacket packet)
            {
                if (packet.Type == NetProtocol.HeartbeatType)
                {
                    socket.Send(NetProtocol.Build(NetProtocol.HeartbeatAckType, NetPacketFlags.Ptc, 0, null));
                    return true;
                }
                if (packet.Type == NetProtocol.PingType)
                {
                    socket.Send(NetProtocol.Build(NetProtocol.PingAckType, NetPacketFlags.Ptc, packet.TagID, null));
                    return true;
                }

                if (packet.Flags != NetPacketFlags.RpcRequest) return true;

                if (packet.Type != LoginProtocol.LoginType)
                {
                    socket.Send(NetProtocol.Build(packet.Type, NetPacketFlags.RpcResponse,
                                                  packet.TagID, packet.Payload));
                    return true;
                }

                string account = LoginProtocol.ParseAccount(packet.Payload);
                if (string.IsNullOrEmpty(account))
                {
                    SendError(socket, packet.TagID, LoginProtocol.ErrorBadRequest);
                    return true;
                }
                if (account == "bad")
                {
                    SendError(socket, packet.TagID, LoginProtocol.ErrorAccountNotFound);
                    return true;
                }
                if (account == TimeoutAccount)
                {
                    return true;   // 故意不应答
                }
                if (account == DropOnceAccount && Interlocked.Exchange(ref _dropOnceServiced, 1) == 0)
                {
                    // 第一次登录直接掐断连接，驱动客户端走重试
                    try { client.Close(); } catch { }
                    return false;
                }

                var info = new PlayerInfo
                {
                    PlayerId = 20001,
                    Level = 12,
                    Diamond = 500,
                    Name = account,
                };
                socket.Send(NetProtocol.Build(LoginProtocol.LoginType, NetPacketFlags.RpcResponse,
                                              packet.TagID, LoginProtocol.BuildResponse(info)));
                return true;
            }

            private static void SendError(Socket socket, uint tag, int code)
            {
                socket.Send(NetProtocol.Build(LoginProtocol.LoginType, NetPacketFlags.RpcError,
                                              tag, BitConverter.GetBytes(code)));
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
