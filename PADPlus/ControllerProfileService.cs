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

        public ControllerProfile Clone() => new() {
            SwapAB = SwapAB,
            SwapXY = SwapXY,
            Deadzone = Deadzone,
            Deadzone2 = Deadzone2
        };
    }

    public static class ControllerProfileService {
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
            string key = GetProfileKey(jc);
            if (string.IsNullOrEmpty(key)) return null;
            EnsureLoaded();
            lock (SyncLock) {
                return _profiles.TryGetValue(key, out var p) ? p.Clone() : null;
            }
        }

        public static void SetSwapAB(Joycon jc, bool? swapAB) {
            UpdateProfile(jc, p => p.SwapAB = swapAB);
        }

        public static void SetSwapXY(Joycon jc, bool? swapXY) {
            UpdateProfile(jc, p => p.SwapXY = swapXY);
        }

        public static void SetDeadzones(Joycon jc, ushort? dz1, ushort? dz2) {
            UpdateProfile(jc, p => {
                p.Deadzone = dz1;
                p.Deadzone2 = dz2;
            });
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

        private static void UpdateProfile(Joycon jc, Action<ControllerProfile> updater) {
            string key = GetProfileKey(jc);
            if (string.IsNullOrEmpty(key)) return;
            EnsureLoaded();
            lock (SyncLock) {
                if (!_profiles.TryGetValue(key, out var profile)) {
                    profile = new ControllerProfile();
                    _profiles[key] = profile;
                }
                updater(profile);
                if (profile.SwapAB == null && profile.SwapXY == null && profile.Deadzone == null && profile.Deadzone2 == null) {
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
