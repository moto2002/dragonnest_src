using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace NewFramework.Resource
{
    /// <summary>
    /// P5-1：ResourceModule 引用计数/缓存自测（纯 C# + 假 Adapter，无 Unity 资源依赖）。
    /// 验收语义：同一 key 多次 Acquire 只向底层 Adapter 加载一次；Release 归零才卸载；
    /// 未命中回退下一个 Adapter；未持有/超额 Release 安全 no-op。
    /// 调用：NewFramework.Resource.XResourceModuleTest.RunAll()
    /// </summary>
    public static class XResourceModuleTest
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

        /// <summary>假 Adapter：记录 Load/Unload 调用，可配置命中表。</summary>
        private sealed class FakeAdapter : IResourceAdapter
        {
            public string Name { get { return _name; } }
            public readonly List<string> LoadKeys = new List<string>();
            public readonly List<string> UnloadKeys = new List<string>();
            private readonly string _name;
            private readonly HashSet<string> _handled;
            private readonly HashSet<string> _hits;

            public FakeAdapter(string name, HashSet<string> handled, HashSet<string> hits = null)
            {
                _name = name;
                _handled = handled ?? new HashSet<string>();
                _hits = hits ?? handled;
            }

            public bool Handles(string key, System.Type type)
            {
                return key != null && _handled.Contains(key);
            }

            public object Load(string key, System.Type type)
            {
                LoadKeys.Add(key);
                return _hits.Contains(key) ? new object() : null;
            }

            public void Unload(string key, object asset)
            {
                UnloadKeys.Add(key);
            }
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            // ---------- 缓存命中：两次 Acquire 只 Load 一次 ----------
            var primary = new FakeAdapter("primary", new HashSet<string> { "a", "b" });
            var module = new XResourceModule(primary);
            object first = module.Acquire("a", typeof(object));
            object second = module.Acquire("a", typeof(object));
            Check(first != null && ReferenceEquals(first, second), "同 key 两次 Acquire 返回同一对象");
            Check(primary.LoadKeys.Count == 1, "缓存命中时底层只 Load 一次");
            Check(module.RefCountOf("a") == 2, "引用计数累加=2");
            Check(module.IsCached("a"), "缓存登记");

            // ---------- 归零释放：Release×2 后 Unload 恰一次 ----------
            module.Release("a");
            Check(module.RefCountOf("a") == 1 && primary.UnloadKeys.Count == 0, "计数>0 不卸载");
            module.Release("a");
            Check(primary.UnloadKeys.Count == 1 && !module.IsCached("a"), "归零才卸载并移除缓存");

            // ---------- 未持有/超额 Release 安全 no-op ----------
            module.Release("a");
            module.Release("notexist");
            Check(primary.UnloadKeys.Count == 1, "超额/未持有 Release 不重复卸载");

            // ---------- Adapter 未命中回退下一个；全未命中返回 null 不计数 ----------
            var originalRes = new FakeAdapter("original", new HashSet<string> { "Original/fx" }, new HashSet<string> { "Original/fx" });
            var miss = new FakeAdapter("miss", new HashSet<string> { "onlyMiss" }, new HashSet<string>());
            var module2 = new XResourceModule(miss, originalRes);
            object routed = module2.Acquire("Original/fx", typeof(object));
            Check(routed != null && miss.LoadKeys.Count == 0 && originalRes.LoadKeys.Count == 1,
                  "首个 Adapter 未命中回退下一个（Original 前缀路由）");
            object none = module2.Acquire("nowhere", typeof(object));
            Check(none == null && module2.RefCountOf("nowhere") == 0, "全部未命中返回 null 且不计数");

            // ---------- 未命中（命中表空）不缓存不卸载 ----------
            object missObj = module2.Acquire("onlyMiss", typeof(object));
            Check(missObj == null, "Adapter Load 返回 null 视为未命中");

            // ---------- Clear：全部卸载并清空 ----------
            module2.Acquire("Original/fx", typeof(object));
            module2.Acquire("Original/fx", typeof(object));
            module2.Clear();
            Check(originalRes.UnloadKeys.Count == 1 && module2.RefCountOf("Original/fx") == 0
                  && module2.CachedKeys.Count == 0, "Clear 一次性卸载全部缓存（计数合并后底层 1 次 Unload）");

            // ---------- 生产装配：Adapter 注册与路由谓词（不触资源 IO） ----------
            var prod = XResourceModule.CreateProduction();
            Check(prod != null && prod.CachedKeys.Count == 0, "生产装配创建成功");
            Check(prod.RefCountOf("nothing") == 0 && !prod.IsCached("nothing"), "生产装配空缓存查询安全");

            // ---------- OriginalRes 前缀路由谓词（Handles 层，非 O* 类型不路由） ----------
            Check(!new XResourceModule().IsCached(null), "null key 安全");

            // ---------- P5-2：门面 Adapter 1:1 语义（假委托注入） ----------
            int loaderCalls = 0;
            int unloadCalls = 0;
            object fakeClip = new object();
            var loaderMgrAdapter = new XResourceLoaderMgrAdapter
            {
                LoadOverride = (key, type) => { loaderCalls++; return fakeClip; },
                UnloadOverride = (key, asset) => { unloadCalls++; },
            };
            var module3 = new XResourceModule(loaderMgrAdapter);
            object c1 = module3.Acquire("Audio/bgm", typeof(AudioClip));
            object c2 = module3.Acquire("Audio/bgm", typeof(AudioClip));
            Check(ReferenceEquals(c1, c2) && loaderCalls == 1, "门面 Adapter：模块层合并，底层 GetData 仅 1 次");
            Check(module3.RefCountOf("Audio/bgm") == 2, "门面 Adapter：引用计数累加");
            module3.Release("Audio/bgm");
            Check(unloadCalls == 0, "门面 Adapter：计数>0 不 Release");
            module3.Release("Audio/bgm");
            Check(unloadCalls == 1 && !module3.IsCached("Audio/bgm"), "门面 Adapter：归零 Release 恰一次（1:1 映射）");

            // ---------- P5-2：门面 Adapter 路由谓词 ----------
            Check(loaderMgrAdapter.Handles("Audio/x", typeof(AudioClip)), "门面 Adapter：Unity 资源类型命中");
            Check(!loaderMgrAdapter.Handles("Original/fx", typeof(AudioClip)), "门面 Adapter：Original 前缀不命中");
            Check(!loaderMgrAdapter.Handles("plain", typeof(string)), "门面 Adapter：非 UnityEngine.Object 类型不命中");

            // ---------- P5-2：Default 进程实例（过渡期，组合根 P6 退役） ----------
            Check(XResourceModule.Default != null, "Default 实例可用");
            Check(!XResourceModule.Default.IsCached("nothing"), "Default 空查询安全");

            string result = "[P5-1] ResourceModule 测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }
    }
}
