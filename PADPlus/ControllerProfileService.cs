using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PADPlus {
    public class ControllerProfile {
        public bool? SwapAB { get; set; }
        public bool? SwapXY { get; set; }
        public ushort? Deadzone { get; set; }
        public ushort? Deadzone2 { get; set; }
        public Dictionary<string, string> ButtonMap { get; set; }

        public ControllerProfile Clone() => new() {
            SwapAB = SwapAB,
            SwapXY = SwapXY,
            Deadzone = Deadzone,
            Deadzone2 = Deadzone2,
            ButtonMap = ButtonMap != null ? new Dictionary<string, string>(ButtonMap, StringComparer.OrdinalIgnoreCase) : null
        };
    }

    public static class ControllerProfileService {
        public const string GlobalProfileKey = "GLOBAL";

        private static readonly string ProfilesPath = Path.Combine(AppContext.BaseDirectory, "profiles.json");
        private static readonly object SyncLock = new();
        private static Dictionary<string, ControllerProfile> _profiles = new(StringComparer.OrdinalIgnoreCase);
        private static bool _loaded;

        private static readonly Regex VidPidRegex = new(@"vid_[0-9a-f]{4}&pid_[0-9a-f]{4}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static void EnsureLoaded() {
            if (_loaded) return;
            lock (SyncLock) {
                if (_loaded) return;
                try {
                    if (File.Exists(ProfilesPath)) {
                        string json = File.ReadAllText(ProfilesPath);
                        var loaded = JsonSerializer.Deserialize<Dictionary<string, ControllerProfile>>(json);
                        if (loaded != null) {
                            _profiles = new Dictionary<string, ControllerProfile>(loaded, StringComparer.OrdinalIgnoreCase);
                        }
                    }
                } catch {
                    _profiles = new Dictionary<string, ControllerProfile>(StringComparer.OrdinalIgnoreCase);
                }
                _loaded = true;
            }
        }

        public static string GetProfileKey(Joycon jc) {
            if (jc == null) return null;

            if (!string.IsNullOrWhiteSpace(jc.serial_number) &&
                !string.Equals(jc.serial_number, "000000000001", StringComparison.OrdinalIgnoreCase)) {
                return "MAC:" + jc.serial_number.Trim().ToUpperInvariant();
            }

            if (!string.IsNullOrWhiteSpace(jc.path)) {
                var match = VidPidRegex.Match(jc.path);
                if (match.Success) {
                    return "HID:" + match.Value.ToUpperInvariant();
                }
                return "PATH:" + jc.path.ToUpperInvariant();
            }

            return null;
        }

        public static ControllerProfile GetProfile(Joycon jc) {
            return GetProfileByKey(GetProfileKey(jc));
        }

        public static ControllerProfile GetProfileByKey(string key) {
            if (string.IsNullOrEmpty(key)) return null;
            EnsureLoaded();
            lock (SyncLock) {
                return _profiles.TryGetValue(key, out var p) ? p.Clone() : null;
            }
        }

        public static void SetSwapAB(Joycon jc, bool? swapAB) {
            SetSwapABByKey(GetProfileKey(jc), swapAB);
        }

        public static void SetSwapABByKey(string key, bool? swapAB) {
            UpdateProfileByKey(key, p => p.SwapAB = swapAB);
        }

        public static void SetSwapXY(Joycon jc, bool? swapXY) {
            SetSwapXYByKey(GetProfileKey(jc), swapXY);
        }

        public static void SetSwapXYByKey(string key, bool? swapXY) {
            UpdateProfileByKey(key, p => p.SwapXY = swapXY);
        }

        public static void SetDeadzones(Joycon jc, ushort? dz1, ushort? dz2) {
            UpdateProfileByKey(GetProfileKey(jc), p => {
                p.Deadzone = dz1;
                p.Deadzone2 = dz2;
            });
        }

        public static void SetButtonMapping(string profileKey, string buttonName, string targetSpec) {
            if (string.IsNullOrEmpty(profileKey) || string.IsNullOrEmpty(buttonName)) return;
            UpdateProfileByKey(profileKey, p => {
                if (string.IsNullOrEmpty(targetSpec) || string.Equals(targetSpec, "default", StringComparison.OrdinalIgnoreCase)) {
                    if (p.ButtonMap != null) {
                        p.ButtonMap.Remove(buttonName);
                        if (p.ButtonMap.Count == 0) p.ButtonMap = null;
                    }
                } else {
                    p.ButtonMap ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    p.ButtonMap[buttonName] = targetSpec;
                }
            });
        }

        public static void ClearButtonMappings(string profileKey) {
            if (string.IsNullOrEmpty(profileKey)) return;
            UpdateProfileByKey(profileKey, p => p.ButtonMap = null);
        }

        public static Dictionary<int, string> GetCompiledButtonMap(Joycon jc) {
            EnsureLoaded();
            lock (SyncLock) {
                Dictionary<int, string> compiled = null;

                void MergeFrom(ControllerProfile profile) {
                    if (profile?.ButtonMap == null || profile.ButtonMap.Count == 0) return;
                    compiled ??= new Dictionary<int, string>();
                    foreach (var kvp in profile.ButtonMap) {
                        if (Enum.TryParse<Joycon.Button>(kvp.Key, ignoreCase: true, out var btn)) {
                            compiled[(int)btn] = kvp.Value;
                        }
                    }
                }

                if (_profiles.TryGetValue(GlobalProfileKey, out var globalProfile)) {
                    MergeFrom(globalProfile);
                }

                string key = GetProfileKey(jc);
                if (!string.IsNullOrEmpty(key) && _profiles.TryGetValue(key, out var deviceProfile)) {
                    MergeFrom(deviceProfile);
                }

                return (compiled != null && compiled.Count > 0) ? compiled : null;
            }
        }

        public static void ClearProfile(Joycon jc) {
            string key = GetProfileKey(jc);
            if (string.IsNullOrEmpty(key)) return;
            EnsureLoaded();
            lock (SyncLock) {
                if (_profiles.Remove(key)) {
                    SaveUnsafe();
                }
            }
        }

        private static void UpdateProfileByKey(string key, Action<ControllerProfile> updater) {
            if (string.IsNullOrEmpty(key)) return;
            EnsureLoaded();
            lock (SyncLock) {
                if (!_profiles.TryGetValue(key, out var profile)) {
                    profile = new ControllerProfile();
                    _profiles[key] = profile;
                }
                updater(profile);
                bool hasButtonMap = profile.ButtonMap != null && profile.ButtonMap.Count > 0;
                if (profile.SwapAB == null && profile.SwapXY == null && profile.Deadzone == null && profile.Deadzone2 == null && !hasButtonMap) {
                    _profiles.Remove(key);
                }
                SaveUnsafe();
            }
        }

        private static void SaveUnsafe() {
            try {
                string json = JsonSerializer.Serialize(_profiles, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(ProfilesPath, json);
            } catch { }
        }
    }
}
