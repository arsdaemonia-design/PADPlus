using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Configuration;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Linq;
using static PADPlus.HIDapi;

namespace PADPlus {
    public partial class MainForm : Form {
        private static SplitButton ActiveMapButton = null;
        private static Action<string> ActiveCustomCaptureCallback = null;
        private static long ArmedAtTick = 0;
        private static ControllerMappingPanel ActiveMappingPanel = null;
        private static readonly object MappingCaptureLock = new();
        private readonly List<Button> disconnectSlotButtons = new();
        private Button btnTabTester;
        private GamepadTesterPanel panelTesterView;
        private ControllerMappingPanel panelInteractiveMapping;

        public static bool IsCapturingMapping {
            get {
                lock (MappingCaptureLock) {
                    return ActiveMapButton != null || ActiveCustomCaptureCallback != null;
                }
            }
        }

        public static void ArmMappingCapture(SplitButton button) {
            lock (MappingCaptureLock) {
                ActiveCustomCaptureCallback = null;
                ActiveMapButton = button;
                ArmedAtTick = Environment.TickCount64;
            }
        }

        public static void ArmCustomMappingCapture(Action<string> callback) {
            lock (MappingCaptureLock) {
                ActiveMapButton = null;
                ActiveCustomCaptureCallback = callback;
                ArmedAtTick = Environment.TickCount64;
            }
        }

        public static void CancelMappingCapture() {
            lock (MappingCaptureLock) {
                if (ActiveMapButton == null && ActiveCustomCaptureCallback == null) return;
                ActiveMapButton = null;
                ActiveCustomCaptureCallback = null;
            }
            ActiveMappingPanel?.OnCaptureCancelled();
        }

        public static bool TryCaptureMapping(string value) {
            SplitButton targetBtn = null;
            Action<string> targetCallback = null;
            lock (MappingCaptureLock) {
                if (ActiveMapButton == null && ActiveCustomCaptureCallback == null) return false;
                if (value != null && value.StartsWith("mse_", StringComparison.OrdinalIgnoreCase) &&
                    (Environment.TickCount64 - ArmedAtTick) < 200) {
                    return false;
                }
                targetBtn = ActiveMapButton;
                targetCallback = ActiveCustomCaptureCallback;
                ActiveMapButton = null;
                ActiveCustomCaptureCallback = null;
            }

            if (targetCallback != null) {
                var panel = ActiveMappingPanel;
                if (panel != null && !panel.IsDisposed) {
                    try {
                        if (panel.InvokeRequired) panel.BeginInvoke(new Action(() => targetCallback(value)));
                        else targetCallback(value);
                        return true;
                    } catch {
                        return false;
                    }
                }
                targetCallback(value);
                return true;
            }

            if (targetBtn == null || targetBtn.IsDisposed) return false;
            Action saveMapping = () => {
                if (targetBtn.IsDisposed) return;
                Config.SetValue((string)targetBtn.Tag, value);
                Config.Save();
                UpdateMapButtonLabel(targetBtn);
            };

            try {
                if (targetBtn.InvokeRequired) targetBtn.BeginInvoke(saveMapping);
                else saveMapping();
                return true;
            } catch {
                return false;
            }
        }

        public static string GetMappingButtonName(int code) {
            return (Joycon.Button)code switch {
                Joycon.Button.DPAD_DOWN => "D-Pad ▼",
                Joycon.Button.DPAD_RIGHT => "D-Pad ►",
                Joycon.Button.DPAD_LEFT => "D-Pad ◄",
                Joycon.Button.DPAD_UP => "D-Pad ▲",
                Joycon.Button.MINUS => "- (Back)",
                Joycon.Button.PLUS => "+ (Start)",
                Joycon.Button.HOME => "Home (Guide)",
                Joycon.Button.CAPTURE => "Capture",
                Joycon.Button.STICK => "L3 (Stick Izq)",
                Joycon.Button.STICK2 => "R3 (Stick Der)",
                Joycon.Button.SHOULDER_1 => "L (LB)",
                Joycon.Button.SHOULDER_2 => "ZL (LT)",
                Joycon.Button.SHOULDER2_1 => "R (RB)",
                Joycon.Button.SHOULDER2_2 => "ZR (RT)",
                _ => Enum.GetName(typeof(Joycon.Button), code) ?? ("Botón " + code)
            };
        }

        public static string FormatMappingSpec(string val) {
            if (string.IsNullOrEmpty(val) || val == "0" || string.Equals(val, "none", StringComparison.OrdinalIgnoreCase)) {
                return "Ninguno";
            }
            if (string.Equals(val, "default", StringComparison.OrdinalIgnoreCase)) {
                return "Por defecto";
            }
            try {
                if (val.StartsWith("joy_", StringComparison.OrdinalIgnoreCase)) {
                    int code = int.Parse(val.Substring(4));
                    return GetMappingButtonName(code);
                }
                if (val.StartsWith("key_", StringComparison.OrdinalIgnoreCase)) {
                    int code = int.Parse(val.Substring(4));
                    return Enum.GetName(typeof(WindowsInput.Events.KeyCode), code) ?? ("Key: " + code);
                }
                if (val.StartsWith("mse_", StringComparison.OrdinalIgnoreCase)) {
                    int code = int.Parse(val.Substring(4));
                    return Enum.GetName(typeof(WindowsInput.Events.ButtonCode), code) ?? ("Mouse: " + code);
                }
            } catch { }
            return val;
        }

        public bool allowCalibration = Boolean.Parse(ConfigurationManager.AppSettings["AllowCalibration"]);
        public List<Button> con, loc;
        public bool calibrate;
        public List<KeyValuePair<string, float[]>> caliData;
        private Timer countDown;
        private int count;
        public List<int> xG, yG, zG, xA, yA, zA;
        public bool shakeInputEnabled = Boolean.Parse(ConfigurationManager.AppSettings["EnableShakeInput"]);
        public float shakeSesitivity = float.Parse(ConfigurationManager.AppSettings["ShakeInputSensitivity"]);
        public float shakeDelay = float.Parse(ConfigurationManager.AppSettings["ShakeInputDelay"]);

        public enum NonOriginalController : int {
            Disabled = 0,
            DefaultCalibration = 1,
            ControllerCalibration = 2,
        }

        public MainForm() {
            xG = new List<int>(); yG = new List<int>(); zG = new List<int>();
            xA = new List<int>(); yA = new List<int>(); zA = new List<int>();
            caliData = new List<KeyValuePair<string, float[]>> {
                new KeyValuePair<string, float[]>("0", new float[6] {0,0,0,-710,0,0})
            };

            InitializeComponent();
            ApplyModernTheme();

            picLogo.Image = ControllerIconHelper.GetIcon("logo");
            try {
                this.Icon = Properties.Resources.padplus_icon;
                notifyIcon.Icon = Properties.Resources.padplus_icon;
            } catch { }

            if (!allowCalibration)
                AutoCalibrate.Hide();

            con = new List<Button> { con1, con2, con3, con4 };
            loc = new List<Button> { loc1, loc2, loc3, loc4 };

            for (int i = 0; i < con.Count; i++) {
                con[i].Click += conBtnClick;
                con[i].MouseEnter += ControllerSlot_MouseEnter;
                con[i].MouseLeave += ControllerSlot_MouseLeave;
                btnTip.SetToolTip(con[i], "Clic para unir/separar Joy-Cons. Pasa el cursor para mostrar × y desconectar de PAD+. Clic derecho para opciones.");
                con[i].BackgroundImage = ControllerIconHelper.GetIcon("empty");
                loc[i].Tag = con[i];
                loc[i].Click += locBtnClickAsync;

                var disconnectButton = new Button {
                    Text = "X",
                    Tag = con[i],
                    Size = new Size(24, 24),
                    Location = new Point(con[i].Right - 27, con[i].Top + 2),
                    BackColor = Color.FromArgb(125, 37, 45),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                    TextAlign = ContentAlignment.MiddleCenter,
                    Padding = Padding.Empty,
                    Cursor = Cursors.Hand,
                    Visible = false,
                    TabStop = false
                };
                disconnectButton.UseVisualStyleBackColor = false;
                disconnectButton.FlatAppearance.BorderColor = Color.FromArgb(255, 105, 115);
                disconnectButton.FlatAppearance.BorderSize = 0;
                btnTip.SetToolTip(disconnectButton, "Desconectar este mando de PAD+ (no elimina el emparejamiento Bluetooth)");
                disconnectButton.MouseEnter += DisconnectSlot_MouseEnter;
                disconnectButton.MouseLeave += DisconnectSlot_MouseLeave;
                disconnectButton.Click += DisconnectSlotButton_Click;
                conCntrls.Controls.Add(disconnectButton);
                disconnectButton.BringToFront();
                disconnectSlotButtons.Add(disconnectButton);
            }

            PopulateSettingsTable();
            InitializeMappingView();
            InitializeTesterTab();
            InitializeSlotProfileMenu();
        }

        private void InitializeTesterTab() {
            btnTabTester = new Button {
                BackColor = Color.FromArgb(38, 42, 50),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(260, 2),
                Name = "btnTabTester",
                Size = new Size(82, 30),
                TabIndex = 3,
                Text = "🔎 Test",
                UseVisualStyleBackColor = false
            };
            btnTabTester.FlatAppearance.BorderSize = 0;
            btnTabTester.Click += (_, _) => ShowRightPanelTab(3);
            panelTabBar.Controls.Add(btnTabTester);

            panelTesterView = new GamepadTesterPanel {
                Visible = false
            };
            rightPanel.Controls.Add(panelTesterView);

            // Replace legacy static mapping table with the interactive 2D controller mapper
            grpXboxLayout.Visible = false;
            grpMapActions.Visible = false;
            panelInteractiveMapping = new ControllerMappingPanel();
            panelInteractiveMapping.GlobalSwapChanged += (key, isChecked) => {
                SetAppSettingValue(key, isChecked.ToString().ToLower());
                if (key == "SwapAB" && chkMapSwapAB != null) {
                    chkMapSwapAB.CheckedChanged -= chkMapSwapAB_CheckedChanged;
                    chkMapSwapAB.Checked = isChecked;
                    chkMapSwapAB.CheckedChanged += chkMapSwapAB_CheckedChanged;
                }
                if (key == "SwapXY" && chkMapSwapXY != null) {
                    chkMapSwapXY.CheckedChanged -= chkMapSwapXY_CheckedChanged;
                    chkMapSwapXY.Checked = isChecked;
                    chkMapSwapXY.CheckedChanged += chkMapSwapXY_CheckedChanged;
                }
                SyncSettingControl(key, isChecked);
                ReloadAllControllers();
            };
            ActiveMappingPanel = panelInteractiveMapping;
            panelMappingView.Controls.Add(panelInteractiveMapping);
            panelInteractiveMapping.BringToFront();

            // WinForms Dock processes controls from highest Z-index to lowest.
            // SendToBack() ensures panelTabBar (Dock.Top) reserves the top 34px before any Dock.Fill view.
            panelTabBar.SendToBack();
        }

        public static void UpdateMapButtonLabel(SplitButton c) {
            if (c == null) return;
            string val = Config.Value((string)c.Tag);
            if (string.IsNullOrEmpty(val) || val == "0") {
                if ((string)c.Tag == "home")
                    c.Text = "Guide";
                else
                    c.Text = "Ninguno (Desactivado)";
                return;
            }

            try {
                if (val.StartsWith("joy_")) {
                    int code = int.Parse(val.Substring(4));
                    c.Text = GetMappingButtonName(code);
                } else if (val.StartsWith("key_")) {
                    int code = int.Parse(val.Substring(4));
                    c.Text = Enum.GetName(typeof(WindowsInput.Events.KeyCode), code) ?? ("Key: " + code);
                } else if (val.StartsWith("mse_")) {
                    int code = int.Parse(val.Substring(4));
                    c.Text = Enum.GetName(typeof(WindowsInput.Events.ButtonCode), code) ?? ("Mouse: " + code);
                } else {
                    c.Text = val;
                }
            } catch {
                c.Text = val;
            }
        }

        private static readonly Dictionary<string, (string Title, string Description)> SettingDocs = new(StringComparer.OrdinalIgnoreCase) {
            { "IP", ("IP Servidor UDP", "Dirección IP para transmitir datos de movimiento (giroscopio) a emuladores compatibles (Cemu, Yuzu, Ryujinx, Dolphin).\r\nPor defecto: 127.0.0.1 (localhost). Cambia a 0.0.0.0 o tu IP local si el emulador corre en otra PC de la red.") },
            { "Port", ("Puerto Servidor UDP", "Puerto de red UDP para la transmisión de datos de movimiento.\r\nPor defecto: 26760. Debe coincidir con el puerto configurado en cemuhook.ini o en la configuración de mandos del emulador.") },
            { "MotionServer", ("Activar Servidor UDP", "Habilita o deshabilita el servidor de transmisión de movimiento por red.\r\nActívalo si juegas en emuladores que leen giroscopio por UDP (CemuHook).") },
            { "LowFreqRumble", ("Frecuencia Baja Vibración", "Ajusta la frecuencia del motor de graves para la vibración HD (HD Rumble).\r\nRango recomendado: 40 a 160. Subir el valor incrementa la intensidad del temblor grave.") },
            { "HighFreqRumble", ("Frecuencia Alta Vibración", "Ajusta la frecuencia del motor de agudos para la vibración HD (HD Rumble).\r\nRango recomendado: 120 a 320. Modifica la nitidez y cosquilleo de los efectos rápidos.") },
            { "EnableRumble", ("Activar Vibración (Rumble)", "Activa o desactiva completamente la retroalimentación de vibración en todos los mandos conectados.") },
            { "EnableShakeInput", ("Sacudida como Botón (Shake)", "Convierte el gesto de agitar físicamente el mando en una pulsación de botón (útil para juegos de Wii/PS4 emulados).") },
            { "ShakeInputSensitivity", ("Sensibilidad de Sacudida", "Fuerza o aceleración requerida para registrar el movimiento de sacudida.\r\nValores más bajos hacen la sacudida más sensible.") },
            { "ShakeInputDelay", ("Retardo entre Sacudidas (ms)", "Tiempo mínimo de espera en milisegundos entre dos detecciones de sacudida consecutivas (mínimo recomendado: 15 ms).") },
            { "SwapAB", ("Invertir Botones A ↔ B", "Intercambia los botones A y B para coincidir con la disposición física tradicional de mandos Xbox (A abajo, B a la derecha).") },
            { "SwapXY", ("Invertir Botones X ↔ Y", "Intercambia los botones X e Y para coincidir con la disposición física tradicional de mandos Xbox (X a la izquierda, Y arriba).") },
            { "AllowCalibration", ("Botón de Calibración", "Muestra el botón 'Calibrar' en la pantalla principal para reajustar los sensores de acelerómetro y giroscopio.") },
            { "N64Range", ("Rango Stick Nintendo 64", "Ajusta la escala del stick analógico a 0.8 para replicar con precisión el recorrido original de los mandos de N64 de Switch Online.") },
            { "acc_sensiti", ("Sensibilidad Acelerómetro", "Valores predeterminados de sensibilidad en 3 ejes del acelerómetro para mandos genéricos o clonados sin calibración de fábrica.") },
            { "gyr_sensiti", ("Sensibilidad Giroscopio", "Valores predeterminados de sensibilidad en 3 ejes del giroscopio para mandos genéricos o clonados sin calibración de fábrica.") },
            { "stick_cal", ("Calibración Stick Izquierdo", "Valores hexadecimales de centro y límites para el stick analógico izquierdo de mandos genéricos.") },
            { "deadzone", ("Zona Muerta Stick Izq", "Rango de zona muerta central para el stick izquierdo.\r\nAuméntalo si el personaje o cursor se mueve solo (drift).") },
            { "stick2_cal", ("Calibración Stick Derecho", "Valores hexadecimales de centro y límites para el stick analógico secundario de mandos genéricos.") },
            { "deadzone2", ("Zona Muerta Stick Der", "Rango de zona muerta central para el stick derecho.\r\nAuméntalo si la cámara se mueve sola (drift).") },
            { "StickScalingFactor", ("Escala Stick Izquierdo", "Multiplicador de sensibilidad para el stick analógico izquierdo (1.00 por defecto).\r\nAuméntalo si el stick físico no alcanza el 100% al empujarlo al tope.") },
            { "StickScalingFactor2", ("Escala Stick Derecho", "Multiplicador de sensibilidad para el stick analógico derecho (1.00 por defecto).\r\nAuméntalo si la cámara gira despacio o no llega al borde.") },
            { "GyroAnalogSliders", ("Gatillos con Giroscopio", "Permite modular progresivamente los gatillos analógicos (LT / RT) inclinando el mando hacia adelante o atrás.") },
            { "GyroAnalogSensitivity", ("Sensibilidad Gatillos Giro", "Sensibilidad y dirección para la modulación de gatillos mediante inclinación.\r\nUsa valores negativos (ej. -400) para invertir el sentido del ángulo.") },
            { "HomeLEDOn", ("Luz Anillo Botón HOME", "Mantiene encendido el aro LED azul alrededor del botón HOME en los mandos que cuentan con dicha luz.") },
            { "UseIncrementalLights", ("Luces LED de Jugador", "Usa combinaciones de los 4 LEDs inferiores para representar el número de jugador asignado de forma progresiva.") },
            { "GyroToJoyOrMouse", ("Giroscopio a Ratón / Stick", "Convierte el movimiento físico del giroscopio en control del cursor del ratón ('mouse') o de un stick analógico ('joy_left' / 'joy_right').") },
            { "UseFilteredIMU", ("Filtro IMU (Madgwick AHRS)", "Aplica filtrado matemático avanzado a los sensores de movimiento para suavizar el apuntado y eliminar el temblor natural de la mano.") },
            { "AHRS_beta", ("Parámetro Beta Filtro AHRS", "Tasa de respuesta del filtro de orientación.\r\nValores más altos reaccionan más rápido pero introducen más ruido; valores bajos son más suaves.") },
            { "GyroMouseSensitivityX", ("Sensibilidad Ratón X", "Velocidad de movimiento horizontal del puntero del ratón al apuntar con el giroscopio del mando.") },
            { "GyroMouseSensitivityY", ("Sensibilidad Ratón Y", "Velocidad de movimiento vertical del puntero del ratón al apuntar con el giroscopio del mando.") },
            { "GyroStickSensitivityX", ("Sensibilidad Stick X", "Sensibilidad horizontal cuando el giroscopio emula el movimiento de un stick analógico.") },
            { "GyroStickSensitivityY", ("Sensibilidad Stick Y", "Sensibilidad vertical cuando el giroscopio emula el movimiento de un stick analógico.") },
            { "GyroStickReduction", ("Reducción Stick al Apuntar", "Divide el rango del joystick físico mientras el giroscopio esté activo para permitir micro-apuntado de alta precisión.") },
            { "GyroHoldToggle", ("Modo Botón Giroscopio", "True = Mantener presionado el botón asignado para usar giroscopio.\r\nFalse = Modo alternador (un toque activa, otro desactiva).") },
            { "GyroMouseLeftHanded", ("Giroscopio Joy-Con Zurdo", "En un par de Joy-Cons combinados, usa el sensor del Joy-Con izquierdo para controlar el ratón en vez del derecho.") },
            { "DragToggle", ("Alternar Arrastre de Ratón", "Al mapear clics de ratón en botones del mando, permite alternar entre presionar y soltar sin tener que mantener pulsado el botón.") },
            { "ShowAsXInput", ("Emular Mando Xbox 360", "Emula mandos virtuales de Xbox 360 en Windows a través de ViGEmBus.\r\nOfrece la máxima compatibilidad nativa con juegos de PC, Steam y Xbox Game Pass.") },
            { "ShowAsDS4", ("Emular Mando DualShock 4", "Emula mandos virtuales de PlayStation 4 (DS4) a través de ViGEmBus.\r\nPermite compatibilidad con panel táctil y barra de luz en juegos compatibles.") },
            { "AutoPowerOff", ("Apagar Mandos al Salir", "Envía la orden de apagado o suspensión a los mandos Switch cuando se cierre la aplicación.") },
            { "PowerOffInactivity", ("Apagar por Inactividad (min)", "Minutos de inactividad sin presionar ningún botón antes de apagar los mandos automáticamente (-1 para desactivar).") },
            { "HomeLongPowerOff", ("Mantener HOME para Apagar", "Permite apagar el mando manteniendo presionado el botón HOME (o Capture) durante 2 segundos.") },
            { "ChangeOrientationDoubleClick", ("Doble Clic Stick Girar Joy-Con", "Permite presionar dos veces el stick analógico (L3/R3) para alternar entre posición horizontal y vertical en un Joy-Con individual.") },
            { "AutoJoinJoycons", ("Auto-Unir Joy-Cons (Modo TV)", "Combina automáticamente un Joy-Con Izquierdo y uno Derecho libres al conectarse para formar un mando completo sin usar ratón.") },
            { "DoNotRejoinJoycons", ("No Reunir Joy-Cons", "Evita que dos Joy-Cons que fueron separados manualmente se vuelvan a combinar de forma automática al reconectarse.") },
            { "StartWithWindows", ("Iniciar con Windows (Bandeja)", "Arranca PAD+ automáticamente al iniciar sesión en Windows, minimizado en la bandeja del sistema (ideal para Steam Deck en Dock / TV).") },
            { "DebugType", ("Nivel de Registro (Debug)", "Define qué tipo de información de diagnóstico se imprime en la consola de la aplicación (0 = ninguno, 1 = todo, etc.).") }
        };

        private static readonly HashSet<string> IgnoredSettings = new(StringComparer.OrdinalIgnoreCase) {
            "UseHIDG",
            "PurgeAffectedDevices",
            "PurgeWhitelist"
        };

        private void PopulateSettingsTable() {
            settingsTable.SuspendLayout();
            settingsTable.Controls.Clear();
            settingsTable.RowStyles.Clear();

            string[] myConfigs = ConfigurationManager.AppSettings.AllKeys;
            var visibleKeys = myConfigs.Where(k => !IgnoredSettings.Contains(k)).ToArray();
            settingsTable.RowCount = visibleKeys.Length;

            for (int i = 0; i < visibleKeys.Length; i++) {
                string key = visibleKeys[i];
                string value = ConfigurationManager.AppSettings[key] ?? "";

                settingsTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));

                var doc = SettingDocs.TryGetValue(key, out var d) ? d : (Title: key, Description: "Configuración: " + key);

                // Panel en Columna 0 con botón [?] y etiqueta con título en español (usando TableLayoutPanel para alineación perfecta)
                var pnlKey = new TableLayoutPanel {
                    Dock = DockStyle.Fill,
                    RowCount = 1,
                    ColumnCount = 2,
                    Margin = new Padding(0),
                    Padding = new Padding(0),
                    Tag = key
                };
                pnlKey.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28F));
                pnlKey.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                pnlKey.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

                var btnHelp = new Button {
                    Text = "¿?",
                    Dock = DockStyle.Fill,
                    Margin = new Padding(1, 4, 3, 4),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.FromArgb(40, 48, 60),
                    ForeColor = Color.FromArgb(0, 229, 255),
                    Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
                    Cursor = Cursors.Hand
                };
                btnHelp.FlatAppearance.BorderSize = 0;
                btnTip.SetToolTip(btnHelp, $"{doc.Title} ({key})\r\n\r\n{doc.Description}\r\n\r\n[Haz clic para leer la descripción detallada]");
                btnHelp.Click += (s, e) => {
                    MessageBox.Show(this, doc.Description, $"PAD+ — {doc.Title} ({key})", MessageBoxButtons.OK, MessageBoxIcon.Information);
                };

                var lbl = new Label {
                    Text = doc.Title,
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleLeft,
                    ForeColor = Color.FromArgb(235, 240, 248),
                    Font = new Font("Segoe UI", 8.25F, FontStyle.Regular),
                    AutoEllipsis = true,
                    Margin = new Padding(2, 0, 0, 0)
                };
                btnTip.SetToolTip(lbl, $"{doc.Title} ({key})\r\n{doc.Description}");

                pnlKey.Controls.Add(btnHelp, 0, 0);
                pnlKey.Controls.Add(lbl, 1, 0);
                settingsTable.Controls.Add(pnlKey, 0, i);

                Control childControl;
                // GyroToJoyOrMouse is an enum-like setting whose default is "false".
                // Handle it before boolean values so it always renders as a mode selector.
                if (key.Equals("GyroToJoyOrMouse", StringComparison.OrdinalIgnoreCase)) {
                    var cmb = new ComboBox {
                        DropDownStyle = ComboBoxStyle.DropDownList,
                        Dock = DockStyle.Fill,
                        BackColor = Color.FromArgb(30, 31, 35),
                        ForeColor = Color.White,
                        FlatStyle = FlatStyle.Flat,
                        Font = new Font("Segoe UI", 8.25F, FontStyle.Regular)
                    };
                    cmb.Items.AddRange(new object[] {
                        "Desactivado (false)",
                        "Ratón (mouse)",
                        "Stick Izquierdo (joy_left)",
                        "Stick Derecho (joy_right)"
                    });
                    string valLower = value.Trim().ToLowerInvariant();
                    if (valLower == "mouse" || valLower == "true") cmb.SelectedIndex = 1;
                    else if (valLower == "joy_left") cmb.SelectedIndex = 2;
                    else if (valLower == "joy_right") cmb.SelectedIndex = 3;
                    else cmb.SelectedIndex = 0;

                    cmb.SelectedIndexChanged += cbBox_Changed;
                    childControl = cmb;
                } else if (value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("false", StringComparison.OrdinalIgnoreCase)) {
                    bool isChecked = Boolean.Parse(value);
                    var cb = new CheckBox {
                        Text = isChecked ? "Activado" : "Desactivado",
                        Checked = isChecked,
                        ForeColor = isChecked ? Color.FromArgb(0, 230, 118) : Color.FromArgb(176, 190, 197),
                        Dock = DockStyle.Left,
                        AutoSize = true,
                        Font = new Font("Segoe UI", 8.5F, isChecked ? FontStyle.Bold : FontStyle.Regular)
                    };
                    cb.CheckedChanged += cbBox_Changed;
                    childControl = cb;
                } else if (key.Equals("DebugType", StringComparison.OrdinalIgnoreCase)) {
                    var cmb = new ComboBox {
                        DropDownStyle = ComboBoxStyle.DropDownList,
                        Dock = DockStyle.Fill,
                        BackColor = Color.FromArgb(30, 31, 35),
                        ForeColor = Color.White,
                        FlatStyle = FlatStyle.Flat,
                        Font = new Font("Segoe UI", 8.25F, FontStyle.Regular)
                    };
                    cmb.Items.AddRange(new object[] {
                        "0 - Ninguno",
                        "1 - Todo (All)",
                        "2 - Comunicaciones (Comms)",
                        "3 - Hilos (Threading)",
                        "4 - IMU / Giroscopio",
                        "5 - Vibración (Rumble)",
                        "6 - Sacudida (Shake)"
                    });
                    int debugVal = 0;
                    int.TryParse(value, out debugVal);
                    if (debugVal >= 0 && debugVal < cmb.Items.Count) cmb.SelectedIndex = debugVal;
                    else cmb.SelectedIndex = 0;

                    cmb.SelectedIndexChanged += cbBox_Changed;
                    childControl = cmb;
                } else {
                    var tb = new TextBox {
                        Text = value,
                        BackColor = Color.FromArgb(30, 31, 35),
                        ForeColor = Color.White,
                        BorderStyle = BorderStyle.FixedSingle,
                        Dock = DockStyle.Fill,
                        Margin = new Padding(3, 4, 16, 4),
                        Font = new Font("Segoe UI", 8.5F, FontStyle.Regular)
                    };
                    tb.TextChanged += cbBox_Changed;
                    childControl = tb;
                }

                settingsTable.Controls.Add(childControl, 1, i);
            }

            settingsTable.ResumeLayout();
        }

        private void InitializeMappingView() {
            grpMapActions.Text = "Mapeo · Switch → Xbox: L/ZL/R/ZR = LB/LT/RB/RT";
            var mappingDefs = new (string label, string key)[] {
                ("Capturar Pantalla", "capture"),
                ("Botón Home (Guía)", "home"),
                ("SL (Joy-Con Izq)", "sl_l"),
                ("SR (Joy-Con Izq)", "sr_l"),
                ("SL (Joy-Con Der)", "sl_r"),
                ("SR (Joy-Con Der)", "sr_r"),
                ("Sacudir (Shake)", "shake"),
                ("Centrar Ratón", "reset_mouse"),
                ("Activar Giroscopio", "active_gyro")
            };

            ContextMenuStrip menu_joy_buttons = new ContextMenuStrip();
            var noneItem = new ToolStripMenuItem("Ninguno (Desactivar)");
            noneItem.Tag = -1;
            menu_joy_buttons.Items.Add(noneItem);
            menu_joy_buttons.Items.Add(new ToolStripSeparator());

            foreach (int i in Enum.GetValues(typeof(Joycon.Button))) {
                var temp = new ToolStripMenuItem(GetMappingButtonName(i));
                temp.Tag = i;
                menu_joy_buttons.Items.Add(temp);
            }

            menu_joy_buttons.ItemClicked += (sender, e) => {
                if (menu_joy_buttons.Tag is SplitButton caller && e.ClickedItem != null) {
                    if (e.ClickedItem.Tag is int tagVal) {
                        Config.SetValue((string)caller.Tag, tagVal < 0 ? "0" : ("joy_" + tagVal));
                        Config.Save();
                        UpdateMapButtonLabel(caller);
                    }
                }
            };

            mapTable.SuspendLayout();
            mapTable.Controls.Clear();
            mapTable.RowStyles.Clear();
            mapTable.RowCount = mappingDefs.Length;

            for (int i = 0; i < mappingDefs.Length; i++) {
                var def = mappingDefs[i];
                mapTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));

                var lbl = new Label {
                    Text = def.label,
                    ForeColor = Color.FromArgb(220, 225, 235),
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleLeft,
                    AutoEllipsis = true,
                    Font = new Font("Segoe UI", 8.5F, FontStyle.Regular)
                };

                var btn = new SplitButton {
                    Name = "btn_map_" + def.key,
                    Tag = def.key,
                    Dock = DockStyle.Fill,
                    Height = 28,
                    BackColor = Color.FromArgb(42, 45, 54),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Menu = menu_joy_buttons,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Font = new Font("Segoe UI", 8.5F, FontStyle.Regular)
                };
                btn.FlatAppearance.BorderColor = Color.FromArgb(65, 70, 82);

                btnTip.SetToolTip(btn, "Clic izquierdo: arma la captura; luego presiona una tecla, clic o botón del mando.\r\nClic central: restablecer por defecto.\r\nFlecha derecha: elegir un botón del mando.");

                btn.MouseDown += (s, e) => {
                    var b = s as SplitButton;
                    if (b == null) return;
                    if (e.Button == MouseButtons.Left) {
                        ArmMappingCapture(b);
                        b.Text = "Presiona tecla/clic/botón...";
                    } else if (e.Button == MouseButtons.Middle) {
                        ArmMappingCapture(null);
                        Config.SetValue((string)b.Tag, Config.GetDefaultValue((string)b.Tag));
                        Config.Save();
                        UpdateMapButtonLabel(b);
                    }
                };

                UpdateMapButtonLabel(btn);

                mapTable.Controls.Add(lbl, 0, i);
                mapTable.Controls.Add(btn, 1, i);
            }

            mapTable.ResumeLayout();
        }

        private ToolStripSeparator menuSepProfile;
        private ToolStripMenuItem menuItemProfileSwapAB;
        private ToolStripMenuItem menuItemProfileSwapXY;
        private ToolStripMenuItem menuItemProfileReset;

        private void InitializeSlotProfileMenu() {
            menuSepProfile = new ToolStripSeparator();
            menuItemProfileSwapAB = new ToolStripMenuItem("Invertir A ↔ B (solo este mando)") { CheckOnClick = false };
            menuItemProfileSwapXY = new ToolStripMenuItem("Invertir X ↔ Y (solo este mando)") { CheckOnClick = false };
            menuItemProfileReset = new ToolStripMenuItem("Restablecer perfil al ajuste global");

            menuItemProfileSwapAB.Click += (_, _) => {
                if (contextMenuSlot.SourceControl is Button slotBtn && slotBtn.Tag is Joycon jc) {
                    bool newVal = !jc.EffectiveSwapAB;
                    ControllerProfileService.SetSwapAB(jc, newVal);
                    jc.ApplyControllerProfile();
                    if (jc.other != null && jc.other != jc) {
                        ControllerProfileService.SetSwapAB(jc.other, newVal);
                        jc.other.ApplyControllerProfile();
                    }
                    AppendTextBox($"Perfil de mando actualizado: Invertir A ↔ B = {(newVal ? "Sí" : "No")}.\r\n");
                }
            };

            menuItemProfileSwapXY.Click += (_, _) => {
                if (contextMenuSlot.SourceControl is Button slotBtn && slotBtn.Tag is Joycon jc) {
                    bool newVal = !jc.EffectiveSwapXY;
                    ControllerProfileService.SetSwapXY(jc, newVal);
                    jc.ApplyControllerProfile();
                    if (jc.other != null && jc.other != jc) {
                        ControllerProfileService.SetSwapXY(jc.other, newVal);
                        jc.other.ApplyControllerProfile();
                    }
                    AppendTextBox($"Perfil de mando actualizado: Invertir X ↔ Y = {(newVal ? "Sí" : "No")}.\r\n");
                }
            };

            menuItemProfileReset.Click += (_, _) => {
                if (contextMenuSlot.SourceControl is Button slotBtn && slotBtn.Tag is Joycon jc) {
                    ControllerProfileService.ClearProfile(jc);
                    jc.ApplyControllerProfile();
                    if (jc.other != null && jc.other != jc) {
                        ControllerProfileService.ClearProfile(jc.other);
                        jc.other.ApplyControllerProfile();
                    }
                    AppendTextBox("Perfil de mando restablecido a la configuración global.\r\n");
                }
            };

            contextMenuSlot.Items.AddRange(new ToolStripItem[] {
                menuSepProfile,
                menuItemProfileSwapAB,
                menuItemProfileSwapXY,
                menuItemProfileReset
            });

            contextMenuSlot.Opening += (_, _) => {
                if (contextMenuSlot.SourceControl is Button slotBtn && slotBtn.Tag is Joycon jc) {
                    var profile = ControllerProfileService.GetProfile(jc);
                    bool hasCustom = profile != null && (profile.SwapAB.HasValue || profile.SwapXY.HasValue);
                    menuItemProfileSwapAB.Checked = jc.EffectiveSwapAB;
                    menuItemProfileSwapXY.Checked = jc.EffectiveSwapXY;
                    menuItemProfileReset.Enabled = hasCustom;
                    menuSepProfile.Visible = true;
                    menuItemProfileSwapAB.Visible = true;
                    menuItemProfileSwapXY.Visible = true;
                    menuItemProfileReset.Visible = true;
                } else {
                    menuSepProfile.Visible = false;
                    menuItemProfileSwapAB.Visible = false;
                    menuItemProfileSwapXY.Visible = false;
                    menuItemProfileReset.Visible = false;
                }
            };
        }

        private void OpenDependencyManager() {
            using var dlg = new DependencyManagerForm();
            dlg.ShowDialog(this);
        }

        private void CheckConflictingApps() {
            string[] conflictApps = new[] { "HandheldCompanion", "DS4Windows", "DualSenseX", "DSX", "reWASD" };
            foreach (var app in conflictApps) {
                try {
                    var procs = Process.GetProcessesByName(app);
                    bool running = procs.Length > 0;
                    foreach (var p in procs) p.Dispose();
                    if (running) {
                        AppendTextBox($"[Aviso] Detectado {app} en ejecución: puede ocupar el Jugador 1 (P1) en XInput. En modo TV/Dock, desactiva su mando virtual si necesitas los 4 slots.\r\n");
                    }
                } catch { }
            }
        }

        private void menuItemJoinSplit_Click(object sender, EventArgs e) {
            if (contextMenuSlot.SourceControl is Button slotBtn) {
                conBtnClick(slotBtn, EventArgs.Empty);
            }
        }

        private void menuItemVibrate_Click(object sender, EventArgs e) {
            if (contextMenuSlot.SourceControl is Button slotBtn) {
                int idx = con.IndexOf(slotBtn);
                if (idx >= 0 && idx < loc.Count) {
                    locBtnClickAsync(loc[idx], EventArgs.Empty);
                }
            }
        }

        private void HideToTray() {
            this.WindowState = FormWindowState.Minimized;
            notifyIcon.Visible = true;
            notifyIcon.BalloonTipText = "¡Haz doble clic para abrir PAD+!";
            notifyIcon.ShowBalloonTip(0);
            this.ShowInTaskbar = false;
            this.Hide();
        }

        private void ShowFromTray() {
            this.Show();
            this.WindowState = FormWindowState.Normal;
            this.ShowInTaskbar = true;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            try {
                string icoPath = Path.Combine(AppContext.BaseDirectory, "Icons", "padplus_icon.ico");
                if (File.Exists(icoPath)) {
                    using var fs = new FileStream(icoPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    this.Icon = new Icon(fs);
                }
            } catch { }
            notifyIcon.Visible = false;
        }

        private void MainForm_Resize(object sender, EventArgs e) {
            if (this.WindowState == FormWindowState.Minimized) {
                HideToTray();
                return;
            }

            int leftEdge = Math.Max(conCntrls.Right, console.Right) + 16;
            if (!rightPanel.Visible && this.ClientSize.Width >= (leftEdge + 400)) {
                rightPanel.Visible = true;
                foldLbl.Text = "⚙ Ocultar <";
            }

            UpdateLayoutSizes();
        }

        private void UpdateLayoutSizes() {
            if (this.WindowState == FormWindowState.Minimized) return;
            int leftEdge = Math.Max(conCntrls.Right, console.Right) + 16;
            if (rightPanel.Visible) {
                int rightWidth = Math.Max(380, this.ClientSize.Width - leftEdge - 12);
                rightPanel.SetBounds(leftEdge, 10, rightWidth, this.ClientSize.Height - 20);

                if (panelTabBar != null && btnTabSettings != null && btnTabMapping != null && btnTab3rdParty != null) {
                    if (btnTabTester != null) {
                        int quarterTab = (panelTabBar.Width - 22) / 4;
                        if (quarterTab > 50) {
                            btnTabSettings.Left = 2;
                            btnTabSettings.Width = quarterTab;
                            btnTabMapping.Left = btnTabSettings.Right + 4;
                            btnTabMapping.Width = quarterTab;
                            btnTab3rdParty.Left = btnTabMapping.Right + 4;
                            btnTab3rdParty.Width = quarterTab;
                            btnTabTester.Left = btnTab3rdParty.Right + 4;
                            btnTabTester.Width = quarterTab;
                        }
                    } else {
                        int thirdTab = (panelTabBar.Width - 18) / 3;
                        if (thirdTab > 60) {
                            btnTabSettings.Width = thirdTab;
                            btnTabMapping.Left = btnTabSettings.Right + 4;
                            btnTabMapping.Width = thirdTab;
                            btnTab3rdParty.Left = btnTabMapping.Right + 4;
                            btnTab3rdParty.Width = thirdTab;
                        }
                    }
                }
            }
        }

        public void ShowRightPanelTab(int tabIndex) {
            int leftEdge = Math.Max(conCntrls.Right, console.Right) + 16;
            int targetWidth = leftEdge + 480 + 12;

            if (!rightPanel.Visible) {
                rightPanel.Visible = true;
                foldLbl.Text = "⚙ Ocultar <";
                if (this.WindowState != FormWindowState.Maximized) {
                    this.MinimumSize = new Size(targetWidth, 480);
                    if (this.ClientSize.Width < targetWidth) {
                        this.ClientSize = new Size(targetWidth, Math.Max(this.ClientSize.Height, 520));
                    }
                }
            } else {
                if (this.WindowState != FormWindowState.Maximized && this.MinimumSize.Width < targetWidth) {
                    this.MinimumSize = new Size(targetWidth, 480);
                }
            }

            panelSettingsView.Visible = (tabIndex == 0);
            panelMappingView.Visible = (tabIndex == 1);
            panel3rdPartyView.Visible = (tabIndex == 2);
            if (panelTesterView != null) {
                panelTesterView.Visible = (tabIndex == 3);
            }

            Color activeTabBg = Color.FromArgb(40, 120, 220);
            Color inactiveTabBg = Color.FromArgb(38, 42, 50);

            btnTabSettings.BackColor = (tabIndex == 0) ? activeTabBg : inactiveTabBg;
            btnTabMapping.BackColor = (tabIndex == 1) ? activeTabBg : inactiveTabBg;
            btnTab3rdParty.BackColor = (tabIndex == 2) ? activeTabBg : inactiveTabBg;
            if (btnTabTester != null) {
                btnTabTester.BackColor = (tabIndex == 3) ? activeTabBg : inactiveTabBg;
            }

            if (tabIndex == 2) {
                Refresh3rdPartyAllControllers();
            }

            UpdateLayoutSizes();
        }

        private void btnTabSettings_Click(object sender, EventArgs e) {
            ShowRightPanelTab(0);
        }

        private void btnTabMapping_Click(object sender, EventArgs e) {
            ShowRightPanelTab(1);
        }

        private void btnTab3rdParty_Click(object sender, EventArgs e) {
            ShowRightPanelTab(2);
        }

        private void notifyIcon_MouseDoubleClick(object sender, MouseEventArgs e) {
            ShowFromTray();
        }

        private void MainForm_Load(object sender, EventArgs e) {
            Config.Init(caliData);

            // Older builds exposed GyroToJoyOrMouse="true" as a checkbox by mistake.
            // Preserve the user's intent to enable gyro aiming by migrating it to mouse mode.
            if (string.Equals(ConfigurationManager.AppSettings["GyroToJoyOrMouse"], "true", StringComparison.OrdinalIgnoreCase)) {
                var configFile = ConfigurationManager.OpenExeConfiguration(ConfigurationUserLevel.None);
                var gyroSetting = configFile.AppSettings.Settings["GyroToJoyOrMouse"];
                if (gyroSetting != null) {
                    gyroSetting.Value = "mouse";
                    configFile.Save(ConfigurationSaveMode.Modified);
                    ConfigurationManager.RefreshSection("appSettings");
                    AppendTextBox("Configuración anterior de giroscopio migrada a Ratón.\r\n");
                }
            }

            BluetoothAutoPairService.OnLog += (msg) => AppendTextBox(msg + "\r\n");

            Program.Start();

            chkMapSwapAB.CheckedChanged -= chkMapSwapAB_CheckedChanged;
            chkMapSwapXY.CheckedChanged -= chkMapSwapXY_CheckedChanged;
            chkMapSwapAB.Checked = string.Equals(ConfigurationManager.AppSettings["SwapAB"], "true", StringComparison.OrdinalIgnoreCase);
            chkMapSwapXY.Checked = string.Equals(ConfigurationManager.AppSettings["SwapXY"], "true", StringComparison.OrdinalIgnoreCase);
            chkMapSwapAB.CheckedChanged += chkMapSwapAB_CheckedChanged;
            chkMapSwapXY.CheckedChanged += chkMapSwapXY_CheckedChanged;

            passiveScanBox.Checked = Config.IntValue("ProgressiveScan") == 1;
            startInTrayBox.Checked = Config.IntValue("StartInTray") == 1;

            if (Program.emClient != null) {
                lblStatusViGEm.Text = "● ViGEm: Activo";
                lblStatusViGEm.ForeColor = Color.FromArgb(70, 210, 100);
            } else {
                lblStatusViGEm.Text = "● ViGEm: Instalar";
                lblStatusViGEm.ForeColor = Color.FromArgb(240, 80, 80);
            }

            if (HidHideService.IsInstalled) {
                lblStatusHidHide.Text = "● HidHide: Activo";
                lblStatusHidHide.ForeColor = Color.FromArgb(70, 210, 100);
            } else {
                lblStatusHidHide.Text = "● HidHide: Instalar";
                lblStatusHidHide.ForeColor = Color.FromArgb(255, 193, 7);
            }

            lblStatusViGEm.Cursor = Cursors.Hand;
            lblStatusHidHide.Cursor = Cursors.Hand;
            lblStatusBT.Cursor = Cursors.Hand;
            btnTip.SetToolTip(lblStatusViGEm, "Clic para abrir el Gestor de Dependencias (ViGEmBus / HidHide / .NET 8)");
            btnTip.SetToolTip(lblStatusHidHide, "Clic para abrir el Gestor de Dependencias (ViGEmBus / HidHide / .NET 8)");
            btnTip.SetToolTip(lblStatusBT, "Clic para abrir Configuración de Bluetooth de Windows");
            lblStatusViGEm.Click += (_, _) => OpenDependencyManager();
            lblStatusHidHide.Click += (_, _) => OpenDependencyManager();
            lblStatusBT.Click += (_, _) => BluetoothAutoPairService.OpenWindowsBluetoothSettings();

            lblStatusBT.Text = "● BT: Listo";
            lblStatusBT.ForeColor = Color.FromArgb(70, 160, 240);

            AppendTextBox("=== PAD+ v1.1.0 — Switch Controller Bridge (@Skasorpg) ===\r\n");
            AppendTextBox($"ViGEmBus: {(Program.emClient != null ? "Activo (Emulación Xbox 360 OK)" : "No detectado — Haz clic en '● ViGEm: Instalar' arriba")}\r\n");
            AppendTextBox($"HidHide: {(HidHideService.IsInstalled ? "Instalado (Anti-Doble Input OK)" : "No instalado (Opcional — clic en '● HidHide: Instalar')")}\r\n");
            CheckConflictingApps();
            AppendTextBox("Listo para conectar mandos Switch (USB / Bluetooth).\r\n");

            string currentVerText = $"v{UpdateCheckService.GetCurrentVersion()}";
            version_lbl.Text = currentVerText;
            version_lbl.Cursor = Cursors.Hand;
            btnTip.SetToolTip(version_lbl, "Clic para ver Releases oficiales de PAD+ en GitHub");
            string latestReleaseUrl = UpdateCheckService.ReleasesPageUrl;
            version_lbl.Click += (_, _) => UpdateCheckService.OpenReleasePage(latestReleaseUrl);

            _ = Task.Run(async () => {
                var update = await UpdateCheckService.CheckForUpdateAsync();
                if (update != null && !IsDisposed) {
                    latestReleaseUrl = update.ReleaseUrl;
                    try {
                        BeginInvoke(new Action(() => {
                            if (IsDisposed || version_lbl == null || version_lbl.IsDisposed) return;
                            version_lbl.Text = $"⬆ {update.LatestTag}";
                            version_lbl.ForeColor = Color.FromArgb(0, 229, 255);
                            version_lbl.Font = new Font("Segoe UI", 8F, FontStyle.Bold);
                            btnTip.SetToolTip(version_lbl, $"Nueva versión disponible: {update.LatestTag} (actual: {currentVerText}). Clic para descargar en GitHub.");
                        }));
                    } catch { }
                    AppendTextBox($"[Actualización] Nueva versión disponible: {update.LatestTag}. Haz clic en '⬆ {update.LatestTag}' abajo para descargar.\r\n");
                }
            });

            if (Program.StartMinimizedArg || Config.IntValue("StartInTray") == 1) {
                HideToTray();
            } else {
                ShowFromTray();
            }

            if (string.Equals(ConfigurationManager.AppSettings["StartWithWindows"], "true", StringComparison.OrdinalIgnoreCase)) {
                ApplyStartWithWindows(true, logResult: false);
            }

            Init3rdPartyTab();
            UpdateLayoutSizes();
        }

        private static readonly string thirdPartyConfigPath = Path.Combine(AppContext.BaseDirectory, "3rdPartyControllers");

        private void Init3rdPartyTab() {
            cbo3rdType.Items.Clear();
            cbo3rdType.Items.AddRange(new string[] { "Pro Controller (Switch)", "Joy-Con Izquierdo (Switch)", "Joy-Con Derecho (Switch)", "Mando DirectInput Genérico (PC -> XInput)" });
            cbo3rdType.SelectedIndex = 0;

            Load3rdPartyCustomControllers();
            Refresh3rdPartyAllControllers();
        }

        private void Load3rdPartyCustomControllers() {
            list3rdCustom.Items.Clear();
            if (File.Exists(thirdPartyConfigPath)) {
                using (StreamReader file = new StreamReader(thirdPartyConfigPath)) {
                    string line = string.Empty;
                    while ((line = file.ReadLine()) != null && (line != string.Empty)) {
                        string[] split = line.Split('|');
                        string serial_number = split.Length > 4 ? split[4] : "";
                        list3rdCustom.Items.Add(new _3rdPartyControllers.SController(split[0], ushort.Parse(split[1]), ushort.Parse(split[2]), byte.Parse(split[3]), serial_number));
                    }
                }
            }
            Copy3rdPartyControllersToProgram();
        }

        private void Copy3rdPartyControllersToProgram() {
            Program.thirdPartyCons.Clear();
            foreach (_3rdPartyControllers.SController v in list3rdCustom.Items) {
                Program.thirdPartyCons.Add(v);
            }
        }

        private void Refresh3rdPartyAllControllers() {
            list3rdAll.Items.Clear();
            IntPtr ptr = HIDapi.hid_enumerate(0x0, 0x0);
            IntPtr top_ptr = ptr;

            while (ptr != IntPtr.Zero) {
                hid_device_info enumerate = (hid_device_info)Marshal.PtrToStructure(ptr, typeof(hid_device_info));

                // Filter out non-gamepad devices (webcams, capture cards, audio)
                if ((enumerate.vendor_id == 0x046D && enumerate.product_id == 0x0944) ||
                    (enumerate.vendor_id == 0x534D && enumerate.product_id == 0x2109)) {
                    ptr = enumerate.next;
                    continue;
                }

                string serial = enumerate.serial_number ?? "000000000001";
                string prodName = enumerate.product_string;

                if (enumerate.vendor_id == 0x1532) {
                    prodName = "Razer Synapse Device";
                } else if (!string.IsNullOrEmpty(prodName)) {
                    bool hasMojibake = false;
                    foreach (char c in prodName) {
                        if (c >= 0x4E00 && c <= 0x9FFF) { hasMojibake = true; break; }
                    }
                    if (hasMojibake) {
                        prodName = $"Generic Device ({enumerate.vendor_id:X4}:{enumerate.product_id:X4})";
                    }
                } else {
                    prodName = $"Device ({enumerate.vendor_id:X4}:{enumerate.product_id:X4})";
                }

                string name = prodName + " (" + enumerate.vendor_id + "-" + enumerate.product_id + "-" + serial + ")";
                if (!ContainsController(list3rdCustom, name) && !ContainsController(list3rdAll, name)) {
                    list3rdAll.Items.Add(new _3rdPartyControllers.SController(name, enumerate.vendor_id, enumerate.product_id, 1, serial));
                }

                ptr = enumerate.next;
            }
            HIDapi.hid_free_enumeration(top_ptr);
        }

        private bool ContainsController(ListBox box, string name) {
            foreach (_3rdPartyControllers.SController v in box.Items) {
                if (v != null && v.name == name) return true;
            }
            return false;
        }

        private void btn3rdAdd_Click(object sender, EventArgs e) {
            if (list3rdAll.SelectedItem != null) {
                _3rdPartyControllers.SController item = (_3rdPartyControllers.SController)list3rdAll.SelectedItem;
                if (cbo3rdType.SelectedIndex >= 0) {
                    item.type = (byte)(cbo3rdType.SelectedIndex + 1);
                } else {
                    bool isDInput = item.vendor_id != 0x057e || (item.name != null && (item.name.IndexOf("fight", StringComparison.OrdinalIgnoreCase) >= 0 || item.name.IndexOf("directinput", StringComparison.OrdinalIgnoreCase) >= 0));
                    item.type = (byte)(isDInput ? 4 : 1);
                }
                list3rdCustom.Items.Add(item);
                list3rdAll.Items.Remove(item);
                list3rdAll.ClearSelected();
            }
        }

        private void btn3rdRemove_Click(object sender, EventArgs e) {
            if (list3rdCustom.SelectedItem != null) {
                _3rdPartyControllers.SController item = (_3rdPartyControllers.SController)list3rdCustom.SelectedItem;
                list3rdAll.Items.Add(item);
                list3rdCustom.Items.Remove(item);
                list3rdCustom.ClearSelected();
            }
        }

        private void btn3rdRefresh_Click(object sender, EventArgs e) {
            Refresh3rdPartyAllControllers();
        }

        private void list3rdCustom_SelectedIndexChanged(object sender, EventArgs e) {
            if (list3rdCustom.SelectedItem != null) {
                _3rdPartyControllers.SController v = (_3rdPartyControllers.SController)list3rdCustom.SelectedItem;
                int idx = v.type - 1;
                cbo3rdType.SelectedIndex = (idx >= 0 && idx < cbo3rdType.Items.Count) ? idx : 0;
                grp3rdConfig.Enabled = true;
            } else {
                grp3rdConfig.Enabled = false;
            }
        }

        private void cbo3rdType_SelectedIndexChanged(object sender, EventArgs e) {
            if (list3rdCustom.SelectedItem != null && cbo3rdType.SelectedIndex >= 0) {
                _3rdPartyControllers.SController v = (_3rdPartyControllers.SController)list3rdCustom.SelectedItem;
                v.type = (byte)(cbo3rdType.SelectedIndex + 1);
                int idx = list3rdCustom.SelectedIndex;
                list3rdCustom.Items[idx] = v;
            }
        }

        private void btn3rdApply_Click(object sender, EventArgs e) {
            string sc = "";
            foreach (_3rdPartyControllers.SController v in list3rdCustom.Items) {
                sc += v.Serialise() + "\r\n";
            }
            File.WriteAllText(thirdPartyConfigPath, sc);
            Copy3rdPartyControllersToProgram();
            Program.mgr?.CheckForNewControllers();
            AppendTextBox("Mandos de terceros actualizados. Escaneando mandos...\r\n");
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e) {
            try {
                Program.Stop();
                Environment.Exit(0);
            } catch { }
        }

        private void exitToolStripMenuItem_Click(object sender, EventArgs e) { // this does not work, for some reason. Fix before release
            try {
                Program.Stop();
                Close();
                Environment.Exit(0);
            } catch { }
        }

        private void linkLabel1_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e) {
            donationLink.LinkVisited = true;
            try {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://www.youtube.com/@Skasorpg") { UseShellExecute = true });
            } catch { }
        }

        private void btnYoutube_Click(object sender, EventArgs e) {
            try {
                Process.Start(new ProcessStartInfo("https://www.youtube.com/@Skasorpg") { UseShellExecute = true });
            } catch { }
        }

        private async void btnAutoPair_Click(object sender, EventArgs e) {
            btnAutoPair.Enabled = false;
            btnAutoPair.Text = "⏳ Buscando...";
            AppendTextBox("[BT Auto-Pair] Buscando Joy-Cons / Pro Controllers en modo sincronización...\r\n");
            var scanTask = Task.Run(() => BluetoothAutoPairService.ScanAndPairOnce());
            var completed = await Task.WhenAny(scanTask, Task.Delay(18000));
            if (completed != scanTask) {
                AppendTextBox("[BT Auto-Pair] Tiempo de espera agotado. Si el mando ya aparece en Windows, presiona un botón en él o abre '● BT' arriba.\r\n");
            } else {
                int paired = await scanTask;
                if (paired > 0) {
                    AppendTextBox($"[BT Auto-Pair] ¡Se detectó y habilitó {paired} mando(s) Switch!\r\n");
                    _ = Task.Run(() => Program.mgr?.CheckForNewControllers());
                } else {
                    AppendTextBox("[BT Auto-Pair] No se encontraron mandos nuevos en modo Sync (mantén presionado el botón redondo de sync del Joy-Con hasta que las luces corran).\r\n");
                }
            }
            btnAutoPair.Text = "🔄 Sync BT";
            btnAutoPair.Enabled = true;
        }

        private void passiveScanBox_CheckedChanged(object sender, EventArgs e) {
            Config.SetValue("ProgressiveScan", passiveScanBox.Checked ? "1" : "0");
            Config.Save();
        }

        public void AppendTextBox(string value) { // Non-blocking append safe for native/RPC/HID worker threads
            if (IsDisposed || console == null || console.IsDisposed) return;
            if (InvokeRequired) {
                try {
                    BeginInvoke(new Action<string>(AppendTextBox), value);
                } catch { }
                return;
            }
            console.AppendText(value);
        }

        bool toRumble = Boolean.Parse(ConfigurationManager.AppSettings["EnableRumble"]);
        bool showAsXInput = Boolean.Parse(ConfigurationManager.AppSettings["ShowAsXInput"]);
        bool showAsDS4 = Boolean.Parse(ConfigurationManager.AppSettings["ShowAsDS4"]);

        public async void locBtnClickAsync(object sender, EventArgs e) {
            Button bb = sender as Button;
            if (bb?.Tag is Button button && button.Tag is Joycon v) {
                v.SetRumble(160.0f, 320.0f, 1.0f);
                await Task.Delay(300);
                v.SetRumble(160.0f, 320.0f, 0);
            }
        }

        bool doNotRejoin = Boolean.Parse(ConfigurationManager.AppSettings["DoNotRejoinJoycons"]);

        public void SetDisconnectButtonVisible(Button slot, bool visible) {
            int index = con.IndexOf(slot);
            if (index < 0 || index >= disconnectSlotButtons.Count) return;
            var disconnectButton = disconnectSlotButtons[index];
            bool showOnHover = visible && IsPointerOverSlot(slot);
            if (disconnectButton.InvokeRequired) {
                disconnectButton.BeginInvoke(new Action(() => {
                    disconnectButton.Enabled = visible;
                    disconnectButton.Visible = showOnHover;
                }));
            } else {
                disconnectButton.Enabled = visible;
                disconnectButton.Visible = showOnHover;
            }
        }

        private bool IsPointerOverSlot(Button slot) =>
            slot != null && !slot.IsDisposed && slot.ClientRectangle.Contains(slot.PointToClient(Cursor.Position));

        private void UpdateDisconnectButtonHover(Button slot) {
            int index = con.IndexOf(slot);
            if (index < 0 || index >= disconnectSlotButtons.Count) return;
            var disconnectButton = disconnectSlotButtons[index];
            bool hovered = IsPointerOverSlot(slot);
            disconnectButton.Visible = disconnectButton.Enabled && hovered;
            if (!hovered) {
                disconnectButton.BackColor = Color.FromArgb(125, 37, 45);
                disconnectButton.FlatAppearance.BorderColor = Color.FromArgb(255, 105, 115);
            }
        }

        private void ControllerSlot_MouseEnter(object sender, EventArgs e) {
            if (sender is Button slot) UpdateDisconnectButtonHover(slot);
        }

        private void ControllerSlot_MouseLeave(object sender, EventArgs e) {
            if (sender is Button slot) UpdateDisconnectButtonHover(slot);
        }

        private void DisconnectSlot_MouseEnter(object sender, EventArgs e) {
            if (sender is Button disconnectButton && disconnectButton.Tag is Button slot) {
                disconnectButton.BackColor = Color.FromArgb(150, 48, 56);
                disconnectButton.FlatAppearance.BorderColor = Color.FromArgb(255, 105, 115);
            }
        }

        private void DisconnectSlot_MouseLeave(object sender, EventArgs e) {
            if (sender is Button disconnectButton && disconnectButton.Tag is Button slot)
                UpdateDisconnectButtonHover(slot);
        }

        private async void DisconnectSlotButton_Click(object sender, EventArgs e) {
            if (sender is not Button disconnectButton || disconnectButton.Tag is not Button slot || slot.Tag is not Joycon joycon)
                return;

            // Split a joined Joy-Con pair first so the remaining controller keeps its own XInput pad.
            if (!joycon.isPro && joycon.other != null)
                conBtnClick(slot, EventArgs.Empty);

            disconnectButton.Enabled = false;
            string controllerLabel = joycon.isGenericDirectInput ? "mando DirectInput" : "mando";
            AppendTextBox($"Desconectando {controllerLabel} de PAD+...\r\n");
            try {
                bool disconnected = await Task.Run(() => Program.mgr?.DisconnectController(joycon) ?? false);
                if (!disconnected && !disconnectButton.IsDisposed) {
                    disconnectButton.Enabled = true;
                    AppendTextBox("No se pudo desconectar el mando; vuelve a intentarlo.\r\n");
                }
            } catch (Exception ex) {
                if (!disconnectButton.IsDisposed) disconnectButton.Enabled = true;
                AppendTextBox("Error al desconectar el mando: " + ex.Message + "\r\n");
            }
        }

        public void conBtnClick(object sender, EventArgs e) {
            Button button = sender as Button;
            if (button?.Tag is Joycon v) {

                if (v.other == null && !v.isPro) { // needs connecting to other joycon (so messy omg)
                    bool succ = false;

                    if (Program.mgr.j.Count == 1 || doNotRejoin) { // when want to have a single joycon in vertical mode
                        v.other = v; // hacky; implement check in Joycon.cs to account for this
                        succ = true;
                    } else {
                        foreach (Joycon jc in Program.mgr.j) {
                            if (!jc.isPro && jc.isLeft != v.isLeft && jc != v && jc.other == null) {
                                v.other = jc;
                                jc.other = v;

                                if (v.out_xbox != null) {
                                    v.out_xbox.Disconnect();
                                    v.out_xbox = null;
                                }

                                if (v.out_ds4 != null) {
                                    v.out_ds4.Disconnect();
                                    v.out_ds4 = null;
                                }

                                // setting the other joycon's button image
                                foreach (Button b in con)
                                    if (b.Tag == jc)
                                        b.BackgroundImage = ControllerIconHelper.GetIcon(jc.isLeft ? "jc_left" : "jc_right");

                                succ = true;
                                break;
                            }
                        }
                    }

                    if (succ) {
                        foreach (Button b in con)
                            if (b.Tag == v)
                                b.BackgroundImage = ControllerIconHelper.GetIcon(v.isLeft ? "jc_left" : "jc_right");
                        v.RefreshSlotVisual();
                    }
                } else if (v.other != null && !v.isPro) { // needs disconnecting from other joycon
                    var oldOther = v.other;
                    ReenableViGEm(v);
                    ReenableViGEm(oldOther);

                    button.BackgroundImage = ControllerIconHelper.GetIcon(v.isLeft ? "jc_left_s" : "jc_right_s");

                    foreach (Button b in con)
                        if (b.Tag == oldOther)
                            b.BackgroundImage = ControllerIconHelper.GetIcon(oldOther.isLeft ? "jc_left_s" : "jc_right_s");

                    oldOther.other = null;
                    v.other = null;
                    v.RefreshSlotVisual();
                    oldOther.RefreshSlotVisual();
                }
            }
        }

        private void startInTrayBox_CheckedChanged(object sender, EventArgs e) {
            Config.SetValue("StartInTray", startInTrayBox.Checked ? "1" : "0");
            Config.Save();
        }

        private void btn_open3rdP_Click(object sender, EventArgs e) {
            if (rightPanel.Visible && panel3rdPartyView.Visible) {
                foldLbl_Click(sender, e);
            } else {
                ShowRightPanelTab(2);
            }
        }

        private void ReloadAllControllers() {
            doNotRejoin = string.Equals(ConfigurationManager.AppSettings["DoNotRejoinJoycons"], "true", StringComparison.OrdinalIgnoreCase);
            if (Program.mgr?.j != null) {
                foreach (Joycon jc in Program.mgr.j) {
                    jc.ReloadSettings();
                }
            }
        }

        private void ApplyStartWithWindows(bool enable, bool logResult = true) {
            const string runKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
            const string valueName = "PADPlus";
            try {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(runKeyPath, writable: true);
                if (key == null) return;
                if (enable) {
                    string exePath = Process.GetCurrentProcess().MainModule?.FileName;
                    if (!string.IsNullOrEmpty(exePath)) {
                        key.SetValue(valueName, $"\"{exePath}\" --minimized");
                        if (logResult) AppendTextBox("Inicio automático con Windows activado (arrancará en bandeja).\r\n");
                    }
                } else {
                    if (key.GetValue(valueName) != null) {
                        key.DeleteValue(valueName, false);
                    }
                    if (logResult) AppendTextBox("Inicio automático con Windows desactivado.\r\n");
                }
            } catch (Exception ex) {
                if (logResult) AppendTextBox("No se pudo actualizar el inicio con Windows: " + ex.Message + "\r\n");
            }
        }

        private void settingsApply_Click(object sender, EventArgs e) {
            var configFile = ConfigurationManager.OpenExeConfiguration(ConfigurationUserLevel.None);
            var settings = configFile.AppSettings.Settings;

            for (int row = 0; row < settingsTable.RowCount; row++) {
                var pnlKey = settingsTable.GetControlFromPosition(0, row);
                string keyCtl = (pnlKey?.Tag as string) ?? pnlKey?.Text;
                var valCtl = settingsTable.GetControlFromPosition(1, row);
                if (string.IsNullOrEmpty(keyCtl) || valCtl == null || settings[keyCtl] == null) continue;

                if (valCtl is CheckBox cb) {
                    settings[keyCtl].Value = cb.Checked.ToString().ToLower();
                } else if (valCtl is ComboBox cmb) {
                    if (keyCtl.Equals("GyroToJoyOrMouse", StringComparison.OrdinalIgnoreCase)) {
                        switch (cmb.SelectedIndex) {
                            case 1: settings[keyCtl].Value = "mouse"; break;
                            case 2: settings[keyCtl].Value = "joy_left"; break;
                            case 3: settings[keyCtl].Value = "joy_right"; break;
                            default: settings[keyCtl].Value = "false"; break;
                        }
                    } else if (keyCtl.Equals("DebugType", StringComparison.OrdinalIgnoreCase)) {
                        settings[keyCtl].Value = cmb.SelectedIndex.ToString();
                    } else {
                        settings[keyCtl].Value = (cmb.SelectedItem?.ToString() ?? cmb.Text).ToLower();
                    }
                } else if (valCtl is TextBox tb) {
                    settings[keyCtl].Value = tb.Text.Trim();
                }
            }

            try {
                configFile.Save(ConfigurationSaveMode.Modified);
                ConfigurationManager.RefreshSection("appSettings");
                if (settings["StartWithWindows"] != null) {
                    ApplyStartWithWindows(string.Equals(settings["StartWithWindows"].Value, "true", StringComparison.OrdinalIgnoreCase));
                }
                ReloadAllControllers();
                AppendTextBox("Ajustes guardados y aplicados correctamente (Hot-Reload OK).\r\n");
            } catch (Exception ex) {
                AppendTextBox("Error al guardar ajustes: " + ex.Message + "\r\n");
            }
        }

        void ReenableViGEm(Joycon v) {
            if (showAsXInput && v.out_xbox == null) {
                v.out_xbox = new Controller.OutputControllerXbox360();
                v.out_xbox.UserIndexChanged += v.OnXboxUserIndexChanged;

                if (toRumble)
                    v.out_xbox.FeedbackReceived += v.ReceiveRumble;
                v.out_xbox.Connect();
            }

            if (showAsDS4 && v.out_ds4 == null) {
                v.out_ds4 = new Controller.OutputControllerDualShock4();

                if (toRumble)
                    v.out_ds4.FeedbackReceived += v.Ds4_FeedbackReceived;
                v.out_ds4.Connect();
            }
        }

        private void foldLbl_Click(object sender, EventArgs e) {
            if (rightPanel.Visible) {
                rightPanel.Visible = false;
                foldLbl.Text = "⚙ Ajustes >";
                if (this.WindowState != FormWindowState.Maximized) {
                    int leftEdge = Math.Max(conCntrls.Right, console.Right) + 16;
                    this.MinimumSize = new Size(conCntrls.Width + 40, 480);
                    this.ClientSize = new Size(leftEdge, Math.Max(this.ClientSize.Height, 520));
                }
            } else {
                ShowRightPanelTab(0);
            }
        }

        private void SetAppSettingValue(string key, string value) {
            try {
                var configFile = ConfigurationManager.OpenExeConfiguration(ConfigurationUserLevel.None);
                var settings = configFile.AppSettings.Settings;
                if (settings[key] != null) {
                    settings[key].Value = value;
                } else {
                    settings.Add(key, value);
                }
                configFile.Save(ConfigurationSaveMode.Modified);
                ConfigurationManager.RefreshSection("appSettings");
            } catch (Exception ex) {
                AppendTextBox($"Error al guardar {key}: {ex.Message}\r\n");
            }
        }

        private void chkMapSwapAB_CheckedChanged(object sender, EventArgs e) {
            SetAppSettingValue("SwapAB", chkMapSwapAB.Checked.ToString().ToLower());
            ReloadAllControllers();
            SyncSettingControl("SwapAB", chkMapSwapAB.Checked);
        }

        private void chkMapSwapXY_CheckedChanged(object sender, EventArgs e) {
            SetAppSettingValue("SwapXY", chkMapSwapXY.Checked.ToString().ToLower());
            ReloadAllControllers();
            SyncSettingControl("SwapXY", chkMapSwapXY.Checked);
        }

        private void SyncSettingControl(string key, bool isChecked) {
            for (int r = 0; r < settingsTable.RowCount; r++) {
                var pnlKey = settingsTable.GetControlFromPosition(0, r);
                string k = (pnlKey?.Tag as string) ?? pnlKey?.Text;
                if (k == key) {
                    if (settingsTable.GetControlFromPosition(1, r) is CheckBox cb) {
                        cb.CheckedChanged -= cbBox_Changed;
                        cb.Checked = isChecked;
                        cb.Text = isChecked ? "Activado" : "Desactivado";
                        cb.ForeColor = isChecked ? Color.FromArgb(0, 230, 118) : Color.FromArgb(176, 190, 197);
                        cb.Font = new Font("Segoe UI", 8.5F, isChecked ? FontStyle.Bold : FontStyle.Regular);
                        cb.CheckedChanged += cbBox_Changed;
                    }
                    break;
                }
            }
        }

        private void cbBox_Changed(object sender, EventArgs e) {
            Control ctl = sender as Control;
            if (ctl == null) return;
            var coord = settingsTable.GetPositionFromControl(ctl);
            var valCtl = settingsTable.GetControlFromPosition(coord.Column, coord.Row);
            var pnlKey = settingsTable.GetControlFromPosition(0, coord.Row);
            string keyCtl = (pnlKey?.Tag as string) ?? pnlKey?.Text;
            if (string.IsNullOrEmpty(keyCtl) || valCtl == null) return;

            try {
                var configFile = ConfigurationManager.OpenExeConfiguration(ConfigurationUserLevel.None);
                var settings = configFile.AppSettings.Settings;
                if (settings[keyCtl] == null) return;

                if (valCtl is CheckBox cb) {
                    settings[keyCtl].Value = cb.Checked.ToString().ToLower();
                    cb.Text = cb.Checked ? "Activado" : "Desactivado";
                    cb.ForeColor = cb.Checked ? Color.FromArgb(0, 230, 118) : Color.FromArgb(176, 190, 197);
                    cb.Font = new Font("Segoe UI", 8.5F, cb.Checked ? FontStyle.Bold : FontStyle.Regular);
                    if (keyCtl == "SwapAB" && chkMapSwapAB != null) {
                        chkMapSwapAB.CheckedChanged -= chkMapSwapAB_CheckedChanged;
                        chkMapSwapAB.Checked = cb.Checked;
                        chkMapSwapAB.CheckedChanged += chkMapSwapAB_CheckedChanged;
                        panelInteractiveMapping?.SyncExternalSwap("SwapAB", cb.Checked);
                    }
                    if (keyCtl == "SwapXY" && chkMapSwapXY != null) {
                        chkMapSwapXY.CheckedChanged -= chkMapSwapXY_CheckedChanged;
                        chkMapSwapXY.Checked = cb.Checked;
                        chkMapSwapXY.CheckedChanged += chkMapSwapXY_CheckedChanged;
                        panelInteractiveMapping?.SyncExternalSwap("SwapXY", cb.Checked);
                    }
                    if (keyCtl.Equals("StartWithWindows", StringComparison.OrdinalIgnoreCase)) {
                        ApplyStartWithWindows(cb.Checked);
                    }
                } else if (valCtl is ComboBox cmb) {
                    if (keyCtl.Equals("GyroToJoyOrMouse", StringComparison.OrdinalIgnoreCase)) {
                        switch (cmb.SelectedIndex) {
                            case 1: settings[keyCtl].Value = "mouse"; break;
                            case 2: settings[keyCtl].Value = "joy_left"; break;
                            case 3: settings[keyCtl].Value = "joy_right"; break;
                            default: settings[keyCtl].Value = "false"; break;
                        }
                    } else if (keyCtl.Equals("DebugType", StringComparison.OrdinalIgnoreCase)) {
                        settings[keyCtl].Value = cmb.SelectedIndex.ToString();
                    } else {
                        settings[keyCtl].Value = (cmb.SelectedItem?.ToString() ?? cmb.Text).ToLower();
                    }
                } else if (valCtl is TextBox tb) {
                    settings[keyCtl].Value = tb.Text.Trim();
                }

                if (keyCtl == "HomeLEDOn") {
                    bool on = settings[keyCtl].Value.ToLower() == "true";
                    foreach (Joycon j in Program.mgr.j) {
                        j.SetHomeLight(on);
                    }
                }

                configFile.Save(ConfigurationSaveMode.Modified);
                ConfigurationManager.RefreshSection("appSettings");
                ReloadAllControllers();
            } catch (Exception ex) {
                AppendTextBox("Error al actualizar configuración: " + ex.Message + "\r\n");
            }
        }

        private void StartCalibrate(object sender, EventArgs e) {
            if (Program.mgr.j.Count == 0) {
                this.console.Text = "Por favor, conecta un solo Switch Pro Controller para calibrar.\r\n";
                return;
            }
            if (Program.mgr.j.Count > 1) {
                this.console.Text = "Por favor, calibra un solo mando a la vez (desconecta los demás).\r\n";
                return;
            }
            this.AutoCalibrate.Enabled = false;
            countDown = new Timer();
            this.count = 4;
            this.CountDown(null, null);
            countDown.Tick += new EventHandler(CountDown);
            countDown.Interval = 1000;
            countDown.Enabled = true;
        }

        private void StartGetData() {
            this.xG.Clear(); this.yG.Clear(); this.zG.Clear();
            this.xA.Clear(); this.yA.Clear(); this.zA.Clear();
            countDown = new Timer();
            this.count = 3;
            this.calibrate = true;
            countDown.Tick += new EventHandler(CalcData);
            countDown.Interval = 1000;
            countDown.Enabled = true;
        }

        private void btn_reassign_open_Click(object sender, EventArgs e) {
            ShowRightPanelTab(1);
        }

        private void CountDown(object sender, EventArgs e) {
            if (this.count == 0) {
                this.console.Text = "Calibrando sensores...\r\n";
                countDown.Stop();
                this.StartGetData();
            } else {
                this.console.Text = "Por favor, mantén el mando completamente plano y quieto sobre la mesa.\r\n";
                this.console.Text += "La calibración iniciará en " + this.count + " segundo(s)...";
                this.count--;
            }
        }
        private void CalcData(object sender, EventArgs e) {
            if (this.count == 0) {
                countDown.Stop();
                this.calibrate = false;
                string serNum = Program.mgr.j.First().serial_number;
                int serIndex = this.findSer(serNum);
                float[] Arr = new float[6] { 0, 0, 0, 0, 0, 0 };
                if (serIndex == -1) {
                    this.caliData.Add(new KeyValuePair<string, float[]>(
                         serNum,
                         Arr
                    ));
                } else {
                    Arr = this.caliData[serIndex].Value;
                }
                Random rnd = new Random();
                Arr[0] = (float)quickselect_median(this.xG, rnd.Next);
                Arr[1] = (float)quickselect_median(this.yG, rnd.Next);
                Arr[2] = (float)quickselect_median(this.zG, rnd.Next);
                Arr[3] = (float)quickselect_median(this.xA, rnd.Next);
                Arr[4] = (float)quickselect_median(this.yA, rnd.Next);
                Arr[5] = (float)quickselect_median(this.zA, rnd.Next) - 4010; //Joycon.cs acc_sen 16384
                this.console.Text += "¡Calibración completada con éxito!\r\n";
                Config.SaveCaliData(this.caliData);
                Program.mgr.j.First().getActiveData();
                this.AutoCalibrate.Enabled = true;
            } else {
                this.count--;
            }
        }
        private double quickselect_median(List<int> l, Func<int, int> pivot_fn) {
            if (l == null || l.Count == 0)
                return 0;
            List<int> sorted = l.OrderBy(x => x).ToList();
            int ll = sorted.Count;
            if (ll % 2 == 1) {
                return sorted[ll / 2];
            } else {
                return 0.5 * (sorted[ll / 2 - 1] + sorted[ll / 2]);
            }
        }

        private void ApplyModernTheme() {
            Color darkBg = Color.FromArgb(26, 27, 32);
            Color cardBg = Color.FromArgb(36, 38, 45);
            Color textLight = Color.FromArgb(235, 235, 240);
            Color textDim = Color.FromArgb(170, 175, 185);
            Color accentBtn = Color.FromArgb(40, 120, 220);

            this.BackColor = darkBg;
            this.ForeColor = textLight;

            conCntrls.BackColor = cardBg;
            conCntrls.ForeColor = textLight;

            groupBox1.BackColor = cardBg;
            groupBox1.ForeColor = textLight;
            rightPanel.BackColor = darkBg;

            panelTabBar.BackColor = Color.FromArgb(20, 21, 25);
            panelSettingsView.BackColor = darkBg;
            panelMappingView.BackColor = darkBg;
            grpXboxLayout.BackColor = cardBg;
            grpXboxLayout.ForeColor = textLight;
            grpMapActions.BackColor = cardBg;
            grpMapActions.ForeColor = textLight;

            console.BackColor = Color.FromArgb(18, 19, 22);
            console.ForeColor = Color.FromArgb(140, 230, 160); // Soft green console text
            console.BorderStyle = BorderStyle.FixedSingle;

            settingsTable.BackColor = cardBg;

            Button[] buttons = new Button[] { btn_reassign_open, btn_open3rdP, AutoCalibrate, btnAutoPair, settingsApply };
            foreach (var btn in buttons) {
                if (btn != null) {
                    btn.BackColor = Color.FromArgb(50, 54, 64);
                    btn.ForeColor = Color.White;
                    btn.FlatStyle = FlatStyle.Flat;
                    btn.FlatAppearance.BorderColor = Color.FromArgb(70, 75, 88);
                }
            }

            if (settingsApply != null) {
                settingsApply.BackColor = accentBtn;
                settingsApply.FlatAppearance.BorderColor = accentBtn;
            }

            passiveScanBox.ForeColor = textLight;
            startInTrayBox.ForeColor = textLight;
            version_lbl.ForeColor = textDim;
            foldLbl.ForeColor = Color.FromArgb(64, 196, 255);
        }

        public float[] activeCaliData(string serNum) {
            for (int i = 0; i < this.caliData.Count; i++) {
                if (this.caliData[i].Key == serNum) {
                    return this.caliData[i].Value;
                }
            }
            return this.caliData[0].Value;
        }

        private int findSer(string serNum) {
            for (int i = 0; i < this.caliData.Count; i++) {
                if (this.caliData[i].Key == serNum) {
                    return i;
                }
            }
            return -1;
        }

        protected override void WndProc(ref Message m) {
            const int WM_DEVICECHANGE = 0x0219;
            const int DBT_DEVNODES_CHANGED = 0x0007;
            const int DBT_DEVICEARRIVAL = 0x8000;
            const int DBT_DEVICEREMOVECOMPLETE = 0x8004;

            if (m.Msg == WM_DEVICECHANGE) {
                if (Program.mgr != null && Environment.TickCount64 - Program.mgr.LastConnectTick < 2000) {
                    base.WndProc(ref m);
                    return;
                }

                int wParam = m.WParam.ToInt32();
                if (wParam == DBT_DEVNODES_CHANGED || wParam == DBT_DEVICEARRIVAL || wParam == DBT_DEVICEREMOVECOMPLETE) {
                    Task.Run(async () => {
                        await Task.Delay(200);
                        Program.mgr?.CheckForNewControllers();
                    });
                }
            }

            base.WndProc(ref m);
        }
    }
}

