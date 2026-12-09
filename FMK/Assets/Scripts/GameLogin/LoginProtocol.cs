using System;
using System.Text;

namespace GameLogin
{
    /// <summary>登录成功后的玩家基础信息。</summary>
    public struct PlayerInfo
    {
        public int PlayerId;
        public int Level;
        public int Diamond;
        public string Name;

        public override string ToString() => $"{Name}(id={PlayerId}, lv={Level}, diamond={Diamond})";
    }

    /// <summary>
    /// 登录协议（业务协议示例，跑在 NewFramework.Net 之上）。
    ///
    /// 请求 type=1001，payload：
    ///   [int32 accountLen][UTF8 account]
    /// 响应（RpcResponse）payload：
    ///   [int32 playerId][int32 level][int32 diamond][int32 nameLen][UTF8 name]
    /// 错误（RpcError）payload：
    ///   [int32 errorCode]
    /// </summary>
    public static class LoginProtocol
    {
        public const uint LoginType = 1001;

        public const int ErrorAccountNotFound = 1001;
        public const int ErrorServerMaintenance = 1002;
        public const int ErrorBadRequest = 1003;

        public static byte[] BuildRequest(string account)
        {
            byte[] name = Encoding.UTF8.GetBytes(account ?? string.Empty);
            var buffer = new byte[4 + name.Length];
            Buffer.BlockCopy(BitConverter.GetBytes(name.Length), 0, buffer, 0, 4);
            if (name.Length > 0) Buffer.BlockCopy(name, 0, buffer, 4, name.Length);
            return buffer;
        }

        public static string ParseAccount(byte[] payload)
        {
            if (payload == null || payload.Length < 4) return null;

            int len = BitConverter.ToInt32(payload, 0);
            if (len <= 0 || payload.Length < 4 + len) return null;

            return Encoding.UTF8.GetString(payload, 4, len);
        }

        public static byte[] BuildResponse(PlayerInfo info)
        {
            byte[] name = Encoding.UTF8.GetBytes(info.Name ?? string.Empty);
            var buffer = new byte[16 + name.Length];
            Buffer.BlockCopy(BitConverter.GetBytes(info.PlayerId), 0, buffer, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(info.Level), 0, buffer, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(info.Diamond), 0, buffer, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(name.Length), 0, buffer, 12, 4);
            if (name.Length > 0) Buffer.BlockCopy(name, 0, buffer, 16, name.Length);
            return buffer;
        }

        public static PlayerInfo ParseResponse(byte[] payload)
        {
            var info = new PlayerInfo();
            if (payload == null || payload.Length < 16) return info;

            info.PlayerId = BitConverter.ToInt32(payload, 0);
            info.Level = BitConverter.ToInt32(payload, 4);
            info.Diamond = BitConverter.ToInt32(payload, 8);

            int len = BitConverter.ToInt32(payload, 12);
            if (len > 0 && payload.Length >= 16 + len)
                info.Name = Encoding.UTF8.GetString(payload, 16, len);

            return info;
        }

        public static string DescribeError(int code)
        {
            switch (code)
            {
                case ErrorAccountNotFound: return "账号不存在";
                case ErrorServerMaintenance: return "服务器维护中";
                case ErrorBadRequest: return "请求参数错误";
                default: return "登录失败(" + code + ")";
            }
        }
    }
}
