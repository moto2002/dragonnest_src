using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NewFramework.Core;

namespace NewFramework.Platform
{
    /// <summary>
    /// 渠道扫描器：通过反射发现所有标注了 JoyYouSDKAttribute 的类，
    /// 然后把它们的 NAME → Attribute 实例注册到内部字典里。
    /// 通常在启动时调用 Scan() 一次，之后通过 FindByName 查询。
    /// </summary>
    public sealed class ChannelScan : XInterfaceBase
    {
        private readonly Dictionary<string, JoyYouSDKAttribute> _channels = new Dictionary<string, JoyYouSDKAttribute>();

        /// <summary>
        /// 返回已扫描到的所有渠道属性实例。
        /// </summary>
        public IReadOnlyCollection<JoyYouSDKAttribute> GetAll => _channels.Values.ToList();

        public override void OnAttach()
        {
            // 作为 InterfaceRegistry 服务被注册时，自动做一次扫描。
            Scan();
        }

        /// <summary>
        /// 扫描当前 AppDomain 所有已加载的程序集，查找所有标注了
        /// JoyYouSDKAttribute 或其子类的类型，收集其 Attribute 实例。
        /// </summary>
        public int Scan()
        {
            _channels.Clear();

            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            foreach (var asm in assemblies)
            {
                Type[] types;
                try
                {
                    types = asm.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    // 动态加载的程序集可能部分类型加载失败，跳过那些失败的
                    types = ex.Types.OfType<Type>().ToArray();
                }
                catch
                {
                    continue;
                }

                foreach (var type in types)
                {
                    if (type == null) continue;
                    if (type.IsAbstract || type.IsInterface) continue;

                    // 获取类型上标注的所有 JoyYouSDKAttribute 派生特性
                    var attrs = type.GetCustomAttributes(typeof(JoyYouSDKAttribute), inherit: true);
                    foreach (var attr in attrs)
                    {
                        var sdkAttr = attr as JoyYouSDKAttribute;
                        if (sdkAttr == null) continue;

                        if (!_channels.ContainsKey(sdkAttr.NAME))
                        {
                            _channels[sdkAttr.NAME] = sdkAttr;
                        }
                        else
                        {
                            PlatformDebug.LogWarning(
                                $"ChannelScan: NAME=\"{sdkAttr.NAME}\" 重复注册，" +
                                $"先到先留（现有={_channels[sdkAttr.NAME].GetType().Name}，新={sdkAttr.GetType().Name}）。");
                        }
                    }
                }
            }

            PlatformDebug.Log($"ChannelScan: 扫描完成，共发现 {_channels.Count} 个渠道特性。");
            return _channels.Count;
        }

        /// <summary>
        /// 按渠道 NAME 查找对应的 JoyYouSDKAttribute 实例。
        /// 找不到返回 null。
        /// </summary>
        public JoyYouSDKAttribute? FindByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            return _channels.TryGetValue(name, out var attr) ? attr : null;
        }

        /// <summary>
        /// 检查是否存在给定 NAME 的渠道。
        /// </summary>
        public bool HasChannel(string name) => !string.IsNullOrEmpty(name) && _channels.ContainsKey(name);
    }
}
