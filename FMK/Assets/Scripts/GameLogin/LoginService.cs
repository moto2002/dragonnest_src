using System;
using NewFramework.Core;
using NewFramework.Net;

namespace GameLogin
{
    /// <summary>登录状态（UI 可订阅 OnStateChanged 驱动按钮/提示）。</summary>
    public enum LoginState
    {
        Idle = 0,
        Connecting,      // 等待 TCP 连接建立
        Authenticating,  // 已发登录 RPC，等待响应
        Succeeded,
        Failed,
        Cancelled,
    }

    /// <summary>
    /// 登录服务：把登录 UI 接到 NetManager 的 RPC 链路。
    ///
    /// 流程：
    ///   1. 账号校验 → 未连接则 Connect(host, port)，连接成功后发 RPC；
    ///   2. 已连接则直接 SendRpc(type=1001)；
    ///   3. 成功 → onOk(PlayerInfo)；失败（RPC 错误 / 超时 / 断线 / 连接失败）→ onFail(中文提示)；
    ///   4. 传输类失败（连接失败/断线/发送失败/超时）可按 AutoRetry/MaxRetries 自动重试；
    ///      业务错误（账号不存在/维护/参数错误）不重试。
    ///
    /// 登录期间会临时关闭 XNetClient 的自动重连，重试完全由本服务控制，避免双重重连。
    /// </summary>
    public sealed class LoginService : Singleton<LoginService>
    {
        /// <summary>登录服务器地址（Bootstrap 可覆盖；生产从 IPlatform.GetLoginServer 解析）。</summary>
        public string Host = "127.0.0.1";
        public int Port = 7777;

        /// <summary>单次登录尝试超时（秒），覆盖连接 + RPC。</summary>
        public float Timeout = 8f;

        /// <summary>传输类失败是否自动重试。</summary>
        public bool AutoRetry = true;

        /// <summary>传输类失败最大重试次数（一次登录流程内）。</summary>
        public int MaxRetries = 1;

        /// <summary>两次尝试之间的等待（秒）。</summary>
        public float RetryDelay = 0.5f;

        /// <summary>登录成功是否写入登录态（PlayerSession）。</summary>
        public bool PersistSession = true;

        /// <summary>登录成功是否交给 SessionKeeper 守护（心跳 + 断线恢复）。</summary>
        public bool ArmSession = true;

        public bool IsBusy { get; private set; }
        public PlayerInfo Player { get; private set; }

        /// <summary>当前登录状态。</summary>
        public LoginState State { get; private set; } = LoginState.Idle;

        /// <summary>本次登录流程已重试次数。</summary>
        public int RetryCount { get; private set; }

        /// <summary>最近一次失败原因（成功后清空）。</summary>
        public string LastError { get; private set; }

        /// <summary>状态变化（主线程）。</summary>
        public event Action<LoginState> OnStateChanged;

        private Action<PlayerInfo> _onOk;
        private Action<string> _onFail;
        private string _account;
        private float _timer;
        private uint _tickId;

        private bool _awaitingConnect;
        private bool _retryPending;
        private float _retryTimer;
        private bool _prevAutoReconnect;

        private readonly Action _connectedHandler;
        private readonly Action<int> _disconnectedHandler;

        public LoginService()
        {
            _connectedHandler = HandleConnected;
            _disconnectedHandler = HandleDisconnected;
        }

        // ============================================================
        //  登录入口
        // ============================================================

        public void Login(string account, Action<PlayerInfo> onOk, Action<string> onFail)
        {
            if (IsBusy)
            {
                onFail?.Invoke("正在登录中，请稍候");
                return;
            }
            if (!ValidateAccount(account, out string invalid))
            {
                LastError = invalid;
                SetState(LoginState.Failed);
                onFail?.Invoke(invalid);
                return;
            }

            IsBusy = true;
            _account = account;
            _onOk = onOk;
            _onFail = onFail;
            RetryCount = 0;
            LastError = null;
            _retryPending = false;
            _retryTimer = 0f;

            var net = NetManager.singleton;
            // 登录期间由本服务控制重试节奏，关闭传输层自动重连
            _prevAutoReconnect = net.Client.AutoReconnect;
            net.Client.AutoReconnect = false;

            net.OnConnected += _connectedHandler;
            net.OnDisconnected += _disconnectedHandler;
            if (_tickId == 0) _tickId = TickManager.singleton.Register(Tick);

            XDebug.singleton.AddLog("[Login] 开始登录: ", account, " → ", Host, ":", Port.ToString());
            StartAttempt();
        }

        /// <summary>取消当前登录（回调 onFail("已取消")）。</summary>
        public void Cancel()
        {
            if (!IsBusy) return;
            FinishFail("已取消", true);
        }

        /// <summary>
        /// 结算钻石（任务奖励等业务奖励入口），并同步持久化登录态，
        /// 保证下次自动登录拿到的仍是结算后的数据。
        /// </summary>
        public void AddDiamond(int amount)
        {
            if (amount == 0 || Player.PlayerId <= 0) return;

            PlayerInfo info = Player;
            info.Diamond = Math.Max(0, info.Diamond + amount);
            Player = info;

            if (PersistSession && !string.IsNullOrEmpty(PlayerSession.Account))
                PlayerSession.Save(PlayerSession.Account, info, Host, Port);
        }

        /// <summary>
        /// 账号合法性：非空、长度 ≤128、不含空白/控制字符（SDK token 也可能走这里，故上限放宽）。
        /// </summary>
        public static bool ValidateAccount(string account, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(account))
            {
                error = "请输入账号";
                return false;
            }
            if (account.Length > 128)
            {
                error = "账号长度不能超过 128";
                return false;
            }
            for (int i = 0; i < account.Length; i++)
            {
                char c = account[i];
                if (char.IsWhiteSpace(c) || char.IsControl(c))
                {
                    error = "账号不能包含空格或控制字符";
                    return false;
                }
            }
            return true;
        }

        // ============================================================
        //  尝试 / 重试
        // ============================================================

        private void StartAttempt()
        {
            var net = NetManager.singleton;
            _timer = 0f;

            if (net.IsConnected)
            {
                _awaitingConnect = false;
                SetState(LoginState.Authenticating);
                SendRequest();
                return;
            }

            _awaitingConnect = true;
            SetState(LoginState.Connecting);
            if (!net.Connect(Host, Port, 5f))
                HandleAttemptFailure("无法连接服务器", NetErrorCode.ConnectFailed);
        }

        private void HandleAttemptFailure(string error, int code)
        {
            if (AutoRetry && IsRetryable(code) && RetryCount < MaxRetries)
            {
                RetryCount++;
                _retryPending = true;
                _retryTimer = 0f;
                XDebug.singleton.AddWarningLog("[Login] 可重试失败: ", error,
                                              "，", RetryDelay.ToString("F2"), "s 后进行第 ",
                                              RetryCount.ToString(), " 次重试");
                SetState(LoginState.Connecting);
                return;
            }

            FinishFail(error, false);
        }

        private static bool IsRetryable(int code)
        {
            return code == NetErrorCode.ConnectFailed
                || code == NetErrorCode.Disconnected
                || code == NetErrorCode.SendFailed
                || code == NetErrorCode.Timeout;
        }

        // ============================================================
        //  网络回调
        // ============================================================

        private void HandleConnected()
        {
            if (!IsBusy || _retryPending || !_awaitingConnect) return;

            _awaitingConnect = false;
            _timer = 0f;
            SetState(LoginState.Authenticating);
            SendRequest();
        }

        private void HandleDisconnected(int code)
        {
            if (!IsBusy || _retryPending) return;

            HandleAttemptFailure(code == NetErrorCode.ConnectFailed
                ? "无法连接服务器"
                : "连接已断开(" + code + ")", code);
        }

        private void SendRequest()
        {
            byte[] request = LoginProtocol.BuildRequest(_account);
            bool sent = NetManager.singleton.SendRpc(
                LoginProtocol.LoginType, request, HandleResponse, HandleError);

            if (!sent) HandleAttemptFailure("发送登录请求失败", NetErrorCode.SendFailed);
        }

        private void HandleResponse(byte[] payload, int length)
        {
            if (!IsBusy) return;

            PlayerInfo info = LoginProtocol.ParseResponse(payload);
            if (info.PlayerId <= 0)
            {
                FinishFail("登录响应异常", false);
                return;
            }

            XDebug.singleton.AddLog("[Login] 成功: ", info.ToString());
            FinishOk(info);
        }

        private void HandleError(int errorCode)
        {
            if (!IsBusy) return;
            HandleAttemptFailure(LoginProtocol.DescribeError(errorCode), errorCode);
        }

        private void Tick(float deltaTime)
        {
            if (!IsBusy) return;

            if (_retryPending)
            {
                _retryTimer += deltaTime;
                if (_retryTimer < RetryDelay) return;

                _retryPending = false;
                StartAttempt();
                return;
            }

            _timer += deltaTime;
            if (_timer >= Timeout) HandleAttemptFailure("登录超时", NetErrorCode.Timeout);
        }

        // ============================================================
        //  收尾
        // ============================================================

        private void FinishOk(PlayerInfo info)
        {
            Player = info;
            LastError = null;
            SetState(LoginState.Succeeded);

            string account = _account;
            Action<PlayerInfo> ok = _onOk;
            Cleanup();

            // 持久化登录态 + 交给会话守护（断线自动恢复）
            if (PersistSession && !string.IsNullOrEmpty(account))
                PlayerSession.Save(account, info, Host, Port);
            if (ArmSession && !string.IsNullOrEmpty(account))
                SessionKeeper.singleton.Arm(account);

            ok?.Invoke(info);
        }

        private void FinishFail(string error, bool cancelled)
        {
            Action<string> fail = _onFail;
            LastError = error;
            XDebug.singleton.AddWarningLog("[Login] 失败: ", error);
            SetState(cancelled ? LoginState.Cancelled : LoginState.Failed);
            Cleanup();
            fail?.Invoke(error);
        }

        private void Cleanup()
        {
            IsBusy = false;
            _onOk = null;
            _onFail = null;
            _account = null;
            _awaitingConnect = false;
            _retryPending = false;
            _retryTimer = 0f;

            var net = NetManager.singleton;
            net.OnConnected -= _connectedHandler;
            net.OnDisconnected -= _disconnectedHandler;
            net.Client.AutoReconnect = _prevAutoReconnect;

            if (_tickId != 0)
            {
                TickManager.singleton.Unregister(_tickId);
                _tickId = 0;
            }
        }

        private void SetState(LoginState next)
        {
            if (State == next) return;
            State = next;
            OnStateChanged?.Invoke(next);
        }
    }
}
