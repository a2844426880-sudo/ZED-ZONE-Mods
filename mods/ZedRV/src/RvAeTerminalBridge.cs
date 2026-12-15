using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace ZedRV
{
    public static class RvAeTerminalBridge
    {
        internal const string AE_TERMINAL_MOD_GUID = "com.xiyue.zedzone.aeterminal";
        internal const string RV3D_KEY_PREFIX = "RV3D_";

        private static bool _bridgeTypeResolved;
        private static float _nextResolveAttemptAt = -10f;
        private static MethodInfo _miQueryStatus;
        private static MethodInfo _miOpenFromRv;
        private static MethodInfo _miIsWindowOpen;

        private static string _cachedQueryRvUid = "";
        private static float _cachedQueryAt = -10f;
        private static bool _cachedQueryResult;
        private static bool _cachedInBaseNet;
        private static string _cachedNetLabel = "";
        private static int _cachedBaseTermCount;
        private static int _cachedPoleCount;

        private static readonly List<RvVehicleAttachment> _rvScratch = new List<RvVehicleAttachment>(8);

        internal static void ResetSession()
        {
            _cachedQueryRvUid = "";
            _cachedQueryAt = -10f;
            _cachedQueryResult = false;
            _cachedInBaseNet = false;
            _cachedNetLabel = "";
            _cachedBaseTermCount = 0;
            _cachedPoleCount = 0;
        }

        internal static void InvalidateQueryCache()
        {
            _cachedQueryAt = -10f;
        }

        internal static bool IsAeTerminalModInstalled()
        {
            try
            {
                var chain = IL2CPPChainloader.Instance;
                var plugins = chain != null ? chain.Plugins : null;
                return plugins != null && plugins.ContainsKey(AE_TERMINAL_MOD_GUID);
            }
            catch
            {
                return false;
            }
        }

        private static bool EnsureExternalBridgeResolved()
        {
            if (_bridgeTypeResolved && _miQueryStatus != null && _miOpenFromRv != null && _miIsWindowOpen != null)
                return true;

            if (!IsAeTerminalModInstalled())
                return false;

            float now = Time.unscaledTime;
            if (now < _nextResolveAttemptAt)
                return false;
            _nextResolveAttemptAt = now + 1.0f;

            try
            {
                Type bridgeType = null;
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                if (asms != null)
                {
                    for (int i = 0; i < asms.Length; i++)
                    {
                        var asm = asms[i];
                        if (asm == null) continue;
                        try
                        {
                            string name = asm.GetName().Name;
                            if (string.Equals(name, "AETerminal", StringComparison.OrdinalIgnoreCase))
                            {
                                bridgeType = asm.GetType("AETerminal.AETerminalRvBridge", false);
                                if (bridgeType != null) break;
                            }
                        }
                        catch { }
                    }
                    if (bridgeType == null)
                    {
                        for (int i = 0; i < asms.Length; i++)
                        {
                            var asm = asms[i];
                            if (asm == null) continue;
                            try
                            {
                                bridgeType = asm.GetType("AETerminal.AETerminalRvBridge", false);
                                if (bridgeType != null) break;
                            }
                            catch { }
                        }
                    }
                }

                if (bridgeType == null)
                    return false;

                var flags = BindingFlags.Public | BindingFlags.Static;
                var miQ = bridgeType.GetMethod("TryQueryRvNetworkStatus", flags);
                var miO = bridgeType.GetMethod("TryOpenTerminalFromRv", flags);
                var miW = bridgeType.GetMethod("IsAnyTerminalWindowOpen", flags);
                if (miQ == null || miO == null || miW == null)
                    return false;

                _miQueryStatus = miQ;
                _miOpenFromRv = miO;
                _miIsWindowOpen = miW;
                _bridgeTypeResolved = true;
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static bool QueryBaseNetworkStatus(RvVehicleAttachment rv, out bool inBaseNetwork, out string networkLabel)
        {
            return QueryBaseNetworkStatus(rv, out inBaseNetwork, out networkLabel, out _, out _);
        }

        internal static bool QueryBaseNetworkStatus(
            RvVehicleAttachment rv,
            out bool inBaseNetwork,
            out string networkLabel,
            out int baseTerminalCount,
            out int connectedPoleCount)
        {
            inBaseNetwork = false;
            networkLabel = "";
            baseTerminalCount = 0;
            connectedPoleCount = 0;

            if (rv == null || rv.Vehicle == null || !IsAeTerminalModInstalled())
                return false;

            string uid = rv.RvUid ?? "";
            float now = Time.unscaledTime;
            if (string.Equals(uid, _cachedQueryRvUid, StringComparison.Ordinal) && (now - _cachedQueryAt) < 0.6f)
            {
                inBaseNetwork = _cachedInBaseNet;
                networkLabel = _cachedNetLabel;
                baseTerminalCount = _cachedBaseTermCount;
                connectedPoleCount = _cachedPoleCount;
                return _cachedQueryResult;
            }

            if (!EnsureExternalBridgeResolved())
                return false;

            try
            {
                object[] args = new object[] { rv.Vehicle, false, "", 0, 0 };
                object ret = _miQueryStatus.Invoke(null, args);
                bool ok = ret is bool b && b;
                inBaseNetwork = args[1] is bool inNet && inNet;
                networkLabel = args[2] as string ?? "";
                baseTerminalCount = args[3] is int tc ? tc : 0;
                connectedPoleCount = args[4] is int pc ? pc : 0;

                if (string.IsNullOrEmpty(networkLabel))
                {
                    if (inBaseNetwork)
                    {
                        networkLabel = connectedPoleCount > 0
                            ? RvL10n.L(
                                $"已接入基地终端大网（终端 {baseTerminalCount} / 光纤杆 {connectedPoleCount}）",
                                $"已接入基地終端大網（終端 {baseTerminalCount} / 光纖桿 {connectedPoleCount}）",
                                $"Base AE Grid Linked ({baseTerminalCount} terminal / {connectedPoleCount} fiber)")
                            : RvL10n.L(
                                $"已接入基地终端大网（终端 {baseTerminalCount}）",
                                $"已接入基地終端大網（終端 {baseTerminalCount}）",
                                $"Base AE Grid Linked ({baseTerminalCount} terminal)");
                    }
                    else
                    {
                        networkLabel = RvL10n.L(
                            "离线车载局域网（仅管理本车 3D 储物与后备箱）",
                            "離線車載區域網路（僅管理本車 3D 儲物與後備箱）",
                            "Offline Vehicle LAN (RV 3D Storage + Trunk Only)");
                    }
                }

                _cachedQueryRvUid = uid;
                _cachedQueryAt = now;
                _cachedQueryResult = ok;
                _cachedInBaseNet = inBaseNetwork;
                _cachedNetLabel = networkLabel;
                _cachedBaseTermCount = baseTerminalCount;
                _cachedPoleCount = connectedPoleCount;
                return ok;
            }
            catch
            {
                return false;
            }
        }

        internal static bool IsAnyTerminalWindowOpen()
        {
            if (!IsAeTerminalModInstalled() || !EnsureExternalBridgeResolved())
                return false;
            try
            {
                object ret = _miIsWindowOpen.Invoke(null, null);
                return ret is bool b && b;
            }
            catch
            {
                return false;
            }
        }

        internal static bool TryOpenSmartTerminal(RvVehicleAttachment rv, out string failReason)
        {
            failReason = "";
            if (rv == null || rv.Vehicle == null)
            {
                failReason = RvL10n.L("未找到目标房车！", "未找到目標房車！", "Target RV not found!");
                return false;
            }
            if (rv.Record == null || !rv.Record.HasSmartTerminal)
            {
                failReason = RvL10n.L(
                    "请先在中控改装分页安装【车载智能仓储终端模块】！",
                    "請先在中控改裝分頁安裝【車載智能倉儲終端模組】！",
                    "Install [Onboard AE Smart Terminal Module] in the Upgrades tab first!");
                return false;
            }
            if (!RvSecuritySystem.CanLocalPlayerAccess(rv, out string deny))
            {
                failReason = deny;
                return false;
            }
            if (!IsAeTerminalModInstalled())
            {
                failReason = RvL10n.L(
                    "未检测到《避难所智能仓储终端 (AETerminal)》模组！",
                    "未偵測到《避難所智能倉儲終端 (AETerminal)》模組！",
                    "[AETerminal] mod is not installed or active!");
                return false;
            }
            if (!EnsureExternalBridgeResolved())
            {
                failReason = RvL10n.L(
                    "未能连接智能仓储终端接口（请确保 AETerminal 已更新至 v2.1.2+）！",
                    "未能連接智能倉儲終端介面（請確保 AETerminal 已更新至 v2.1.2+）！",
                    "Cannot link to AETerminal bridge (ensure AETerminal v2.1.2+ is installed)!");
                return false;
            }

            try
            {
                rv.FurnitureMgr?.FlushAllRuntimeInventoriesToRecord();
            }
            catch { }

            try
            {
                var ci = CharacterInput.instance;
                if (ci != null)
                {
                    ci.movementInput = Vector2.zero;
                    ci.keyboardSprintToggleFlag = false;
                    ci.controllerSprintFlag = false;
                }
            }
            catch { }

            try
            {
                InvalidateQueryCache();
                object[] args = new object[] { rv.Vehicle, "" };
                object ret = _miOpenFromRv.Invoke(null, args);
                bool ok = ret is bool b && b;
                failReason = args[1] as string ?? "";
                if (!ok && string.IsNullOrEmpty(failReason))
                {
                    failReason = RvL10n.L("智能终端打开失败，请稍后再试。", "智能終端開啟失敗，請稍後再試。", "Failed to open Smart Terminal.");
                }
                return ok;
            }
            catch (Exception ex)
            {
                failReason = RvL10n.L(
                    "打开车载智能终端时发生异常：" + ex.Message,
                    "開啟車載智能終端時發生異常：" + ex.Message,
                    "Smart Terminal error: " + ex.Message);
                return false;
            }
        }

        internal static bool TryOpenSmartTerminalWithToast(RvVehicleAttachment rv)
        {
            if (TryOpenSmartTerminal(rv, out string failReason))
                return true;

            if (!string.IsNullOrEmpty(failReason))
                RvManager.ShowToast(failReason, true);
            return false;
        }

        internal static string GetNorthAnchorTerminalButtonLabel(RvVehicleAttachment rv)
        {
            if (rv == null || rv.Record == null || !rv.Record.HasSmartTerminal || !IsAeTerminalModInstalled())
                return "";

            if (QueryBaseNetworkStatus(rv, out bool inNet, out _) && inNet)
            {
                return RvL10n.L(
                    "开启车载智能终端 [基地联网]",
                    "開啟車載智能終端 [基地聯網]",
                    "Open Smart Terminal [Base Grid]");
            }

            return RvL10n.L(
                "开启车载智能终端 [车内局域网]",
                "開啟車載智能終端 [車內區域網]",
                "Open Smart Terminal [Vehicle LAN]");
        }

        // ====== External Reflection Entrypoints Called By AETerminal ======

        public static string GetRvDisplayTitle(BasicVehicle rvVehicle)
        {
            if (rvVehicle == null) return "";
            if (RvVehicleAttachment.TryGet(rvVehicle, out var rv) && rv != null)
                return rv.GetDisplayTitle();
            return "";
        }

        public static bool CollectRv3DStorageContainers(
            BasicVehicle rvVehicle,
            List<string> outKeys,
            List<string> outTitles,
            List<InventoryData> outInventories,
            List<bool> outIsFridge,
            List<bool> outIsPowered)
        {
            if (outKeys == null || outTitles == null || outInventories == null || outIsFridge == null || outIsPowered == null)
                return false;

            outKeys.Clear();
            outTitles.Clear();
            outInventories.Clear();
            outIsFridge.Clear();
            outIsPowered.Clear();

            if (rvVehicle == null)
                return false;

            if (!RvVehicleAttachment.TryGet(rvVehicle, out var rv) || rv == null || rv.FurnitureMgr == null)
                return false;

            if (!RvSecuritySystem.CanLocalPlayerAccess(rv, out _))
                return false;

            try
            {
                rv.FurnitureMgr.CollectStorageContainersForExternalBridge(outKeys, outTitles, outInventories, outIsFridge, outIsPowered);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool NotifyRv3DContainerModified(string rvContainerKey)
        {
            if (string.IsNullOrEmpty(rvContainerKey) || !rvContainerKey.StartsWith(RV3D_KEY_PREFIX, StringComparison.Ordinal))
                return false;

            try
            {
                _rvScratch.Clear();
                RvManager.GetAllLiveRvs(_rvScratch, null);
                if (string.Equals(rvContainerKey, "RV3D_FLUSH_ALL", StringComparison.Ordinal))
                {
                    for (int i = 0; i < _rvScratch.Count; i++)
                    {
                        var rv = _rvScratch[i];
                        if (rv == null || rv.FurnitureMgr == null) continue;
                        rv.FurnitureMgr.FlushAllRuntimeInventoriesToRecord();
                    }
                    RvStatePersistence.SaveCurrentWorld();
                    return true;
                }

                for (int i = 0; i < _rvScratch.Count; i++)
                {
                    var rv = _rvScratch[i];
                    if (rv == null || string.IsNullOrEmpty(rv.RvUid) || rv.FurnitureMgr == null)
                        continue;

                    string prefix = RV3D_KEY_PREFIX + rv.RvUid + "_";
                    if (rvContainerKey.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        string furnUid = rvContainerKey.Substring(prefix.Length);
                        rv.FurnitureMgr.NotifyExternalStorageModified(furnUid);
                        return true;
                    }
                }
            }
            catch { }

            return false;
        }
    }
}
