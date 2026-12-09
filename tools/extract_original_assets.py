#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
从 APK（Unity 4.7.2f1）的 assets/bin/Data 导出真实资源，供 FMK（Unity 2022）运行期重建。

用法：
  python tools/extract_original_assets.py --list prefabs/monster
  python tools/extract_original_assets.py --model prefabs/monster_goblin_green
  python tools/extract_original_assets.py --texture ui/xxx
  python tools/extract_original_assets.py --index

输出目录（默认 FMK/Assets/StreamingAssets/OriginalRes）：
  models/<name>.omodel.json    骨骼 + 网格 + 材质贴图引用
  textures/<name>.png          贴图
  index.json                   容器条目索引（可选）

关键实现依据（已实测）：
  - mainData 的 ResourceManager.m_Container: key -> PPtr；文件 = externals[m_FileID-1]（1 基）
  - Unity 4.7 Mesh 使用 m_CompressedMesh，PackedBitVector.m_Data 是 **byte 字节流**（不是 uint）
  - UnityPy 的 MeshHandler 已正确解码压缩网格（顶点/法线/UV/索引/骨骼权重）
  - 骨架：Avatar.m_Avatar.m_AvatarSkeleton.m_TOS 给出骨骼完整路径，AvatarSkeletonPose 给出静止姿态
  - 骨骼绑定：Mesh.m_BoneNameHashes 与 Avatar.m_TOS 的 hash 对应
"""
import argparse
import glob
import json
import os
import re
import struct
import sys
import tempfile

import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler, unpack_ints

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA_DIR = os.path.join(ROOT, "assets", "bin", "Data")
MAIN_DATA = os.path.join(DATA_DIR, "mainData")
AB_DIR = os.path.join(ROOT, "assets", "update", "Android", "AssetBundles")
OUT_DIR = os.path.join(ROOT, "FMK", "Assets", "StreamingAssets", "OriginalRes")


def load_env():
    return UnityPy.load(MAIN_DATA)


def get_container(env):
    for obj in env.objects:
        if obj.type.name == "ResourceManager":
            c = obj.read().m_Container
            return dict(c.items()) if hasattr(c, "items") else dict(c)
    raise RuntimeError("ResourceManager not found")


def resolve(env, container, key):
    """容器 key -> (SerializedFile, path_id)。"""
    sf = list(env.files.values())[0]
    if key not in container:
        raise KeyError("资源不存在: %s" % key)
    p = container[key]
    if p.m_FileID == 0:
        return sf, p.m_PathID
    ext = sf.externals[p.m_FileID - 1].path
    return env.load_file(ext, True), p.m_PathID


def read_obj(env, container, key):
    f, pid = resolve(env, container, key)
    if pid not in f.objects:
        raise KeyError("对象不存在: %s path_id=%s" % (key, pid))
    return f, f.objects[pid]


def read_pptr(env, file_sf, pptr):
    """PPtr -> 对象；FileID=0 表示本文件。接受 PPtr 对象或 dict。"""
    if pptr is None:
        return None
    fid = pptr.m_FileID if hasattr(pptr, "m_FileID") else pptr.get("m_FileID", 0)
    pid = pptr.m_PathID if hasattr(pptr, "m_PathID") else pptr.get("m_PathID")
    if fid == 0:
        return file_sf.objects.get(pid)
    path = file_sf.externals[fid - 1].path
    sub = env.load_file(path, True)
    return sub.objects.get(pid)


def _components(v, n):
    if isinstance(v, dict):
        keys = ("x", "y", "z", "w")[:n]
        return [round(float(v[k]), 6) for k in keys]
    if hasattr(v, "x"):
        vals = [v.x, v.y, v.z, getattr(v, "w", 0.0)]
    else:
        vals = [v[i] for i in range(len(v))]
    return [round(float(vals[i]), 6) for i in range(n)]


def vec3(v):
    return _components(v, 3)


def vec4(v):
    return _components(v, 4)


def flatten_matrix(m):
    return [round(float(getattr(m, "e%d%d" % (r, c))), 6) for r in range(4) for c in range(4)]


def save_texture(env, file_sf, pptr, out_dir, key_hint=None):
    """把 Texture2D 存 PNG，返回相对文件名；失败返回 None。"""
    obj = read_pptr(env, file_sf, pptr)
    if obj is None:
        return None
    tex = obj.read()
    name = getattr(tex, "m_Name", None) or key_hint or ("tex_%d" % obj.path_id)
    safe = re.sub(r"[^0-9A-Za-z_.-]", "_", name)
    img = getattr(tex, "image", None)
    if img is None:
        print("  [warn] 无法解码贴图:", name)
        return None
    os.makedirs(os.path.join(out_dir, "textures"), exist_ok=True)
    rel = os.path.join("textures", safe + ".png")
    img.save(os.path.join(out_dir, rel))
    print("  texture -> %s (%dx%d)" % (rel, tex.m_Width, tex.m_Height))
    return rel.replace("\\", "/")


def read_skeleton(env, file_sf, avatar_pptr):
    """从 Avatar 读骨骼：顺序与姿态都按 m_AvatarSkeleton.m_ID（不是 m_TOS 顺序）。

    实测：m_TOS 是 hash -> 完整路径 的映射表，顺序与节点无关；
    m_AvatarSkeletonPose.m_X 与 m_AvatarSkeleton.m_ID / m_Node 一一对应。
    按 TOS 顺序取姿态会把子骨骼的局部变换套到别的骨骼上（表现为蒙皮尖刺）。
    """
    av_obj = read_pptr(env, file_sf, avatar_pptr)
    if av_obj is None:
        return [], []
    av = av_obj.read()
    tos = {int(h): str(p) for h, p in (av.m_TOS or [])}
    inner = av.m_Avatar
    if inner is None:
        return [], []
    skel = inner.m_AvatarSkeleton
    skel = skel.data if hasattr(skel, "data") else skel
    pose = inner.m_AvatarSkeletonPose
    pose = pose.data if hasattr(pose, "data") else pose
    xs = pose.m_X or []
    nodes = skel.m_Node or []
    ids = [int(h) for h in (skel.m_ID or [])]

    bones = []
    for i, h in enumerate(ids):
        path = tos.get(h, "")
        segs = [s for s in path.split("/") if s]
        name = segs[-1] if segs else ("Root" if i == 0 else ("bone_%d" % i))
        parent = int(nodes[i].m_ParentId) if i < len(nodes) else -1
        if parent == i or parent < -1 or parent >= len(ids):
            parent = -1
        x = xs[i] if i < len(xs) else None
        if x is None:
            t, q, s = [0, 0, 0], [0, 0, 0, 1], [1, 1, 1]
        else:
            t, q, s = vec3(x.t), vec4(x.q), vec3(x.s)
        bones.append({"name": name, "path": path, "parent": parent, "t": t, "q": q, "s": s})
    return bones, ids


def decode_bone_weights(mesh, vertex_count):
    """Unity 4 压缩网格的骨骼权重解码。

    权重按 5 bit 量化（0..31）：逐顶点读取，累计到 31 即结束；
    若读了 3 个仍不足 31，则第 4 个权重 = (31 - 累计) / 31，并额外读一个骨骼索引。

    UnityPy 的 MeshHandler 在该分支写成 `1 - 累计`（未除以 31），
    会得到 -28 之类的负权重，导致蒙皮出现巨大尖刺，故这里自行解码。
    """
    cm = mesh.m_CompressedMesh
    if cm is None or cm.m_Weights is None or not cm.m_Weights.m_NumItems:
        return [], []
    raw_w = unpack_ints(cm.m_Weights)
    raw_b = unpack_ints(cm.m_BoneIndices)
    weights = [[0.0, 0.0, 0.0, 0.0] for _ in range(vertex_count)]
    indices = [[0, 0, 0, 0] for _ in range(vertex_count)]
    bone_iter = iter(raw_b)
    vi = 0
    j = 0
    total = 0
    for w in raw_w:
        if vi >= vertex_count:
            break
        weights[vi][j] = w / 31.0
        indices[vi][j] = next(bone_iter)
        j += 1
        total += w
        if total >= 31:
            vi += 1
            j = 0
            total = 0
        elif j == 3:
            weights[vi][3] = (31 - total) / 31.0
            indices[vi][3] = next(bone_iter)
            vi += 1
            j = 0
            total = 0
    return weights, indices


def export_mesh(env, mesh_obj, out_dir, bone_hashes):
    mesh = mesh_obj.read()
    h = MeshHandler(mesh, endianess="<")
    h.process()
    verts = h.m_Vertices or []
    normals = h.m_Normals or []
    uvs = h.m_UV0 or []
    tris = h.m_IndexBuffer or []
    bindposes = [c for bp in (mesh.m_BindPose or []) for c in flatten_matrix(bp)]

    # 骨骼映射：mesh.m_BoneNameHashes -> avatar 骨骼下标
    bone_map = []
    hash_to_bone = {}
    for idx, hh in enumerate(bone_hashes):
        hash_to_bone[int(hh)] = idx
    for hh in (mesh.m_BoneNameHashes or []):
        bone_map.append(hash_to_bone.get(int(hh), -1))

    weights, indices = decode_bone_weights(mesh, len(verts))
    if not weights:
        weights = h.m_BoneWeights or []
        indices = h.m_BoneIndices or []
    submeshes = []
    for sm in (mesh.m_SubMeshes or []):
        submeshes.append({"first": int(sm.firstByte or 0), "count": int(sm.indexCount),
                          "topology": int(sm.topology or 0)})

    data = {
        "name": getattr(mesh, "m_Name", "mesh_%d" % mesh_obj.path_id),
        "vertexCount": int(h.m_VertexCount or len(verts)),
        "vertices": [round(float(c), 6) for v in verts for c in v],
        "normals": [round(float(c), 6) for v in normals for c in v],
        "uv": [round(float(c), 6) for v in uvs for c in v],
        "triangles": [int(i) for i in tris],
        "subMeshes": submeshes,
        "boneMap": bone_map,
        "bindposes": bindposes,
        "boneWeights": [round(float(c), 6) for w in weights for c in w],
        "boneIndices": [int(c) for w in indices for c in w],
        "texture": None,
    }

    return data, mesh


def get_material_texture(env, mat_obj):
    try:
        mat = mat_obj.read()
    except Exception:
        return None, None
    sp = getattr(mat, "m_SavedProperties", None)
    if sp is None:
        return mat.m_Name, None
    texs = sp.m_TexEnvs
    pairs = list(texs.items()) if hasattr(texs, "items") else list(texs)
    for k, v in pairs:
        key = k[0] if isinstance(k, (tuple, list)) else k
        if "MainTex" in str(key):
            pptr = v.m_Texture if hasattr(v, "m_Texture") else v
            return mat.m_Name, pptr
    return mat.m_Name, None


def build_transform_paths(file_sf):
    """Transform path_id -> 局部 TRS + 与 Avatar TOS 一致的层级路径。

    原版武器不是 SkinnedMeshRenderer，而是挂在骨骼 GameObject 上的
    MeshFilter + MeshRenderer；这里把 prefab 的 Transform 树还原成
    "Bip01_xxx/Bip01 yyy" 形式的路径，便于运行期挂回同名骨骼。
    路径去掉最顶层模型根节点。
    """
    trs = {}
    for pid, o in file_sf.objects.items():
        if o.type.name == "Transform":
            trs[pid] = o.read()
    go_name = {}
    for pid, o in file_sf.objects.items():
        if o.type.name == "GameObject":
            go_name[pid] = getattr(o.read(), "m_Name", "")

    go_tr = {}
    for pid, t in trs.items():
        gp = getattr(t.m_GameObject, "m_PathID", 0)
        go_tr[gp] = pid

    cache = {}
    def path_of(pid):
        if pid in cache:
            return cache[pid]
        names = []
        cur = pid
        seen = set()
        while cur in trs and cur not in seen:
            seen.add(cur)
            t = trs[cur]
            gp = getattr(t.m_GameObject, "m_PathID", 0)
            names.append(go_name.get(gp, ""))
            par = t.m_Father
            pp = getattr(par, "m_PathID", 0) if par is not None else 0
            cur = pp if pp in trs else 0
        names.reverse()
        if len(names) > 1:
            names = names[1:]      # 去掉模型根节点
        p = "/".join(n for n in names if n)
        cache[pid] = p
        return p

    return trs, go_tr, path_of


def export_static_meshes(env, file_sf, out_dir, bone_hashes, bone_paths):
    """导出挂在骨骼上的静态网格（武器/挂件），返回 OMesh 列表。

    之前只导出第一个 SkinnedMeshRenderer，所以玩家的剑整把丢失。
    静态网格用 "bone" 记录所属骨骼 TOS 路径，用 "node" 记录相对骨骼的局部 TRS。
    """
    trs, go_tr, path_of = build_transform_paths(file_sf)
    if not trs:
        return []

    renderers = {}
    for pid, o in file_sf.objects.items():
        if o.type.name == "MeshRenderer":
            mr = o.read()
            gp = getattr(mr.m_GameObject, "m_PathID", 0)
            renderers[gp] = mr

    out = []
    for pid, o in file_sf.objects.items():
        if o.type.name != "MeshFilter":
            continue
        mf = o.read()
        mesh_obj = read_pptr(env, file_sf, mf.m_Mesh)
        if mesh_obj is None:
            continue
        gp = getattr(mf.m_GameObject, "m_PathID", 0)
        tr_pid = go_tr.get(gp)
        if tr_pid is None:
            continue
        path = path_of(tr_pid)
        identity_node = False
        if path not in bone_paths:
            # 部分职业（如 archer）prefab 里武器挂在根节点，但 Avatar 骨骼里
            # 存在同名武器骨（BoxBone01/xxx_weapon）。按叶子名唯一匹配回骨骼，
            # 网格枢轴即武器骨原点，用单位局部变换。
            leaf = path.split("/")[-1]
            cands = [bp for bp in bone_paths if bp.split("/")[-1] == leaf]
            if len(cands) != 1:
                print("  [skip] 静态网格未挂在骨骼上: %s" % path)
                continue
            path = cands[0]
            identity_node = True

        mesh_data, _mesh = export_mesh(env, mesh_obj, out_dir, bone_hashes)
        mesh_data["bone"] = path
        t = trs[tr_pid]
        mesh_data["node"] = ({ "t": [0, 0, 0], "q": [0, 0, 0, 1], "s": [1, 1, 1] }
                             if identity_node else
                             {"t": vec3(t.m_LocalPosition),
                              "q": vec4(t.m_LocalRotation),
                              "s": vec3(t.m_LocalScale)})

        mr = renderers.get(gp)
        if mr is not None and mr.m_Materials:
            mat_obj = read_pptr(env, file_sf, mr.m_Materials[0])
            if mat_obj is not None:
                mat_name, tex_pptr = get_material_texture(env, mat_obj)
                print("  static material=%s tex=%s" %
                      (mat_name, None if tex_pptr is None else (tex_pptr.m_FileID, tex_pptr.m_PathID)))
                if tex_pptr is not None:
                    mat_file = getattr(mat_obj, "assets_file", file_sf)
                    mesh_data["texture"] = save_texture(env, mat_file, tex_pptr, out_dir)

        out.append(mesh_data)
        print("  [static mesh] %s -> bone=%s verts=%d tex=%s" %
              (mesh_data.get("name"), path, mesh_data.get("vertexCount", 0), mesh_data.get("texture")))
    return out


# ---------------------------------------------------------------------------
# 职业详细 rig（方案 A：多 SkinnedMeshRenderer 共享一套骨骼）
#
# 原版玩家角色不是单个网格，而是由「基础身体 + 装备部件」在运行时拼成：
#   - 详细骨架：prefabs/player_<class>_skinnedmesh(_createchar) 的 Avatar（44/56/61 骨）
#   - 部件：equipments/player_<class>_body + equipments/<pfx>_costume_<set>_<slot>
#   - 部件资源有两种形态：直接 Mesh，或 XMeshTexData（_mesh + _tex + _offset）
# 所有部件的骨骼 hash 均能在详细 Avatar 的 TOS 里解析，因此运行期只要在同一骨架下
# 建多个 SMR 即可，不需要真正合并网格。
# ---------------------------------------------------------------------------

CLASS_RIGS = {
    "warrior": {
        "prefab": "prefabs/player_warrior_skinnedmesh_createchar",
        "prefix": "wa",
        "body": "equipments/player_warrior_body",
        "weapon": "equipments/weapon/wa_costume_myth_a01_sword_weapon",
        # 详细 rig 的武器骨本身不被动作驱动，剑跟随手上动画挂点 Point001（与 32 骨 master 一致）
        "weapon_bone": "Point001_zhanshi",
    },
    # 弓/法/牧：详细 rig 的武器根骨（Player_*_weapon）同样不被动作驱动，
    # 统一挂到 master 使用的 BoxBone01 手部挂点（该类 clip 全部驱动该骨，
    # 武器 mesh 在该骨局部空间下以单位变换挂载，与 master 的 node 变换一致）。
    "archer": {
        "prefab": "prefabs/player_archer_skinnedmesh",
        "prefix": "ar",
        "body": "equipments/player_archer_body",
        "weapon": "equipments/weapon/ar_costume_myth_a01_bigbow_weapon",
        "weapon_bone": "BoxBone01_archer",
    },
    "sorceress": {
        "prefab": "prefabs/player_sorceress_skinnedmesh",
        "prefix": "so",
        # 法师 base body 不含头，单独并入 head + 默认长发（hair_01 为备用短发）
        "body": "equipments/player_sorceress_body",
        "extras": ["equipments/player_sorceress_head", "equipments/player_sorceress_hair"],
        "weapon": "equipments/weapon/so_costume_myth_a01_staff_weapon",
        "weapon_bone": "BoxBone01_sorceress",
    },
    "cleric": {
        # 牧师没有 player_cleric_body，默认身体用 cl_normal02_*（身体 + 头）。
        # 头发（cl_normal02_hair01）是包住整颗头的发帽网格，运行期单材质不透明渲染会
        # 盖住脸部（实测"光头罩"），故不并入；head 贴图本身已带鬓角/发际线。
        "prefab": "prefabs/player_cleric_skinnedmesh",
        "prefix": "cl",
        "body": "equipments/cl_normal02_body",
        "extras": ["equipments/cl_normal02_head"],
        "weapon": "equipments/weapon/cl_costume_myth_a01_mace_weapon",
        "weapon_bone": "BoxBone01_Cleric",
    },
}

_TEXTURE_INDEX = None
_TEXTURE_INDEX_PATH = os.path.join(tempfile.gettempdir(), "dn_texture_index.json")


def read_aligned_string(raw, off):
    """Unity 序列化字符串：int32 长度 + UTF8 + 4 字节对齐。"""
    n = struct.unpack_from("<i", raw, off)[0]
    off += 4
    s = raw[off:off + n].decode("utf-8", "ignore")
    off += n
    return s, off + ((4 - (n % 4)) % 4)


def parse_xmeshtexdata(raw):
    """XMeshTexData：PPtr(go) + enabled + PPtr(script) + name + PPtr(mesh) + PPtr(tex) + offset。"""
    off = 20
    _name, off = read_aligned_string(raw, off)
    mesh_fid, mesh_pid = struct.unpack_from("<ii", raw, off)
    off += 8
    tex_fid, tex_pid = struct.unpack_from("<ii", raw, off)
    off += 8
    offset, _ = read_aligned_string(raw, off)
    return (mesh_fid, mesh_pid), (tex_fid, tex_pid), offset


def get_texture_index(env):
    """Texture2D 名称 -> assets/bin/Data 文件名（首次全量扫描后缓存到临时目录）。"""
    global _TEXTURE_INDEX
    if _TEXTURE_INDEX is not None:
        return _TEXTURE_INDEX
    if os.path.isfile(_TEXTURE_INDEX_PATH):
        try:
            with open(_TEXTURE_INDEX_PATH, encoding="utf-8") as fp:
                _TEXTURE_INDEX = json.load(fp)
            print("[tex] 贴图索引缓存 %d 条" % len(_TEXTURE_INDEX))
            return _TEXTURE_INDEX
        except Exception:
            pass

    print("[tex] 首次建立贴图索引（扫描 assets/bin/Data，较慢）...")
    idx = {}
    files = [p for p in glob.glob(os.path.join(DATA_DIR, "*")) if os.path.isfile(p)]
    for i, fp in enumerate(files):
        if i % 2000 == 0:
            print("[tex]   %d/%d" % (i, len(files)))
        try:
            sub_env = UnityPy.load(fp)
            objs = list(sub_env.objects)
        except Exception:
            continue
        for o in objs:
            if o.type.name != "Texture2D":
                continue
            try:
                t = o.read()
            except Exception:
                continue
            name = str(getattr(t, "m_Name", ""))
            if name and name not in idx:
                idx[name] = os.path.basename(fp)
    try:
        with open(_TEXTURE_INDEX_PATH, "w", encoding="utf-8") as fp:
            json.dump(idx, fp, ensure_ascii=False)
    except Exception:
        pass
    print("[tex] 索引完成：%d 张 -> %s" % (len(idx), _TEXTURE_INDEX_PATH))
    _TEXTURE_INDEX = idx
    return idx


def load_texture_by_name(env, name):
    """按贴图名从索引定位 Texture2D（装备部件的直接 Mesh 不自带贴图引用）。"""
    if not name:
        return None
    idx = get_texture_index(env)
    file = idx.get(name)
    if file is None:
        low = name.lower()
        for k, v in idx.items():
            if k.lower() == low:
                file = v
                break
    if file is None:
        return None
    try:
        sub = env.load_file(file, True)
    except Exception:
        return None
    for o in sub.objects.values():
        if o.type.name != "Texture2D":
            continue
        try:
            t = o.read()
        except Exception:
            continue
        if str(getattr(t, "m_Name", "")).lower() == name.lower():
            return t
    return None


def save_texture_object(tex, out_dir):
    """Texture2D 对象 -> textures/<name>.png，返回相对路径。"""
    if tex is None:
        return None
    name = str(getattr(tex, "m_Name", "")) or ("tex_%d" % id(tex))
    img = getattr(tex, "image", None)
    if img is None:
        return None
    safe = re.sub(r"[^0-9A-Za-z_.-]", "_", name)
    os.makedirs(os.path.join(out_dir, "textures"), exist_ok=True)
    rel = os.path.join("textures", safe + ".png")
    img.save(os.path.join(out_dir, rel))
    print("  texture -> %s (%dx%d)" % (rel, tex.m_Width, tex.m_Height))
    return rel.replace("\\", "/")


def resolve_class_part(env, container, key):
    """装备部件 -> (Mesh ObjectReader, Texture2D 或 None, offset 字符串)。

    支持两种部件形态：直接 Mesh 资源 / XMeshTexData 配置（_mesh + _tex + _offset）。
    容器 key 指向的是部件 GameObject（不是组件），这里在文件内查找 Mesh / MonoBehaviour。
    """
    file_sf, _ = read_obj(env, container, key)
    leaf = key.split("/")[-1]
    mesh_obj = None
    mf_obj = None
    mb_obj = None
    for o in file_sf.objects.values():
        if o.type.name == "Mesh" and mesh_obj is None:
            mesh_obj = o
        elif o.type.name == "MeshFilter" and mf_obj is None:
            mf_obj = o
        elif o.type.name == "MonoBehaviour" and mb_obj is None:
            mb_obj = o
    if mesh_obj is not None:
        return mesh_obj, load_texture_by_name(env, leaf), None
    # 部分武器资源是带 MeshFilter 的 GameObject 预制体（如法师法杖），网格是外部引用
    if mf_obj is not None:
        mf = mf_obj.read()
        mesh_obj = read_pptr(env, file_sf, getattr(mf, "m_Mesh", None))
        if mesh_obj is not None:
            return mesh_obj, load_texture_by_name(env, leaf), None
    if mb_obj is not None:
        (mesh_fid, mesh_pid), (tex_fid, tex_pid), offset = parse_xmeshtexdata(mb_obj.get_raw_data())
        mesh_obj = read_pptr(env, file_sf, {"m_FileID": mesh_fid, "m_PathID": mesh_pid})
        tex_obj = read_pptr(env, file_sf, {"m_FileID": tex_fid, "m_PathID": tex_pid})
        tex = tex_obj.read() if tex_obj is not None else None
        if tex is None:
            tex = load_texture_by_name(env, leaf)
        return mesh_obj, tex, offset
    return None, None, None


def export_class_rig(env, container, cls, costume, out_dir, name=None):
    """导出某职业的详细 rig（骨架 + 全部装备部件 + 武器），供多 SMR 方案使用。"""
    cfg = CLASS_RIGS.get(cls)
    if cfg is None:
        raise SystemExit("暂未支持该职业: %s（支持 warrior/archer/sorceress/cleric）" % cls)
    name = name or ("player_%s_detailed" % cls)

    file_sf, _ = resolve(env, container, cfg["prefab"])
    animator = None
    for o in file_sf.objects.values():
        if o.type.name == "Animator":
            animator = o.read()
            break
    if animator is None:
        raise RuntimeError("未找到 Animator: %s" % cfg["prefab"])
    bones, bone_hashes = read_skeleton(env, file_sf, getattr(animator, "m_Avatar", None))
    bone_paths = set(b["path"] for b in bones if b.get("path"))
    print("[classrig] %s bones=%d prefab=%s" % (cls, len(bones), cfg["prefab"]))

    keys = []
    if cfg.get("body"):
        keys.append(cfg["body"])
    keys.extend(cfg.get("extras") or [])
    part_prefix = "equipments/%s_costume_%s_" % (cfg["prefix"], costume)
    keys.extend(sorted(k for k in container
                       if k.startswith(part_prefix) and not k[len(part_prefix):].startswith("high_")))

    meshes = []
    for key in keys:
        mesh, tex, offset = resolve_class_part(env, container, key)
        if mesh is None:
            print("  [skip] %s 无网格" % key)
            continue
        mesh_data, _ = export_mesh(env, mesh, out_dir, bone_hashes)
        mesh_data["texture"] = save_texture_object(tex, out_dir)
        meshes.append(mesh_data)
        print("  [part] %-42s verts=%-5d tex=%s offset=%s" % (
            key.split("/")[-1], mesh_data.get("vertexCount", 0), mesh_data.get("texture"), offset))

    weapon_key = cfg.get("weapon")
    if weapon_key and weapon_key in container:
        mesh, tex, _ = resolve_class_part(env, container, weapon_key)
        if mesh is not None:
            # 配置里可写短骨名（如 BoxBone01_archer），导出时解析成 Avatar 完整 TOS 路径，
            # 运行期 BuildModel 按 path 查骨骼，短名（根骨）与完整路径都能命中。
            weapon_bone = cfg["weapon_bone"]
            if weapon_bone not in bone_paths:
                for b in bones:
                    if b.get("name") == weapon_bone and b.get("path"):
                        weapon_bone = b["path"]
                        break
            mesh_data, _ = export_mesh(env, mesh, out_dir, bone_hashes)
            mesh_data["bone"] = weapon_bone
            # 与 master 的武器挂载一致：武器网格在挂点骨骼局部空间下用单位变换。
            # 武器资源自带的预制体 Transform（如法杖 -90°X）是"独立摆放"朝向，
            # 不能叠加到骨骼上，否则法杖会以杖头为握点倒挂。
            mesh_data["node"] = {"t": [0, 0, 0], "q": [0, 0, 0, 1], "s": [1, 1, 1]}
            mesh_data["texture"] = save_texture_object(tex, out_dir)
            if weapon_bone not in bone_paths:
                print("  [warn] 武器骨不在骨架里: %s" % weapon_bone)
            meshes.append(mesh_data)
            print("  [weapon] %-40s -> bone=%s verts=%d" % (
                weapon_key.split("/")[-1], weapon_bone, mesh_data.get("vertexCount", 0)))

    model = {
        "name": name,
        "source": cfg["prefab"],
        "bones": bones,
        "meshes": meshes,
        "node": {"t": [0, 0, 0], "q": [0, 0, 0, 1], "s": [1, 1, 1]},
    }
    os.makedirs(os.path.join(out_dir, "models"), exist_ok=True)
    path = os.path.join(out_dir, "models", re.sub(r"[^0-9A-Za-z_.-]", "_", name) + ".omodel.json")
    with open(path, "w", encoding="utf-8") as fp:
        json.dump(model, fp, ensure_ascii=False, separators=(",", ":"))
    print("[classrig] 写出 %s (%.1f KB) meshes=%d" % (path, os.path.getsize(path) / 1024.0, len(meshes)))
    return path


def export_model(env, container, key, out_dir, name=None):
    file_sf, obj = read_obj(env, container, key)
    name = name or key.split("/")[-1]
    gobj = obj.read()
    print("[model] %s -> file=%s path_id=%s name=%s" %
          (key, os.path.basename(getattr(file_sf, "name", "?")), obj.path_id, getattr(gobj, "m_Name", "?")))

    smr_objs = [o for o in file_sf.objects.values() if o.type.name == "SkinnedMeshRenderer"]
    animator = None
    for o in file_sf.objects.values():
        if o.type.name == "Animator":
            animator = o.read()
            break
    if not smr_objs:
        raise RuntimeError("未找到 SkinnedMeshRenderer: %s" % key)

    avatar_pptr = getattr(animator, "m_Avatar", None) if animator else None
    bones, bone_hashes = read_skeleton(env, file_sf, avatar_pptr) if avatar_pptr else ([], [])
    print("  bones=%d smr=%d" % (len(bones), len(smr_objs)))

    # 一个 prefab 可能有多个 SkinnedMeshRenderer（身体/书/盾等），全部导出；
    # 只取第一个会漏件或取错（如法师首个 SMR 是书，导致导出的"身体"只有 0.25 单位高）。
    meshes = []
    for smr_obj in smr_objs:
        smr = smr_obj.read()
        mesh_obj = read_pptr(env, file_sf, smr.m_Mesh)
        if mesh_obj is None:
            print("  [warn] 网格解析失败 path_id=%s" % smr_obj.path_id)
            continue
        mesh_data, mesh = export_mesh(env, mesh_obj, out_dir, bone_hashes)

        tex_rel = None
        if smr.m_Materials:
            mat_obj = read_pptr(env, file_sf, smr.m_Materials[0])
            if mat_obj is not None:
                mat_name, tex_pptr = get_material_texture(env, mat_obj)
                print("  material=%s tex=%s" % (mat_name, None if tex_pptr is None else (tex_pptr.m_FileID, tex_pptr.m_PathID)))
                if tex_pptr is not None:
                    # 材质贴图 PPtr 相对材质所在文件
                    mat_file = getattr(mat_obj, "assets_file", file_sf)
                    tex_rel = save_texture(env, mat_file, tex_pptr, out_dir)
        mesh_data["texture"] = tex_rel
        meshes.append(mesh_data)
        print("  [skinned mesh] %s verts=%d tex=%s" %
              (mesh_data.get("name"), mesh_data.get("vertexCount", 0), tex_rel))

    # 静态挂件（武器等）：挂在骨骼上的 MeshFilter + MeshRenderer
    bone_paths = set(b["path"] for b in bones if b.get("path"))
    meshes.extend(export_static_meshes(env, file_sf, out_dir, bone_hashes, bone_paths))

    model = {
        "name": name,
        "source": key,
        "bones": bones,
        "meshes": meshes,
        "node": {"t": [0, 0, 0], "q": [0, 0, 0, 1], "s": [1, 1, 1]},
    }
    os.makedirs(os.path.join(out_dir, "models"), exist_ok=True)
    path = os.path.join(out_dir, "models", re.sub(r"[^0-9A-Za-z_.-]", "_", name) + ".omodel.json")
    with open(path, "w", encoding="utf-8") as fp:
        json.dump(model, fp, ensure_ascii=False, separators=(",", ":"))
    print("[model] 写出 %s (%.1f KB)" % (path, os.path.getsize(path) / 1024.0))
    return path


# ---------------------------------------------------------------------------
# 动画 clip 导出（Unity 4.7 通用 clip：m_MuscleClip 流式 + 常值曲线）
#
# 实测结论（Monster_goblin_hit_left_back）：
#   - StreamedClip.data 按 big-endian 解析为帧块：float 时间 + int 键数 + N*(int 通道号 + 4 float 系数)
#     首帧时间 = -FLT_MAX（全部通道一次，供前延），末帧时间 = +inf（0 键），中间为真实关键帧
#   - 值通道总数 = 绑定渠道数（pos=3 / rot=4 / scale=3）；
#     前 streamed.curveCount 条为流式关键帧，其余为常值曲线（ConstantClip.data 每通道 1 float）
#   - m_IndexArray 全 -1（generic clip 不使用），Clip.m_Binding.m_ValueArray 为空，均可忽略
#   - 绑定 path hash 与 Avatar.m_TOS 的 key 一致，可直接解析出骨骼路径
# ---------------------------------------------------------------------------
ATTR_CURVE_COUNT = {1: 3, 2: 4, 3: 3, 4: 3}  # 1=pos 2=rot(quat xyzw) 3=scale 4=euler


def decode_streamed_frames(data):
    """StreamedClip.data -> [(time, [(channel_index, coeff[4]), ...]), ...]"""
    import struct

    def w2f(w):
        return struct.unpack(">f", struct.pack(">I", w))[0]

    def w2i(w):
        return struct.unpack(">i", struct.pack(">I", w))[0]

    i, frames = 0, []
    while i < len(data):
        t = w2f(data[i]); i += 1
        n = w2i(data[i]); i += 1
        keys = []
        for _ in range(n):
            idx = w2i(data[i]); i += 1
            coeff = [w2f(data[i + k]) for k in range(4)]; i += 4
            keys.append((idx, coeff))
        frames.append((t, keys))
    assert i == len(data), "streamed 数据未对齐: %d/%d" % (i, len(data))
    return frames


def _anim_dict(tt, tos_map, nm):
    """AnimationClip typetree -> oanim 字典（muscle clip 流式/常值解码，P9-4.14 规则）。"""
    mc = tt["m_MuscleClip"]
    clip = mc["m_Clip"]["data"]
    streamed = clip["m_StreamedClip"]
    constant = clip["m_ConstantClip"]["data"]
    binds = tt["m_ClipBindingConstant"]["genericBindings"]

    raw = streamed["data"]
    if isinstance(raw, (bytes, bytearray)):
        import struct as _s
        raw = list(_s.unpack(">%dI" % (len(raw) // 4), raw))
    frames = decode_streamed_frames(raw)
    real = [f for f in frames if f[0] != -3.4028234663852886e38 and f[0] != float("inf")]
    if frames and frames[0][0] == -3.4028234663852886e38:
        pre_keys = dict(frames[0][1])
    else:
        pre_keys = {}
    streamed_count = streamed["curveCount"]

    chan_keys = {}  # idx -> [(t, v)]
    for t, keys in real:
        for idx, coeff in keys:
            chan_keys.setdefault(idx, []).append((t, coeff[3]))
    pre_only = set(pre_keys) - set(chan_keys)

    total = 0
    tracks = []
    bad = 0
    for b in binds:
        attr = int(b["attribute"])
        n = ATTR_CURVE_COUNT.get(attr, 1)
        chans = []
        for k in range(n):
            idx = total + k
            if idx < streamed_count and idx in chan_keys:
                ks = sorted(chan_keys[idx])
                flat = []
                for t, v in ks:
                    flat.append(round(t, 4)); flat.append(round(v, 5))
                chans.append({"k": flat})
            elif idx < streamed_count and idx in pre_only:
                chans.append({"c": round(pre_keys[idx], 5)})
            elif idx >= streamed_count and (idx - streamed_count) < len(constant):
                chans.append({"c": round(constant[idx - streamed_count], 5)})
            else:
                chans.append({"c": 0.0})
                bad += 1
        total += n
        entry = {"h": int(b["path"]), "a": attr, "ch": chans}
        if int(b.get("classID", 0)):
            entry["cid"] = int(b["classID"])
        p = tos_map.get(int(b["path"]))
        if p is not None:
            entry["p"] = p
        tracks.append(entry)

    return {
        "name": nm,
        "duration": round(float(mc["m_StopTime"]), 4),
        "loop": bool(mc.get("m_LoopTime", 0)),
        "sampleRate": float(tt.get("m_SampleRate", 30.0)),
        "streamed": streamed_count,
        "channels": total,
        "tracks": tracks,
        # P7-5 动画事件：原版 AnimationClip.m_Events（Unity AnimationEvent：函数名+时刻+参数）。
        # 旧版产物无此字段；运行时 OAnim.events 缺省 null 即向后兼容。
        "events": _anim_events(tt),
        "_bad": bad,
    }


def _anim_events(tt):
    """AnimationClip typetree m_Events -> oanim events 列表（P7-5）。"""
    out = []
    for ev in tt.get("m_Events") or []:
        if not isinstance(ev, dict):
            continue
        out.append({
            "t": round(float(ev.get("time", 0) or 0), 4),
            "fn": str(ev.get("functionName", "") or ""),
            "f": float(ev.get("floatParameter", 0) or 0),
            "i": int(ev.get("intParameter", 0) or 0),
        })
    return out


def export_sound(env, sound_names, out_dir):
    """导出原版音效（FMOD bank 嵌入 FSB5）为 sounds/<name>.ogg。

    原版音频不在 .ab 容器里，而是 FMOD 4 的 .fev 事件文件（assets/*.bank，RIFF/FEV 头），
    其内部偏移处嵌有 FSB5 音频容器（Vorbis 编码）。用 python-fsb5 解析：
      1. data.find(b"FSB5") 切出音频段；
      2. rebuild_sample 重建 Ogg Vorbis 容器（可直接给 Unity 的 AudioType.OGGVORBIS 解码）。
    样本名带 GUID 后缀（"名字 {GUID}"），按前缀匹配。
    """
    import fsb5

    # python-fsb5 的 Vorbis rebuild 依赖 libvorbis/libogg（Windows DLL 放 tools/dll）
    dll_dir = os.path.join(ROOT, "tools", "dll")
    if os.path.isdir(dll_dir):
        os.environ["PATH"] = dll_dir + os.pathsep + os.environ.get("PATH", "")
        try:
            os.add_dll_directory(dll_dir)
        except Exception:
            pass

    ASSETS = os.path.join(ROOT, "assets")
    bank_path = os.path.join(ASSETS, "monster.bank")
    data = open(bank_path, "rb").read()
    idx = data.find(b"FSB5")
    if idx < 0:
        raise SystemExit("[sound] monster.bank 中未找到嵌入 FSB5")
    bank = fsb5.FSB5(data[idx:])
    print("[sound] bank=%s samples=%d ext=%s" % ("monster.bank", bank.header.numSamples, bank.get_sample_extension()))

    wanted = [s.strip() for s in sound_names if s.strip()]
    wanted_l = {}
    for w in wanted:
        wanted_l.setdefault(w.lower(), w)
    found = {}
    for s in bank.samples:
        nm = s.name if isinstance(s.name, str) else s.name.decode("utf-8", "replace")
        base = nm.split("{")[0].strip()
        key = base.lower()
        if key in wanted_l and wanted_l[key] not in found:
            found[wanted_l[key]] = s

    missing = [w for w in wanted if w not in found]
    if missing:
        print("[sound] 未找到: %s" % ", ".join(missing))

    os.makedirs(os.path.join(out_dir, "sounds"), exist_ok=True)
    out_paths = []
    for nm in sorted(found):
        try:
            payload = bank.rebuild_sample(found[nm])
            if isinstance(payload, tuple):
                payload = payload[1]
            path = os.path.join(out_dir, "sounds", re.sub(r"[^0-9A-Za-z_.-]", "_", nm) + ".ogg")
            with open(path, "wb") as f:
                f.write(payload)
            out_paths.append(path)
            print("[sound] %s -> %.1f KB" % (nm, os.path.getsize(path) / 1024.0))
        except Exception as ex:
            print("[sound] %s 导出失败: %s %s" % (nm, type(ex).__name__, ex))
    print("[sound] 导出 %d/%d" % (len(out_paths), len(wanted)))
    return out_paths


def _open_bank(bank_name="monster.bank"):
    """加载 .bank 嵌入的 FSB5（含 Vorbis rebuild DLL 路径准备）。"""
    import fsb5

    dll_dir = os.path.join(ROOT, "tools", "dll")
    if os.path.isdir(dll_dir):
        os.environ["PATH"] = dll_dir + os.pathsep + os.environ.get("PATH", "")
        try:
            os.add_dll_directory(dll_dir)
        except Exception:
            pass

    bank_path = os.path.join(ROOT, "assets", bank_name)
    data = open(bank_path, "rb").read()
    idx = data.find(b"FSB5")
    if idx < 0:
        raise SystemExit("[sound] %s 中未找到嵌入 FSB5" % bank_name)
    return fsb5.FSB5(data[idx:])


# 玩法音效 bank 清单（P9-4.37/4.38）：monster 怪物/patch + player 玩家技能 + UI 界面 + Cutscene 过场音；
# VO.bank 暂缓——fsb5 库不识别其 Vorbis header（crc32=708450570，536 样本全失败，实测 2026-11-26）
GAMEPLAY_BANKS = ["monster.bank", "player.bank", "UI.bank", "MonsterPatch1.bank", "Cutscene.bank"]


def export_sound_all(out_dir):
    """批量导出全部玩法 bank 样本（P9-4.36/4.37）：增量 + sounds/index.json 清单。

    清单条目：{ 样本名: {bank, file, freq, samples} }；重名（同 base 不同 GUID/bank）只导一份（先到先得）。
    """
    import json

    sounds_dir = os.path.join(out_dir, "sounds")
    os.makedirs(sounds_dir, exist_ok=True)
    index_path = os.path.join(sounds_dir, "index.json")

    index = {}
    if os.path.isfile(index_path):
        try:
            index = json.load(open(index_path, encoding="utf-8"))
        except Exception:
            index = {}

    done = skipped = failed = total_unique = 0
    for bank_name in GAMEPLAY_BANKS:
        bank = _open_bank(bank_name)
        print("[sound] bank=%s samples=%d ext=%s" % (bank_name, bank.header.numSamples, bank.get_sample_extension()))
        seen = set()
        for s in bank.samples:
            nm = s.name if isinstance(s.name, str) else s.name.decode("utf-8", "replace")
            base = nm.split("{")[0].strip()
            if not base or base in seen:
                continue
            seen.add(base)
            key = base.lower()
            if key in index:
                continue   # 跨 bank 重名（含上次导出），先到先得
            total_unique += 1
            entry = {"bank": bank_name,
                     "file": re.sub(r"[^0-9A-Za-z_.-]", "_", base) + ".ogg",
                     "freq": getattr(s, "frequency", 0),
                     "samples": getattr(s, "samples", 0)}
            path = os.path.join(sounds_dir, entry["file"])
            if os.path.isfile(path) and os.path.getsize(path) > 0:
                index[key] = entry
                skipped += 1
                continue
            try:
                payload = bank.rebuild_sample(s)
                if isinstance(payload, tuple):
                    payload = payload[1]
                with open(path, "wb") as f:
                    f.write(payload)
                index[key] = entry
                done += 1
            except Exception as ex:
                failed += 1
                print("[sound] %s(%s) 导出失败: %s %s" % (base, bank_name, type(ex).__name__, ex))
            if done and done % 300 == 0:
                print("[sound] 进度 done=%d skipped=%d failed=%d" % (done, skipped, failed))

    with open(index_path, "w", encoding="utf-8") as fp:
        json.dump(index, fp, ensure_ascii=False, indent=0, sort_keys=True)
    print("[sound] 全量完成: 本轮新导=%d 跳过=%d 失败=%d 清单总条目=%d -> %s" %
          (done, skipped, failed, len(index), index_path))
    return index


def export_fx(env, fx_key, out_dir, fx_name=None):
    """导出 FX prefab（网格刀光类特效）为 fx/<name>.ofx.json。

    结构：GameObject 树（局部变换）+ MeshRenderer（材质/贴图引用）+ Animator（材质属性动画 clip）。
    原版 Mesh 顶点数据被剥离（readable=False），运行期用程序化面片 + 原版贴图重建。
    绑定路径 hash 用 prefab 内 GO 名的 CRC32 解析（实测 daoguang_03/02 均命中）。
    """
    import zlib
    container = get_container(env)
    f, pid = resolve(env, container, fx_key)
    objs = f.objects

    go_tt = {o.path_id: o.read_typetree() for o in objs.values() if o.type.name == "GameObject"}
    tr_tt = {o.path_id: o.read_typetree() for o in objs.values() if o.type.name == "Transform"}
    go_tr = {}
    for gpid, d in go_tt.items():
        for c in d["m_Component"]:
            comp = c["component"] if isinstance(c, dict) else c[1]
            if isinstance(comp, dict) and comp.get("m_PathID") in tr_tt:
                go_tr[gpid] = comp["m_PathID"]
    tr_go = {v: k for k, v in go_tr.items()}

    def tr_path(tpid):
        """Transform -> 相对 Animator 根的路径（用 GO 名拼接）。"""
        names = []
        cur = tpid
        while cur in tr_tt:
            gpid = tr_go.get(cur)
            if gpid is None:
                break
            names.append(go_tt[gpid]["m_Name"])
            father = tr_tt[cur]["m_Father"]
            cur = father.get("m_PathID") if isinstance(father, dict) else father
        names.reverse()
        return "/".join(names[1:]) if len(names) > 1 else ""

    tos_map = {zlib.crc32(n.encode()) & 0xFFFFFFFF: n for n in [d["m_Name"] for d in go_tt.values()]}
    tos_map[zlib.crc32(b"")] = ""

    # 节点（含 MeshRenderer 信息）
    nodes = []
    for gpid, d in go_tt.items():
        tpid = go_tr.get(gpid)
        if tpid is None:
            continue
        t = tr_tt[tpid]
        lp, lr, ls = t["m_LocalPosition"], t["m_LocalRotation"], t["m_LocalScale"]
        father = t["m_Father"]
        fp = father.get("m_PathID") if isinstance(father, dict) else father
        pname = go_tt[tr_go[fp]]["m_Name"] if fp in tr_go else ""
        node = {
            "n": d["m_Name"], "p": pname,
            "pos": vec3(lp), "rot": vec4(lr), "scale": vec3(ls),
        }
        # MeshFilter + MeshRenderer
        for c in d["m_Component"]:
            comp = c["component"] if isinstance(c, dict) else c[1]
            cpid = comp.get("m_PathID") if isinstance(comp, dict) else None
            co = objs.get(cpid)
            if co is None or co.type.name not in ("MeshFilter", "MeshRenderer"):
                continue
            cd = co.read_typetree()
            if co.type.name == "MeshFilter":
                mesh_pptr = cd.get("m_Mesh")
                if isinstance(mesh_pptr, dict) and mesh_pptr.get("m_PathID"):
                    try:
                        mf = env.load_file(f.externals[mesh_pptr["m_FileID"] - 1].path, True) if mesh_pptr.get("m_FileID", 0) > 0 else f
                        mo = mf.objects.get(mesh_pptr["m_PathID"])
                        mm = mo.read_typetree()
                        node["meshBounds"] = {"c": vec3(mm["m_LocalAABB"]["m_Center"]), "e": vec3(mm["m_LocalAABB"]["m_Extent"])}
                    except Exception as ex:
                        print("  [warn] mesh bounds 读取失败:", ex)
            else:
                mats = cd.get("m_Materials", [])
                for mp in mats:
                    if not (isinstance(mp, dict) and mp.get("m_PathID")):
                        continue
                    try:
                        mf = env.load_file(f.externals[mp["m_FileID"] - 1].path, True) if mp.get("m_FileID", 0) > 0 else f
                        mo = mf.objects.get(mp["m_PathID"])
                        md = mo.read_typetree()
                        sp = md.get("m_SavedProperties", {})
                        shader = None
                        shp = md.get("m_Shader")
                        if isinstance(shp, dict) and shp.get("m_PathID"):
                            try:
                                sf2 = env.load_file(mf.externals[shp["m_FileID"] - 1].path, True) if shp.get("m_FileID", 0) > 0 else mf
                                shader = sf2.objects[shp["m_PathID"]].read().m_Name
                            except Exception:
                                pass
                        def _pair(x):
                            if isinstance(x, dict):
                                return x.get("first"), x.get("second")
                            return x[0], x[1]

                        def _pname(x):
                            if isinstance(x, dict):
                                return x.get("name") or x.get("first")
                            if isinstance(x, str):
                                return x
                            return None

                        entry = {"shader": shader}
                        for fl in sp.get("m_Floats", []):
                            nm2, val = _pair(fl)
                            if _pname(nm2) == "_TintColor":
                                entry["tint"] = val
                        for cl in sp.get("m_Colors", []):
                            nm2, val = _pair(cl)
                            if nm2 is None or _pname(nm2) not in (None, "_TintColor"):
                                continue
                            entry.setdefault("tint", [round(float(val["r"] if isinstance(val, dict) else getattr(val, "r", 0)), 4),
                                                      round(float(val["g"] if isinstance(val, dict) else getattr(val, "g", 0)), 4),
                                                      round(float(val["b"] if isinstance(val, dict) else getattr(val, "b", 0)), 4),
                                                      round(float(val["a"] if isinstance(val, dict) else getattr(val, "a", 0)), 4)])
                        tex = None
                        for te in sp.get("m_TexEnvs", []):
                            tn, tv = _pair(te)
                            if _pname(tn) == "_MainTex":
                                tex = save_texture(env, mf, tv.get("m_Texture"), out_dir, key_hint=md.get("m_Name"))
                        entry["tex"] = tex
                        node["mat"] = entry
                        break
                    except Exception as ex:
                        print("  [warn] 材质读取失败:", ex)
        nodes.append(node)

    # Animator -> controller -> clip
    anim = None
    for gpid, d in go_tt.items():
        for c in d["m_Component"]:
            comp = c["component"] if isinstance(c, dict) else c[1]
            cpid = comp.get("m_PathID") if isinstance(comp, dict) else None
            co = objs.get(cpid)
            if co is None or co.type.name != "Animator":
                continue
            ad = co.read_typetree()
            cp = ad.get("m_Controller")
            if not (isinstance(cp, dict) and cp.get("m_PathID")):
                continue
            cf = env.load_file(f.externals[cp["m_FileID"] - 1].path, True) if cp.get("m_FileID", 0) > 0 else f
            ctrl = cf.objects[cp["m_PathID"]].read_typetree()
            clips = ctrl.get("m_AnimationClips", [])
            if not clips:
                continue
            clp = clips[0]
            clf = env.load_file(cf.externals[clp["m_FileID"] - 1].path, True) if clp.get("m_FileID", 0) > 0 else cf
            clip_obj = clf.objects[clp["m_PathID"]]
            ctt = clip_obj.read_typetree()
            anim = _anim_dict(ctt, tos_map, clip_obj.read().m_Name)
            break
        if anim:
            break

    name = fx_name or fx_key.split("/")[-1]
    fx = {
        "name": name,
        "key": fx_key,
        "nodes": nodes,
        "anim": {k: v for k, v in anim.items() if k != "_bad"} if anim else None,
    }
    os.makedirs(os.path.join(out_dir, "fx"), exist_ok=True)
    path = os.path.join(out_dir, "fx", re.sub(r"[^0-9A-Za-z_.-]", "_", name) + ".ofx.json")
    with open(path, "w", encoding="utf-8") as fp:
        json.dump(fx, fp, ensure_ascii=False, separators=(",", ":"))
    nmat = sum(1 for n in nodes if "mat" in n)
    print("[fx] %s: nodes=%d renderers=%d anim=%s tracks=%d channels=%d -> %.1f KB"
          % (name, len(nodes), nmat, bool(anim), len(anim["tracks"]) if anim else 0,
             anim["channels"] if anim else 0, os.path.getsize(path) / 1024.0))
    return path


_TOS_CACHE = {}  # tos_model -> {hash: path}（P9-4.39：同 rig 多 clip 批量导出时免重复解析）


def resolve_tos_map(env, tos_model):
    """解析模型 Avatar 的 TOS 表（hash->骨骼路径），带缓存。

    P9-4.48：tos_model 传 dict 时直接作为伪 TOS 表（Main_Camera 镜头 rig 无
    Avatar——实测 93 个镜头动画统一双 hash：0=挂点根 + 1058044976=同名子节点）。
    """
    if isinstance(tos_model, dict):
        return tos_model
    if tos_model in _TOS_CACHE:
        return _TOS_CACHE[tos_model]
    tos_map = {}
    container = get_container(env)
    file_sf, _ = resolve(env, container, tos_model)
    animator = None
    for o in file_sf.objects.values():
        if o.type.name == "Animator":
            animator = o.read()
            break
    if animator is not None:
        av_obj = read_pptr(env, file_sf, animator.m_Avatar)
        if av_obj is not None:
            av = av_obj.read()
            tos_map = {int(h): str(p) for h, p in (av.m_TOS or [])}
    _TOS_CACHE[tos_model] = tos_map
    return tos_map


def export_anim(env, clip_names, out_dir, tos_model=None, skip_existing=False):
    """导出动画 clip 为 oanim.json。tos_model 用于把绑定 hash 解析成骨骼路径。

    skip_existing=True（P9-4.39 批处理增量）：目标 oanim.json 已存在则跳过该 clip。
    """
    import glob

    tos_map = {}
    if tos_model:
        tos_map = resolve_tos_map(env, tos_model)
        print("[anim] TOS 条目: %d (%s)" % (len(tos_map), tos_model))

    # 一次扫描 .ab 目录，收集目标 clip
    wanted = set(clip_names)
    found = {}  # name -> AnimationClip typetree
    for fp in sorted(glob.glob(os.path.join(AB_DIR, "*.ab"))):
        try:
            e = UnityPy.load(fp)
        except Exception:
            continue
        for obj in e.objects:
            if obj.type.name != "AnimationClip":
                continue
            try:
                d = obj.read()
                nm = d.m_Name
            except Exception:
                continue
            if nm in wanted and nm not in found:
                found[nm] = obj

    missing = wanted - set(found)
    if missing:
        print("[anim] 未找到: %s" % ", ".join(sorted(missing)))

    anim_dir = os.path.join(out_dir, "anims")
    os.makedirs(anim_dir, exist_ok=True)
    if skip_existing:
        wanted = {nm for nm in wanted
                  if not os.path.isfile(os.path.join(anim_dir, re.sub(r"[^0-9A-Za-z_.-]", "_", nm) + ".oanim.json"))}
        if missing:
            missing &= wanted
    out_paths = []
    for nm in sorted(set(found) & wanted):
        obj = found[nm]
        tt = obj.read_typetree()
        mc = tt["m_MuscleClip"]
        clip = mc["m_Clip"]["data"]
        streamed = clip["m_StreamedClip"]
        dense = clip["m_DenseClip"]
        constant = clip["m_ConstantClip"]["data"]
        binds = tt["m_ClipBindingConstant"]["genericBindings"]

        frames = decode_streamed_frames(streamed["data"])
        real = [f for f in frames if f[0] != -3.4028234663852886e38 and f[0] != float("inf")]
        if frames and frames[0][0] == -3.4028234663852886e38:
            pre_keys = dict(frames[0][1])
        else:
            pre_keys = {}
        streamed_count = streamed["curveCount"]

        # 通道收集：streamed 关键帧 + 常值
        chan_keys = {}  # idx -> [(t, v)]
        for t, keys in real:
            for idx, coeff in keys:
                chan_keys.setdefault(idx, []).append((t, coeff[3]))
        # 仅出现在前延帧的通道按常值处理
        pre_only = set(pre_keys) - set(chan_keys)

        # 绑定遍历，累计通道号
        total = 0
        tracks = []
        bad = 0
        for b in binds:
            attr = int(b["attribute"])
            n = ATTR_CURVE_COUNT.get(attr, 1)
            chans = []
            for k in range(n):
                idx = total + k
                if idx < streamed_count and idx in chan_keys:
                    ks = sorted(chan_keys[idx])
                    flat = []
                    for t, v in ks:
                        flat.append(round(t, 4)); flat.append(round(v, 5))
                    chans.append({"k": flat})
                elif idx < streamed_count and idx in pre_only:
                    chans.append({"c": round(pre_keys[idx], 5)})
                elif idx >= streamed_count and (idx - streamed_count) < len(constant):
                    chans.append({"c": round(constant[idx - streamed_count], 5)})
                else:
                    chans.append({"c": 0.0})
                    bad += 1
            total += n
            entry = {"h": int(b["path"]), "a": attr, "ch": chans}
            p = tos_map.get(int(b["path"]))
            if p is not None:
                entry["p"] = p
            tracks.append(entry)

        anim = {
            "name": nm,
            "duration": round(float(mc["m_StopTime"]), 4),
            "loop": bool(mc.get("m_LoopTime", 0)),
            "sampleRate": float(tt.get("m_SampleRate", 30.0)),
            "streamed": streamed_count,
            "channels": total,
            "tracks": tracks,
        }
        path = os.path.join(out_dir, "anims", re.sub(r"[^0-9A-Za-z_.-]", "_", nm) + ".oanim.json")
        with open(path, "w", encoding="utf-8") as fp:
            json.dump(anim, fp, ensure_ascii=False, separators=(",", ":"))
        print("[anim] %s: dur=%.2fs loop=%s tracks=%d channels=%d constant=%d bad=%d -> %.1f KB"
              % (nm, anim["duration"], anim["loop"], len(tracks), total,
                 total - streamed_count, bad, os.path.getsize(path) / 1024.0))
        out_paths.append(path)
    return out_paths


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--model", help="容器路径，如 prefabs/monster_goblin_green")
    ap.add_argument("--classrig", help="导出职业详细 rig（warrior/archer/sorceress/cleric）")
    ap.add_argument("--costume", default="myth_a01", help="装备套装后缀（默认 myth_a01）")
    ap.add_argument("--texture", help="容器路径或贴图名")
    ap.add_argument("--anim", help="动画 clip 名，逗号分隔，如 Monster_goblin_idle,Monster_goblin_walk")
    ap.add_argument("--fx", help="FX 容器路径，如 effects/fx_particle/npc/lzg_boss/hopgoblin_attack")
    ap.add_argument("--sound", help="音效样本名，逗号分隔，如 Monster_hopgoblin_attack,goblin_dead")
    ap.add_argument("--sound-all", action="store_true", help="批量导出 monster.bank 全部样本（增量，生成 sounds/index.json）")
    ap.add_argument("--tos-model", help="解析绑定 hash 用的模型容器路径（如 prefabs/monster_goblin_green）")
    ap.add_argument("--list", help="按前缀列出容器条目")
    ap.add_argument("--index", action="store_true", help="生成 index.json")
    ap.add_argument("--out", default=OUT_DIR)
    ap.add_argument("--name", default=None)
    args = ap.parse_args()

    env = load_env()
    container = get_container(env)
    os.makedirs(args.out, exist_ok=True)

    if args.list:
        items = [k for k in container if k.startswith(args.list)]
        for k in sorted(items):
            print(k)
        print("total", len(items))
        return

    if args.index:
        entries = []
        sf = list(env.files.values())[0]
        for k, p in container.items():
            ext = sf.externals[p.m_FileID - 1].path if p.m_FileID > 0 else "(self)"
            entries.append({"path": k, "file": ext, "path_id": p.m_PathID})
        path = os.path.join(args.out, "index.json")
        with open(path, "w", encoding="utf-8") as fp:
            json.dump(entries, fp, ensure_ascii=False)
        print("index ->", path, len(entries), "entries")
        return

    if args.classrig:
        export_class_rig(env, container, args.classrig, args.costume, args.out, args.name)
        return

    if args.model:
        export_model(env, container, args.model, args.out, args.name)
        return

    if args.anim:
        names = [s.strip() for s in args.anim.split(",") if s.strip()]
        export_anim(env, names, args.out, args.tos_model)
        return

    if args.fx:
        export_fx(env, args.fx, args.out)
        return

    if args.sound_all:
        export_sound_all(args.out)
        return

    if args.sound:
        names = [s for s in args.sound.split(",") if s.strip()]
        export_sound(env, names, args.out)
        return

    if args.texture:
        key = args.texture
        if key not in container:
            hits = [k for k in container if k.split("/")[-1] == key]
            if not hits:
                raise KeyError("找不到贴图: %s" % key)
            key = hits[0]
        f, pid = resolve(env, container, key)
        rel = save_texture(env, f, f.objects[pid], args.out)
        print("done", rel)
        return

    ap.print_help()


if __name__ == "__main__":
    main()
