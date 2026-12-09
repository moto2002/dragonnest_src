# -*- coding: utf-8 -*-
"""批量资源提取编排器（P9-4.38）。

设计：
  - manifest 驱动：tools/manifests/*.json 定义批次任务（type 分发，类型无关统一结构）
  - 增量：各 extractor 自带「已存在跳过」，批次可断点重跑
  - 复用 extract_original_assets 的成熟管线（A 级类型），不重复实现
  - 汇总报告：tools/batch_reports/<manifest>_<ts>.json（成功/失败/跳过+失败清单）

job 类型：
  sounds      {banks: [...]}            # bank 音频批量（可覆盖玩法库清单，加 VO/Cutscene）
  textures    {filter: "ui/", max: 500} # 全 bundle Texture2D 扫描导 png（B 级新 extractor）
  anim_names  {names: [...], tos_model} # 按名单导动画（复用 export_anim）
  model       {key, name?}              # 单模型（复用 export_model）

用法：
  python tools/batch_extract.py --manifest tools/manifests/p9-4-38.json
"""
import os
import sys
import json
import time
import glob as _glob

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, "tools"))

import extract_original_assets as eoa  # noqa: E402
import UnityPy  # noqa: E402


def sanitize(name):
    import re
    return re.sub(r"[^0-9A-Za-z_.-]", "_", name)


def run_sounds(job, report):
    """bank 音频批量：job.banks 覆盖玩法库清单（P9-4.37 四库 + 可加 VO/Cutscene）。"""
    banks = job.get("banks")
    if banks:
        eoa.GAMEPLAY_BANKS[:] = [b if b.endswith(".bank") else b + ".bank" for b in banks]
    idx = eoa.export_sound_all(eoa.OUT_DIR)
    by_bank = {}
    for v in idx.values():
        b = v.get("bank", "legacy")
        by_bank[b] = by_bank.get(b, 0) + 1
    report["entries"] = len(idx)
    report["by_bank"] = by_bank
    return True


def run_textures(job, report):
    """全 bundle Texture2D 扫描导 png（B 级）：filter 前缀可选，max 限张数防失控。"""
    prefix = job.get("filter", "")
    max_count = int(job.get("max", 500))
    out_dir = os.path.join(eoa.OUT_DIR, "textures_lib")
    os.makedirs(out_dir, exist_ok=True)
    done = skipped = failed = scanned = 0
    failures = []
    seen = set()
    for fp in sorted(_glob.glob(os.path.join(eoa.AB_DIR, "*.ab"))):
        if done >= max_count:
            break
        try:
            env = UnityPy.load(fp)
        except Exception:
            continue
        for obj in env.objects:
            if done >= max_count:
                break
            if obj.type.name != "Texture2D":
                continue
            try:
                tex = obj.read()
                nm = tex.m_Name
            except Exception:
                continue
            if not nm or nm in seen:
                continue
            scanned += 1
            if prefix and not nm.lower().startswith(prefix.lower()):
                continue
            seen.add(nm)
            path = os.path.join(out_dir, sanitize(nm) + ".png")
            if os.path.isfile(path) and os.path.getsize(path) > 0:
                skipped += 1
                continue
            try:
                img = tex.image
                if img is None or img.width <= 0:
                    raise ValueError("empty image")
                img.save(path)
                done += 1
            except Exception as ex:
                failed += 1
                failures.append({"name": nm, "err": "%s %s" % (type(ex).__name__, ex)})
    report.update({"scanned": scanned, "done": done, "skipped": skipped,
                   "failed": failed, "failures": failures[:20], "out": out_dir})
    # 字体纹理等无图像数据对象属预期失败，有产出即视为通过
    return (done + skipped) > 0


def run_textures_main(job, report):
    """mainData container 全库贴图（P9-4.40 批 3）：key→PPtr 分组到 externals 文件，
    逐文件独立 load（21693 externals 全挂一个 env 会句柄耗尽 OSError Errno 24），
    Texture2D 导 png。filter key 前缀可选（如 atlas/ui/），max 限张防失控，增量跳过。"""
    prefix = job.get("filter", "")
    max_count = int(job.get("max", 2000))
    out_dir = os.path.join(eoa.OUT_DIR, "textures_lib")
    os.makedirs(out_dir, exist_ok=True)

    env = eoa.load_env()
    container = eoa.get_container(env)
    sf = list(env.files.values())[0]

    # (fid, path) -> [(key, path_id)]
    groups = {}
    for k, p in container.items():
        fid = p.m_FileID
        if fid <= 0:
            continue  # 本文件内无贴图，AB 批已覆盖
        try:
            path = sf.externals[fid - 1].path
        except Exception:
            continue
        if prefix and not k.lower().startswith(prefix.lower()):
            continue
        groups.setdefault(os.path.basename(path), []).append((k, p.m_PathID))

    done = skipped = failed = scanned = 0
    failed_files = 0
    failures = []
    used_names = set(os.listdir(out_dir))
    written = set()  # 本轮已写文件名（区分磁盘已有 vs 同批重名贴图）
    for fname, items in sorted(groups.items()):
        if done >= max_count:
            break
        full = os.path.join(eoa.DATA_DIR, fname)
        sub = None
        objs = None
        try:
            sub = UnityPy.load(full)
            # Environment.objects 是 list；按 path_id 建索引供 PPtr 查找
            objs = {o.path_id: o for o in sub.objects}
        except Exception as ex:
            failed_files += 1
            failures.append({"file": fname, "err": "%s %s" % (type(ex).__name__, ex)})
            continue
        try:
            for k, pid in items:
                if done >= max_count:
                    break
                o = objs.get(pid) if objs else None
                if o is None or o.type.name != "Texture2D":
                    continue
                try:
                    tex = o.read()
                    nm = tex.m_Name
                except Exception:
                    continue
                if not nm:
                    nm = "tex_%d" % pid
                scanned += 1
                safe = sanitize(nm) + ".png"
                if safe in used_names:
                    if os.path.isfile(os.path.join(out_dir, safe)) and os.path.getsize(os.path.join(out_dir, safe)) > 0 \
                            and safe not in written:
                        skipped += 1
                        continue
                    # 同批重名贴图（不同文件 m_Name 撞名）：用 path_id 后缀区分，防止覆盖
                    safe = sanitize("%s_%d" % (nm, pid)) + ".png"
                    if safe in used_names:
                        skipped += 1
                        continue
                try:
                    img = tex.image
                    if img is None or img.width <= 0:
                        raise ValueError("empty image")
                    img.save(os.path.join(out_dir, safe))
                    used_names.add(safe)
                    written.add(safe)
                    done += 1
                except Exception as ex:
                    failed += 1
                    failures.append({"name": nm, "key": k, "err": "%s %s" % (type(ex).__name__, ex)})
        finally:
            del sub, objs  # 释放文件句柄，防 Errno 24

    report.update({"scanned": scanned, "done": done, "skipped": skipped, "failed": failed,
                   "failed_files": failed_files, "files": len(groups),
                   "failures": failures[:20], "out": out_dir})
    return (done + skipped) > 0


def run_textassets(job, report):
    """mainData container 全量 TextAsset（P9-4.41 批 4）：key 路径直存到
    OriginalRes/textassets/<key>.txt（skillpackage=XSkillData XML / table/*=关卡脚本 /
    cutscene=XCutSceneData，全部 UTF-8 文本）。逐文件独立 load 防 Errno 24，增量跳过。"""
    max_count = int(job.get("max", 6000))
    out_root = os.path.join(eoa.OUT_DIR, "textassets")
    os.makedirs(out_root, exist_ok=True)

    env = eoa.load_env()
    container = eoa.get_container(env)
    sf = list(env.files.values())[0]

    groups = {}
    for k, p in container.items():
        fid = p.m_FileID
        if fid <= 0:
            continue
        try:
            path = sf.externals[fid - 1].path
        except Exception:
            continue
        groups.setdefault(os.path.basename(path), []).append((k, p.m_PathID))

    done = skipped = failed = scanned = 0
    failed_files = 0
    failures = []
    for fname, items in sorted(groups.items()):
        if done >= max_count:
            break
        full = os.path.join(eoa.DATA_DIR, fname)
        sub = None
        objs = None
        try:
            sub = UnityPy.load(full)
            objs = {o.path_id: o for o in sub.objects}
        except Exception as ex:
            failed_files += 1
            failures.append({"file": fname, "err": "%s %s" % (type(ex).__name__, ex)})
            continue
        try:
            for k, pid in items:
                if done >= max_count:
                    break
                o = objs.get(pid) if objs else None
                if o is None or o.type.name != "TextAsset":
                    continue
                scanned += 1
                out_path = os.path.join(out_root, k.replace("/", os.sep) + ".txt")
                if os.path.isfile(out_path) and os.path.getsize(out_path) > 0:
                    skipped += 1
                    continue
                try:
                    script = o.read().m_Script
                    raw = script.encode("utf-8", "surrogateescape") if isinstance(script, str) else bytes(script)
                    os.makedirs(os.path.dirname(out_path), exist_ok=True)
                    with open(out_path, "wb") as fp:
                        fp.write(raw)
                    done += 1
                except Exception as ex:
                    failed += 1
                    failures.append({"key": k, "err": "%s %s" % (type(ex).__name__, ex)})
        finally:
            del sub, objs

    report.update({"scanned": scanned, "done": done, "skipped": skipped, "failed": failed,
                   "failed_files": failed_files, "files": len(groups),
                   "failures": failures[:20], "out": out_root})
    return (done + skipped) > 0


def run_anim_names(job, report):
    """按名单导动画（复用 export_anim，含 tos-model 绑定解析）。"""
    env = eoa.load_env()
    names = job["names"]
    paths = eoa.export_anim(env, names, eoa.OUT_DIR, job.get("tos_model"))
    report["done"] = len(paths)
    report["failed"] = len(names) - len(paths)
    return len(paths) == len(names)


def run_model(job, report):
    """单模型导出（复用 export_model）。"""
    env = eoa.load_env()
    container = eoa.get_container(env)
    eoa.export_model(env, container, job["key"], eoa.OUT_DIR, job.get("name"))
    return True


# rig 前缀 → TOS 模型（P9-4.39 批 2：全量动画按前缀自动匹配绑定 rig）
# P9-4.47 扩 5 职业：createchar 44 骨绑定版不适用（P9-4.39 实测 bad=95）
RIG_MAP = [
    ("Monster_goblin_", "prefabs/monster_goblin_green"),
    ("Monster_hopgoblin_", "prefabs/monster_hopgoblin_green"),
    ("Monster_koboldwarrior_", "prefabs/monster_koboldwarrior_green"),
    ("Monster_koboldarcher_", "prefabs/monster_koboldarcher_green"),
    ("Monster_orc_", "prefabs/monster_orc_green"),
    ("Player_warrior_", "prefabs/player_warrior_blademaster_master"),
    ("Player_archer_", "prefabs/player_archer_ranger_master"),
    ("Player_sorceress_", "prefabs/player_sorceress_element_master"),
    ("Player_cleric_", "prefabs/player_cleric_priest_master"),
    ("Player_academic_", "prefabs/player_academic_skinnedmesh"),
    # P9-4.48：Main_Camera 镜头 rig——无 Avatar，伪 TOS（实测 93 clip 统一双 hash：
    # 0=挂点根（相机位移/旋转）+ 1058044976=挂点下 "Main_Camera" 同名子节点）
    ("Main_Camera_", {0: "", 1058044976: "Main_Camera"}),
]


def run_anims_all(job, report):
    """全量动画批次（P9-4.39 批 2）：扫 AB 全 AnimationClip，按前缀分组到 rig，复用 TOS 缓存增量导出。
    P9-4.48：rig 可为 dict（伪 TOS），分组键用 prefix（dict 不可哈希）。"""
    groups = {}   # prefix -> (tos_model, [clip 名])
    ungrouped = set()
    for fp in sorted(_glob.glob(os.path.join(eoa.AB_DIR, "*.ab"))):
        try:
            env = UnityPy.load(fp)
        except Exception:
            continue
        for obj in env.objects:
            if obj.type.name != "AnimationClip":
                continue
            try:
                nm = obj.read().m_Name
            except Exception:
                continue
            for prefix, model in RIG_MAP:
                if nm.startswith(prefix):
                    groups.setdefault(prefix, (model, []))[1].append(nm)
                    break
            else:
                ungrouped.add(nm)

    env = eoa.load_env()
    total_done = 0
    group_stats = {}
    for prefix, (model, names) in sorted(groups.items()):
        paths = eoa.export_anim(env, names, eoa.OUT_DIR, model, skip_existing=True)
        group_stats[prefix] = {"clips": len(names), "done": len(paths)}
        total_done += len(paths)
        print("[anims_all] %s: %d/%d" % (prefix, len(paths), len(names)))
    report.update({"groups": group_stats, "total_done": total_done,
                   "ungrouped_count": len(ungrouped),
                   "ungrouped_sample": sorted(ungrouped)[:20]})
    return True


DISPATCH = {
    "sounds": run_sounds,
    "textures": run_textures,
    "textures_main": run_textures_main,
    "textassets": run_textassets,
    "anim_names": run_anim_names,
    "model": run_model,
    "anims_all": run_anims_all,
}


def main():
    import argparse
    ap = argparse.ArgumentParser()
    ap.add_argument("--manifest", required=True, help="批次定义 JSON（tools/manifests/ 下）")
    args = ap.parse_args()

    with open(args.manifest, encoding="utf-8") as fp:
        manifest = json.load(fp)

    jobs = manifest.get("jobs", [])
    results = []
    all_ok = True
    t0 = time.time()
    for i, job in enumerate(jobs):
        jtype = job.get("type", "?")
        jname = job.get("name", "%s#%d" % (jtype, i))
        rep = {"job": jname, "type": jtype, "ok": False}
        print("=== [%d/%d] %s (%s) ===" % (i + 1, len(jobs), jname, jtype))
        try:
            fn = DISPATCH.get(jtype)
            if fn is None:
                raise ValueError("未知 job 类型: " + jtype)
            rep["ok"] = bool(fn(job, rep))
        except Exception as ex:
            rep["error"] = "%s %s" % (type(ex).__name__, ex)
        all_ok &= rep["ok"]
        print("    -> ok=%s" % rep["ok"])
        results.append(rep)

    summary = {
        "manifest": args.manifest,
        "ok": all_ok,
        "elapsed_sec": round(time.time() - t0, 1),
        "results": results,
    }
    rep_dir = os.path.join(ROOT, "tools", "batch_reports")
    os.makedirs(rep_dir, exist_ok=True)
    rep_path = os.path.join(rep_dir, sanitize(os.path.splitext(os.path.basename(args.manifest))[0]) + "_"
                           + time.strftime("%Y%m%d_%H%M%S") + ".json")
    with open(rep_path, "w", encoding="utf-8") as fp:
        json.dump(summary, fp, ensure_ascii=False, indent=1)
    print(json.dumps({k: v for k, v in summary.items() if k != "results"}, ensure_ascii=False))
    for r in results:
        slim = {k: v for k, v in r.items() if k not in ("failures",)}
        print("  %s: %s" % (r["job"], json.dumps(slim, ensure_ascii=False)[:220]))
    print("report ->", rep_path)


if __name__ == "__main__":
    main()
