using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ZedRV
{
    internal static class RvSecuritySystem
    {
        internal const string NET_PREFIX = "__ZEDRV_SEC__:";

        internal struct OnlineTeammateInfo
        {
            public int PlayerId;
            public string Name;
        }

        private static readonly HashSet<string> DedupKeys = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Queue<string> DedupOrder = new Queue<string>(160);
        private static readonly List<RvVehicleAttachment> RvScratch = new List<RvVehicleAttachment>(8);

        private static int _seqCounter = 1;
        private static bool _wasOnlineLastTick;
        private static float _clientReqSyncAt = -1f;
        private static bool _clientSentInitialReq;

        internal static void ResetSession()
        {
            DedupKeys.Clear();
            DedupOrder.Clear();
            _wasOnlineLastTick = false;
            _clientReqSyncAt = -1f;
            _clientSentInitialReq = false;
        }

        internal static void TickJoinSync()
        {
            bool online = false;
            bool isClient = false;
            try
            {
                online = ZedZone.Net.NetworkManager.isOnline && ZedZone.Net.NetworkManager.instance != null;
                isClient = online && ZedZone.Net.NetworkManager.isClient && !ZedZone.Net.NetworkManager.isHost;
            }
            catch { online = false; isClient = false; }

            if (!online)
            {
                _wasOnlineLastTick = false;
                _clientReqSyncAt = -1f;
                _clientSentInitialReq = false;
                return;
            }

            if (!_wasOnlineLastTick)
            {
                _wasOnlineLastTick = true;
                _clientSentInitialReq = false;
                _clientReqSyncAt = isClient ? Time.unscaledTime + 1.8f : -1f;
            }

            if (isClient && !_clientSentInitialReq && _clientReqSyncAt > 0f && Time.unscaledTime >= _clientReqSyncAt)
            {
                if (IsOnlineAndReady())
                {
                    _clientSentInitialReq = true;
                    int seq = unchecked(_seqCounter++);
                    int lid = GetLocalNetPlayerId();
                    SendNetPayload($"{NET_PREFIX}REQ|{seq}|{lid}");
                }
            }
        }

        internal static string GetLocalPrimaryKey()
        {
            GetLocalPlayerIdentity(out string key, out _);
            return key;
        }

        internal static void GetLocalPlayerIdentity(out string key, out string displayName)
        {
            key = "";
            displayName = "";

            string steamStr = "";
            try
            {
                if (SteamManager.Initialized)
                {
                    ulong sid = Steamworks.SteamUser.GetSteamID().m_SteamID;
                    if (sid != 0) steamStr = sid.ToString();
                }
            }
            catch { }

            string netName = "";
            try
            {
                if (ZedZone.Net.NetworkManager.isOnline && ZedZone.Net.NetworkManager.instance != null)
                    netName = (ZedZone.Net.NetworkManager.instance.localPlayerName ?? "").Trim();
            }
            catch { }

            string charNick = "";
            string charName = "";
            string charId = "";
            try
            {
                var cd = GameController.instance?.playerCharacter?.characterData;
                if (cd != null)
                {
                    charNick = (cd.nickname ?? "").Trim();
                    charName = (cd.characterName ?? "").Trim();
                    charId = (cd.characterId ?? "").Trim();
                }
            }
            catch { }

            displayName = FirstNonEmpty(netName, charNick, charName, RvL10n.L("房车车主", "房車車主", "RV Owner"));
            if (!string.IsNullOrEmpty(steamStr))
                key = "steam:" + steamStr;
            else if (!string.IsNullOrEmpty(charId))
                key = "char:" + charId;
            else
                key = "name:" + displayName;
        }

        internal static List<string> GetLocalIdentityAliases()
        {
            var list = new List<string>(10);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddToken(string s)
            {
                if (string.IsNullOrWhiteSpace(s)) return;
                string t = s.Trim();
                if (seen.Add(t)) list.Add(t);
            }

            GetLocalPlayerIdentity(out string key, out string disp);
            AddToken(key);
            AddToken(disp);

            try
            {
                if (SteamManager.Initialized)
                {
                    ulong sid = Steamworks.SteamUser.GetSteamID().m_SteamID;
                    if (sid != 0)
                    {
                        string s = sid.ToString();
                        AddToken(s);
                        AddToken("steam:" + s);
                    }
                }
            }
            catch { }

            try
            {
                if (ZedZone.Net.NetworkManager.isOnline && ZedZone.Net.NetworkManager.instance != null)
                {
                    string ln = (ZedZone.Net.NetworkManager.instance.localPlayerName ?? "").Trim();
                    AddToken(ln);
                    if (!string.IsNullOrEmpty(ln))
                    {
                        AddToken("net:" + ln);
                        AddToken("name:" + ln);
                    }
                }
            }
            catch { }

            try
            {
                var cd = GameController.instance?.playerCharacter?.characterData;
                if (cd != null)
                {
                    AddToken(cd.nickname);
                    AddToken(cd.characterName);
                    AddToken(cd.characterId);
                    if (!string.IsNullOrWhiteSpace(cd.characterId))
                        AddToken("char:" + cd.characterId.Trim());
                    if (!string.IsNullOrWhiteSpace(cd.characterName))
                        AddToken("name:" + cd.characterName.Trim());
                    if (!string.IsNullOrWhiteSpace(cd.nickname))
                        AddToken("name:" + cd.nickname.Trim());
                }
            }
            catch { }

            return list;
        }

        internal static List<string> GetPeerIdentityAliases(LiteNetLib.NetPeer peer, out string displayName)
        {
            displayName = "";
            var list = new List<string>(10);
            if (peer == null) return list;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddToken(string s)
            {
                if (string.IsNullOrWhiteSpace(s)) return;
                string t = s.Trim();
                if (seen.Add(t)) list.Add(t);
            }

            try
            {
                var nm = ZedZone.Net.NetworkManager.instance;
                if (nm != null)
                {
                    int pid = nm.GetPeerPlayerId(peer);
                    string dn = (nm.GetPeerDisplayName(peer) ?? "").Trim();
                    string pn = (nm.GetPlayerName(pid) ?? "").Trim();
                    ulong sid = 0;
                    try { sid = nm.GetPeerReportedSteamId(peer); } catch { sid = 0; }

                    AddToken(dn);
                    AddToken(pn);
                    if (!string.IsNullOrEmpty(dn)) { AddToken("net:" + dn); AddToken("name:" + dn); }
                    if (!string.IsNullOrEmpty(pn)) { AddToken("net:" + pn); AddToken("name:" + pn); }
                    if (sid != 0)
                    {
                        string ss = sid.ToString();
                        AddToken(ss);
                        AddToken("steam:" + ss);
                    }

                    displayName = FirstNonEmpty(dn, pn, RvL10n.L($"玩家#{pid}", $"玩家#{pid}", $"Player#{pid}"));

                    if (ZedZone.Net.NetworkManager.isHost && pid == nm.localPlayerId)
                    {
                        var localAliases = GetLocalIdentityAliases();
                        for (int i = 0; i < localAliases.Count; i++)
                            AddToken(localAliases[i]);
                    }
                }
            }
            catch { }

            return list;
        }

        internal static List<OnlineTeammateInfo> GetOnlineTeammates()
        {
            var result = new List<OnlineTeammateInfo>(8);
            try
            {
                var nm = ZedZone.Net.NetworkManager.instance;
                if (nm == null || !ZedZone.Net.NetworkManager.isOnline || nm.members == null)
                    return result;

                int localId = nm.localPlayerId;
                var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < nm.members.Count; i++)
                {
                    var m = nm.members[i];
                    if (m == null) continue;
                    if (m.playerId == localId) continue;
                    string name = (m.playerName ?? "").Trim();
                    if (string.IsNullOrEmpty(name) || !seenNames.Add(name)) continue;
                    result.Add(new OnlineTeammateInfo
                    {
                        PlayerId = m.playerId,
                        Name = name
                    });
                }
            }
            catch { }
            return result;
        }

        internal static bool HasOwner(RvPersistentRecord rec)
        {
            return rec != null &&
                   (!string.IsNullOrWhiteSpace(rec.OwnerKey) || !string.IsNullOrWhiteSpace(rec.OwnerName));
        }

        internal static string GetOwnerDisplayName(RvPersistentRecord rec)
        {
            if (rec == null) return RvL10n.L("未知", "未知", "Unknown");
            string nm = (rec.OwnerName ?? "").Trim();
            if (!string.IsNullOrEmpty(nm)) return nm;
            string ok = (rec.OwnerKey ?? "").Trim();
            return !string.IsNullOrEmpty(ok) ? ok : RvL10n.L("未认领", "未認領", "Unclaimed");
        }

        internal static bool IsOwnerAliases(RvPersistentRecord rec, List<string> aliases)
        {
            if (rec == null || aliases == null || aliases.Count == 0) return false;
            string ok = (rec.OwnerKey ?? "").Trim();
            string on = (rec.OwnerName ?? "").Trim();
            for (int i = 0; i < aliases.Count; i++)
            {
                string a = aliases[i];
                if (string.IsNullOrEmpty(a)) continue;
                if (!string.IsNullOrEmpty(ok) && string.Equals(ok, a, StringComparison.OrdinalIgnoreCase)) return true;
                if (!string.IsNullOrEmpty(on) && string.Equals(on, a, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        internal static bool IsWhitelistedAliases(RvPersistentRecord rec, List<string> aliases)
        {
            if (rec == null || rec.Whitelist == null || rec.Whitelist.Count == 0 || aliases == null || aliases.Count == 0)
                return false;

            for (int w = 0; w < rec.Whitelist.Count; w++)
            {
                string entry = (rec.Whitelist[w] ?? "").Trim();
                if (string.IsNullOrEmpty(entry)) continue;
                for (int i = 0; i < aliases.Count; i++)
                {
                    if (string.Equals(entry, aliases[i], StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }

        internal static bool IsWhitelistedName(RvPersistentRecord rec, string name)
        {
            if (rec?.Whitelist == null || string.IsNullOrWhiteSpace(name)) return false;
            string t = name.Trim();
            for (int i = 0; i < rec.Whitelist.Count; i++)
            {
                if (string.Equals((rec.Whitelist[i] ?? "").Trim(), t, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        internal static bool CanAliasesAccess(RvPersistentRecord rec, List<string> aliases, out string denyReason)
        {
            denyReason = "";
            if (rec == null || !rec.IsSecurityLocked) return true;
            // Fail-open when record lacks owner metadata so players never softlock on orphaned saves
            if (!HasOwner(rec)) return true;
            if (IsOwnerAliases(rec, aliases) || IsWhitelistedAliases(rec, aliases)) return true;

            denyReason = RvL10n.L(
                $"此房车已上锁（车主：{GetOwnerDisplayName(rec)}），仅车主与白名单成员可操作！",
                $"此房車已上鎖（車主：{GetOwnerDisplayName(rec)}），僅車主與白名單成員可操作！",
                $"RV locked (Owner: {GetOwnerDisplayName(rec)}). Owner & whitelist only!");
            return false;
        }

        internal static bool CanLocalPlayerAccess(RvVehicleAttachment rv, out string denyReason)
        {
            denyReason = "";
            if (rv == null || rv.Record == null) return true;
            return CanAliasesAccess(rv.Record, GetLocalIdentityAliases(), out denyReason);
        }

        internal static bool CanPeerAccess(RvVehicleAttachment rv, LiteNetLib.NetPeer peer, out string denyReason)
        {
            denyReason = "";
            if (rv == null || rv.Record == null) return true;
            return CanAliasesAccess(rv.Record, GetPeerIdentityAliases(peer, out _), out denyReason);
        }

        internal static bool CanLocalPlayerManageSecurity(RvVehicleAttachment rv)
        {
            if (rv == null || rv.Record == null) return false;
            if (!HasOwner(rv.Record)) return true;
            return IsOwnerAliases(rv.Record, GetLocalIdentityAliases());
        }

        internal static void ClaimOwnerIfUnowned(RvVehicleAttachment rv, bool broadcast = true)
        {
            if (rv == null || rv.Record == null || HasOwner(rv.Record)) return;
            GetLocalPlayerIdentity(out string key, out string disp);
            rv.Record.OwnerKey = key;
            rv.Record.OwnerName = disp;
            RvStatePersistence.SaveCurrentWorld();
            if (broadcast) BroadcastSecurityState(rv);
        }

        internal static bool ClaimOwnership(RvVehicleAttachment rv, out string msg)
        {
            msg = "";
            if (rv == null || rv.Record == null) { msg = RvL10n.L("未找到房车记录", "未找到房車記錄", "RV record not found"); return false; }
            var rec = rv.Record;
            if (HasOwner(rec) && !IsOwnerAliases(rec, GetLocalIdentityAliases()))
            {
                msg = RvL10n.L(
                    $"该房车已归属车主【{GetOwnerDisplayName(rec)}】，只有原车主释放权限后才可认领！",
                    $"該房車已歸屬車主【{GetOwnerDisplayName(rec)}】，只有原車主釋放權限後才可認領！",
                    $"Already owned by [{GetOwnerDisplayName(rec)}]. Original owner must release first!");
                return false;
            }

            GetLocalPlayerIdentity(out string key, out string disp);
            rec.OwnerKey = key;
            rec.OwnerName = disp;
            RvStatePersistence.SaveCurrentWorld();
            BroadcastSecurityState(rv);
            msg = RvL10n.L($"已将此房车认领为【{disp}】所有！", $"已將此房車認領為【{disp}】所有！", $"Claimed this RV for [{disp}]!");
            return true;
        }

        internal static bool ReleaseOwnership(RvVehicleAttachment rv, out string msg)
        {
            msg = "";
            if (rv == null || rv.Record == null) { msg = RvL10n.L("未找到房车记录", "未找到房車記錄", "RV record not found"); return false; }
            if (!CanLocalPlayerManageSecurity(rv))
            {
                msg = RvL10n.L(
                    $"只有车主【{GetOwnerDisplayName(rv.Record)}】可以释放车辆所有权！",
                    $"只有車主【{GetOwnerDisplayName(rv.Record)}】可以釋放車輛所有權！",
                    $"Only owner [{GetOwnerDisplayName(rv.Record)}] can release ownership!");
                return false;
            }

            rv.Record.IsSecurityLocked = false;
            rv.Record.OwnerKey = "";
            rv.Record.OwnerName = "";
            RvStatePersistence.SaveCurrentWorld();
            BroadcastSecurityState(rv);
            msg = RvL10n.L(
                "已解除门禁锁定并释放车主归属，其他玩家现在可自由操作或重新认领！",
                "已解除門禁鎖定並釋放車主歸屬，其他玩家現在可自由操作或重新認領！",
                "Unlocked access and released ownership. Anyone can now operate or claim.");
            return true;
        }

        internal static bool SetLockState(RvVehicleAttachment rv, bool locked, out string msg)
        {
            msg = "";
            if (rv == null || rv.Record == null) { msg = RvL10n.L("未找到房车记录", "未找到房車記錄", "RV record not found"); return false; }
            if (!CanLocalPlayerManageSecurity(rv))
            {
                msg = RvL10n.L(
                    $"仅车主【{GetOwnerDisplayName(rv.Record)}】可设置房车门禁锁！",
                    $"僅車主【{GetOwnerDisplayName(rv.Record)}】可設定房車門禁鎖！",
                    $"Only owner [{GetOwnerDisplayName(rv.Record)}] can toggle the lock!");
                return false;
            }

            if (locked && !HasOwner(rv.Record))
            {
                GetLocalPlayerIdentity(out string key, out string disp);
                rv.Record.OwnerKey = key;
                rv.Record.OwnerName = disp;
            }

            rv.Record.IsSecurityLocked = locked;
            if (locked && rv.Record.DoorOpen)
            {
                rv.ForceCloseDoorFromSecurity();
            }

            RvStatePersistence.SaveCurrentWorld();
            BroadcastSecurityState(rv);
            msg = locked
                ? RvL10n.L(
                    $"房车已上锁！现在仅车主【{GetOwnerDisplayName(rv.Record)}】与白名单成员可开关车门、展开/收车及驾驶。",
                    $"房車已上鎖！現在僅車主【{GetOwnerDisplayName(rv.Record)}】與白名單成員可開關車門、展開/收車及駕駛。",
                    $"RV locked! Only [{GetOwnerDisplayName(rv.Record)}] & whitelist can access or drive.")
                : RvL10n.L(
                    "房车门禁锁已解除，所有玩家均可自由出入和驾驶！",
                    "房車門禁鎖已解除，所有玩家均可自由出入和駕駛！",
                    "RV unlocked! Anyone may enter and drive.");
            return true;
        }

        internal static bool AddWhitelistEntry(RvVehicleAttachment rv, string rawName, out string msg)
        {
            msg = "";
            if (rv == null || rv.Record == null) { msg = RvL10n.L("未找到房车记录", "未找到房車記錄", "RV record not found"); return false; }
            if (!CanLocalPlayerManageSecurity(rv))
            {
                msg = RvL10n.L($"仅车主【{GetOwnerDisplayName(rv.Record)}】可编辑白名单！", $"僅車主【{GetOwnerDisplayName(rv.Record)}】可編輯白名單！", $"Only owner [{GetOwnerDisplayName(rv.Record)}] can edit whitelist!");
                return false;
            }

            string clean = (rawName ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (string.IsNullOrEmpty(clean))
            {
                msg = RvL10n.L(
                    "请输入要加入白名单的玩家角色名、联机显示名或 SteamID！",
                    "請輸入要加入白名單的玩家角色名、連線顯示名或 SteamID！",
                    "Enter player character name, Steam name, or SteamID!");
                return false;
            }
            if (clean.Length > 40)
            {
                msg = RvL10n.L("名称长度不能超过 40 个字符！", "名稱長度不能超過 40 個字元！", "Name cannot exceed 40 characters!");
                return false;
            }

            if (!HasOwner(rv.Record))
            {
                GetLocalPlayerIdentity(out string key, out string disp);
                rv.Record.OwnerKey = key;
                rv.Record.OwnerName = disp;
            }

            rv.Record.Whitelist ??= new List<string>();
            if (IsWhitelistedName(rv.Record, clean))
            {
                msg = RvL10n.L($"【{clean}】已在房车白名单中！", $"【{clean}】已在房車白名單中！", $"[{clean}] is already whitelisted!");
                return false;
            }

            rv.Record.Whitelist.Add(clean);
            rv.Record.RecalculateCapacities();
            RvStatePersistence.SaveCurrentWorld();
            BroadcastSecurityState(rv);
            msg = RvL10n.L($"已将【{clean}】加入房车白名单！", $"已將【{clean}】加入房車白名單！", $"Added [{clean}] to RV whitelist!");
            return true;
        }

        internal static bool RemoveWhitelistEntry(RvVehicleAttachment rv, string entry, out string msg)
        {
            msg = "";
            if (rv == null || rv.Record == null) { msg = RvL10n.L("未找到房车记录", "未找到房車記錄", "RV record not found"); return false; }
            if (!CanLocalPlayerManageSecurity(rv))
            {
                msg = RvL10n.L($"仅车主【{GetOwnerDisplayName(rv.Record)}】可编辑白名单！", $"僅車主【{GetOwnerDisplayName(rv.Record)}】可編輯白名單！", $"Only owner [{GetOwnerDisplayName(rv.Record)}] can edit whitelist!");
                return false;
            }

            rv.Record.Whitelist ??= new List<string>();
            string target = (entry ?? "").Trim();
            int removed = rv.Record.Whitelist.RemoveAll(s => string.Equals((s ?? "").Trim(), target, StringComparison.OrdinalIgnoreCase));
            if (removed <= 0)
            {
                msg = RvL10n.L("未在白名单中找到该成员！", "未在白名單中找到該成員！", "Entry not found in whitelist!");
                return false;
            }

            RvStatePersistence.SaveCurrentWorld();
            BroadcastSecurityState(rv);
            msg = RvL10n.L($"已将【{target}】移出房车白名单！", $"已將【{target}】移出房車白名單！", $"Removed [{target}] from RV whitelist!");
            return true;
        }

        internal static bool ClearWhitelist(RvVehicleAttachment rv, out string msg)
        {
            msg = "";
            if (rv == null || rv.Record == null) { msg = RvL10n.L("未找到房车记录", "未找到房車記錄", "RV record not found"); return false; }
            if (!CanLocalPlayerManageSecurity(rv))
            {
                msg = RvL10n.L($"仅车主【{GetOwnerDisplayName(rv.Record)}】可清空白名单！", $"僅車主【{GetOwnerDisplayName(rv.Record)}】可清空白名單！", $"Only owner [{GetOwnerDisplayName(rv.Record)}] can clear whitelist!");
                return false;
            }

            rv.Record.Whitelist ??= new List<string>();
            if (rv.Record.Whitelist.Count == 0)
            {
                msg = RvL10n.L("当前白名单本来就是空的。", "目前白名單本來就是空的。", "Whitelist is already empty.");
                return false;
            }

            rv.Record.Whitelist.Clear();
            RvStatePersistence.SaveCurrentWorld();
            BroadcastSecurityState(rv);
            msg = RvL10n.L(
                "已清空此房车的白名单列表（车主本人权限不受影响）。",
                "已清空此房車的白名單列表（車主本人權限不受影響）。",
                "Cleared RV whitelist (owner access preserved).");
            return true;
        }

        internal static void BroadcastSecurityState(RvVehicleAttachment rv)
        {
            if (rv == null || rv.Record == null || !IsOnlineAndReady()) return;
            var rec = rv.Record;
            int seq = unchecked(_seqCounter++);
            int sender = GetLocalNetPlayerId();
            int lock01 = rec.IsSecurityLocked ? 1 : 0;
            int door01 = rec.DoorOpen ? 1 : 0;
            string joinedWl = (rec.Whitelist != null && rec.Whitelist.Count > 0)
                ? string.Join("\n", rec.Whitelist)
                : "";

            string msg = $"{NET_PREFIX}SYNC|{seq}|{sender}|{rv.Uid}|{lock01}|{door01}|{B64(rec.OwnerKey)}|{B64(rec.OwnerName)}|{B64(joinedWl)}";
            SendNetPayload(msg);
        }

        internal static void BroadcastAllSecurityStates()
        {
            if (!IsOnlineAndReady()) return;
            RvManager.GetAllLiveRvs(RvScratch);
            for (int i = 0; i < RvScratch.Count; i++)
            {
                var rv = RvScratch[i];
                if (rv != null && rv.Vehicle != null && rv.Record != null)
                    BroadcastSecurityState(rv);
            }
        }

        internal static void SendDenyToPeer(LiteNetLib.NetPeer peer, string message)
        {
            if (peer == null || string.IsNullOrEmpty(message) || !IsOnlineAndReady()) return;
            try
            {
                var nm = ZedZone.Net.NetworkManager.instance;
                if (nm == null) return;
                int targetPid = nm.GetPeerPlayerId(peer);
                int localPid = GetLocalNetPlayerId();
                if (targetPid < 0) return;
                if (targetPid == localPid)
                {
                    RvManager.ShowToast(message, true);
                    return;
                }
                int seq = unchecked(_seqCounter++);
                SendNetPayload($"{NET_PREFIX}DENY|{seq}|{localPid}|{targetPid}|{B64(message)}");
            }
            catch { }
        }

        internal static void HandleNetMessage(string raw, bool isOnHost)
        {
            if (string.IsNullOrEmpty(raw) || !raw.StartsWith(NET_PREFIX, StringComparison.Ordinal)) return;
            string body = raw.Substring(NET_PREFIX.Length);
            string[] parts = body.Split('|');
            if (parts.Length < 3) return;

            string cmd = parts[0];
            if (!int.TryParse(parts[1], out int seq)) return;
            if (!int.TryParse(parts[2], out int senderId)) return;

            int localId = GetLocalNetPlayerId();

            if (cmd == "REQ")
            {
                if (isOnHost && senderId != localId)
                {
                    if (RememberDedupKey("REQ|" + senderId + "|" + seq))
                        BroadcastAllSecurityStates();
                }
                return;
            }

            if (senderId == localId) return;

            string dedup = cmd + "|" + senderId + "|" + seq + "|" + (parts.Length > 3 ? parts[3] : "");
            if (!RememberDedupKey(dedup)) return;

            if (isOnHost)
            {
                ZedRvDirectNet.SendText(raw, ZedRvDirectNet.CurrentRxPeer);
            }

            if (cmd == "DENY" && parts.Length >= 5)
            {
                if (int.TryParse(parts[3], out int targetPid) && targetPid == localId)
                {
                    string denyText = UnB64(parts[4]);
                    if (!string.IsNullOrEmpty(denyText))
                        RvManager.ShowToast(denyText, true);
                }
                return;
            }

            if (cmd == "SYNC" && parts.Length >= 9)
            {
                string rvUid = parts[3];
                if (string.IsNullOrEmpty(rvUid)) return;

                bool locked = parts[4] == "1";
                string ownerKey = UnB64(parts[6]);
                string ownerName = UnB64(parts[7]);
                string rawWl = UnB64(parts[8]);

                var liveRv = FindLiveRvByUid(rvUid);
                RvKind fallbackKind = liveRv != null
                    ? liveRv.Kind
                    : (rvUid.IndexOf("heavy", StringComparison.OrdinalIgnoreCase) >= 0 ? RvKind.HeavyExpandable : RvKind.LightCamper);
                var rec = liveRv?.Record ?? RvStatePersistence.GetOrCreateRecord(rvUid, fallbackKind);
                if (rec != null)
                {
                    rec.IsSecurityLocked = locked;
                    rec.OwnerKey = ownerKey;
                    rec.OwnerName = ownerName;
                    rec.Whitelist ??= new List<string>();
                    rec.Whitelist.Clear();
                    if (!string.IsNullOrEmpty(rawWl))
                    {
                        string[] lines = rawWl.Split('\n');
                        for (int i = 0; i < lines.Length; i++)
                        {
                            string t = lines[i].Trim();
                            if (!string.IsNullOrEmpty(t)) rec.Whitelist.Add(t);
                        }
                    }
                    rec.RecalculateCapacities();
                    if (ZedZone.Net.NetworkManager.isHost)
                        RvStatePersistence.SaveCurrentWorld();
                }

                if (liveRv != null)
                {
                    liveRv.SyncUpgradesAndVisuals();
                }
            }
        }

        private static RvVehicleAttachment FindLiveRvByUid(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return null;
            RvManager.GetAllLiveRvs(RvScratch);
            for (int i = 0; i < RvScratch.Count; i++)
            {
                var rv = RvScratch[i];
                if (rv != null && rv.Vehicle != null && string.Equals(rv.Uid, uid, StringComparison.Ordinal))
                    return rv;
            }
            return null;
        }

        private static bool IsOnlineAndReady()
        {
            return ZedRvDirectNet.IsOnline();
        }

        private static int GetLocalNetPlayerId()
        {
            try { return ZedZone.Net.NetworkManager.instance != null ? ZedZone.Net.NetworkManager.instance.localPlayerId : 0; }
            catch { return 0; }
        }

        private static void SendNetPayload(string payload)
        {
            try
            {
                if (!IsOnlineAndReady()) return;
                ZedRvDirectNet.SendText(payload);
            }
            catch { }
        }

        private static bool RememberDedupKey(string key)
        {
            if (!DedupKeys.Add(key)) return false;
            DedupOrder.Enqueue(key);
            while (DedupOrder.Count > 160)
            {
                string old = DedupOrder.Dequeue();
                DedupKeys.Remove(old);
            }
            return true;
        }

        private static string B64(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
        }

        private static string UnB64(string b64)
        {
            if (string.IsNullOrEmpty(b64)) return "";
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(b64)); }
            catch { return ""; }
        }

        private static string FirstNonEmpty(params string[] vals)
        {
            for (int i = 0; i < vals.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(vals[i]))
                    return vals[i].Trim();
            }
            return "";
        }
    }
}
