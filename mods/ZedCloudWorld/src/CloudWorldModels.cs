using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZedCloudWorld
{
    public enum CloudBackendType
    {
        Folder = 0,
        WebDav = 1
    }

    public enum CloudWorldLiveStatus
    {
        Unknown = 0,
        Checking = 1,
        Idle = 2,
        HostedByTeammate = 3,
        HostingBySelf = 4,
        Uploading = 5,
        Error = 6
    }

    public sealed class CloudWorldConfig
    {
        public int SchemaVersion { get; set; } = 1;
        public string LastSelectedWorldId { get; set; } = "";
        public List<CloudWorldEntry> Worlds { get; set; } = new List<CloudWorldEntry>();
    }

    public sealed class CloudWorldEntry
    {
        public string WorldId { get; set; } = "";
        public string WorldName { get; set; } = "未命名共享世界";
        public string GameId { get; set; } = "";
        public int SaveSlotIndex { get; set; } = 0;

        public CloudBackendType BackendType { get; set; } = CloudBackendType.Folder;

        // Folder backend
        public string FolderPath { get; set; } = "";

        // WebDAV backend
        public string WebDavUrl { get; set; } = "";
        public string WebDavUsername { get; set; } = "";
        public string WebDavPassword { get; set; } = "";

        // Relative subpath under WebDAV root or shared sync folder
        public string RemoteSubPath { get; set; } = "";

        // Room & gameplay settings
        public string RoomPassword { get; set; } = "";
        public int MaxPlayers { get; set; } = 8;
        public bool FriendlyFire { get; set; } = false;
        public int RespawnDelaySeconds { get; set; } = 10;
        public bool ForbidHardcore { get; set; } = false;

        // Local sync tracking
        public int LastPulledVersion { get; set; } = 0;
        public string LastKnownHostName { get; set; } = "";
        public string LastSyncUtc { get; set; } = "";

        [JsonIgnore]
        public CloudWorldLiveStatus LiveStatus { get; set; } = CloudWorldLiveStatus.Unknown;

        [JsonIgnore]
        public CloudWorldManifest CachedManifest { get; set; }

        [JsonIgnore]
        public CloudLockState CachedLock { get; set; }

        [JsonIgnore]
        public string LastStatusMessage { get; set; } = "未刷新";

        public CloudWorldEntry Clone()
        {
            return new CloudWorldEntry
            {
                WorldId = WorldId ?? "",
                WorldName = WorldName ?? "",
                GameId = GameId ?? "",
                SaveSlotIndex = SaveSlotIndex,
                BackendType = BackendType,
                FolderPath = FolderPath ?? "",
                WebDavUrl = WebDavUrl ?? "",
                WebDavUsername = WebDavUsername ?? "",
                WebDavPassword = WebDavPassword ?? "",
                RemoteSubPath = RemoteSubPath ?? "",
                RoomPassword = RoomPassword ?? "",
                MaxPlayers = MaxPlayers,
                FriendlyFire = FriendlyFire,
                RespawnDelaySeconds = RespawnDelaySeconds,
                ForbidHardcore = ForbidHardcore,
                LastPulledVersion = LastPulledVersion,
                LastKnownHostName = LastKnownHostName ?? "",
                LastSyncUtc = LastSyncUtc ?? ""
            };
        }
    }

    public sealed class CloudWorldManifest
    {
        public int SchemaVersion { get; set; } = 1;
        public string WorldId { get; set; } = "";
        public string WorldName { get; set; } = "";
        public int Version { get; set; } = 1;
        public string GameId { get; set; } = "";
        public int SaveSlotIndex { get; set; } = 0;
        public long SaveGeneration { get; set; } = 0;
        public string MainMapId { get; set; } = "";
        public string SecondIslandMapId { get; set; } = "";
        public List<string> ExtraMapIds { get; set; } = new List<string>();
        public int InGameDay { get; set; } = 1;
        public float InGameTime { get; set; } = 0f;
        public string BundleFileName { get; set; } = "";
        public string BundleSha256 { get; set; } = "";
        public long BundleSizeBytes { get; set; } = 0;
        public string UploadedBySteamId { get; set; } = "";
        public string UploadedByName { get; set; } = "";
        public string UploadedUtc { get; set; } = "";
        public string ModListSummary { get; set; } = "";
    }

    public sealed class CloudLockState
    {
        public const string StateIdle = "Idle";
        public const string StateStarting = "Starting";
        public const string StateHosting = "Hosting";
        public const string StateUploading = "Uploading";

        public string WorldId { get; set; } = "";
        public string State { get; set; } = StateIdle;
        public string HolderSteamId { get; set; } = "";
        public string HolderName { get; set; } = "";
        public string SessionNonce { get; set; } = "";
        public string RoomCode { get; set; } = "";
        public string DirectAddress { get; set; } = "";
        public int HostPort { get; set; } = 0;
        public bool HasPassword { get; set; } = false;
        public int InGameDay { get; set; } = 1;
        public int OnlinePlayers { get; set; } = 0;
        public int MaxPlayers { get; set; } = 8;
        public string AcquiredUtc { get; set; } = "";
        public string HeartbeatUtc { get; set; } = "";
        public int Version { get; set; } = 0;

        public static bool TryParseUtc(string iso, out DateTime utc)
        {
            if (string.IsNullOrWhiteSpace(iso))
            {
                utc = DateTime.MinValue;
                return false;
            }
            return DateTime.TryParse(
                iso,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out utc);
        }

        public bool IsFresh(DateTime utcNow, int timeoutSeconds)
        {
            if (TryParseUtc(HeartbeatUtc, out var hb))
            {
                return (utcNow - hb).TotalSeconds <= timeoutSeconds;
            }
            if (TryParseUtc(AcquiredUtc, out var acq))
            {
                return (utcNow - acq).TotalSeconds <= timeoutSeconds;
            }
            return false;
        }

        public bool IsActiveHosting(DateTime utcNow, int timeoutSeconds = 120)
        {
            return (string.Equals(State, StateHosting, StringComparison.OrdinalIgnoreCase)
                 || string.Equals(State, StateStarting, StringComparison.OrdinalIgnoreCase))
                && IsFresh(utcNow, timeoutSeconds);
        }

        public bool IsUploadingFresh(DateTime utcNow, int timeoutSeconds = 90)
        {
            return string.Equals(State, StateUploading, StringComparison.OrdinalIgnoreCase)
                && IsFresh(utcNow, timeoutSeconds);
        }
    }

    public sealed class ShareTokenPayload
    {
        public int V { get; set; } = 1;
        public string WorldId { get; set; } = "";
        public string WorldName { get; set; } = "";
        public string GameId { get; set; } = "";
        public int SaveSlotIndex { get; set; } = 0;
        public int BackendType { get; set; } = 0;
        public string WebDavUrl { get; set; } = "";
        public string WebDavUsername { get; set; } = "";
        public string WebDavPassword { get; set; } = "";
        public string RemoteSubPath { get; set; } = "";
        public string RoomPassword { get; set; } = "";
        public int MaxPlayers { get; set; } = 8;
        public bool FriendlyFire { get; set; } = false;
        public int RespawnDelaySeconds { get; set; } = 10;
        public bool ForbidHardcore { get; set; } = false;
    }

    public static class CloudJson
    {
        public static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            AllowTrailingCommas = true
        };

        public static string Serialize<T>(T value)
        {
            return JsonSerializer.Serialize(value, Options);
        }

        public static T Deserialize<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            return JsonSerializer.Deserialize<T>(json, Options);
        }
    }

    public static class ShareTokenCodec
    {
        public const string Prefix = "ZZCW1:";

        public static string Encode(CloudWorldEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            var payload = new ShareTokenPayload
            {
                V = 1,
                WorldId = entry.WorldId ?? "",
                WorldName = entry.WorldName ?? "",
                GameId = entry.GameId ?? "",
                SaveSlotIndex = entry.SaveSlotIndex,
                BackendType = (int)entry.BackendType,
                WebDavUrl = entry.BackendType == CloudBackendType.WebDav ? (entry.WebDavUrl ?? "") : "",
                WebDavUsername = entry.BackendType == CloudBackendType.WebDav ? (entry.WebDavUsername ?? "") : "",
                WebDavPassword = entry.BackendType == CloudBackendType.WebDav ? (entry.WebDavPassword ?? "") : "",
                RemoteSubPath = entry.RemoteSubPath ?? "",
                RoomPassword = entry.RoomPassword ?? "",
                MaxPlayers = entry.MaxPlayers,
                FriendlyFire = entry.FriendlyFire,
                RespawnDelaySeconds = entry.RespawnDelaySeconds,
                ForbidHardcore = entry.ForbidHardcore
            };

            string json = JsonSerializer.Serialize(payload);
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            string b64 = Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
            return Prefix + b64;
        }

        public static bool TryDecode(string token, out CloudWorldEntry entry, out string error)
        {
            entry = null;
            error = "";
            if (string.IsNullOrWhiteSpace(token))
            {
                error = "口令为空，请先复制队友发来的 ZZCW1: 口令。";
                return false;
            }

            string trimmed = token.Trim();
            if (!trimmed.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                error = "口令格式不正确（必须以 ZZCW1: 开头）。";
                return false;
            }

            string b64 = trimmed.Substring(Prefix.Length).Trim();
            b64 = b64.Replace('-', '+').Replace('_', '/');
            switch (b64.Length % 4)
            {
                case 2: b64 += "=="; break;
                case 3: b64 += "="; break;
                case 1:
                    error = "口令内容不完整或被截断，请重新完整复制。";
                    return false;
            }

            try
            {
                byte[] raw = Convert.FromBase64String(b64);
                string json = Encoding.UTF8.GetString(raw);
                var p = JsonSerializer.Deserialize<ShareTokenPayload>(json, CloudJson.Options);
                if (p == null || string.IsNullOrWhiteSpace(p.WorldId) || string.IsNullOrWhiteSpace(p.GameId))
                {
                    error = "口令缺少世界编号或存档编号，无法导入。";
                    return false;
                }

                if (p.BackendType != (int)CloudBackendType.Folder && p.BackendType != (int)CloudBackendType.WebDav)
                {
                    error = "该口令使用了当前版本不支持的同步方式。";
                    return false;
                }

                entry = new CloudWorldEntry
                {
                    WorldId = p.WorldId.Trim(),
                    WorldName = string.IsNullOrWhiteSpace(p.WorldName) ? "共享云世界" : p.WorldName.Trim(),
                    GameId = p.GameId.Trim(),
                    SaveSlotIndex = p.SaveSlotIndex,
                    BackendType = (CloudBackendType)p.BackendType,
                    FolderPath = "",
                    WebDavUrl = p.WebDavUrl ?? "",
                    WebDavUsername = p.WebDavUsername ?? "",
                    WebDavPassword = p.WebDavPassword ?? "",
                    RemoteSubPath = string.IsNullOrWhiteSpace(p.RemoteSubPath) ? ("ZedCloudWorlds/" + p.WorldId.Trim()) : p.RemoteSubPath.Trim(),
                    RoomPassword = p.RoomPassword ?? "",
                    MaxPlayers = p.MaxPlayers <= 0 ? 8 : Math.Clamp(p.MaxPlayers, 2, 16),
                    FriendlyFire = p.FriendlyFire,
                    RespawnDelaySeconds = p.RespawnDelaySeconds < 0 ? 10 : p.RespawnDelaySeconds,
                    ForbidHardcore = p.ForbidHardcore,
                    LastPulledVersion = 0
                };
                return true;
            }
            catch (Exception ex)
            {
                error = "口令解析失败: " + ex.Message;
                return false;
            }
        }
    }
}
