# -*- coding: utf-8 -*-
"""P9-4.54：导出 15 职业代表技能的真版 FX（export_fx 复用，网格刀光类）。

用法：python tools/export_skill_fx.py [--all]
默认只导 PlayerClassSkills 15 技能引用的 FX；--all 导全库 1642 个唯一命中（耗时大）。
"""
import json
import os
import sys
import xml.etree.ElementTree as ET

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import extract_original_assets as eoa

SKILL15 = [
    "player_warrior_attack_banyuezhan", "player_warrior_attack_chengjiebo", "player_warrior_attack_chengfagongji",
    "player_archer_attack_baolieti", "player_archer_attack_baozhajianshi", "player_archer_attack_mihuanxinxing",
    "player_sorceress_attack_binghe", "player_sorceress_attack_bingjianzhu", "player_sorceress_attack_bingwu",
    "player_cleric_attack_chongjizhishou", "player_cleric_attack_dunchong", "player_cleric_attack_dianguangjian",
    "player_academic_attack_aiqingbingdu", "player_academic_attack_bingzhushifang", "player_academic_attack_bingxueliantian",
]


def collect_fx_paths(names):
    """skillpackage XML 里收集指定技能（或全部）的 FX 路径（去重、保序）。
    来源：主特效 Fx/XFxData + 命中特效 Hit/XHitData/Fx（P9-4.63 补收集）
    + 预警特效 Warning/XWarningData/Fx（P9-4.72 补收集，yjsh_sd_yj 98 引用实锤）。"""
    out = []
    seen = set()
    skill_root = os.path.join(eoa.ROOT, "FMK", "Assets", "StreamingAssets", "OriginalRes", "textassets", "skillpackage")
    want = set(names) if names else None
    for dirpath, _, files in os.walk(skill_root):
        for fn in files:
            if not fn.endswith(".txt"):
                continue
            key = fn[:-4]
            if want is not None and key not in want:
                continue
            try:
                root = ET.parse(os.path.join(dirpath, fn)).getroot()
            except Exception:
                continue
            paths = []
            for fx in root.findall("./Fx/XFxData"):
                el = fx.find("Fx")
                if el is not None and el.text:
                    paths.append(el.text.strip().rstrip("/"))
            hit = root.find("./Hit/XHitData/Fx")
            if hit is not None and hit.text:
                paths.append(hit.text.strip().rstrip("/"))
            warn = root.find("./Warning/XWarningData/Fx")
            if warn is not None and warn.text:
                paths.append(warn.text.strip().rstrip("/"))
            for p in paths:
                if p.lower() not in seen:
                    seen.add(p.lower())
                    out.append(p)
    return out


def main():
    only15 = "--all" not in sys.argv
    names = SKILL15 if only15 else None
    paths = collect_fx_paths(names)
    print("fx paths:", len(paths))

    env = eoa.load_env()
    container = eoa.get_container(env)
    cl = {k.lower(): k for k in container}

    os.makedirs(os.path.join(eoa.OUT_DIR, "fx"), exist_ok=True)
    done = skipped = miss = failed = 0
    fails = []
    for p in paths:
        key = cl.get(p.lower())
        if key is None:
            miss += 1
            continue
        name = p.split("/")[-1]
        out_path = os.path.join(eoa.OUT_DIR, "fx", name + ".ofx.json")
        if os.path.isfile(out_path) and os.path.getsize(out_path) > 0:
            skipped += 1
            continue
        try:
            eoa.export_fx(env, key, eoa.OUT_DIR, fx_name=name)
            done += 1
        except Exception as ex:
            failed += 1
            fails.append((name, "%s %s" % (type(ex).__name__, ex)))
        if done and done % 100 == 0:
            print("progress done=%d skipped=%d failed=%d" % (done, skipped, failed))

    print("result done=%d skipped=%d miss=%d failed=%d" % (done, skipped, miss, failed))
    for n, e in fails[:10]:
        print("  FAIL", n, e)


if __name__ == "__main__":
    main()
