"""导出原版关卡合并网格（Unity 4.7 static batch）与材质贴图，供运行时重建地图。

用法:
  python tools/extract_original_scene.py level0
  python tools/extract_original_scene.py level0 --name saint_haven

产物:
  FMK/Assets/StreamingAssets/OriginalRes/scenes/<name>.oscene.json
  FMK/Assets/StreamingAssets/OriginalRes/scenes/tex/<material>.png

说明:
  - 关卡与依赖资源以 *.splitN 分块存放，先按序号拼接到临时目录再交给 UnityPy；
  - 顶点/UV 走 MeshHandler（Unity 4 的 m_VertexData 流）；索引直接读 m_IndexBuffer（16 位 LE）；
  - 合并网格顶点已是世界坐标，运行时用 identity transform 渲染即可。
"""
import argparse
import array
import glob
import json
import math
import os
import shutil
import tempfile

import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA = os.path.join(ROOT, "assets", "bin", "Data")
OUT_ROOT = os.path.join(ROOT, "FMK", "Assets", "StreamingAssets", "OriginalRes", "scenes")


def merge(name, outdir):
    """把 <name>.split0..N 拼成完整文件；已存在则复用。"""
    target = os.path.join(outdir, name)
    if os.path.isfile(target):
        return target

    parts = glob.glob(os.path.join(DATA, name + ".split*"))
    if not parts:
        return None
    parts.sort(key=lambda p: int(p.rsplit("split", 1)[1]))
    with open(target, "wb") as out:
        for p in parts:
            with open(p, "rb") as g:
                out.write(g.read())
    return target


def collect_materials(renderers, out_tex_dir):
    """按首次出现顺序收集唯一材质，导出贴图 PNG。

    返回 (materials, keys)：
      materials: [{name, color:[r,g,b,a], texture:"tex/xxx.png"|None}]
      keys:      与 materials 一一对应的材质 PPtr 键 (fileID, pathID)
    """
    materials = []
    keys = []
    seen = set()
    for r in renderers:
        for pptr in r.m_Materials:
            key = (pptr.m_FileID, pptr.m_PathID)
            if key in seen:
                continue
            seen.add(key)

            mat = pptr.read()
            color = [1.0, 1.0, 1.0, 1.0]
            tex_rel = None
            try:
                for pair in mat.m_SavedProperties.m_Colors:
                    if pair[0].name == "_Color":
                        c = pair[1]
                        color = [c.r, c.g, c.b, c.a]
                        break
            except Exception:
                pass

            try:
                for pair in mat.m_SavedProperties.m_TexEnvs:
                    if pair[0].name != "_MainTex":
                        continue
                    p = pair[1].m_Texture
                    if p is None or p.m_PathID == 0:
                        continue
                    tex = p.read()
                    safe = "".join(ch if ch.isalnum() or ch in "._-" else "_" for ch in mat.m_Name)
                    file_name = safe + ".png"
                    tex_rel = "tex/" + file_name
                    path = os.path.join(out_tex_dir, file_name)
                    if not os.path.isfile(path):
                        try:
                            tex.image.save(path)
                        except Exception as e:
                            print("  [warn] 贴图导出失败", mat.m_Name, e)
                            tex_rel = None
                    break
            except Exception:
                pass

            materials.append({"name": mat.m_Name, "color": color, "texture": tex_rel})
            keys.append(key)
    return materials, keys


def quat_mul(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return (aw*bx + ax*bw + ay*bz - az*by,
            aw*by - ax*bz + ay*bw + az*bx,
            aw*bz + ax*by - ay*bx + az*bw,
            aw*bw - ax*bx - ay*by - az*bz)


def quat_rot(q, v):
    x, y, z, w = q
    vx, vy, vz = v
    tx = 2 * (y*vz - z*vy)
    ty = 2 * (z*vx - x*vz)
    tz = 2 * (x*vy - y*vx)
    return (vx + w*tx + (y*tz - z*ty),
            vy + w*ty + (z*tx - x*tz),
            vz + w*tz + (x*ty - y*tx))


def read_mesh_payload(obj):
    """读网格：顶点/UV（MeshHandler）+ 索引 + 子网格区间。

    Unity 4 的网格有两种存放方式：
      - 未压缩：索引在 m_IndexBuffer（16 位，字节偏移），子网格 firstByte/indexCount 也是字节；
      - 压缩（m_MeshCompression>0）：索引是 m_CompressedMesh.m_Triangles，
        MeshHandler.process() 已解到 m_IndexBuffer（元素个数），子网格计数就是索引个数。
    """
    m = obj.read()
    handler = MeshHandler(m)
    handler.process()
    verts = handler.m_Vertices or []
    uvs = handler.m_UV0 or []
    tt = obj.read_typetree()

    raw = bytes(tt.get("m_IndexBuffer") or b"")
    if raw:
        indices = array.array("H")
        indices.frombytes(raw)
        if os.sys.byteorder == "big":
            indices.byteswap()
        indices = indices.tolist()
        subs = [{"indexStart": int(s["firstByte"]) // 2,
                 "indexCount": int(s["indexCount"]) // 2} for s in tt["m_SubMeshes"]]
    else:
        indices = list(handler.m_IndexBuffer or [])
        subs = [{"indexStart": int(s["firstByte"]),
                 "indexCount": int(s["indexCount"])} for s in tt["m_SubMeshes"]]
    return verts, uvs, indices, subs


def collect_props(level, tmp, needed_files, mat_index):
    """导出未参与 static batch 的独立物件（MeshFilter + Transform 世界变换）。

    返回 (props, prop_meshes)：
      prop_meshes: 唯一网格的顶点/UV/索引（局部坐标）
      props:       每个实例的网格序号 + 世界 TRS + 材质序号
    """
    lvl = UnityPy.load(os.path.join(tmp, level))
    dep_envs = {}
    for fid in needed_files:
        p = os.path.join(tmp, "sharedassets%d.assets" % fid)
        if os.path.isfile(p):
            dep_envs[fid] = UnityPy.load(p)

    trs = {}
    tr_of_go = {}
    go_names = {}
    objs = list(lvl.objects)
    for o in objs:
        if o.type.name == "Transform":
            tt = o.read_typetree()
            trs[o.path_id] = tt
            tr_of_go[tt.get("m_GameObject", {}).get("m_PathID", 0)] = o.path_id
        elif o.type.name == "GameObject":
            go_names[o.path_id] = o.read_typetree().get("m_Name", "")

    cache = {}

    def world(tid):
        if tid in cache:
            return cache[tid]
        tr = trs.get(tid)
        if not tr:
            cache[tid] = ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0, 1.0), (1.0, 1.0, 1.0))
            return cache[tid]
        lp = tr["m_LocalPosition"]; lr = tr["m_LocalRotation"]; ls = tr["m_LocalScale"]
        P = (lp["x"], lp["y"], lp["z"])
        Q = (lr["x"], lr["y"], lr["z"], lr["w"])
        S = (ls["x"], ls["y"], ls["z"])
        pid = tr.get("m_Father", {}).get("m_PathID", 0)
        if pid:
            Pp, Qp, Sp = world(pid)
            rp = quat_rot(Qp, (Sp[0] * P[0], Sp[1] * P[1], Sp[2] * P[2]))
            Pw = (Pp[0] + rp[0], Pp[1] + rp[1], Pp[2] + rp[2])
            Qw = quat_mul(Qp, Q)
            Sw = (Sp[0] * S[0], Sp[1] * S[1], Sp[2] * S[2])
        else:
            Pw, Qw, Sw = P, Q, S
        cache[tid] = (Pw, Qw, Sw)
        return cache[tid]

    go_mat = {}
    for o in objs:
        if o.type.name != "MeshRenderer":
            continue
        tt = o.read_typetree()
        mats = tt.get("m_Materials") or []
        if mats:
            go_mat[tt["m_GameObject"]["m_PathID"]] = (mats[0].get("m_FileID", 0), mats[0].get("m_PathID", 0))

    mesh_objs = {}
    mat_names = {}
    for fid, e in dep_envs.items():
        for o in e.objects:
            if o.type.name == "Mesh":
                mesh_objs[(fid, o.path_id)] = o
            elif o.type.name == "Material":
                mat_names[(fid, o.path_id)] = o.read_typetree().get("m_Name", "")
    print("  [props] transforms=%d renderers=%d depMeshes=%d" % (len(trs), len(go_mat), len(mesh_objs)))

    mesh_cache = {}
    prop_meshes = []
    mesh_slot = {}

    props = []
    dbg_mf = 0
    dbg_hit = 0
    for o in objs:
        if o.type.name != "MeshFilter":
            continue
        dbg_mf += 1
        tt = o.read_typetree()
        mp = tt.get("m_Mesh", {})
        key = (mp.get("m_FileID", 0), mp.get("m_PathID", 0))
        if key[0] == 0:
            continue  # (0,1)=合并网格，(0,0)=空
        obj = mesh_objs.get(key)
        if obj is None:
            continue
        dbg_hit += 1
        if key not in mesh_cache:
            verts, uvs, idx, subs = read_mesh_payload(obj)
            if not verts or not idx:
                mesh_cache[key] = None
                continue
            mesh_cache[key] = len(prop_meshes)
            prop_meshes.append({
                "name": obj.read_typetree().get("m_Name", "prop"),
                "vertexCount": len(verts),
                "vertices": [round(v, 4) for tri in verts for v in tri],
                "uvs": [round(v, 4) for uv in uvs for v in uv],
                "indices": list(idx),
                "subMeshes": subs,
            })
        slot = mesh_cache[key]
        if slot is None:
            continue
        goid = tt["m_GameObject"]["m_PathID"]
        P, Q, S = world(tr_of_go.get(goid, 0))
        mkey = go_mat.get(goid)
        props.append({
            "name": go_names.get(goid, ""),
            "mesh": slot,
            "pos": [round(P[0], 4), round(P[1], 4), round(P[2], 4)],
            "rot": [round(Q[0], 5), round(Q[1], 5), round(Q[2], 5), round(Q[3], 5)],
            "scale": [round(S[0], 4), round(S[1], 4), round(S[2], 4)],
            "material": mat_index.get(mkey, 0),
            "materialName": mat_names.get(mkey, ""),
        })
    print("  [props] meshFilters=%d meshHit=%d props=%d" % (dbg_mf, dbg_hit, len(props)))
    return props, prop_meshes


def compute_arena(sub_meta, vertices, indices):
    """从最大几个子网格（斗兽场环形看台）推算竞技场中心与内圈半径。

    合并网格里没有中央地面，运行时需要按这里的结果补一块圆形地面。
    """
    ring = [i for i, s in enumerate(sub_meta) if s["indexCount"] // 3 >= 2000]
    if not ring:
        return None
    xs = []
    zs = []
    pts = []
    for i in ring:
        s = sub_meta[i]
        for k in range(s["indexStart"], s["indexStart"] + s["indexCount"]):
            vi = indices[k]
            y = vertices[vi * 3 + 1]
            if -3.0 <= y <= 3.0:
                x = vertices[vi * 3]
                z = vertices[vi * 3 + 2]
                xs.append(x)
                zs.append(z)
                pts.append((x, z))
    if not pts:
        return None
    cx = (min(xs) + max(xs)) / 2.0
    cz = (min(zs) + max(zs)) / 2.0
    inner = min(math.hypot(x - cx, z - cz) for x, z in pts)
    return {"center": [round(cx, 3), 0.0, round(cz, 3)], "radius": round(inner - 0.5, 2)}


def export(level, name):
    tmp = tempfile.mkdtemp(prefix="dn_scene_")
    try:
        merge(level, tmp)
        # 材质/贴图所在依赖：先扫一遍 renderer 的 PPtr fileID，再按需拼 sharedassetsN
        env = UnityPy.load(os.path.join(tmp, level))

        mesh_obj = None
        mesh_sub_count = -1
        renderer_objs = []
        for o in env.objects:
            if o.type.name == "Mesh":
                # 依赖里可能还有别的网格，取子网格最多的那个（= 场景合并网格）
                try:
                    n = len(o.read_typetree().get("m_SubMeshes", []))
                except Exception:
                    n = 0
                if n > mesh_sub_count:
                    mesh_sub_count = n
                    mesh_obj = o
            elif o.type.name == "MeshRenderer":
                renderer_objs.append(o)

        if mesh_obj is None:
            raise SystemExit("未找到合并网格: " + level)

        needed_files = set()
        for o in env.objects:
            if o.type.name == "MeshRenderer":
                tt = o.read_typetree()
                for m in tt.get("m_Materials", []):
                    if m.get("m_FileID", 0) > 0:
                        needed_files.add(m["m_FileID"])
            elif o.type.name == "MeshFilter":
                tt = o.read_typetree()
                m = tt.get("m_Mesh", {})
                if m.get("m_FileID", 0) > 0:
                    needed_files.add(m["m_FileID"])
        for fid in sorted(needed_files):
            dep = "sharedassets%d.assets" % fid
            if merge(dep, tmp):
                print("  依赖已合并:", dep)

        # 重新加载以解析外部引用
        env = UnityPy.load(os.path.join(tmp, level))
        renderers = []
        for o in env.objects:
            if o.type.name == "MeshRenderer":
                try:
                    renderers.append(o.read())
                except Exception:
                    pass

    # ---- 网格 ----
        m = mesh_obj.read()
        handler = MeshHandler(m)
        handler.process()
        verts = handler.m_Vertices or []
        uvs = handler.m_UV0 or []

        tt = mesh_obj.read_typetree()
        index_bytes = bytes(tt["m_IndexBuffer"])
        indices = array.array("H")
        indices.frombytes(index_bytes)
        if os.sys.byteorder == "big":
            indices.byteswap()

        subs = tt["m_SubMeshes"]
        sub_meta = []
        for s in subs:
            sub_meta.append({
                "indexStart": int(s["firstByte"]) // 2,
                "indexCount": int(s["indexCount"]) // 2,
            })

        os.makedirs(os.path.join(OUT_ROOT, "tex"), exist_ok=True)
        materials, mat_keys = collect_materials(renderers, os.path.join(OUT_ROOT, "tex"))
        print("  顶点=%d UV=%d 索引=%d 子网格=%d 材质=%d"
              % (len(verts), len(uvs), len(indices), len(sub_meta), len(materials)))

        # 子网格→材质：static batch 的每个 MeshRenderer 用 m_SubsetIndices 声明它占用的子网格
        mat_index = {k: i for i, k in enumerate(mat_keys)}
        sub_material = {}
        for o in env.objects:
            if o.type.name != "MeshRenderer":
                continue
            try:
                tt = o.read_typetree()
            except Exception:
                continue
            subset = tt.get("m_SubsetIndices") or []
            mats = tt.get("m_Materials") or []
            if not subset or not mats:
                continue
            key = (mats[0].get("m_FileID", 0), mats[0].get("m_PathID", 0))
            mi = mat_index.get(key, 0)
            for s in subset:
                sub_material[int(s)] = mi
        missing = len(sub_meta) - len(sub_material)
        if missing > 0:
            print("  [warn] %d 个子网格未找到材质映射，回退材质 0" % missing)

        for i, sm in enumerate(sub_meta):
            sm["material"] = sub_material.get(i, 0)

        props, prop_meshes = collect_props(level, tmp, needed_files, mat_index)
        print("  独立物件=%d 唯一网格=%d" % (len(props), len(prop_meshes)))

        flat_verts = [round(v, 4) for tri in verts for v in tri]
        arena = compute_arena(sub_meta, flat_verts, indices.tolist())
        if arena:
            print("  竞技场中心=%s 内圈半径=%.1f" % (arena["center"], arena["radius"]))

        data = {
            "name": name,
            "sourceLevel": level,
            "vertexCount": len(verts),
            "vertices": flat_verts,
            "uvs": [round(v, 4) for uv in uvs for v in uv],
            "indices": indices.tolist(),
            "subMeshes": sub_meta,
            "materials": materials,
            "propMeshes": prop_meshes,
            "props": props,
            "arena": arena,
        }

        os.makedirs(OUT_ROOT, exist_ok=True)
        out_path = os.path.join(OUT_ROOT, name + ".oscene.json")
        with open(out_path, "w", encoding="utf-8") as f:
            json.dump(data, f, ensure_ascii=False)
        print("[OK] %s -> %s (%.1f KB)" % (level, out_path, os.path.getsize(out_path) / 1024.0))
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("level", help="关卡名，如 level0")
    ap.add_argument("--name", default=None, help="输出名（默认同关卡名）")
    args = ap.parse_args()
    export(args.level, args.name or args.level)


if __name__ == "__main__":
    main()
