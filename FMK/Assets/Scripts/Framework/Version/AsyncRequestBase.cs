namespace NewFramework.Version
{
    /// <summary>
    /// 异步请求基类。原版 XUpdater.Async*Request 全是纯数据容器 + IsDone/HasError 轮询。
    /// 子系统（XVersion、XCaching、XBundle）在后台线程/协程里设置 IsDone=true + 填结果。
    /// 驱动侧（XUpdater 协程循环）每帧 yield return null 轮询 IsDone，完成后切 Phase。
    /// </summary>
    public abstract class AsyncRequestBase
    {
        /// <summary>子系统完成处理后置 true。驱动协程退出等待。</summary>
        public bool IsDone { get; set; }

        /// <summary>失败置 true + IsDone=true。驱动协程走 OnError 分支。</summary>
        public bool HasError { get; set; }

        /// <summary>错误描述。HasError=true 时有效。</summary>
        public string ErrorMessage { get; set; } = string.Empty;

        /// <summary>0~1 进度百分比。子系统更新。</summary>
        public float Progress { get; set; }

        public bool Succeeded => IsDone && !HasError;

        public AsyncRequestBase() { }
    }
}
