using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.UI
{
    /// <summary>
    /// 飞散收集器组件（原版 src/XSthCollector.cs 的框架化实现，P10-G4c）。
    ///
    /// 原版：按模板名（或外部 GameObject 列表）批量创建粒子节点，从 Src 发射、
    /// 飞向 Des（带延迟 / 扇形随机初速 / 三段加速度状态机），全部到达后回调完成。
    /// 本工程把状态机抽到 <see cref="SthCollectorCore"/>（纯 C#、可单测），
    /// 组件只负责 GameObject 生命周期与坐标同步（本地坐标，与原版一致）。
    ///
    /// 用法：
    ///   collector.SetSth("ui_sth_gold");   // 或 collector.SetSth(goList)
    ///   collector.Emit();
    /// </summary>
    public sealed class XSthCollector : MonoBehaviour
    {
        [Header("模板列表（按名字查找）")]
        public List<GameObject> SthList = new List<GameObject>();

        public Vector3 Src = new Vector3(0f, 0f, 0f);
        public Vector3 Des = new Vector3(-450f, -280f, 0f);

        public int Count = 15;
        public float EmitInterval = 0.01f;
        public int EmitDegreeRange = 300;
        public float MinEmitSpeed = 1900f;
        public float MaxEmitSpeed = 2100f;
        public float SrcAcceleration = 20000f;
        public float DesAcceleration = 8000f;
        public float SthAcceleration = 10000f;
        public float MinStartFindDesTime = 0.3f;
        public float MaxStartFindDesTime = 0.6f;
        public float MinIdleSpeed = 30f;

        /// <summary>单个粒子到达（参数=已到达计数，原版 SthArrivedEventHandler 语义）。</summary>
        public event Action<int> SthArrived;

        /// <summary>全部粒子到达（原版 CollectFinishEventHandler）。</summary>
        public event Action CollectFinish;

        private readonly SthCollectorCore _core = new SthCollectorCore();
        private readonly Dictionary<string, GameObject> _tplMap = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, List<GameObject>> _goMap = new Dictionary<string, List<GameObject>>();
        private List<GameObject> _activeGos;
        private string _currentName;
        private bool _active;
        private int _arrivedCount;
        private readonly List<int> _arrivedBuffer = new List<int>();

        private void Awake()
        {
            for (int i = 0; i < SthList.Count; i++)
            {
                if (SthList[i] == null) continue;
                _tplMap[SthList[i].name] = SthList[i];
                SthList[i].SetActive(false);
            }
            SyncCore();
        }

        /// <summary>设置世界坐标起终点（转本地，与原版 SetPosition 一致）。</summary>
        public void SetPosition(Vector3 srcGlobalPos, Vector3 desGlobalPos)
        {
            Src = transform.worldToLocalMatrix.MultiplyPoint3x4(srcGlobalPos);
            Des = transform.worldToLocalMatrix.MultiplyPoint3x4(desGlobalPos);
            SyncCore();
        }

        /// <summary>按模板名设置粒子来源（原版 SetSth(string)）。</summary>
        public void SetSth(string name)
        {
            if (_activeGos != null && _currentName != name)
            {
                for (int i = 0; i < _activeGos.Count; i++) _activeGos[i].SetActive(false);
            }

            if (!_tplMap.TryGetValue(name, out GameObject tpl))
            {
                Debug.LogError("XSthCollector 找不到模板: " + name);
                return;
            }

            _currentName = name;
            if (!_goMap.TryGetValue(name, out List<GameObject> gos))
            {
                gos = new List<GameObject>();
                _goMap[name] = gos;
            }
            Generate(gos, tpl);
            _activeGos = gos;
            _core.EnsureCount(_activeGos.Count);
        }

        /// <summary>直接使用外部节点列表（原版 SetSth(List&lt;GameObject&gt;)）。</summary>
        public void SetSth(List<GameObject> goes)
        {
            _activeGos = goes;
            _currentName = null;
            for (int i = 0; i < goes.Count; i++)
            {
                if (goes[i] == null) continue;
                goes[i].SetActive(false);
            }
            _core.EnsureCount(goes.Count);
        }

        /// <summary>发射（原版 Emit）。</summary>
        public void Emit()
        {
            if (_activeGos == null || _activeGos.Count == 0) return;

            SyncCore();
            _core.EnsureCount(_activeGos.Count);
            _core.Emit();
            _arrivedCount = 0;
            _active = true;

            for (int i = 0; i < _core.Particles.Count; i++)
            {
                SthParticle p = _core.Particles[i];
                if (_activeGos[i] == null) continue;
                _activeGos[i].transform.localPosition = p.Position;
                _activeGos[i].SetActive(p.DelayTime <= 0f);
            }
        }

        public void RegisterSthArrivedEventHandler(Action<int> handler)
        {
            SthArrived += handler;
        }

        public void RegisterCollectFinishEventHandler(Action handler)
        {
            CollectFinish += handler;
        }

        private void Update()
        {
            if (!_active) return;

            _arrivedBuffer.Clear();
            bool stillActive = _core.Step(Time.deltaTime, _arrivedBuffer);

            for (int i = 0; i < _arrivedBuffer.Count; i++)
            {
                SthArrived?.Invoke(_arrivedCount++);
                GameObject go = _activeGos != null && _arrivedBuffer[i] < _activeGos.Count
                    ? _activeGos[_arrivedBuffer[i]]
                    : null;
                if (go != null) go.SetActive(false);
            }

            if (_activeGos != null)
            {
                for (int i = 0; i < _core.Particles.Count && i < _activeGos.Count; i++)
                {
                    SthParticle p = _core.Particles[i];
                    GameObject go = _activeGos[i];
                    if (go == null) continue;
                    if (p.Enabled)
                    {
                        if (!go.activeSelf) go.SetActive(true);
                        go.transform.localPosition = p.Position;
                    }
                }
            }

            if (!stillActive)
            {
                _active = false;
                CollectFinish?.Invoke();
            }
        }

        private void Generate(List<GameObject> gos, GameObject tpl)
        {
            tpl.SetActive(true);
            for (int i = gos.Count; i < Count; i++)
            {
                GameObject go = Instantiate(tpl);
                go.transform.SetParent(transform, false);
                go.transform.localScale = Vector3.one;
                go.SetActive(false);
                gos.Add(go);
            }
            tpl.SetActive(false);

            for (int i = gos.Count - 1; i >= Count; i--)
            {
                if (gos[i] != null) Destroy(gos[i]);
                gos.RemoveAt(i);
            }
        }

        private void SyncCore()
        {
            _core.Src = Src;
            _core.Des = Des;
            _core.Count = Count;
            _core.EmitInterval = EmitInterval;
            _core.EmitDegreeRange = EmitDegreeRange;
            _core.MinEmitSpeed = MinEmitSpeed;
            _core.MaxEmitSpeed = MaxEmitSpeed;
            _core.SrcAcceleration = SrcAcceleration;
            _core.DesAcceleration = DesAcceleration;
            _core.SthAcceleration = SthAcceleration;
            _core.MinStartFindDesTime = MinStartFindDesTime;
            _core.MaxStartFindDesTime = MaxStartFindDesTime;
            _core.MinIdleSpeed = MinIdleSpeed;
        }
    }
}
