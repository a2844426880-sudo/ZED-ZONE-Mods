using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ZedDevToolkit
{
    internal sealed class ModTestAction
    {
        public string Id;
        public string Label;
        public string Hint;
        public bool CloseDevPanel;
        public string Style;
    }

    internal sealed class ModTestGroup
    {
        public string Key;
        public string Name;
        public string Desc;
        public int SortOrder;
        public Type TargetType;
        public MethodInfo InvokeMethod;
        public readonly List<ModTestAction> Actions = new List<ModTestAction>(16);
    }

    internal static class DevModTestHub
    {
        private static readonly string[] SkipAssemblyPrefixes =
        {
            "System",
            "Microsoft",
            "mscorlib",
            "netstandard",
            "Unity",
            "Il2Cpp",
            "BepInEx",
            "0Harmony",
            "Harmony",
            "Mono",
            "Assembly-CSharp",
            "Iced",
            "LibCpp2IL",
            "ZedZoneSerializer",
            "com.rlabrecque",
            "ZedDevToolkit"
        };

        private static bool _discovered;
        private static readonly List<ModTestGroup> _groups = new List<ModTestGroup>(16);

        public static IReadOnlyList<ModTestGroup> Groups => _groups;

        public static void EnsureDiscovered(bool forceRefresh = false)
        {
            if (_discovered && !forceRefresh) return;
            _discovered = true;
            _groups.Clear();

            Assembly[] assemblies;
            try
            {
                assemblies = AppDomain.CurrentDomain.GetAssemblies();
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("枚举已加载程序集失败: " + ex.Message);
                return;
            }

            for (int i = 0; i < assemblies.Length; i++)
            {
                Assembly asm = assemblies[i];
                if (asm == null || asm.IsDynamic) continue;

                string asmName = "";
                try { asmName = asm.GetName().Name ?? ""; } catch { continue; }
                if (ShouldSkipAssembly(asmName)) continue;

                Type[] types = null;
                try
                {
                    types = asm.GetTypes();
                }
                catch (ReflectionTypeLoadException rtle)
                {
                    types = rtle.Types;
                }
                catch
                {
                    continue;
                }

                if (types == null) continue;

                for (int t = 0; t < types.Length; t++)
                {
                    Type type = types[t];
                    if (type == null || !type.IsPublic) continue;

                    TryRegisterBridgeType(asmName, type);
                }
            }

            _groups.Sort((a, b) =>
            {
                int c = a.SortOrder.CompareTo(b.SortOrder);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.Ordinal);
            });
        }

        private static bool ShouldSkipAssembly(string asmName)
        {
            if (string.IsNullOrEmpty(asmName)) return true;
            for (int i = 0; i < SkipAssemblyPrefixes.Length; i++)
            {
                if (asmName.StartsWith(SkipAssemblyPrefixes[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static void TryRegisterBridgeType(string asmName, Type type)
        {
            try
            {
                const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
                MethodInfo specMethod = type.GetMethod("GetDevToolkitActionSpecs", flags, null, Type.EmptyTypes, null);
                MethodInfo invokeMethod = type.GetMethod("InvokeDevToolkitAction", flags, null, new Type[] { typeof(string) }, null);
                if (specMethod == null || invokeMethod == null) return;
                if (specMethod.ReturnType != typeof(string[])) return;

                string[] specs = specMethod.Invoke(null, null) as string[];
                if (specs == null || specs.Length == 0) return;

                string groupName = ReadStaticStringMember(type, "DevToolkitGroupName");
                if (string.IsNullOrWhiteSpace(groupName)) groupName = asmName;

                string groupDesc = ReadStaticStringMember(type, "DevToolkitGroupDesc") ?? "";
                int sortOrder = ReadStaticIntMember(type, "DevToolkitSortOrder", 100);

                var group = new ModTestGroup
                {
                    Key = type.FullName ?? (asmName + ":" + type.Name),
                    Name = groupName.Trim(),
                    Desc = groupDesc.Trim(),
                    SortOrder = sortOrder,
                    TargetType = type,
                    InvokeMethod = invokeMethod
                };

                for (int i = 0; i < specs.Length; i++)
                {
                    ModTestAction act = ParseActionSpec(specs[i]);
                    if (act != null) group.Actions.Add(act);
                }

                if (group.Actions.Count > 0)
                {
                    _groups.Add(group);
                }
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn($"读取模组测试桥接 {asmName}/{type.Name} 失败: {ex.Message}");
            }
        }

        private static string ReadStaticStringMember(Type type, string name)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            PropertyInfo prop = type.GetProperty(name, flags);
            if (prop != null && prop.PropertyType == typeof(string))
            {
                return prop.GetValue(null, null) as string;
            }
            FieldInfo field = type.GetField(name, flags);
            if (field != null && field.FieldType == typeof(string))
            {
                return field.GetValue(null) as string;
            }
            return null;
        }

        private static int ReadStaticIntMember(Type type, string name, int fallback)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            PropertyInfo prop = type.GetProperty(name, flags);
            if (prop != null && prop.PropertyType == typeof(int))
            {
                object v = prop.GetValue(null, null);
                if (v is int iv) return iv;
            }
            FieldInfo field = type.GetField(name, flags);
            if (field != null && field.FieldType == typeof(int))
            {
                object v = field.GetValue(null);
                if (v is int iv) return iv;
            }
            return fallback;
        }

        private static ModTestAction ParseActionSpec(string spec)
        {
            if (string.IsNullOrWhiteSpace(spec)) return null;
            string[] parts = spec.Split('|');
            if (parts.Length < 2) return null;

            string id = (parts[0] ?? "").Trim();
            string label = (parts[1] ?? "").Trim();
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(label)) return null;

            string hint = parts.Length >= 3 ? (parts[2] ?? "").Trim() : "";
            bool closePanel = parts.Length >= 4 && ((parts[3] ?? "").Trim() == "1" || string.Equals((parts[3] ?? "").Trim(), "true", StringComparison.OrdinalIgnoreCase));
            string style = parts.Length >= 5 ? (parts[4] ?? "").Trim().ToLowerInvariant() : "normal";
            if (string.IsNullOrEmpty(style)) style = "normal";

            return new ModTestAction
            {
                Id = id,
                Label = label,
                Hint = hint,
                CloseDevPanel = closePanel,
                Style = style
            };
        }

        public static bool InGameReady()
        {
            try
            {
                var gc = GameController.instance;
                return gc != null && GameController.initFinishFlag && gc.playerCharacter != null;
            }
            catch
            {
                return false;
            }
        }

        public static void InvokeAction(ModTestGroup group, ModTestAction action)
        {
            if (group == null || action == null || group.InvokeMethod == null) return;
            if (!InGameReady())
            {
                DevCheatState.Notify("请先载入存档进入游戏后再使用模组测试功能！");
                return;
            }

            try
            {
                if (action.CloseDevPanel)
                {
                    DevToolkitPanelUI.ArmClickBlock(0.30f);
                    DevToolkitPanelUI.ArmTabSuppress(0.22f);
                    DevToolkitPanelUI.SetPanelOpen(false);
                }

                group.InvokeMethod.Invoke(null, new object[] { action.Id });
            }
            catch (TargetInvocationException tie)
            {
                Exception inner = tie.InnerException ?? tie;
                ZedDevToolkitPlugin.LogWarn($"执行 [{group.Name} -> {action.Label}] 失败: {inner.Message}");
                DevCheatState.Notify($"执行失败 ({group.Name}): {inner.Message}");
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn($"调用 [{group.Name} -> {action.Label}] 异常: {ex.Message}");
                DevCheatState.Notify($"调用失败 ({group.Name}): {ex.Message}");
            }
        }
    }
}
