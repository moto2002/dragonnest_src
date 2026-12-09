using System.Text;
using UnityEngine;
using XUtliPoolLib;

namespace NewFramework.Core
{
    /// <summary>
    /// P6-2：服务/日志统一自测（编辑态可跑）。
    /// 验证 ServiceRegistry 注册表语义（注册/覆盖/取/GetAlive Deprecated 清理/注销/清空）、
    /// AIMgrUtil 门面委托（Set→Get 往返）、GameDebug 薄门面调用不异常。
    /// 调用：NewFramework.Core.XServiceRegistryTest.RunAll()
    /// </summary>
    public static class XServiceRegistryTest
    {
        private static int _pass;
        private static int _total;
        private static readonly StringBuilder Fails = new StringBuilder();

        private static void Check(bool cond, string label)
        {
            _total++;
            if (cond) _pass++;
            else Fails.AppendLine("FAIL: " + label);
        }

        /// <summary>注册表语义验证用的小接口（ServiceRegistry 对任意接口类型工作）。</summary>
        private interface IFakeService
        {
            int Value { get; }
        }

        private sealed class FakeImpl : IFakeService
        {
            public int Value { get { return 1; } }
        }

        /// <summary>类型名带 Deprecated → GetAlive 视为未注册（与 AIMgrUtil 原语义一致）。</summary>
        private sealed class FakeImplDeprecated : IFakeService
        {
            public int Value { get { return 2; } }
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            // ---------- 注册表语义（IFakeService） ----------
            var reg = new ServiceRegistry();
            var a = new FakeImpl();
            reg.Register<IFakeService>(a);
            Check(ReferenceEquals(reg.Get<IFakeService>(), a), "注册后按接口取回同实例");
            Check(reg.IsRegistered<IFakeService>(), "IsRegistered");

            var b = new FakeImpl();
            reg.Register<IFakeService>(b);
            Check(ReferenceEquals(reg.Get<IFakeService>(), b), "重复注册覆盖旧实现");

            reg.Unregister<IFakeService>();
            Check(reg.Get<IFakeService>() == null && !reg.IsRegistered<IFakeService>(), "注销后未注册");

            // ---------- GetAlive：Deprecated 命名实现视为未注册 ----------
            reg.Register<IFakeService>(new FakeImplDeprecated());
            Check(reg.IsRegistered<IFakeService>() && reg.GetAlive<IFakeService>() == null,
                  "Deprecated 命名实现被 GetAlive 清理（视为未注册）");
            reg.Register<IFakeService>(a);
            Check(ReferenceEquals(reg.GetAlive<IFakeService>(), a), "重新注册后 GetAlive 恢复");

            reg.Clear();
            Check(reg.Get<IFakeService>() == null, "Clear 清空");

            // ---------- AIMgrUtil 门面委托（Default 注册表 + 真 IXAIGeneralMgr 实现往返） ----------
            var impl = new XAIRealGeneralMgr();
            AIMgrUtil.Set(impl);
            Check(ReferenceEquals(AIMgrUtil.GetAIMgrInterface(), (IXAIGeneralMgr)impl), "AIMgrUtil.Set→Get 往返同实例");
            Check(AIMgrUtil.GetAIMgrInterface() != null, "AIMgrUtil 非 Deprecated 实现 GetAlive 可取");
            AIMgrUtil.Set(impl); // 恢复生产注册（后续测试/实机共用 Default 表）

            // ---------- GameDebug 薄门面：调用不异常（输出统一走 XDebug） ----------
            GameDebug.singleton.Log("[测试] GameDebug.Log 经 XDebug 输出");
            GameDebug.singleton.Error("[测试] GameDebug.Error 经 XDebug 落盘");
            GameDebug.singleton.Green("[测试] GameDebug.Green");
            GameDebug.singleton.Yellow("[测试] GameDebug.Yellow");
            Check(true, "GameDebug 四种日志调用不异常");

            string result = "[P6-2] 服务/日志统一测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }
    }
}
