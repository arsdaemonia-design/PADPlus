using System;
using System.Collections.Generic;
using System.Configuration;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PADPlus {
    public class ControllerMappingPanel : Panel {
        private sealed class ButtonNode {
            public Joycon.Button Button { get; init; }
            public string Label { get; init; }
            public bool IsRound { get; init; }
            public RectangleF RelBounds { get; init; }
            public Rectangle Bounds { get; set; }
        }

        private sealed class MappingCanvas : Control {
            private readonly List<ButtonNode> nodes = new();
            public Joycon.Button? HoveredButton { get; private set; }
            public Joycon.Button? ArmedButton { get; set; }
            public Dictionary<string, string> ActiveMap { get; set; }
            public bool[] PhysicalState { get; set; }

            public event Action<Joycon.Button, MouseButtons, Point> NodeClicked;
            public event Action<Joycon.Button?> HoverChanged;

            public MappingCanvas() {
                DoubleBuffered = true;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Color.FromArgb(20, 22, 28);
                Cursor = Cursors.Default;

                // Normalized coordinates inside a 420 x 240 virtual controller canvas
                nodes.AddRange(new[] {
                    // Triggers & Bumpers
                    new ButtonNode { Button = Joycon.Button.SHOULDER_2, Label = "ZL", RelBounds = new(56, 12, 66, 22) },
                    new ButtonNode { Button = Joycon.Button.SHOULDER_1, Label = "L", RelBounds = new(56, 38, 66, 20) },
                    new ButtonNode { Button = Joycon.Button.SHOULDER2_1, Label = "R", RelBounds = new(298, 38, 66, 20) },
                    new ButtonNode { Button = Joycon.Button.SHOULDER2_2, Label = "ZR", RelBounds = new(298, 12, 66, 22) },

                    // Left Stick (L3) & D-Pad
                    new ButtonNode { Button = Joycon.Button.STICK, Label = "L3", IsRound = true, RelBounds = new(74, 80, 44, 44) },
                    new ButtonNode { Button = Joycon.Button.DPAD_UP, Label = "▲", RelBounds = new(126, 134, 24, 22) },
                    new ButtonNode { Button = Joycon.Button.DPAD_LEFT, Label = "◄", RelBounds = new(101, 157, 24, 22) },
                    new ButtonNode { Button = Joycon.Button.DPAD_RIGHT, Label = "►", RelBounds = new(151, 157, 24, 22) },
                    new ButtonNode { Button = Joycon.Button.DPAD_DOWN, Label = "▼", RelBounds = new(126, 180, 24, 22) },

                    // Center System Buttons
                    new ButtonNode { Button = Joycon.Button.MINUS, Label = "−", IsRound = true, RelBounds = new(156, 86, 26, 22) },
                    new ButtonNode { Button = Joycon.Button.CAPTURE, Label = "Cap", RelBounds = new(162, 114, 34, 20) },
                    new ButtonNode { Button = Joycon.Button.HOME, Label = "Home", IsRound = true, RelBounds = new(192, 84, 36, 30) },
                    new ButtonNode { Button = Joycon.Button.CHAT, Label = "Chat", RelBounds = new(224, 114, 34, 20) },
                    new ButtonNode { Button = Joycon.Button.PLUS, Label = "+", IsRound = true, RelBounds = new(238, 86, 26, 22) },

                    // Right Face Buttons (Switch Layout: X top, Y left, A right, B bottom)
                    new ButtonNode { Button = Joycon.Button.X, Label = "X", IsRound = true, RelBounds = new(308, 72, 28, 28) },
                    new ButtonNode { Button = Joycon.Button.Y, Label = "Y", IsRound = true, RelBounds = new(280, 98, 28, 28) },
                    new ButtonNode { Button = Joycon.Button.A, Label = "A", IsRound = true, RelBounds = new(336, 98, 28, 28) },
                    new ButtonNode { Button = Joycon.Button.B, Label = "B", IsRound = true, RelBounds = new(308, 124, 28, 28) },

                    // Right Stick (R3)
                    new ButtonNode { Button = Joycon.Button.STICK2, Label = "R3", IsRound = true, RelBounds = new(244, 142, 44, 44) },

                    // Extra Joy-Con / Switch 2 Rear Paddles
                    new ButtonNode { Button = Joycon.Button.SL, Label = "SL", RelBounds = new(16, 210, 44, 22) },
                    new ButtonNode { Button = Joycon.Button.SR, Label = "SR", RelBounds = new(66, 210, 44, 22) },
                    new ButtonNode { Button = Joycon.Button.GL, Label = "GL", RelBounds = new(310, 210, 44, 22) },
                    new ButtonNode { Button = Joycon.Button.GR, Label = "GR", RelBounds = new(360, 210, 44, 22) }
                });
            }

            private void UpdateNodeBounds() {
                const float refW = 420f;
                const float refH = 240f;
                float scale = Math.Min((Width - 12f) / refW, (Height - 10f) / refH);
                if (scale <= 0.1f) scale = 0.1f;
                float offsetX = (Width - refW * scale) / 2f;
                float offsetY = (Height - refH * scale) / 2f;

                foreach (var node in nodes) {
                    node.Bounds = new Rectangle(
                        (int)Math.Round(offsetX + node.RelBounds.X * scale),
                        (int)Math.Round(offsetY + node.RelBounds.Y * scale),
                        Math.Max(14, (int)Math.Round(node.RelBounds.Width * scale)),
                        Math.Max(14, (int)Math.Round(node.RelBounds.Height * scale))
                    );
                }
            }

            private ButtonNode HitTest(Point pt) {
                foreach (var node in nodes) {
                    if (node.Bounds.Contains(pt)) return node;
                }
                return null;
            }

            protected override void OnMouseMove(MouseEventArgs e) {
                base.OnMouseMove(e);
                var hit = HitTest(e.Location);
                Joycon.Button? next = hit?.Button;
                Cursor = hit != null ? Cursors.Hand : Cursors.Default;
                if (next != HoveredButton) {
                    HoveredButton = next;
                    HoverChanged?.Invoke(next);
                    Invalidate();
                }
            }

            protected override void OnMouseLeave(EventArgs e) {
                base.OnMouseLeave(e);
                if (HoveredButton != null) {
                    HoveredButton = null;
                    HoverChanged?.Invoke(null);
                    Invalidate();
                }
            }

            protected override void OnMouseDown(MouseEventArgs e) {
                base.OnMouseDown(e);
                var hit = HitTest(e.Location);
                if (hit != null) {
                    NodeClicked?.Invoke(hit.Button, e.Button, e.Location);
                }
            }

            protected override void OnPaint(PaintEventArgs e) {
                base.OnPaint(e);
                UpdateNodeBounds();

                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(BackColor);

                const float refW = 420f;
                const float refH = 240f;
                float scale = Math.Min((Width - 12f) / refW, (Height - 10f) / refH);
                if (scale <= 0.1f) return;
                float ox = (Width - refW * scale) / 2f;
                float oy = (Height - refH * scale) / 2f;

                // Stylized controller body silhouette
                RectangleF body = new RectangleF(ox + 34 * scale, oy + 58 * scale, 352 * scale, 146 * scale);
                using (var bodyPath = CreateRoundedRect(body, 42 * scale)) {
                    using var bodyBrush = new SolidBrush(Color.FromArgb(30, 33, 42));
                    using var bodyPen = new Pen(Color.FromArgb(62, 70, 88), 1.6f);
                    g.FillPath(bodyBrush, bodyPath);
                    g.DrawPath(bodyPen, bodyPath);
                }

                // Draw button nodes
                using var font = new Font("Segoe UI", Math.Max(6.5f, 7.6f * scale), FontStyle.Bold);
                using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

                foreach (var node in nodes) {
                    bool isPhysPressed = PhysicalState != null && (int)node.Button < PhysicalState.Length && PhysicalState[(int)node.Button];
                    bool isArmed = ArmedButton == node.Button;
                    bool isHovered = HoveredButton == node.Button;
                    bool hasOverride = ActiveMap != null && ActiveMap.ContainsKey(node.Button.ToString());

                    Color fill = isArmed
                        ? Color.FromArgb(255, 179, 0)
                        : isPhysPressed
                            ? Color.FromArgb(0, 230, 118)
                            : isHovered
                                ? Color.FromArgb(56, 66, 86)
                                : Color.FromArgb(40, 44, 56);

                    Color border = isArmed
                        ? Color.FromArgb(255, 224, 130)
                        : hasOverride
                            ? Color.FromArgb(0, 229, 255)
                            : isPhysPressed
                                ? Color.FromArgb(185, 246, 202)
                                : Color.FromArgb(84, 94, 114);

                    Color textColor = (isArmed || isPhysPressed) ? Color.FromArgb(16, 20, 26) : Color.White;

                    float borderW = (isArmed || hasOverride || isHovered) ? 2f : 1.2f;
                    using var brush = new SolidBrush(fill);
                    using var pen = new Pen(border, borderW);
                    using var txtBrush = new SolidBrush(textColor);

                    if (node.IsRound) {
                        g.FillEllipse(brush, node.Bounds);
                        g.DrawEllipse(pen, node.Bounds);
                    } else {
                        using var path = CreateRoundedRect(node.Bounds, 5f * scale);
                        g.FillPath(brush, path);
                        g.DrawPath(pen, path);
                    }

                    g.DrawString(node.Label, font, txtBrush, node.Bounds, fmt);

                    // Small cyan dot indicating custom mapping override
                    if (hasOverride && !isArmed) {
                        using var dotBrush = new SolidBrush(Color.FromArgb(0, 229, 255));
                        g.FillEllipse(dotBrush, node.Bounds.Right - 6, node.Bounds.Top + 1, 5, 5);
                    }
                }
            }

            private static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius) {
                float d = Math.Max(2f, Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height)));
                var path = new GraphicsPath();
                path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
                path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
                path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
                path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                return path;
            }
        }

        private readonly ComboBox cboProfile;
        private readonly CheckBox chkSwapAB;
        private readonly CheckBox chkSwapXY;
        private readonly Button btnReset;
        private readonly MappingCanvas canvas;
        private readonly Label lblStatus;
        private readonly Button btnShake;
        private readonly Button btnResetMouse;
        private readonly Button btnActiveGyro;
        private readonly Timer refreshTimer;
        private readonly ContextMenuStrip nodeMenu;
        private readonly List<(string Key, string Label, Joycon Controller)> profileEntries = new();

        private bool updatingControls;
        private Joycon.Button? armedNodeButton;
        private string armedSpecialKey;
        private Joycon.Button menuTargetButton;
        private string menuTargetSpecialKey;

        public event Action<string, bool> GlobalSwapChanged;

        public ControllerMappingPanel() {
            Dock = DockStyle.Fill;
            BackColor = Color.FromArgb(26, 27, 32);
            Padding = new Padding(6);

            // Top bar: Profile selector + SwapAB / SwapXY + Reset
            var topPanel = new Panel {
                Dock = DockStyle.Top,
                Height = 66,
                BackColor = Color.FromArgb(22, 24, 30),
                Padding = new Padding(4, 2, 4, 2)
            };

            var topTable = new TableLayoutPanel {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 2,
                Margin = Padding.Empty,
                Padding = new Padding(4, 2, 4, 2)
            };
            topTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 50F));
            topTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            topTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76F));
            topTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            topTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));

            var lblProfile = new Label {
                Text = "Perfil:",
                ForeColor = Color.FromArgb(210, 220, 235),
                Font = new Font("Segoe UI", 8.25F, FontStyle.Bold),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = Padding.Empty
            };

            cboProfile = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(34, 37, 46),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Dock = DockStyle.Fill,
                Margin = new Padding(2, 3, 6, 3)
            };
            cboProfile.SelectedIndexChanged += (_, _) => LoadSelectedProfile();

            btnReset = new Button {
                Text = "↺ Reset",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 3, 0, 3),
                BackColor = Color.FromArgb(58, 62, 74),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 7.8F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnReset.FlatAppearance.BorderSize = 0;
            btnReset.Click += (_, _) => ResetSelectedMappings();

            var swapRow = new FlowLayoutPanel {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };

            chkSwapAB = new CheckBox {
                Text = "Invertir A ↔ B",
                ForeColor = Color.FromArgb(230, 235, 245),
                Font = new Font("Segoe UI", 8F, FontStyle.Regular),
                AutoSize = true,
                Margin = new Padding(2, 3, 16, 0)
            };
            chkSwapAB.CheckedChanged += (_, _) => OnSwapChanged(isAB: true);

            chkSwapXY = new CheckBox {
                Text = "Invertir X ↔ Y",
                ForeColor = Color.FromArgb(230, 235, 245),
                Font = new Font("Segoe UI", 8F, FontStyle.Regular),
                AutoSize = true,
                Margin = new Padding(0, 3, 0, 0)
            };
            chkSwapXY.CheckedChanged += (_, _) => OnSwapChanged(isAB: false);

            swapRow.Controls.Add(chkSwapAB);
            swapRow.Controls.Add(chkSwapXY);

            topTable.Controls.Add(lblProfile, 0, 0);
            topTable.Controls.Add(cboProfile, 1, 0);
            topTable.Controls.Add(btnReset, 2, 0);
            topTable.Controls.Add(swapRow, 0, 1);
            topTable.SetColumnSpan(swapRow, 3);

            topPanel.Controls.Add(topTable);

            // Status bar between canvas and special actions
            lblStatus = new Label {
                Dock = DockStyle.Bottom,
                Height = 32,
                BackColor = Color.FromArgb(22, 24, 30),
                ForeColor = Color.FromArgb(180, 195, 214),
                Font = new Font("Segoe UI", 7.8F, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleCenter,
                Text = "Clic izq: capturar botón/tecla/clic  •  Clic der: menú rápido  •  Rueda: restablecer"
            };

            // Bottom bar: Special actions (Shake, Reset Mouse, Active Gyro)
            var bottomPanel = new GroupBox {
                Text = "Acciones Especiales (Global)",
                Dock = DockStyle.Bottom,
                Height = 62,
                ForeColor = Color.FromArgb(215, 224, 238),
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                BackColor = Color.FromArgb(26, 27, 32)
            };

            var tblSpecial = new TableLayoutPanel {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Padding = new Padding(2, 0, 2, 2)
            };
            tblSpecial.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
            tblSpecial.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
            tblSpecial.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));

            btnShake = CreateSpecialActionButton("Sacudir", "shake");
            btnResetMouse = CreateSpecialActionButton("Centrar Ratón", "reset_mouse");
            btnActiveGyro = CreateSpecialActionButton("Giroscopio", "active_gyro");

            tblSpecial.Controls.Add(btnShake, 0, 0);
            tblSpecial.Controls.Add(btnResetMouse, 1, 0);
            tblSpecial.Controls.Add(btnActiveGyro, 2, 0);
            bottomPanel.Controls.Add(tblSpecial);

            // Interactive 2D canvas
            canvas = new MappingCanvas {
                Dock = DockStyle.Fill
            };
            canvas.HoverChanged += UpdateHoverStatus;
            canvas.NodeClicked += OnCanvasNodeClicked;

            nodeMenu = new ContextMenuStrip {
                BackColor = Color.FromArgb(30, 33, 42),
                ForeColor = Color.White,
                ShowImageMargin = false
            };

            Controls.Add(canvas);
            Controls.Add(lblStatus);
            Controls.Add(bottomPanel);
            Controls.Add(topPanel);

            refreshTimer = new Timer { Interval = 33 };
            refreshTimer.Tick += (_, _) => TickRefresh();

            VisibleChanged += (_, _) => {
                refreshTimer.Enabled = Visible;
                if (Visible) {
                    SyncProfiles();
                    LoadSelectedProfile();
                    RefreshSpecialButtons();
                    TickRefresh();
                } else if (armedNodeButton != null || armedSpecialKey != null) {
                    MainForm.CancelMappingCapture();
                }
            };
        }

        private Button CreateSpecialActionButton(string title, string configKey) {
            var btn = new Button {
                Dock = DockStyle.Fill,
                Margin = new Padding(2),
                BackColor = Color.FromArgb(38, 42, 52),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 7.3F, FontStyle.Regular),
                Cursor = Cursors.Hand,
                Tag = configKey
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(65, 72, 88);
            btn.MouseDown += (_, e) => {
                if (e.Button == MouseButtons.Left) {
                    ArmSpecialActionCapture(configKey, title, btn);
                } else if (e.Button == MouseButtons.Middle) {
                    MainForm.CancelMappingCapture();
                    Config.SetValue(configKey, Config.GetDefaultValue(configKey));
                    Config.Save();
                    RefreshSpecialButtons();
                } else if (e.Button == MouseButtons.Right) {
                    ShowSpecialContextMenu(configKey, btn);
                }
            };
            return btn;
        }

        private string SelectedProfileKey =>
            (cboProfile.SelectedIndex >= 0 && cboProfile.SelectedIndex < profileEntries.Count)
                ? profileEntries[cboProfile.SelectedIndex].Key
                : ControllerProfileService.GlobalProfileKey;

        private Joycon SelectedController =>
            (cboProfile.SelectedIndex >= 0 && cboProfile.SelectedIndex < profileEntries.Count)
                ? profileEntries[cboProfile.SelectedIndex].Controller
                : null;

        public void SyncExternalSwap(string key, bool isChecked) {
            if (SelectedProfileKey != ControllerProfileService.GlobalProfileKey) return;
            updatingControls = true;
            try {
                if (key == "SwapAB") chkSwapAB.Checked = isChecked;
                else if (key == "SwapXY") chkSwapXY.Checked = isChecked;
            } finally {
                updatingControls = false;
            }
        }

        public void OnCaptureCancelled() {
            if (IsDisposed) return;
            Action resetUi = () => {
                armedNodeButton = null;
                armedSpecialKey = null;
                canvas.ArmedButton = null;
                canvas.Invalidate();
                RefreshSpecialButtons();
                lblStatus.ForeColor = Color.FromArgb(180, 195, 214);
                lblStatus.Text = "Captura cancelada. Clic izq: capturar  •  Clic der: menú rápido  •  Rueda: restablecer";
            };
            if (InvokeRequired) BeginInvoke(resetUi);
            else resetUi();
        }

        private void SyncProfiles() {
            string currentKey = SelectedProfileKey;
            var entries = new List<(string Key, string Label, Joycon Controller)> {
                (ControllerProfileService.GlobalProfileKey, "🌐 Global (Todos los mandos)", null)
            };

            var mgrList = Program.mgr?.j;
            if (mgrList != null) {
                foreach (var jc in mgrList) {
                    if (jc == null || jc.state <= Joycon.state_.DROPPED) continue;
                    string key = ControllerProfileService.GetProfileKey(jc);
                    if (string.IsNullOrEmpty(key)) continue;
                    if (entries.Exists(e => string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase))) continue;
                    entries.Add((key, jc.GetDisplayName(), jc));
                }
            }

            bool changed = entries.Count != profileEntries.Count;
            if (!changed) {
                for (int i = 0; i < entries.Count; i++) {
                    if (entries[i].Key != profileEntries[i].Key || entries[i].Label != profileEntries[i].Label) {
                        changed = true;
                        break;
                    }
                }
            }

            if (changed) {
                profileEntries.Clear();
                profileEntries.AddRange(entries);
                updatingControls = true;
                try {
                    cboProfile.Items.Clear();
                    int selIdx = 0;
                    for (int i = 0; i < profileEntries.Count; i++) {
                        cboProfile.Items.Add(profileEntries[i].Label);
                        if (string.Equals(profileEntries[i].Key, currentKey, StringComparison.OrdinalIgnoreCase)) {
                            selIdx = i;
                        }
                    }
                    cboProfile.SelectedIndex = selIdx;
                } finally {
                    updatingControls = false;
                }
            }
        }

        private void LoadSelectedProfile() {
            updatingControls = true;
            try {
                string key = SelectedProfileKey;
                bool globalAB = string.Equals(ConfigurationManager.AppSettings["SwapAB"], "true", StringComparison.OrdinalIgnoreCase);
                bool globalXY = string.Equals(ConfigurationManager.AppSettings["SwapXY"], "true", StringComparison.OrdinalIgnoreCase);
                var profile = ControllerProfileService.GetProfileByKey(key);

                if (key == ControllerProfileService.GlobalProfileKey) {
                    chkSwapAB.Checked = globalAB;
                    chkSwapXY.Checked = globalXY;
                } else {
                    chkSwapAB.Checked = profile?.SwapAB ?? globalAB;
                    chkSwapXY.Checked = profile?.SwapXY ?? globalXY;
                }

                canvas.ActiveMap = profile?.ButtonMap;
                canvas.Invalidate();
            } finally {
                updatingControls = false;
            }
        }

        private void OnSwapChanged(bool isAB) {
            if (updatingControls) return;
            string key = SelectedProfileKey;
            bool val = isAB ? chkSwapAB.Checked : chkSwapXY.Checked;

            if (key == ControllerProfileService.GlobalProfileKey) {
                GlobalSwapChanged?.Invoke(isAB ? "SwapAB" : "SwapXY", val);
            } else {
                if (isAB) ControllerProfileService.SetSwapABByKey(key, val);
                else ControllerProfileService.SetSwapXYByKey(key, val);
                ReloadActiveControllers();
            }
        }

        private void ResetSelectedMappings() {
            MainForm.CancelMappingCapture();
            string key = SelectedProfileKey;
            ControllerProfileService.ClearButtonMappings(key);
            ReloadActiveControllers();
            LoadSelectedProfile();
            lblStatus.ForeColor = Color.FromArgb(0, 230, 118);
            lblStatus.Text = "Mapeos personalizados restablecidos para este perfil.";
        }

        private void OnCanvasNodeClicked(Joycon.Button btn, MouseButtons mouseBtn, Point loc) {
            if (mouseBtn == MouseButtons.Left) {
                ArmButtonCapture(btn);
            } else if (mouseBtn == MouseButtons.Middle) {
                MainForm.CancelMappingCapture();
                ControllerProfileService.SetButtonMapping(SelectedProfileKey, btn.ToString(), "default");
                ReloadActiveControllers();
                LoadSelectedProfile();
                UpdateHoverStatus(btn);
            } else if (mouseBtn == MouseButtons.Right) {
                ShowNodeContextMenu(btn, loc);
            }
        }

        private void ArmButtonCapture(Joycon.Button btn) {
            armedSpecialKey = null;
            armedNodeButton = btn;
            canvas.ArmedButton = btn;
            canvas.Invalidate();
            RefreshSpecialButtons();

            string btnName = MainForm.GetMappingButtonName((int)btn);
            lblStatus.ForeColor = Color.FromArgb(255, 193, 7);
            lblStatus.Text = $"Esperando entrada para [{btnName}]... Presiona botón, tecla o clic (Esc cancelar)";

            MainForm.ArmCustomMappingCapture(spec => {
                ControllerProfileService.SetButtonMapping(SelectedProfileKey, btn.ToString(), spec);
                armedNodeButton = null;
                canvas.ArmedButton = null;
                ReloadActiveControllers();
                LoadSelectedProfile();
                lblStatus.ForeColor = Color.FromArgb(0, 230, 118);
                lblStatus.Text = $"{btnName} → {MainForm.FormatMappingSpec(spec)}";
            });
        }

        private void ArmSpecialActionCapture(string configKey, string title, Button btn) {
            armedNodeButton = null;
            armedSpecialKey = configKey;
            canvas.ArmedButton = null;
            canvas.Invalidate();
            RefreshSpecialButtons();
            btn.BackColor = Color.FromArgb(160, 110, 0);
            btn.Text = $"{title}\nEsperando...";

            lblStatus.ForeColor = Color.FromArgb(255, 193, 7);
            lblStatus.Text = $"Esperando entrada para [{title}]... Presiona botón, tecla o clic (Esc cancelar)";

            MainForm.ArmCustomMappingCapture(spec => {
                armedSpecialKey = null;
                Config.SetValue(configKey, spec);
                Config.Save();
                RefreshSpecialButtons();
                lblStatus.ForeColor = Color.FromArgb(0, 230, 118);
                lblStatus.Text = $"{title} → {MainForm.FormatMappingSpec(spec)}";
            });
        }

        private void ShowNodeContextMenu(Joycon.Button btn, Point loc) {
            menuTargetButton = btn;
            menuTargetSpecialKey = null;
            nodeMenu.Items.Clear();

            var itemCapture = new ToolStripMenuItem("Capturar tecla / clic / botón...");
            itemCapture.Click += (_, _) => ArmButtonCapture(menuTargetButton);
            nodeMenu.Items.Add(itemCapture);

            var itemDefault = new ToolStripMenuItem("Por defecto (Restablecer)");
            itemDefault.Click += (_, _) => {
                ControllerProfileService.SetButtonMapping(SelectedProfileKey, menuTargetButton.ToString(), "default");
                ReloadActiveControllers();
                LoadSelectedProfile();
                UpdateHoverStatus(menuTargetButton);
            };
            nodeMenu.Items.Add(itemDefault);

            var itemDisable = new ToolStripMenuItem("Desactivar botón");
            itemDisable.Click += (_, _) => {
                ControllerProfileService.SetButtonMapping(SelectedProfileKey, menuTargetButton.ToString(), "none");
                ReloadActiveControllers();
                LoadSelectedProfile();
                UpdateHoverStatus(menuTargetButton);
            };
            nodeMenu.Items.Add(itemDisable);

            nodeMenu.Items.Add(new ToolStripSeparator());
            foreach (Joycon.Button b in Enum.GetValues(typeof(Joycon.Button))) {
                var target = b;
                var item = new ToolStripMenuItem(MainForm.GetMappingButtonName((int)target));
                item.Click += (_, _) => {
                    ControllerProfileService.SetButtonMapping(SelectedProfileKey, menuTargetButton.ToString(), "joy_" + (int)target);
                    ReloadActiveControllers();
                    LoadSelectedProfile();
                    UpdateHoverStatus(menuTargetButton);
                };
                nodeMenu.Items.Add(item);
            }

            nodeMenu.Show(canvas, loc);
        }

        private void ShowSpecialContextMenu(string configKey, Button btn) {
            menuTargetSpecialKey = configKey;
            nodeMenu.Items.Clear();

            var itemDefault = new ToolStripMenuItem("Por defecto / Desactivar");
            itemDefault.Click += (_, _) => {
                Config.SetValue(menuTargetSpecialKey, Config.GetDefaultValue(menuTargetSpecialKey));
                Config.Save();
                RefreshSpecialButtons();
            };
            nodeMenu.Items.Add(itemDefault);

            var itemNone = new ToolStripMenuItem("Ninguno (Desactivado)");
            itemNone.Click += (_, _) => {
                Config.SetValue(menuTargetSpecialKey, "0");
                Config.Save();
                RefreshSpecialButtons();
            };
            nodeMenu.Items.Add(itemNone);

            nodeMenu.Items.Add(new ToolStripSeparator());
            foreach (Joycon.Button b in Enum.GetValues(typeof(Joycon.Button))) {
                var target = b;
                var item = new ToolStripMenuItem(MainForm.GetMappingButtonName((int)target));
                item.Click += (_, _) => {
                    Config.SetValue(menuTargetSpecialKey, "joy_" + (int)target);
                    Config.Save();
                    RefreshSpecialButtons();
                };
                nodeMenu.Items.Add(item);
            }

            nodeMenu.Show(btn, new Point(0, btn.Height));
        }

        private void UpdateHoverStatus(Joycon.Button? btn) {
            if (armedNodeButton != null || armedSpecialKey != null) return;
            if (btn == null) {
                lblStatus.ForeColor = Color.FromArgb(180, 195, 214);
                lblStatus.Text = "Clic izq: capturar botón/tecla/clic  •  Clic der: menú rápido  •  Rueda: restablecer";
                return;
            }

            string name = MainForm.GetMappingButtonName((int)btn.Value);
            string target = "Por defecto";
            if (canvas.ActiveMap != null && canvas.ActiveMap.TryGetValue(btn.Value.ToString(), out var spec)) {
                target = MainForm.FormatMappingSpec(spec);
            }
            lblStatus.ForeColor = Color.FromArgb(0, 229, 255);
            lblStatus.Text = $"{name} → {target}";
        }

        private void RefreshSpecialButtons() {
            void UpdateBtn(Button b, string title, string key) {
                if (armedSpecialKey == key) return;
                b.BackColor = Color.FromArgb(38, 42, 52);
                string val = Config.Value(key);
                b.Text = $"{title}\n{MainForm.FormatMappingSpec(val)}";
            }
            UpdateBtn(btnShake, "Sacudir", "shake");
            UpdateBtn(btnResetMouse, "Centrar Ratón", "reset_mouse");
            UpdateBtn(btnActiveGyro, "Giroscopio", "active_gyro");
        }

        private static void ReloadActiveControllers() {
            var mgrList = Program.mgr?.j;
            if (mgrList == null) return;
            foreach (var jc in mgrList) {
                jc?.ApplyControllerProfile();
            }
        }

        private void TickRefresh() {
            SyncProfiles();
            Joycon live = SelectedController;
            if (live == null) {
                var mgrList = Program.mgr?.j;
                if (mgrList != null) {
                    foreach (var jc in mgrList) {
                        if (jc != null && jc.state > Joycon.state_.DROPPED) { live = jc; break; }
                    }
                }
            }

            canvas.PhysicalState = live?.GetPhysicalButtonsSnapshot();
            canvas.Invalidate();
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                refreshTimer?.Stop();
                refreshTimer?.Dispose();
                nodeMenu?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
