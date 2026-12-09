using XUtliPoolLib;

/// <summary>
/// BD 任务库取感知接口的唯一入口。
///
/// P3-2：去掉旧服务定位依赖——不再经 XSingleton&lt;XInterfaceMgr&gt; + XCommon hash 查接口表，
/// 改为组合根（BDBehaviorDemo）显式 <see cref="Set"/>；任务侧仍只调 <see cref="GetAIMgrInterface"/>。
/// P6-2：双注册收敛——静态字段改为委托统一 <see cref="NewFramework.Core.ServiceRegistry"/>，
/// 本类仅保留兼容门面（Deprecated 清理语义保留：过期实现视为未注册，由组合根重新注册）。
/// </summary>
public class AIMgrUtil
{
	private static readonly NewFramework.Core.ServiceRegistry Registry = NewFramework.Core.ServiceRegistry.Default;

	/// <summary>组合根注册感知接口实现（覆盖旧值）。</summary>
	public static void Set(IXAIGeneralMgr mgr)
	{
		Registry.Register<IXAIGeneralMgr>(mgr);
	}

	public static IXAIGeneralMgr GetAIMgrInterface()
	{
		return Registry.GetAlive<IXAIGeneralMgr>();
	}
}
