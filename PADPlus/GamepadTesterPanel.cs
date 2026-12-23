using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using PADPlus.Controller;

namespace PADPlus {
    public class GamepadTesterPanel : Panel {
        private sealed class TesterCanvas : Control {
            public Joycon.TesterSnapshot? Snapshot { get; set; }

            public TesterCanvas() {
                DoubleBuffered = true;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Color.FromArgb(20, 22, 28);
            }

            protected override void OnPaint(PaintEventArgs e) {
                base.OnPaint(e);
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(BackColor);

                if (Snapshot == null) {
                    using var font = new Font("Segoe UI", 9.5F, FontStyle.Regular);
                    using var brush = new SolidBrush(Color.FromArgb(140, 150, 165));
                    var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("Conecta un mando para probar sticks,\nbotones, gatillos y drift en tiempo real.", font, brush, ClientRectangle, fmt);
                    return;
                }

                var snap = Snapshot.Value;
                int w = Width;
                int stickSize = Math.Clamp((w - 60) / 2, 100, 140);
                int topY = 12;

                // Sticks
                int leftX = Math.Max(16, (w / 2 - stickSize) / 2);
                int rightX = w / 2 + Math.Max(8, (w / 2 - stickSize) / 2);
                DrawStick(g, new Rectangle(leftX, topY, stickSize, stickSize), "Stick Izq (L)", snap.RawLX, snap.RawLY, snap.OutLX, snap.OutLY, snap.Dz1Frac, true, snap.XInput.thumb_stick_left);
                DrawStick(g, new Rectangle(rightX, topY, stickSize, stickSize), "Stick Der (R)", snap.RawRX, snap.RawRY, snap.OutRX, snap.OutRY, snap.Dz2Frac, snap.HasSecondStick, snap.XInput.thumb_stick_right);

                int y = topY + stickSize + 36;

                // Triggers
                int barW = Math.Max(80, (w - 48) / 2);
                DrawTriggerBar(g, new Rectangle(16, y, barW, 18), "LT / ZL", snap.XInput.trigger_left);
                DrawTriggerBar(g, new Rectangle(w - 16 - barW, y, barW, 18), "RT / ZR", snap.XInput.trigger_right);
                y += 30;

                // Shoulder & System Buttons
                int pillW = Math.Max(48, (w - 44) / 5);
                int px = 16;
                DrawPill(g, new Rectangle(px, y, pillW, 24), "LB", snap.XInput.shoulder_left); px += pillW + 3;
                DrawPill(g, new Rectangle(px, y, pillW, 24), "Back", snap.XInput.back); px += pillW + 3;
                DrawPill(g, new Rectangle(px, y, pillW, 24), "Home", snap.XInput.guide); px += pillW + 3;
                DrawPill(g, new Rectangle(px, y, pillW, 24), "Start", snap.XInput.start); px += pillW + 3;
                DrawPill(g, new Rectangle(px, y, pillW, 24), "RB", snap.XInput.shoulder_right);
                y += 32;

                // D-Pad + Face Buttons
                DrawDpad(g, 24, y, snap.XInput);
                DrawFaceButtons(g, w - 118, y, snap.XInput);
                y += 76;

                // Gyro Bars
                if (snap.HasGyro) {
                    using var lblFont = new Font("Segoe UI", 7.8F, FontStyle.Bold);
                    using var lblBrush = new SolidBrush(Color.FromArgb(160, 175, 195));
                    g.DrawString("Giroscopio (deg/s)", lblFont, lblBrush, 16, y);
                    y += 16;
                    DrawGyroBar(g, new Rectangle(16, y, w - 32, 12), "X", snap.GyroX, 250f); y += 17;
                    DrawGyroBar(g, new Rectangle(16, y, w - 32, 12), "Y", snap.GyroY, 250f); y += 17;
                    DrawGyroBar(g, new Rectangle(16, y, w - 32, 12), "Z", snap.GyroZ, 250f);
                }
            }

            private static void DrawStick(Graphics g, Rectangle rect, string label, float rawX, float rawY, float outX, float outY, float dzFrac, bool active, bool pressed) {
                float cx = rect.X + rect.Width / 2f;
                float cy = rect.Y + rect.Height / 2f;
                float r = rect.Width / 2f - 4f;

                using var bgBrush = new SolidBrush(active ? Color.FromArgb(28, 32, 42) : Color.FromArgb(24, 25, 30));
                using var borderPen = new Pen(pressed ? Color.FromArgb(0, 230, 118) : Color.FromArgb(70, 80, 98), pressed ? 2.5f : 1.5f);
                g.FillEllipse(bgBrush, cx - r, cy - r, r * 2, r * 2);
                g.DrawEllipse(borderPen, cx - r, cy - r, r * 2, r * 2);

                // Crosshair
                using var axisPen = new Pen(Color.FromArgb(46, 52, 66), 1f);
                g.DrawLine(axisPen, cx - r, cy, cx + r, cy);
                g.DrawLine(axisPen, cx, cy - r, cx, cy + r);

                // Deadzone circle
                if (active && dzFrac > 0.005f) {
                    float dzR = Math.Clamp(dzFrac, 0f, 0.5f) * r;
                    using var dzBrush = new SolidBrush(Color.FromArgb(48, 255, 193, 7));
                    using var dzPen = new Pen(Color.FromArgb(180, 255, 193, 7), 1f) { DashStyle = DashStyle.Dash };
                    g.FillEllipse(dzBrush, cx - dzR, cy - dzR, dzR * 2, dzR * 2);
                    g.DrawEllipse(dzPen, cx - dzR, cy - dzR, dzR * 2, dzR * 2);
                }

                if (active) {
                    // Raw dot (amber/gray — shows drift!)
                    float rawPx = cx + Math.Clamp(rawX, -1f, 1f) * r;
                    float rawPy = cy - Math.Clamp(rawY, -1f, 1f) * r;
                    using var rawBrush = new SolidBrush(Color.FromArgb(180, 255, 152, 0));
                    g.FillEllipse(rawBrush, rawPx - 4, rawPy - 4, 8, 8);

                    // Filtered XInput output dot (cyan/neon green)
                    float outPx = cx + Math.Clamp(outX, -1f, 1f) * r;
                    float outPy = cy - Math.Clamp(outY, -1f, 1f) * r;
                    using var outBrush = new SolidBrush(Color.FromArgb(0, 229, 255));
                    g.FillEllipse(outBrush, outPx - 5, outPy - 5, 10, 10);
                }

                using var font = new Font("Segoe UI", 7.5F, FontStyle.Regular);
                using var txtBrush = new SolidBrush(active ? Color.FromArgb(200, 210, 225) : Color.FromArgb(100, 110, 125));
                var fmt = new StringFormat { Alignment = StringAlignment.Center };
                g.DrawString(label, font, txtBrush, cx, rect.Bottom + 2, fmt);
                string coords = active ? $"Out: {outX:+0.00;-0.00;0.00}, {outY:+0.00;-0.00;0.00}" : "N/A";
                g.DrawString(coords, font, txtBrush, cx, rect.Bottom + 15, fmt);
            }

            private static void DrawTriggerBar(Graphics g, Rectangle rect, string label, byte value) {
                using var bg = new SolidBrush(Color.FromArgb(30, 34, 44));
                using var border = new Pen(Color.FromArgb(62, 70, 86), 1f);
                g.FillRectangle(bg, rect);
                int fillW = (int)(rect.Width * (value / 255f));
                if (fillW > 0) {
                    using var fill = new SolidBrush(Color.FromArgb(0, 229, 255));
                    g.FillRectangle(fill, rect.X, rect.Y, fillW, rect.Height);
                }
                g.DrawRectangle(border, rect);
                using var font = new Font("Segoe UI", 7.5F, FontStyle.Bold);
                using var txt = new SolidBrush(Color.White);
                var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString($"{label}: {value}", font, txt, rect, fmt);
            }

            private static void DrawPill(Graphics g, Rectangle rect, string text, bool active) {
                using var bg = new SolidBrush(active ? Color.FromArgb(0, 230, 118) : Color.FromArgb(34, 38, 48));
                using var border = new Pen(active ? Color.FromArgb(120, 255, 190) : Color.FromArgb(64, 72, 88), 1f);
                using var txt = new SolidBrush(active ? Color.FromArgb(15, 20, 25) : Color.FromArgb(200, 210, 225));
                using var font = new Font("Segoe UI", 7.5F, FontStyle.Bold);
                g.FillRectangle(bg, rect);
                g.DrawRectangle(border, rect);
                var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(text, font, txt, rect, fmt);
            }

            private static void DrawDpad(Graphics g, int x, int y, OutputControllerXbox360InputState s) {
                DrawPill(g, new Rectangle(x + 28, y, 28, 22), "▲", s.dpad_up);
                DrawPill(g, new Rectangle(x, y + 23, 28, 22), "◄", s.dpad_left);
                DrawPill(g, new Rectangle(x + 56, y + 23, 28, 22), "►", s.dpad_right);
                DrawPill(g, new Rectangle(x + 28, y + 46, 28, 22), "▼", s.dpad_down);
            }

            private static void DrawFaceButtons(Graphics g, int x, int y, OutputControllerXbox360InputState s) {
                DrawPill(g, new Rectangle(x + 28, y, 28, 22), "Y", s.y);
                DrawPill(g, new Rectangle(x, y + 23, 28, 22), "X", s.x);
                DrawPill(g, new Rectangle(x + 56, y + 23, 28, 22), "B", s.b);
                DrawPill(g, new Rectangle(x + 28, y + 46, 28, 22), "A", s.a);
            }

            private static void DrawGyroBar(Graphics g, Rectangle rect, string axis, float value, float maxRange) {
                using var bg = new SolidBrush(Color.FromArgb(30, 34, 44));
                g.FillRectangle(bg, rect);
                int midX = rect.X + rect.Width / 2;
                float norm = Math.Clamp(value / maxRange, -1f, 1f);
                int len = (int)(Math.Abs(norm) * (rect.Width / 2f));
                if (len > 0) {
                    using var fill = new SolidBrush(Color.FromArgb(64, 196, 255));
                    g.FillRectangle(fill, norm >= 0 ? midX : midX - len, rect.Y + 1, len, rect.Height - 2);
                }
                using var midPen = new Pen(Color.FromArgb(90, 100, 120), 1f);
                g.DrawLine(midPen, midX, rect.Y, midX, rect.Bottom);
                using var font = new Font("Segoe UI", 7F, FontStyle.Regular);
                using var txt = new SolidBrush(Color.FromArgb(210, 220, 235));
                g.DrawString($"{axis}: {value:+0.0;-0.0;0.0}", font, txt, rect.X + 4, rect.Y - 1);
            }
        }

        private readonly ComboBox cboController;
        private readonly TesterCanvas canvas;
        private readonly TrackBar trkDz1;
        private readonly TrackBar trkDz2;
        private readonly Label lblDz1Val;
        private readonly Label lblDz2Val;
        private readonly Button btnSaveDz;
        private readonly Button btnResetDz;
        private readonly Timer refreshTimer;
        private readonly List<Joycon> listedControllers = new();
        private bool updatingSliders;

        public GamepadTesterPanel() {
            Dock = DockStyle.Fill;
            BackColor = Color.FromArgb(26, 27, 32);
            Padding = new Padding(8);

            var topPanel = new Panel {
                Dock = DockStyle.Top,
                Height = 34,
                BackColor = Color.Transparent
            };

            var topTable = new TableLayoutPanel {
                Dock = DockStyle.Fill,
                RowCount = 1,
                ColumnCount = 2,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            topTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58F));
            topTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            topTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var lblSel = new Label {
                Text = "Mando:",
                ForeColor = Color.FromArgb(210, 220, 235),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = Padding.Empty
            };

            cboController = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(30, 32, 38),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 3, 2, 3)
            };
            cboController.SelectedIndexChanged += (_, _) => LoadSelectedDeadzones();

            topTable.Controls.Add(lblSel, 0, 0);
            topTable.Controls.Add(cboController, 1, 0);
            topPanel.Controls.Add(topTable);

            var bottomPanel = new GroupBox {
                Text = "Calibrador de Drift (Zona Muerta en Vivo)",
                Dock = DockStyle.Bottom,
                Height = 138,
                ForeColor = Color.FromArgb(220, 228, 240),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                BackColor = Color.FromArgb(26, 27, 32)
            };

            var bottomTable = new TableLayoutPanel {
                Dock = DockStyle.Fill,
                Padding = new Padding(6, 2, 6, 4),
                Margin = Padding.Empty,
                ColumnCount = 3,
                RowCount = 4
            };
            bottomTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56F));
            bottomTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            bottomTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82F));
            bottomTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 20F));
            bottomTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            bottomTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            bottomTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));

            var lblLegend = new Label {
                Text = "● Naranja: lectura cruda (drift)   ● Cian: salida XInput   ◌ Amarillo: zona muerta",
                ForeColor = Color.FromArgb(165, 178, 196),
                Font = new Font("Segoe UI", 7.2F, FontStyle.Regular),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = Padding.Empty
            };

            var lblDz1 = new Label {
                Text = "Stick L:",
                ForeColor = Color.FromArgb(210, 220, 235),
                Font = new Font("Segoe UI", 8F, FontStyle.Regular),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = Padding.Empty
            };
            trkDz1 = new TrackBar {
                Minimum = 0,
                Maximum = 700,
                TickFrequency = 50,
                SmallChange = 10,
                LargeChange = 50,
                Value = 200,
                AutoSize = false,
                TickStyle = TickStyle.None,
                Height = 24,
                Dock = DockStyle.Fill,
                Margin = new Padding(2, 2, 4, 2),
                BackColor = Color.FromArgb(26, 27, 32)
            };
            lblDz1Val = new Label {
                Text = "200 (10%)",
                ForeColor = Color.FromArgb(255, 202, 40),
                Font = new Font("Segoe UI", 7.8F, FontStyle.Bold),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                Margin = Padding.Empty
            };

            var lblDz2 = new Label {
                Text = "Stick R:",
                ForeColor = Color.FromArgb(210, 220, 235),
                Font = new Font("Segoe UI", 8F, FontStyle.Regular),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = Padding.Empty
            };
            trkDz2 = new TrackBar {
                Minimum = 0,
                Maximum = 700,
                TickFrequency = 50,
                SmallChange = 10,
                LargeChange = 50,
                Value = 200,
                AutoSize = false,
                TickStyle = TickStyle.None,
                Height = 24,
                Dock = DockStyle.Fill,
                Margin = new Padding(2, 2, 4, 2),
                BackColor = Color.FromArgb(26, 27, 32)
            };
            lblDz2Val = new Label {
                Text = "200 (10%)",
                ForeColor = Color.FromArgb(255, 202, 40),
                Font = new Font("Segoe UI", 7.8F, FontStyle.Bold),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                Margin = Padding.Empty
            };

            var btnRow = new FlowLayoutPanel {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };

            btnSaveDz = new Button {
                Text = "💾 Guardar en Perfil",
                Size = new Size(146, 26),
                Margin = new Padding(0, 3, 8, 0),
                BackColor = Color.FromArgb(40, 120, 220),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSaveDz.FlatAppearance.BorderSize = 0;

            btnResetDz = new Button {
                Text = "Restablecer Fábrica",
                Size = new Size(140, 26),
                Margin = new Padding(0, 3, 0, 0),
                BackColor = Color.FromArgb(55, 60, 72),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8F, FontStyle.Regular),
                Cursor = Cursors.Hand
            };
            btnResetDz.FlatAppearance.BorderSize = 0;

            trkDz1.ValueChanged += (_, _) => OnSliderChanged(save: false);
            trkDz2.ValueChanged += (_, _) => OnSliderChanged(save: false);
            btnSaveDz.Click += (_, _) => OnSliderChanged(save: true);
            btnResetDz.Click += (_, _) => ResetDeadzones();

            btnRow.Controls.Add(btnSaveDz);
            btnRow.Controls.Add(btnResetDz);

            bottomTable.Controls.Add(lblLegend, 0, 0);
            bottomTable.SetColumnSpan(lblLegend, 3);
            bottomTable.Controls.Add(lblDz1, 0, 1);
            bottomTable.Controls.Add(trkDz1, 1, 1);
            bottomTable.Controls.Add(lblDz1Val, 2, 1);
            bottomTable.Controls.Add(lblDz2, 0, 2);
            bottomTable.Controls.Add(trkDz2, 1, 2);
            bottomTable.Controls.Add(lblDz2Val, 2, 2);
            bottomTable.Controls.Add(btnRow, 0, 3);
            bottomTable.SetColumnSpan(btnRow, 3);

            bottomPanel.Controls.Add(bottomTable);

            canvas = new TesterCanvas {
                Dock = DockStyle.Fill
            };

            Controls.Add(canvas);
            Controls.Add(topPanel);
            Controls.Add(bottomPanel);

            refreshTimer = new Timer { Interval = 33 }; // ~30 FPS
            refreshTimer.Tick += (_, _) => TickRefresh();
            VisibleChanged += (_, _) => {
                refreshTimer.Enabled = Visible;
                if (Visible) {
                    SyncControllerList();
                    TickRefresh();
                }
            };
        }

        private Joycon GetSelectedController() {
            int idx = cboController.SelectedIndex;
            if (idx >= 0 && idx < listedControllers.Count) return listedControllers[idx];
            return null;
        }

        private void SyncControllerList() {
            var current = GetSelectedController();
            var mgrList = Program.mgr?.j;
            var active = new List<Joycon>();
            if (mgrList != null) {
                foreach (var jc in mgrList) {
                    if (jc == null || jc.state <= Joycon.state_.DROPPED) continue;
                    // Avoid duplicate entries for the secondary Joy-Con in a joined pair
                    if (!jc.isPro && jc.other != null && jc.other != jc && !jc.isLeft) continue;
                    active.Add(jc);
                }
            }

            bool changed = active.Count != listedControllers.Count;
            if (!changed) {
                for (int i = 0; i < active.Count; i++) {
                    if (!ReferenceEquals(active[i], listedControllers[i])) { changed = true; break; }
                }
            }

            if (changed) {
                listedControllers.Clear();
                listedControllers.AddRange(active);
                cboController.Items.Clear();
                int selIdx = -1;
                for (int i = 0; i < listedControllers.Count; i++) {
                    cboController.Items.Add(listedControllers[i].GetDisplayName());
                    if (ReferenceEquals(listedControllers[i], current)) selIdx = i;
                }
                if (cboController.Items.Count > 0) {
                    cboController.SelectedIndex = selIdx >= 0 ? selIdx : 0;
                } else {
                    LoadSelectedDeadzones();
                }
            } else {
                for (int i = 0; i < listedControllers.Count; i++) {
                    string name = listedControllers[i].GetDisplayName();
                    if (!string.Equals(cboController.Items[i]?.ToString(), name, StringComparison.Ordinal)) {
                        cboController.Items[i] = name;
                    }
                }
            }
        }

        private void LoadSelectedDeadzones() {
            var jc = GetSelectedController();
            bool hasJc = jc != null;
            trkDz1.Enabled = hasJc;
            trkDz2.Enabled = hasJc && (jc.isPro || (jc.other != null && jc.other != jc));
            btnSaveDz.Enabled = hasJc;
            btnResetDz.Enabled = hasJc;

            updatingSliders = true;
            try {
                if (hasJc) {
                    var snap = jc.GetTesterSnapshot();
                    trkDz1.Value = Math.Clamp(snap.Dz1, trkDz1.Minimum, trkDz1.Maximum);
                    trkDz2.Value = Math.Clamp(snap.Dz2, trkDz2.Minimum, trkDz2.Maximum);
                } else {
                    trkDz1.Value = 200;
                    trkDz2.Value = 200;
                }
                UpdateDeadzoneLabels();
            } finally {
                updatingSliders = false;
            }
        }

        private void UpdateDeadzoneLabels() {
            lblDz1Val.Text = $"{trkDz1.Value} ({trkDz1.Value * 100 / 1920}%)";
            lblDz2Val.Text = $"{trkDz2.Value} ({trkDz2.Value * 100 / 1920}%)";
        }

        private void OnSliderChanged(bool save) {
            if (updatingSliders) return;
            UpdateDeadzoneLabels();
            var jc = GetSelectedController();
            if (jc == null) return;
            jc.SetDeadzoneLive((ushort)trkDz1.Value, (ushort)trkDz2.Value, save);
            if (save) {
                jc.form?.AppendTextBox($"Zona muerta guardada en perfil ({jc.GetDisplayName()}): L={trkDz1.Value}, R={trkDz2.Value}.\r\n");
            }
        }

        private void ResetDeadzones() {
            var jc = GetSelectedController();
            if (jc == null) return;
            ushort f1, f2;
            if (!jc.isPro && jc.other != null && jc.other != jc) {
                Joycon leftJc = jc.isLeft ? jc : jc.other;
                Joycon rightJc = jc.isLeft ? jc.other : jc;
                f1 = leftJc.FactoryDeadzone1;
                f2 = rightJc.FactoryDeadzone1;
                ControllerProfileService.SetDeadzones(leftJc, null, null);
                ControllerProfileService.SetDeadzones(rightJc, null, null);
                leftJc.SetDeadzoneLive(f1, leftJc.FactoryDeadzone2, false);
                rightJc.SetDeadzoneLive(f2, rightJc.FactoryDeadzone2, false);
            } else {
                f1 = jc.FactoryDeadzone1;
                f2 = jc.FactoryDeadzone2;
                ControllerProfileService.SetDeadzones(jc, null, null);
                jc.SetDeadzoneLive(f1, f2, false);
            }
            LoadSelectedDeadzones();
            jc.form?.AppendTextBox($"Zona muerta restablecida de fábrica ({jc.GetDisplayName()}): L={f1}, R={f2}.\r\n");
        }

        private void TickRefresh() {
            SyncControllerList();
            var jc = GetSelectedController();
            canvas.Snapshot = jc?.GetTesterSnapshot();
            canvas.Invalidate();
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                refreshTimer?.Stop();
                refreshTimer?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
