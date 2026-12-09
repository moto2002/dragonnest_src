using System;

namespace NewFramework.Platform
{
    /// <summary>
    /// 场景加载抽象，对应原工程 XUtliPoolLib.IXScene。
    /// 原接口不带 IXInterface 基类，这里保持原样。
    /// </summary>
    public interface IXScene
    {
        bool XSceneLoadScene(string scenename, Action<float> progress);
        bool XSceneIsDone();
        bool XSceneEnable(string scenename);
    }
}
