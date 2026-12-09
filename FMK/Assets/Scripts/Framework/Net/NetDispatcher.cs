using System;
using System.Collections.Generic;
using NewFramework.Core;

namespace NewFramework.Net
{
    /// <summary>RPC 响应回调（对应原版 DelLuaRespond）。</summary>
    public delegate void NetRespond(byte[] buffer, int length);

    /// <summary>RPC 错误回调（对应原版 DelLuaError）。</summary>
    public delegate void NetError(int errorCode);

    /// <summary>
    /// 网络包分发器：Ptc 通知路由 + RPC 请求/响应配对 + 超时。
    ///
    /// 对应原版 ILuaNetwork 的语义：
    ///   LuaRigsterPtc  → RegisterPtc
    ///   LuaRigsterRPC  → RegisterRpc（按 type 注册默认响应/错误回调）
    ///   LuaSendPtc     → BeginRpc 之外的单向发送（由 NetManager 组包）
    ///   LuaSendRPC     → BeginRpc + 发送，响应按 tagId 回到对应回调
    ///
    /// 全部方法只在主线程调用（Dispatch 由 NetManager.Update 驱动）。
    /// </summary>
    public sealed class NetDispatcher
    {
        /// <summary>RPC 超时（秒），&lt;=0 不超时。</summary>
        public float RpcTimeout = 5f;

        private sealed class RpcEntry
        {
            public NetRespond OnRespond;
            public NetError OnError;
        }

        private sealed class PendingRpc
        {
            public uint Type;
            public RpcEntry Callback;
            public float Elapsed;
        }

        private readonly Dictionary<uint, Action<NetPacket>> _ptcHandlers = new Dictionary<uint, Action<NetPacket>>();
        private readonly Dictionary<uint, RpcEntry> _rpcDefaults = new Dictionary<uint, RpcEntry>();
        private readonly Dictionary<uint, PendingRpc> _pending = new Dictionary<uint, PendingRpc>();

        private uint _nextTag = 1;

        /// <summary>当前未完成的 RPC 数（诊断用）。</summary>
        public int PendingCount => _pending.Count;

        // ============================================================
        //  注册
        // ============================================================

        /// <summary>注册单向通知处理（原版 LuaRigsterPtc）。</summary>
        public void RegisterPtc(uint type, Action<NetPacket> handler)
        {
            if (handler == null) _ptcHandlers.Remove(type);
            else _ptcHandlers[type] = handler;
        }

        public void UnregisterPtc(uint type) => _ptcHandlers.Remove(type);

        /// <summary>按协议号注册默认 RPC 回调（原版 LuaRigsterRPC），SendRpc 未显式传回调时使用。</summary>
        public void RegisterRpc(uint type, NetRespond onRespond, NetError onError)
        {
            if (onRespond == null && onError == null)
            {
                _rpcDefaults.Remove(type);
                return;
            }
            _rpcDefaults[type] = new RpcEntry { OnRespond = onRespond, OnError = onError };
        }

        public void UnregisterRpc(uint type) => _rpcDefaults.Remove(type);

        public void Clear()
        {
            _ptcHandlers.Clear();
            _rpcDefaults.Clear();
            _pending.Clear();
        }

        // ============================================================
        //  RPC 发起
        // ============================================================

        /// <summary>
        /// 登记一次 RPC，返回 tagId 供发送方写入包头。
        /// onRespond/onError 为空时回落到 RegisterRpc 注册的默认回调。
        /// </summary>
        public uint BeginRpc(uint type, NetRespond onRespond, NetError onError)
        {
            RpcEntry entry;
            if (onRespond == null && onError == null)
                _rpcDefaults.TryGetValue(type, out entry);
            else
                entry = new RpcEntry { OnRespond = onRespond, OnError = onError };

            uint tag = NextTag();
            _pending[tag] = new PendingRpc { Type = type, Callback = entry, Elapsed = 0f };
            return tag;
        }

        /// <summary>取消一次 RPC（发送失败等场景），按错误回调通知。</summary>
        public void CancelRpc(uint tagId, int errorCode)
        {
            if (!_pending.TryGetValue(tagId, out PendingRpc pending)) return;
            _pending.Remove(tagId);
            pending.Callback?.OnError?.Invoke(errorCode);
        }

        /// <summary>断线时把所有未完成 RPC 以指定错误码结束。</summary>
        public void FailAll(int errorCode)
        {
            if (_pending.Count == 0) return;
            var list = new List<PendingRpc>(_pending.Values);
            _pending.Clear();
            for (int i = 0; i < list.Count; i++)
                list[i].Callback?.OnError?.Invoke(errorCode);
        }

        private uint NextTag()
        {
            for (int guard = 0; guard < 1000; guard++)
            {
                uint tag = _nextTag++;
                if (tag == 0) continue;                 // 0 保留给 Ptc/心跳
                if (!_pending.ContainsKey(tag)) return tag;
            }
            throw new InvalidOperationException("[NetDispatcher] tagId 分配失败");
        }

        // ============================================================
        //  分发
        // ============================================================

        /// <summary>处理一个已收到的包。返回 false 表示未匹配到任何处理者。</summary>
        public bool Dispatch(NetPacket packet)
        {
            if (packet == null) return false;

            switch (packet.Flags)
            {
                case NetPacketFlags.Ptc:
                case NetPacketFlags.RpcRequest:
                {
                    if (packet.Type == NetProtocol.HeartbeatType ||
                        packet.Type == NetProtocol.HeartbeatAckType ||
                        packet.Type == NetProtocol.PingType ||
                        packet.Type == NetProtocol.PingAckType)
                        return true;   // 心跳/Ping 属于传输层，业务层不感知

                    if (_ptcHandlers.TryGetValue(packet.Type, out var handler))
                    {
                        handler(packet);
                        return true;
                    }
                    return false;
                }

                case NetPacketFlags.RpcResponse:
                {
                    if (!_pending.TryGetValue(packet.TagID, out PendingRpc pending))
                    {
                        XDebug.singleton.AddWarningLog("[NetDispatcher] 收到未知 RPC 响应 tag=", packet.TagID.ToString(),
                                                      " type=", packet.Type.ToString());
                        return false;
                    }
                    _pending.Remove(packet.TagID);
                    pending.Callback?.OnRespond?.Invoke(packet.Payload, packet.PayloadLength);
                    return true;
                }

                case NetPacketFlags.RpcError:
                {
                    if (!_pending.TryGetValue(packet.TagID, out PendingRpc pending))
                    {
                        XDebug.singleton.AddWarningLog("[NetDispatcher] 收到未知 RPC 错误 tag=", packet.TagID.ToString());
                        return false;
                    }
                    _pending.Remove(packet.TagID);
                    pending.Callback?.OnError?.Invoke(NetProtocol.ReadErrorCode(packet));
                    return true;
                }

                default:
                    return false;
            }
        }

        /// <summary>推进 RPC 超时计时。</summary>
        public void Update(float deltaTime)
        {
            if (_pending.Count == 0 || RpcTimeout <= 0f) return;

            List<uint> expired = null;
            foreach (var kv in _pending)
            {
                kv.Value.Elapsed += deltaTime;
                if (kv.Value.Elapsed >= RpcTimeout)
                    (expired ??= new List<uint>()).Add(kv.Key);
            }
            if (expired == null) return;

            for (int i = 0; i < expired.Count; i++)
            {
                uint tag = expired[i];
                if (!_pending.TryGetValue(tag, out PendingRpc pending)) continue;
                _pending.Remove(tag);
                XDebug.singleton.AddWarningLog("[NetDispatcher] RPC 超时 tag=", tag.ToString(),
                                              " type=", pending.Type.ToString());
                pending.Callback?.OnError?.Invoke(NetErrorCode.Timeout);
            }
        }
    }
}
