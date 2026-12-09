#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using NewFramework.Lua;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// Lua 绑定清单导出（P9-2.1 自动导出的对账产物）。
    ///
    /// Tools → Lua → 导出绑定清单：
    /// 反射枚举 <see cref="LuaTypeRegistry"/> 中每个导出类型的 public
    /// 方法/属性/字段，写入 Assets/StreamingAssets/Lua/binding_manifest.txt
    /// （UTF-8 无 BOM），供文档对账与运行时提示。
    /// </summary>
    public static class LuaBindingExporter
    {
        private const string OutputPath = "Assets/StreamingAssets/Lua/binding_manifest.txt";

        [MenuItem("Tools/Lua/导出绑定清单")]
        public static void Export()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Lua 绑定清单（自动生成，勿手改）");
            sb.AppendLine("# 生成工具: Tools/Lua/导出绑定清单   选型: xLua 反射自动导出 (docs/adr/lua-binding.md)");
            sb.AppendLine("# Lua 调用形态: 全局名:成员（单例服务为实例导出，冒号调用）");
            sb.AppendLine();

            foreach (LuaTypeEntry entry in LuaTypeRegistry.Default)
            {
                sb.AppendLine("== " + entry.GlobalName + "  →  " + entry.Type.FullName + " ==");

                foreach (var m in entry.Type.GetMethods(
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Static |
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.DeclaredOnly))
                {
                    if (m.IsSpecialName || m.DeclaringType != entry.Type) continue;
                    sb.AppendLine("  method  " + m.Name + "(" + string.Join(", ", ParameterNames(m)) + ")");
                }

                foreach (var p in entry.Type.GetProperties(
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Static |
                    System.Reflection.BindingFlags.Instance))
                {
                    if (p.DeclaringType != entry.Type) continue;
                    string access = p.CanWrite ? "get/set" : "get";
                    sb.AppendLine("  prop    " + p.Name + " : " + p.PropertyType.Name + " (" + access + ")");
                }

                foreach (var f in entry.Type.GetFields(
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Static |
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.DeclaredOnly))
                {
                    sb.AppendLine("  field   " + f.Name + " : " + f.FieldType.Name);
                }

                sb.AppendLine();
            }

            string dir = Path.GetDirectoryName(OutputPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(OutputPath, sb.ToString(), new UTF8Encoding(false));

            Debug.Log("[LuaBindingExporter] 绑定清单已导出: " + OutputPath +
                      "（" + sb.Length + " chars, " + LuaTypeRegistry.Default.Length + " 个类型）");
        }

        private static string[] ParameterNames(System.Reflection.MethodInfo m)
        {
            var names = new string[m.GetParameters().Length];
            for (int i = 0; i < names.Length; i++)
            {
                var p = m.GetParameters()[i];
                names[i] = p.ParameterType.Name + " " + p.Name + (p.HasDefaultValue ? " = default" : "");
            }
            return names;
        }
    }
}
#endif
