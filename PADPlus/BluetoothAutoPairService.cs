using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace PADPlus {
    public static class BluetoothAutoPairService {
        private const int BLUETOOTH_MAX_NAME_SIZE = 248;
        private const uint BLUETOOTH_SERVICE_ENABLE = 0x00000001;
        private const uint ERROR_SUCCESS = 0;
        private const uint ERROR_NO_MORE_ITEMS = 259;

        // Standard Human Interface Device (HID) Service Class UUID
        private static readonly Guid HidServiceGuid = new Guid("00001124-0000-1000-8000-00805f9b34fb");

        private enum AUTHENTICATION_REQUIREMENTS : uint {
            MITMProtectionNotRequired = 0x00,
            MITMProtectionRequired = 0x01,
            MITMProtectionNotRequiredBonding = 0x02,
            MITMProtectionRequiredBonding = 0x03,
            MITMProtectionNotRequiredGeneralBonding = 0x04,
            MITMProtectionRequiredGeneralBonding = 0x05,
            MITMProtectionNotDefined = 0xff
        }

        private enum BLUETOOTH_AUTHENTICATION_METHOD : uint {
            LEGACY = 0x1,
            OOB = 0x2,
            NUMERIC_COMPARISON = 0x3,
            PASSKEY_NOTIFICATION = 0x4,
            PASSKEY = 0x5
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BLUETOOTH_FIND_RADIO_PARAMS {
            public uint dwSize;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct BLUETOOTH_DEVICE_SEARCH_PARAMS {
            public uint dwSize;
            public bool fReturnAuthenticated;
            public bool fReturnRemembered;
            public bool fReturnUnknown;
            public bool fReturnConnected;
            public bool fIssueInquiry;
            public byte cTimeoutMultiplier;
            public IntPtr hRadio;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SYSTEMTIME {
            public ushort wYear;
            public ushort wMonth;
            public ushort wDayOfWeek;
            public ushort wDay;
            public ushort wHour;
            public ushort wMinute;
            public ushort wSecond;
            public ushort wMilliseconds;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct BLUETOOTH_DEVICE_INFO {
            public uint dwSize;
            public ulong Address;
            public uint ulClassofDevice;
            public bool fConnected;
            public bool fRemembered;
            public bool fAuthenticated;
            public SYSTEMTIME stLastSeen;
            public SYSTEMTIME stLastUsed;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = BLUETOOTH_MAX_NAME_SIZE)]
            public string szName;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct BLUETOOTH_AUTHENTICATION_CALLBACK_PARAMS {
            public BLUETOOTH_DEVICE_INFO deviceInfo;
            public BLUETOOTH_AUTHENTICATION_METHOD authenticationMethod;
            public uint ioCapability;
            public AUTHENTICATION_REQUIREMENTS authenticationRequirements;
            public uint numericValueOrPasskey;
        }

        [StructLayout(LayoutKind.Explicit, Size = 48)]
        private struct BLUETOOTH_AUTHENTICATE_RESPONSE {
            [FieldOffset(0)] public ulong bthAddressRemote;
            [FieldOffset(8)] public BLUETOOTH_AUTHENTICATION_METHOD authMethod;
            [FieldOffset(12)] public uint numericValueOrPasskey;
            [FieldOffset(44)] public byte negativeResponse;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate bool PFN_AUTHENTICATION_CALLBACK_EX(IntPtr pvParam, ref BLUETOOTH_AUTHENTICATION_CALLBACK_PARAMS pAuthCallbackParams);

        [DllImport("bthprops.cpl", SetLastError = true)]
        private static extern IntPtr BluetoothFindFirstRadio(ref BLUETOOTH_FIND_RADIO_PARAMS pbtfrp, out IntPtr phRadio);

        [DllImport("bthprops.cpl", SetLastError = true)]
        private static extern bool BluetoothFindNextRadio(IntPtr hFind, out IntPtr phRadio);

        [DllImport("bthprops.cpl", SetLastError = true)]
        private static extern bool BluetoothFindRadioClose(IntPtr hFind);

        [DllImport("bthprops.cpl", SetLastError = true)]
        private static extern bool BluetoothFindDeviceClose(IntPtr hFind);

        [DllImport("bthprops.cpl", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr BluetoothFindFirstDevice(ref BLUETOOTH_DEVICE_SEARCH_PARAMS pbtsp, ref BLUETOOTH_DEVICE_INFO pbtdi);

        [DllImport("bthprops.cpl", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool BluetoothFindNextDevice(IntPtr hFind, ref BLUETOOTH_DEVICE_INFO pbtdi);

        [DllImport("bthprops.cpl", SetLastError = true)]
        private static extern uint BluetoothRemoveDevice(ref ulong pAddress);

        [DllImport("bthprops.cpl", SetLastError = true)]
        private static extern uint BluetoothSetServiceState(IntPtr hRadio, ref BLUETOOTH_DEVICE_INFO pbtdi, ref Guid pGuidService, uint dwServiceFlags);

        [DllImport("bthprops.cpl", SetLastError = true)]
        private static extern uint BluetoothRegisterForAuthenticationEx(
            ref BLUETOOTH_DEVICE_INFO pbtdiln,
            out IntPtr phRegHandleOut,
            PFN_AUTHENTICATION_CALLBACK_EX pfnCallbackIn,
            IntPtr pvParam);

        [DllImport("bthprops.cpl", SetLastError = true)]
        private static extern bool BluetoothUnregisterAuthentication(IntPtr hRegHandle);

        [DllImport("bthprops.cpl", SetLastError = true)]
        private static extern uint BluetoothAuthenticateDeviceEx(
            IntPtr hwndParentIn,
            IntPtr hRadioIn,
            ref BLUETOOTH_DEVICE_INFO pbtdiInout,
            IntPtr pbtOobData,
            AUTHENTICATION_REQUIREMENTS authenticationRequirement);

        [DllImport("bthprops.cpl", SetLastError = true)]
        private static extern uint BluetoothSendAuthenticationResponseEx(
            IntPtr hRadioIn,
            ref BLUETOOTH_AUTHENTICATE_RESPONSE pauthResponse);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        public static event Action<string> OnLog;

        private static CancellationTokenSource _cts;
        private static bool _isRunning = false;

        public static bool IsRunning => _isRunning;

        public static void OpenWindowsBluetoothSettings() {
            try {
                Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true });
            } catch { }
        }

        public static void StartAutoPairing() {
            if (_isRunning) return;
            _cts = new CancellationTokenSource();
            _isRunning = true;
            Task.Run(() => ScanLoop(_cts.Token));
        }

        public static void StopAutoPairing() {
            if (!_isRunning) return;
            _cts?.Cancel();
            _isRunning = false;
        }

        private static async Task ScanLoop(CancellationToken token) {
            OnLog?.Invoke("[Auto-Pair] Monitor Bluetooth SSP iniciado (Switch 1 / Switch 2 / Pro / GameCube).");
            while (!token.IsCancellationRequested) {
                try {
                    ScanAndPairOnce();
                } catch (Exception ex) {
                    OnLog?.Invoke($"[Auto-Pair] Error en ciclo: {ex.Message}");
                }

                try {
                    await Task.Delay(3000, token);
                } catch (OperationCanceledException) {
                    break;
                }
            }
            OnLog?.Invoke("[Auto-Pair] Monitor Bluetooth detenido.");
        }

        public static int ScanAndPairOnce() {
            int pairedCount = 0;
            BLUETOOTH_FIND_RADIO_PARAMS radioParams = new BLUETOOTH_FIND_RADIO_PARAMS {
                dwSize = (uint)Marshal.SizeOf<BLUETOOTH_FIND_RADIO_PARAMS>()
            };

            IntPtr hRadioFind = BluetoothFindFirstRadio(ref radioParams, out IntPtr hRadio);
            if (hRadioFind == IntPtr.Zero) {
                OnLog?.Invoke("[Auto-Pair] No se detectó adaptador Bluetooth activo.");
                return 0;
            }

            try {
                do {
                    pairedCount += SearchDevicesOnRadio(hRadio);
                    CloseHandle(hRadio);
                } while (BluetoothFindNextRadio(hRadioFind, out hRadio));
            } finally {
                BluetoothFindRadioClose(hRadioFind);
            }

            return pairedCount;
        }

        private static string FormatMac(ulong address) {
            byte[] b = BitConverter.GetBytes(address);
            return $"{b[5]:X2}:{b[4]:X2}:{b[3]:X2}:{b[2]:X2}:{b[1]:X2}:{b[0]:X2}";
        }

        private static string FormatMacCompact(ulong address) {
            byte[] b = BitConverter.GetBytes(address);
            return $"{b[5]:X2}{b[4]:X2}{b[3]:X2}{b[2]:X2}{b[1]:X2}{b[0]:X2}";
        }

        /// <summary>
        /// Fast, non-blocking query (no RF inquiry) returning compact 12-hex MACs of Bluetooth devices
        /// that Windows currently reports as actively connected (fConnected == true).
        /// </summary>
        public static HashSet<string> GetConnectedBluetoothMacs() {
            var connected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            BLUETOOTH_FIND_RADIO_PARAMS radioParams = new BLUETOOTH_FIND_RADIO_PARAMS {
                dwSize = (uint)Marshal.SizeOf<BLUETOOTH_FIND_RADIO_PARAMS>()
            };

            IntPtr hRadioFind = BluetoothFindFirstRadio(ref radioParams, out IntPtr hRadio);
            if (hRadioFind == IntPtr.Zero) return connected;

            try {
                do {
                    try {
                        BLUETOOTH_DEVICE_SEARCH_PARAMS searchParams = new BLUETOOTH_DEVICE_SEARCH_PARAMS {
                            dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_SEARCH_PARAMS>(),
                            fReturnAuthenticated = true,
                            fReturnRemembered = true,
                            fReturnUnknown = false,
                            fReturnConnected = true,
                            fIssueInquiry = false,
                            cTimeoutMultiplier = 0,
                            hRadio = hRadio
                        };

                        BLUETOOTH_DEVICE_INFO deviceInfo = new BLUETOOTH_DEVICE_INFO {
                            dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_INFO>()
                        };

                        IntPtr hDeviceFind = BluetoothFindFirstDevice(ref searchParams, ref deviceInfo);
                        if (hDeviceFind != IntPtr.Zero) {
                            try {
                                do {
                                    if (deviceInfo.fConnected && deviceInfo.Address != 0) {
                                        connected.Add(FormatMacCompact(deviceInfo.Address));
                                    }
                                } while (BluetoothFindNextDevice(hDeviceFind, ref deviceInfo));
                            } finally {
                                BluetoothFindDeviceClose(hDeviceFind);
                            }
                        }
                    } finally {
                        CloseHandle(hRadio);
                    }
                } while (BluetoothFindNextRadio(hRadioFind, out hRadio));
            } finally {
                BluetoothFindRadioClose(hRadioFind);
            }

            return connected;
        }

        private static string DescribeWin32(uint code) {
            try {
                return $"{code} ({new Win32Exception((int)code).Message})";
            } catch {
                return code.ToString();
            }
        }

        private static int SearchDevicesOnRadio(IntPtr hRadio) {
            // Collect all candidates FIRST and close the inquiry handle before pairing/enabling HID.
            // Calling BluetoothAuthenticateDeviceEx while an inquiry handle is still open can stall or fail.
            var candidates = new List<BLUETOOTH_DEVICE_INFO>();
            var seenAddresses = new HashSet<ulong>();

            BLUETOOTH_DEVICE_SEARCH_PARAMS searchParams = new BLUETOOTH_DEVICE_SEARCH_PARAMS {
                dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_SEARCH_PARAMS>(),
                fReturnAuthenticated = true,
                fReturnRemembered = true,
                fReturnUnknown = true,
                fReturnConnected = false,
                fIssueInquiry = true,
                cTimeoutMultiplier = 2, // ~2.5s inquiry
                hRadio = hRadio
            };

            BLUETOOTH_DEVICE_INFO deviceInfo = new BLUETOOTH_DEVICE_INFO {
                dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_INFO>()
            };

            IntPtr hDeviceFind = BluetoothFindFirstDevice(ref searchParams, ref deviceInfo);
            if (hDeviceFind == IntPtr.Zero) {
                return 0;
            }

            try {
                do {
                    if (IsSwitchController(deviceInfo.szName) && seenAddresses.Add(deviceInfo.Address)) {
                        candidates.Add(deviceInfo);
                    }
                } while (BluetoothFindNextDevice(hDeviceFind, ref deviceInfo));
            } finally {
                BluetoothFindDeviceClose(hDeviceFind);
            }

            int count = 0;
            foreach (var candidate in candidates) {
                var dev = candidate;
                string mac = FormatMac(dev.Address);
                OnLog?.Invoke($"[Auto-Pair] Mando detectado: {dev.szName} [{mac}] (Emparejado: {(dev.fAuthenticated ? "Sí" : "No")}, Recordado: {(dev.fRemembered ? "Sí" : "No")})");

                if (!dev.fAuthenticated) {
                    if (dev.fRemembered) {
                        ulong addr = dev.Address;
                        uint remRes = BluetoothRemoveDevice(ref addr);
                        OnLog?.Invoke($"[Auto-Pair] Limpiando entrada previa sin emparejar ({DescribeWin32(remRes)})...");
                        dev.fRemembered = false;
                    }

                    bool authOk = TryModernSspPair(hRadio, ref dev);
                    if (authOk) {
                        OnLog?.Invoke($"[Auto-Pair] Emparejamiento SSP completado para {dev.szName} [{mac}].");
                    } else {
                        continue;
                    }
                }

                // Activar servicio HID para que Windows exponga el mando inmediatamente (con reintentos por SDP)
                Guid guid = HidServiceGuid;
                uint res = uint.MaxValue;
                for (int attempt = 1; attempt <= 3; attempt++) {
                    res = BluetoothSetServiceState(hRadio, ref dev, ref guid, BLUETOOTH_SERVICE_ENABLE);
                    if (res == ERROR_SUCCESS) {
                        OnLog?.Invoke($"[Auto-Pair] Servicio HID activado con éxito para {dev.szName} [{mac}].");
                        count++;
                        break;
                    }
                    if (attempt < 3) {
                        Thread.Sleep(350);
                    }
                }
                if (res != ERROR_SUCCESS) {
                    OnLog?.Invoke($"[Auto-Pair] No se pudo activar servicio HID para {dev.szName} [{mac}]: {DescribeWin32(res)}");
                }
            }

            return count;
        }

        private static bool TryModernSspPair(IntPtr hRadio, ref BLUETOOTH_DEVICE_INFO deviceInfo) {
            IntPtr hReg = IntPtr.Zero;
            int responded = 0;
            // Keep delegate alive for the full duration of BluetoothAuthenticateDeviceEx
            PFN_AUTHENTICATION_CALLBACK_EX callback = (IntPtr pvParam, ref BLUETOOTH_AUTHENTICATION_CALLBACK_PARAMS authParams) => {
                if (Interlocked.Exchange(ref responded, 1) != 0) {
                    return true;
                }

                ulong addr = authParams.deviceInfo.Address;
                var method = authParams.authenticationMethod;
                var req = authParams.authenticationRequirements;
                uint numVal = authParams.numericValueOrPasskey;
                OnLog?.Invoke($"[Auto-Pair] Solicitud de auth recibida: {method} (req: {req})");

                // Dispatch response off the Bluetooth stack callback thread to prevent deadlocks.
                ThreadPool.QueueUserWorkItem(_ => {
                    var response = new BLUETOOTH_AUTHENTICATE_RESPONSE {
                        bthAddressRemote = addr,
                        authMethod = method,
                        numericValueOrPasskey = (method == BLUETOOTH_AUTHENTICATION_METHOD.NUMERIC_COMPARISON ||
                                                 method == BLUETOOTH_AUTHENTICATION_METHOD.PASSKEY) ? numVal : 0,
                        negativeResponse = 0
                    };
                    uint sendRes = BluetoothSendAuthenticationResponseEx(IntPtr.Zero, ref response);
                    if (sendRes != ERROR_SUCCESS) {
                        OnLog?.Invoke($"[Auto-Pair] Respuesta auth falló: {DescribeWin32(sendRes)}");
                    }
                });
                return true;
            };

            try {
                uint regRes = BluetoothRegisterForAuthenticationEx(ref deviceInfo, out hReg, callback, IntPtr.Zero);
                if (regRes != ERROR_SUCCESS) {
                    OnLog?.Invoke($"[Auto-Pair] No se pudo registrar callback de auth: {DescribeWin32(regRes)}");
                    return false;
                }

                uint authRes = BluetoothAuthenticateDeviceEx(
                    IntPtr.Zero,
                    hRadio,
                    ref deviceInfo,
                    IntPtr.Zero,
                    AUTHENTICATION_REQUIREMENTS.MITMProtectionNotRequired);

                GC.KeepAlive(callback);
                if (authRes == ERROR_SUCCESS || authRes == ERROR_NO_MORE_ITEMS) {
                    deviceInfo.fAuthenticated = true;
                    return true;
                }
                OnLog?.Invoke($"[Auto-Pair] Emparejamiento rechazado/falló: {DescribeWin32(authRes)}");
                return false;
            } catch (Exception ex) {
                OnLog?.Invoke($"[Auto-Pair] Excepción en emparejamiento SSP: {ex.Message}");
                return false;
            } finally {
                if (hReg != IntPtr.Zero) {
                    try { BluetoothUnregisterAuthentication(hReg); } catch { }
                }
            }
        }

        private static bool IsSwitchController(string name) {
            if (string.IsNullOrWhiteSpace(name)) return false;
            return name.StartsWith("Joy-Con", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("Pro Controller", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("SNES Controller", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("N64 Controller", StringComparison.OrdinalIgnoreCase) ||
                   name.IndexOf("Nintendo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Switch", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("GameCube", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
