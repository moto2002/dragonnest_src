using BehaviorDesigner.Runtime.Tasks;

namespace NewFramework.AI
{
    /// <summary>BD Task 公共工具：从行为树宿主 GameObject 上取通用 AI 契约。</summary>
    internal static class XAITaskUtil
    {
        public static IXAIBrainHost Host(Task task)
        {
            if (task == null || task.Owner == null) return null;
            var host = task.Owner.gameObject.GetComponent(typeof(IXAIBrainHost));
            return host as IXAIBrainHost;
        }
    }
}
