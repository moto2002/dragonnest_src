"""从原始 APK 反编译资源中导出真实配置表（Unity 4.7 UnityRaw）。

用法:
  python tools/extract_original_tables.py            # 导出默认精选表
  python tools/extract_original_tables.py --all      # 导出 table/* 全部容器项
  python tools/extract_original_tables.py --list     # 仅列出可导出表
  python tools/extract_original_tables.py bufflist skilllist   # 指定表

原理:
  assets/bin/Data/mainData 中 ResourceManager.m_Container 记录
  key("table/xxx") -> PPtr(m_FileID, m_PathID)。m_FileID 是 mainData
  externals 的 1 基下标（externals[0] 为 mainData 自身），因此真实文件
  路径是 externals[m_FileID - 1]。目标文件内通常只有一个 TextAsset，
  其 m_Script 即原版 CVSReader 生成的二进制表（非 CSV）。
"""
import argparse
import os
import sys

try:
    import UnityPy
except ImportError:
    sys.exit("需要 UnityPy: python -m pip install UnityPy")

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA = os.path.join(ROOT, "assets", "bin", "Data")
OUT = os.path.join(ROOT, "FMK", "Assets", "StreamingAssets", "Tables")

DEFAULT_TABLES = [
    "bufflist", "battlecommand", "skilllist", "professionskill", "skillcombo",
    "shop", "randomtask", "itemlist", "droplist", "xentitypresentation",
    "xentitystatistics", "xnpclist", "attributelist", "characterattributes",
    "actionaudio", "preloadanimationlist", "preloadfxlist", "scenefxtable",
    "stringtable", "tasklistnew",
]


def load_container():
    main = UnityPy.load(os.path.join(DATA, "mainData"))
    serialized = list(main.files.values())[0]
    rm = next(o.read() for o in main.objects if o.type.name == "ResourceManager")
    entries = {}
    for key, pptr in rm.m_Container:
        idx = pptr.m_FileID - 1  # externals 为 1 基
        if 0 <= idx < len(serialized.externals):
            entries[key] = serialized.externals[idx].path
    return entries


def read_text_asset(path):
    """直接解析 TextAsset 原始字节，避免 UnityPy 把二进制 m_Script 当文本解码。

    Unity 4.7 TextAsset 布局: int32 名称长度 + 名称 + 4 字节对齐 + int32 脚本长度 + 脚本。
    """
    env = UnityPy.load(os.path.join(DATA, path))
    for obj in env.objects:
        if obj.type.name != "TextAsset":
            continue
        raw = obj.get_raw_data()
        pos = 0
        name_len = int.from_bytes(raw[pos:pos + 4], "little", signed=True)
        pos += 4
        name = raw[pos:pos + name_len].decode("utf-8", "ignore")
        pos = (pos + name_len + 3) & ~3
        script_len = int.from_bytes(raw[pos:pos + 4], "little", signed=True)
        pos += 4
        return name, raw[pos:pos + script_len]
    return None, None


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("tables", nargs="*", help="表名（table/ 之后的部分）")
    parser.add_argument("--all", action="store_true", help="导出全部 table/* ")
    parser.add_argument("--list", action="store_true", help="仅列出可导出表")
    parser.add_argument("--out", default=OUT, help="输出目录")
    args = parser.parse_args()

    entries = load_container()
    available = sorted(k[len("table/"):] for k in entries if k.startswith("table/"))

    if args.list:
        for name in available:
            print(name)
        return

    if args.all:
        wanted = available
    elif args.tables:
        wanted = args.tables
    else:
        wanted = DEFAULT_TABLES

    os.makedirs(args.out, exist_ok=True)
    failed = 0
    for name in wanted:
        key = "table/" + name
        path = entries.get(key)
        if not path:
            print(f"[MISS] {key} 不在容器中")
            failed += 1
            continue
        try:
            asset_name, blob = read_text_asset(path)
        except Exception as ex:  # noqa: BLE001
            print(f"[ERR ] {key}: {ex!r}")
            failed += 1
            continue
        if blob is None:
            print(f"[ERR ] {key}: {path} 无 TextAsset")
            failed += 1
            continue
        dst = os.path.join(args.out, name.replace("/", "_") + ".bytes")
        with open(dst, "wb") as f:
            f.write(blob)
        head = blob[:4]
        rows = int.from_bytes(head, "little", signed=True) if len(head) == 4 else -1
        print(f"[OK  ] {key} -> {os.path.basename(dst)} asset={asset_name} bytes={len(blob)} rows={rows}")

    if failed:
        print(f"完成，{failed} 个失败")
        sys.exit(1)


if __name__ == "__main__":
    main()
