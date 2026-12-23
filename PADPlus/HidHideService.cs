using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace PADPlus {
    public static class HidHideService {
        private static readonly string[] PossibleCliPaths = new string[] {
            @"C:\Program Files\Nefarius Software Solutions\HidHideCLI\HidHideCLI.exe",
            @"C:\Program Files\Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe",
            @"C:\Program Files\Nefarius Software Solutions\HidHide\HidHideCLI.exe",
            Path.Combine(AppContext.BaseDirectory, "HidHideCLI.exe"),
            Path.Combine(AppContext.BaseDirectory, "Drivers", "HidHideCLI.exe")
        };

        private static readonly object _syncLock = new object();
        private static string _cliPath = null;
        private static readonly HashSet<string> _hiddenDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly string[] CompanionHidHideApps = new string[] {
            "HandheldCompanion",
            "DS4Windows",
            "DualSenseX",
            "DSX",
            "JoyShockMapper"
        };
        private static bool _unhideCompleted;
        private static bool _wasCloakAlreadyOn;

        public static bool IsInstalled {
            get {
                if (_cliPath != null && File.Exists(_cliPath)) return true;
                foreach (var path in PossibleCliPaths) {
                    if (File.Exists(path)) {
                        _cliPath = path;
                        return true;
                    }
                }
                return false;
            }
        }

        public static event Action<string> OnLog;

        public static void Initialize() {
            if (!IsInstalled) {
                OnLog?.Invoke("[HidHide] No instalado (opcional para evitar doble input).");
                return;
            }

            try {
                bool wasAlreadyOn;
                string cloakState = RunCli("--cloak-state", captureOutput: true);
                wasAlreadyOn = cloakState != null && cloakState.IndexOf("--cloak-on", StringComparison.OrdinalIgnoreCase) >= 0;

                lock (_syncLock) {
                    _unhideCompleted = false;
                    _wasCloakAlreadyOn = wasAlreadyOn;
                }

                // Registrar PAD+.exe en la lista blanca de HidHide
                string currentExe = Process.GetCurrentProcess().MainModule?.FileName;
                if (!string.IsNullOrEmpty(currentExe)) {
                    RunCli($"--app-reg \"{currentExe}\"");
                    if (!wasAlreadyOn) {
                        RunCli("--cloak-on");
                    }
                    OnLog?.Invoke(wasAlreadyOn
                        ? "[HidHide] PAD+ registrado en lista blanca (cloaking ya estaba activo por otra app)."
                        : "[HidHide] PAD+ registrado en lista blanca y cloaking activado.");
                }
            } catch (Exception ex) {
                OnLog?.Invoke($"[HidHide] Error al inicializar: {ex.Message}");
            }
        }

        public static void HideDevice(string hidPath) {
            if (!IsInstalled || string.IsNullOrWhiteSpace(hidPath)) return;

            try {
                // Extraer el Device Instance Path típico de Windows HID
                // Formato hidapi: \\?\hid#vid_057e&pid_2009&col01#...#{4d1e55b2-f16f-11cf-88cb-001111000030}
                string devInstance = FormatDeviceInstanceId(hidPath);
                if (string.IsNullOrEmpty(devInstance)) return;

                bool shouldHide;
                lock (_syncLock) {
                    shouldHide = !_hiddenDevices.Contains(devInstance);
                    if (shouldHide) {
                        _unhideCompleted = false;
                    }
                }

                if (shouldHide) {
                    RunCli($"--dev-hide \"{devInstance}\"");
                    lock (_syncLock) {
                        _hiddenDevices.Add(devInstance);
                    }
                    OnLog?.Invoke($"[HidHide] Ocultado mando Switch DirectInput: {devInstance}");
                }
            } catch (Exception ex) {
                OnLog?.Invoke($"[HidHide] Error al ocultar dispositivo: {ex.Message}");
            }
        }

        public static void UnhideDevice(string hidPath) {
            if (!IsInstalled || string.IsNullOrWhiteSpace(hidPath)) return;

            string devInstance = FormatDeviceInstanceId(hidPath);
            if (string.IsNullOrEmpty(devInstance)) return;

            bool isTracked;
            lock (_syncLock) {
                isTracked = _hiddenDevices.Contains(devInstance);
            }
            if (!isTracked) return;

            if (RunCli($"--dev-unhide \"{devInstance}\"") != null) {
                lock (_syncLock) {
                    _hiddenDevices.Remove(devInstance);
                }
                OnLog?.Invoke($"[HidHide] Dispositivo devuelto a Windows: {devInstance}");
            } else {
                OnLog?.Invoke($"[HidHide] No se pudo restaurar el dispositivo: {devInstance}");
            }
        }

        public static void UnhideAll() {
            if (!IsInstalled) return;

            List<string> snapshot;
            bool wasAlreadyOn;
            lock (_syncLock) {
                if (_unhideCompleted) return;
                snapshot = new List<string>(_hiddenDevices);
                _hiddenDevices.Clear();
                wasAlreadyOn = _wasCloakAlreadyOn;
                _unhideCompleted = true;
            }

            try {
                foreach (var devInstance in snapshot) {
                    RunCli($"--dev-unhide \"{devInstance}\"");
                }

                bool keepCloakActive = wasAlreadyOn || IsOtherHidHideAppRunning();
                if (!keepCloakActive) {
                    RunCli("--cloak-off");
                    OnLog?.Invoke("[HidHide] Mandos desocultados y cloaking desactivado.");
                } else {
                    OnLog?.Invoke("[HidHide] Mandos de PAD+ restaurados. Cloaking mantenido activo para convivir con otras apps (ej. Handheld Companion).");
                }
            } catch (Exception ex) {
                OnLog?.Invoke($"[HidHide] Error al desocultar dispositivos: {ex.Message}");
            }
        }

        private static string FormatDeviceInstanceId(string path) {
            // Elimina prefijo \\?\ y sufijos de GUID de interfaz
            string p = path.TrimStart('\\', '?', '/');
            int guidIdx = p.LastIndexOf("#{", StringComparison.Ordinal);
            if (guidIdx > 0) {
                p = p.Substring(0, guidIdx);
            }
            return p.Replace('#', '\\').ToUpperInvariant();
        }

        private static bool IsOtherHidHideAppRunning() {
            try {
                foreach (var appName in CompanionHidHideApps) {
                    var procs = Process.GetProcessesByName(appName);
                    bool found = procs.Length > 0;
                    foreach (var proc in procs) proc.Dispose();
                    if (found) return true;
                }
            } catch { }
            return false;
        }

        private static string RunCli(string args, bool captureOutput = false) {
            if (!IsInstalled) return null;

            try {
                var output = captureOutput ? new System.Text.StringBuilder() : null;
                using var p = new Process {
                    StartInfo = new ProcessStartInfo {
                        FileName = _cliPath,
                        Arguments = args,
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardOutput = captureOutput
                    }
                };
                if (captureOutput) {
                    p.OutputDataReceived += (_, e) => {
                        if (e.Data != null) output.AppendLine(e.Data);
                    };
                }
                p.Start();
                if (captureOutput) {
                    p.BeginOutputReadLine();
                }
                // HidHideCLI can stall while the driver/service is shutting down. Do not
                // read redirected pipes synchronously before waiting: ReadToEnd can block indefinitely.
                if (!p.WaitForExit(3000)) {
                    try {
                        p.Kill(entireProcessTree: true);
                        p.WaitForExit(500);
                    } catch { }
                    OnLog?.Invoke($"[HidHide] Tiempo de espera agotado al ejecutar {Path.GetFileName(_cliPath)} {args}.");
                    return null;
                }

                return p.ExitCode == 0 ? (captureOutput ? output.ToString() : string.Empty) : null;
            } catch {
                return null;
            }
        }
    }
}

