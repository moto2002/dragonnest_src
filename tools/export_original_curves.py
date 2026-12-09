# -*- coding: utf-8 -*-
"""
导出原版技能曲线（Curve/…）到 OriginalRes/curves/<name>.ocurve.json。

背景：
  skillpackage 的 XChargeData 只给曲线名（Curve_Forward / Curve_Side / Curve_Up），
  位移数值全部存在曲线资源里。原版曲线是 Unity 4.7 的 GameObject + MonoBehaviour
  （AnimationCurve），容器 key 为小写 "curve/<rig>/<name>"。

实测格式（Unity 4.7 MonoBehaviour，无 typetree）：
  - 头部 28 字节：m_GameObject PPtr(12) + m_Enabled(1+3 pad) + m_Script PPtr(12)
  - 28..35：两个 float（曲线组件自带缓存值，非关键帧）
  - 36 起：Keyframe 序列，每帧 16 字节 = time/value/inSlope/outSlope（little-endian float）
  - 末尾 12 字节：m_PreInfinity / m_PostInfinity / m_RotationOrder

用法：
  python tools/export_original_curves.py            # 全量导出（增量跳过已存在）
  python tools/export_original_curves.py --limit 50 # 只导前 50 条（调试）
"""
import argparse
import json
import os
import struct

import UnityPy

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA_DIR = os.path.join(ROOT, "assets", "bin", "Data")
MAIN_DATA = os.path.join(DATA_DIR, "mainData")
OUT_DIR = os.path.join(ROOT, "FMK", "Assets", "StreamingAssets", "OriginalRes", "curves")

HEADER = 36
STRIDE = 16
TAIL = 12


def load_container():
    env = UnityPy.load(MAIN_DATA)
    for obj in env.objects:
        if obj.type.name == "ResourceManager":
            c = obj.read().m_Container
            return env, (dict(c.items()) if hasattr(c, "items") else dict(c))
    raise RuntimeError("ResourceManager not found")


def resolve(env, container, key):
    sf = list(env.files.values())[0]
    p = container[key]
    if p.m_FileID == 0:
        return sf, p.m_PathID
    return env.load_file(sf.externals[p.m_FileID - 1].path, True), p.m_PathID


def parse_curve(raw):
    """解析 AnimationCurve 关键帧；格式不符返回 None。"""
    if len(raw) < HEADER + TAIL + STRIDE:
        return None
    body = len(raw) - HEADER - TAIL
    n = body // STRIDE
    if n <= 0:
        return None
    keys = []
    for i in range(n):
        t, v, ins, outs = struct.unpack_from("<ffff", raw, HEADER + i * STRIDE)
        if t < -0.001 or t > 60.0:
            return None
        keys.append([round(t, 5), round(v, 5), round(ins, 4), round(outs, 4)])
    # 时间必须单调递增，否则视为非曲线对象
    for i in range(1, n):
        if keys[i][0] < keys[i - 1][0]:
            return None
    return keys


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--limit", type=int, default=0)
    args = ap.parse_args()

    env, container = load_container()
    keys = sorted(k for k in container if k.startswith("curve/"))
    os.makedirs(OUT_DIR, exist_ok=True)

    done = skipped = failed = 0
    total_bytes = 0
    for key in keys:
        if args.limit and done >= args.limit:
            break
        name = key.split("/")[-1]
        out_path = os.path.join(OUT_DIR, name + ".ocurve.json")
        if os.path.isfile(out_path) and os.path.getsize(out_path) > 0:
            skipped += 1
            continue
        try:
            sf, pid = resolve(env, container, key)
            go = sf.objects[pid].read_typetree()
            comps = go.get("m_Component") or []
            curve_keys = None
            for pair in comps:
                ptr = pair[1] if isinstance(pair, tuple) else pair
                if ptr["m_FileID"] != 0:
                    continue
                comp = sf.objects.get(ptr["m_PathID"])
                if comp is None or comp.type.name != "MonoBehaviour":
                    continue
                curve_keys = parse_curve(comp.get_raw_data())
                if curve_keys:
                    break
            if not curve_keys:
                failed += 1
                continue
            duration = curve_keys[-1][0]
            flat = []
            for k in curve_keys:
                flat.extend(k)
            data = {
                "name": name,
                "duration": duration,
                "value": curve_keys[-1][1],
                "keys": flat,
            }
            text = json.dumps(data, ensure_ascii=False, separators=(",", ":"))
            with open(out_path, "w", encoding="utf-8") as fp:
                fp.write(text)
            total_bytes += len(text)
            done += 1
        except Exception as ex:
            failed += 1
            if failed <= 3:
                print("FAIL", key, type(ex).__name__, ex)

    print("curves=%d done=%d skipped=%d failed=%d bytes=%d out=%s"
          % (len(keys), done, skipped, failed, total_bytes, OUT_DIR))


if __name__ == "__main__":
    main()
