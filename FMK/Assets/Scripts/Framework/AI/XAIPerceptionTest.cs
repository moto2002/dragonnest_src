using System.Collections;
using System.Text;
using NewFramework.AI;
using UnityEngine;
using XUtliPoolLib;

/// <summary>
/// P9-4.2 感知接口场景级测试（Play 自跑）。
///
/// 用假目标（挂 XAIEntityState，faction 对立）+ 数值注入，逐项断言 XAIRealGeneralMgr 真实现：
///   1. HP/MP 区间判定（IsHPValue/IsMPValue 百分比区间）
///   2. 存活/有效（IsValid：死亡后失效）
///   3. 施法 + CD 链路（DoCastSkill → IsCastSkill → CD 拒绝 → StopCastingSkill → IsFixedInCd）
///   4. 晕眩（ApplyStun → IsWoozy → 到期解除）
///   5. QTE（HasQTE：状态匹配）
///   6. 状态机（IsAtState：1=Move 4=Freeze 5=BeHit 6=Death 约定）
///   7. 范围探测（DetectEnemyInRange：圆形/扇形/距离分层）
///   8. 目标选择（DoSelectNearest/Farthest/InOrder 基于候选列表）
///   9. 死亡/无敌过滤（FindTargetByDistance filterImmortal、ForceDead 排除）
///  10. AI 事件（SendAIEvent 延迟 → ReceiveAIEvent 取包解析）
///  11. 接口注册集成（AIMgrUtil 能取到 XAIRealGeneralMgr）
///
/// 结果经 XDebug 输出："P9-4.2 感知测试 PASS 11/11" 或逐条 FAIL 明细。
/// </summary>
public class XAIPerceptionTest : MonoBehaviour
{
    private XAIRealGeneralMgr _mgr;
    private GameObject _host;    // 宿主（faction 2，怪物视角）
    private GameObject _near;    // 近距假目标（faction 1）
    private GameObject _far;     // 远距假目标
    private GameObject _behind;  // 宿主身后假目标（扇形外）

    private int _pass;
    private int _total;
    private readonly StringBuilder _fails = new StringBuilder();

    private void Start()
    {
        _mgr = new XAIRealGeneralMgr();
        BuildActors();
        StartCoroutine(RunAll());
    }

    private void Awake()
    {
        // 去重：execute_code 反复创建会残留旧实例，销毁旧的（其 actor 挂在自身下随之销毁）
        foreach (var old in Object.FindObjectsOfType<XAIPerceptionTest>())
            if (old != this) Destroy(old.gameObject);
    }

    private void BuildActors()
    {
        // 舞台移到远端 (1000,0,1000)：与 demo 场景实体（NPC/玩家在原点附近活动）空间隔离，
        // 探测半径内不会混入移动中的 demo 实体；阵营 90/91 再做一层逻辑隔离
        var org = new Vector3(1000f, 0f, 1000f);
        _host = MakeActor("AI测试宿主", org, 90, 50f, 100f, 50f, 100f);

        _near = MakeActor("AI测试目标A", org + new Vector3(0, 0, 2), 91, 80f, 100f, 0f, 0f);    // 正前方 2m
        _far = MakeActor("AI测试目标B", org + new Vector3(8, 0, 0), 91, 30f, 100f, 0f, 0f);     // 右侧 8m
        _behind = MakeActor("AI测试目标C", org + new Vector3(0, 0, -3), 91, 60f, 100f, 0f, 0f); // 身后 3m
        _host.transform.rotation = Quaternion.LookRotation(Vector3.forward); // 朝 +Z
    }

    private GameObject MakeActor(string name, Vector3 pos, int faction,
        float hp, float maxHp, float mp, float maxMp)
    {
        var go = new GameObject(name);
        go.transform.position = pos;
        // 注意：actor 不挂宿主子级——宿主旋转会镜像子物体 world 位置，干扰扇形/距离断言
        var st = go.AddComponent<XAIEntityState>();
        st.FactionId = faction;
        st.SetHP(hp, maxHp);
        if (maxMp > 0f) st.SetMP(mp, maxMp);
        return go;
    }

    // —— 断言工具 ——

    private void Check(bool cond, string label)
    {
        _total++;
        if (cond) _pass++;
        else _fails.AppendLine("FAIL: " + label);
    }

    private IEnumerator RunAll()
    {
        yield return new WaitForSeconds(0.2f); // 等 Start 全部完成

        // 1. HP 区间
        var hostState = _host.GetComponent<XAIEntityState>();
        Check(_mgr.IsHPValue(_host.transform, 0, 60), "1a IsHPValue 50% 落在 [0,60]");
        Check(!_mgr.IsHPValue(_host.transform, 0, 40), "1b IsHPValue 50% 不落在 [0,40]");
        hostState.SetHP(20f, 100f);
        Check(_mgr.IsHPValue(_host.transform, 0, 25), "1c 注入 20% 后落区间");
        Check(_mgr.IsMPValue(_host.transform, 0, 60), "1d IsMPValue 50% 落区间");

        // 2. 存活/有效
        Check(_mgr.IsValid(_host.transform), "2a 存活时 IsValid");
        hostState.SetHP(0f, 100f);
        Check(!_mgr.IsValid(_host.transform), "2b HP=0 后 IsValid 失效");
        Check(!_mgr.IsHPValue(_host.transform, 0, 100), "2c 死亡后 IsHPValue 不再命中");
        hostState.SetHP(100f, 100f); // 恢复

        // 3. 施法 + CD
        var hostSkill = 101;
        hostState.RegisterSkill(hostSkill, 2f);
        Check(_mgr.DoCastSkill(_host, _near), "3a 首次施法成功");
        Check(_mgr.IsCastSkill(_host), "3b 施法中 IsCastSkill");
        Check(!_mgr.DoCastSkill(_host, _near), "3c CD 中再次施法被拒");
        Check(_mgr.IsFixedInCd(_host.transform), "3d 唯一技能在 CD → IsFixedInCd");
        _mgr.StopCastingSkill(_host);
        Check(!_mgr.IsCastSkill(_host), "3e StopCastingSkill 后不再施法中");
        Check(_mgr.IsFixedInCd(_host.transform), "3f 全部注册技能均在 CD → IsFixedInCd=true");

        // 4. 晕眩
        hostState.ApplyStun(0.3f);
        Check(_mgr.IsWoozy(_host), "4a 晕眩中 IsWoozy");
        yield return new WaitForSeconds(0.5f);
        Check(!_mgr.IsWoozy(_host), "4b 晕眩到期解除");

        // 5. QTE
        hostState.QTEState = XQTEState.HitFlyStraight;
        Check(_mgr.HasQTE(_host, (int)XQTEState.HitFlyStraight), "5a QTE 状态匹配");
        Check(!_mgr.HasQTE(_host, (int)XQTEState.None), "5b QTE 状态不匹配");
        hostState.QTEState = XQTEState.None;

        // 6. 状态机
        hostState.StateId = 5;
        Check(_mgr.IsAtState(_host, 5), "6a IsAtState(5)=受击");
        Check(!_mgr.IsAtState(_host, 1), "6b IsAtState(1)=移动 不匹配");
        hostState.StateId = 0;

        // 7. 范围探测
        Check(_mgr.DetectEnemyInRange(_host, 0, 3f, 0f, 0f, 0f, 0f), "7a 圆形 r=3 命中近目标");
        Check(!_mgr.DetectEnemyInRange(_host, 0, 1f, 0f, 0f, 0f, 0f), "7b 圆形 r=1 无目标");
        _host.transform.rotation = Quaternion.LookRotation(Vector3.forward); // 朝 +Z
        Check(_mgr.DetectEnemyInRange(_host, 1, 10f, 60f, 0f, 0f, 0f), "7c 扇形 60° 命中前方目标");
        _host.transform.rotation = Quaternion.LookRotation(Vector3.back);   // 朝 -Z
        _behind.SetActive(false); // C 正在朝向前方，禁用后验证"扇形内无目标"
        bool hitBehind = _mgr.DetectEnemyInRange(_host, 1, 10f, 60f, 0f, 0f, 0f);
        if (hitBehind)
        {
            // 诊断：dump 全部敌对目标及夹角
            var dbg = new StringBuilder("7d 诊断 敌对表:");
            foreach (var e in XAIRealGeneralMgr.CollectEnemies(_host))
                dbg.Append(" " + e.name + "@" + e.transform.position);
            NewFramework.Core.XDebug.singleton.AddLog("[P9-4.2]", dbg.ToString());
        }
        Check(!hitBehind, "7d 扇形 60° 背对时前方无目标");
        _behind.SetActive(true);

        // 8. 目标选择（基于 7a 写入的候选：圆形 r=3 → 仅目标A）
        _host.transform.rotation = Quaternion.LookRotation(Vector3.forward);
        _mgr.DetectEnemyInRange(_host, 0, 10f, 0f, 0f, 0f, 0f); // 重建候选（A、B 前方，C 在身后）
        Check(_mgr.DoSelectNearest(_host) && _mgr.GetTargetOf(_host) == _near, "8a 最近选择 → 目标A");
        Check(_mgr.DoSelectFarthest(_host) && _mgr.GetTargetOf(_host) == _far, "8b 最远选择 → 目标B");
        _mgr.DetectEnemyInRange(_host, 0, 10f, 0f, 0f, 0f, 0f);
        Check(_mgr.DoSelectInOrder(_host) && _mgr.GetTargetOf(_host) != null, "8c 顺序选择 → 命中一个活目标");

        // 9. 死亡/无敌过滤
        _near.GetComponent<XAIEntityState>().ForceDead = true;
        Check(!_mgr.FindTargetByDistance(_host, 2.5f, false, 0f, 0f, 0), "9a 2.5m 内唯一目标已死 → 找不到");
        _far.GetComponent<XAIEntityState>().Immortal = true;
        Check(_mgr.FindTargetByDistance(_host, 10f, true, 0f, 0f, 0) && _mgr.GetTargetOf(_host) != _far,
            "9b filterImmortal 跳过无敌目标");
        _near.GetComponent<XAIEntityState>().ForceDead = false;
        _far.GetComponent<XAIEntityState>().Immortal = false;

        // 10. AI 事件（延迟）
        _mgr.SendAIEvent(_host, 0, 7, 42, "hello", 0.6f, new Vector3(1, 2, 3));
        var empty = _mgr.ReceiveAIEvent(_host, 7, false);
        Check(empty == string.Empty, "10a 延迟期内 Receive 为 Empty");
        yield return new WaitForSeconds(0.8f);
        var got = _mgr.ReceiveAIEvent(_host, 7, false);
        Check(got != null && got != string.Empty, "10b 延迟到期收到事件");
        if (!string.IsNullOrEmpty(got))
        {
            var parts = got.Split(' ');
            Check(parts.Length == 6 && parts[0] == "hello" && parts[1] == "42"
                  && parts[5] == "-1", "10c 事件格式 6 段可解析");
        }

        // 11. 接口注册集成（P3-2：AIMgrUtil 显式注册点）
        AIMgrUtil.Set(_mgr);
        var viaUtil = AIMgrUtil.GetAIMgrInterface();
        Check(viaUtil is XAIRealGeneralMgr, "11 AIMgrUtil 取到真实现");

        // —— 汇总 ——
        string summary = "P9-4.2 感知测试 PASS " + _pass + "/" + _total;
        if (_fails.Length > 0) summary += "\n" + _fails;
        NewFramework.Core.XDebug.singleton.AddLog("[P9-4.2]", summary);
    }
}
