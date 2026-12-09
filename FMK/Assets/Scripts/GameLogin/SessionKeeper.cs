using System;
using NewFramework.Core;
using NewFramework.Net;

namespace GameLogin
{
    /// <summary>
    /// 会话守护：登录成功后接管长连接的心跳与断线恢复。
    ///
    /// 联动逻辑：
    ///   1. Arm() 后调整心跳参数（5s 心跳 / 20s 空闲超时）并开启自动重连；
    ///   2. 断线 → OnSessionLost（UI 显示“重连中…”），XNetClient 自动重连；
    ///   3. 重连成功 → 用持久化的账号静默重新登录（恢复会话）；
    ///   4. 恢复失败 → 解除守护并通知 UI（由玩家手动重新登录）。
    /// </summary>
    public sealed class SessionKeeper : Singleton<SessionKeeper>
    {
        public bool IsArmed { get; private set; }
        public bool IsRecovering { get; private set; }
        public int RecoverAttempts { get; private set; }

        /// <summary>连接断开，进入重连。</summary>
        public event Action OnSessionLost;

        /// <summary>重连并重新登录成功。</summary>
        public event Action OnSessionRecovered;

        /// <summary>恢复失败（参数为错误文案）。</summary>
        public event Action<string> OnRecoveryFailed;

        private string _account;
        private readonly Action<int> _disconnectedHandler;
        private readonly Action _connectedHandler;

        public SessionKeeper()
        {
            _disconnectedHandler = HandleDisconnected;
            _connectedHandler = HandleConnected;
        }

        // ============================================================
        //  接管 / 解除
        // ============================================================

        public void Arm(string account)
        {
            if (string.IsNullOrEmpty(account)) return;

            _account = account;
            if (IsArmed) return;

            IsArmed = true;
            IsRecovering = false;
            RecoverAttempts = 0;

            var net = NetManager.singleton;
            net.OnDisconnected += _disconnectedHandler;
            net.OnConnected += _connectedHandler;

            net.Client.AutoReconnect = true;
            net.Client.ReconnectDelay = 2f;
            net.Client.MaxReconnectAttempts = 8;
            net.Client.HeartbeatInterval = 5f;
            net.Client.IdleTimeout = 20f;

            XDebug.singleton.AddLog("[SessionKeeper] armed: ", account);
        }

        public void Disarm()
        {
            if (!IsArmed) return;

            IsArmed = false;
            IsRecovering = false;

            var net = NetManager.singleton;
            net.OnDisconnected -= _disconnectedHandler;
            net.OnConnected -= _connectedHandler;

            XDebug.singleton.AddLog("[SessionKeeper] disarmed");
        }

        // ============================================================
        //  网络事件
        // ============================================================

        private void HandleDisconnected(int code)
        {
            if (!IsArmed) return;

            IsRecovering = true;
            RecoverAttempts = 0;
            XDebug.singleton.AddWarningLog("[SessionKeeper] 会话断开 code=", code.ToString(), "，等待自动重连");
            OnSessionLost?.Invoke();
        }

        private void HandleConnected()
        {
            if (!IsArmed || !IsRecovering) return;

            RecoverAttempts++;
            XDebug.singleton.AddLog("[SessionKeeper] 重连成功，恢复会话 #", RecoverAttempts.ToString());

            LoginService.singleton.Login(
                _account,
                info =>
                {
                    IsRecovering = false;
                    XDebug.singleton.AddLog("[SessionKeeper] 会话已恢复: ", info.ToString());
                    OnSessionRecovered?.Invoke();
                },
                error =>
                {
                    XDebug.singleton.AddWarningLog("[SessionKeeper] 会话恢复失败: ", error);
                    Disarm();
                    OnRecoveryFailed?.Invoke(error);
                });
        }
    }
}
