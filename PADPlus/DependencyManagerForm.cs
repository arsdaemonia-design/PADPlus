using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PADPlus {
    public class DependencyManagerForm : Form {
        private const string ViGEmRepoUrl = "https://github.com/nefarius/ViGEmBus/releases";
        private const string HidHideRepoUrl = "https://github.com/nefarius/HidHide/releases";
        private const string DotNetDownloadUrl = "https://dotnet.microsoft.com/en-us/download/dotnet/8.0";

        private const string ViGEmApiUrl = "https://api.github.com/repos/nefarius/ViGEmBus/releases/latest";
        private const string HidHideApiUrl = "https://api.github.com/repos/nefarius/HidHide/releases/latest";

        private static readonly HttpClient Http = CreateHttpClient();

        private readonly Label lblStatus;
        private readonly Button btnInstallViGEm;
        private readonly Button btnInstallHidHide;

        private static HttpClient CreateHttpClient() {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("PADPlus-DependencyManager/1.0");
            return client;
        }

        public DependencyManagerForm() {
            Text = "PAD+ — Gestor de Dependencias y Drivers";
            Size = new Size(560, 420);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(24, 26, 32);
            ForeColor = Color.FromArgb(235, 240, 248);
            Font = new Font("Segoe UI", 9F, FontStyle.Regular);

            var lblTitle = new Label {
                Text = "Dependencias Oficiales de PAD+",
                Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 229, 255),
                Location = new Point(18, 14),
                AutoSize = true
            };
            Controls.Add(lblTitle);

            var lblSub = new Label {
                Text = "Descarga e instala las últimas versiones oficiales directamente desde los repositorios de sus creadores.",
                ForeColor = Color.FromArgb(176, 190, 197),
                Location = new Point(18, 42),
                Size = new Size(510, 32)
            };
            Controls.Add(lblSub);

            bool vigemOk = Program.emClient != null;
            btnInstallViGEm = AddDependencyCard(
                top: 84,
                name: "ViGEmBus Driver (Obligatorio — Nefarius)",
                statusText: vigemOk ? "● Instalado y activo" : "● No detectado (Requerido para Xbox 360 / DS4)",
                statusColor: vigemOk ? Color.FromArgb(70, 210, 100) : Color.FromArgb(240, 80, 80),
                repoUrl: ViGEmRepoUrl,
                buttonText: vigemOk ? "Reinstalar / Actualizar" : "Descargar e Instalar",
                onInstall: () => DownloadAndRunReleaseAsync("ViGEmBus", ViGEmApiUrl, ".exe", ".msi", ViGEmRepoUrl));

            bool hidHideOk = HidHideService.IsInstalled;
            btnInstallHidHide = AddDependencyCard(
                top: 174,
                name: "HidHide Driver (Recomendado — Nefarius)",
                statusText: hidHideOk ? "● Instalado (Anti-Doble Input activo)" : "● No instalado (Opcional, evita doble pulsación)",
                statusColor: hidHideOk ? Color.FromArgb(70, 210, 100) : Color.FromArgb(255, 193, 7),
                repoUrl: HidHideRepoUrl,
                buttonText: hidHideOk ? "Reinstalar / Actualizar" : "Descargar e Instalar",
                onInstall: () => DownloadAndRunReleaseAsync("HidHide", HidHideApiUrl, "x64.exe", ".exe", HidHideRepoUrl));

            AddDependencyCard(
                top: 264,
                name: ".NET 8.0 Desktop Runtime (Microsoft)",
                statusText: $"● Activo ({Environment.Version})",
                statusColor: Color.FromArgb(70, 210, 100),
                repoUrl: DotNetDownloadUrl,
                buttonText: "Abrir web oficial",
                onInstall: () => { OpenUrl(DotNetDownloadUrl); return Task.CompletedTask; });

            lblStatus = new Label {
                Text = "Listo. Si instalas ViGEmBus o HidHide, reinicia PAD+ (o Windows si lo solicita el instalador).",
                ForeColor = Color.FromArgb(160, 175, 190),
                Location = new Point(18, 354),
                Size = new Size(510, 24)
            };
            Controls.Add(lblStatus);
        }

        private Button AddDependencyCard(int top, string name, string statusText, Color statusColor, string repoUrl, string buttonText, Func<Task> onInstall) {
            var panel = new Panel {
                Location = new Point(18, top),
                Size = new Size(508, 78),
                BackColor = Color.FromArgb(32, 35, 43),
                BorderStyle = BorderStyle.FixedSingle
            };

            var lblName = new Label {
                Text = name,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(12, 10),
                AutoSize = true
            };

            var lblSt = new Label {
                Text = statusText,
                ForeColor = statusColor,
                Location = new Point(12, 32),
                AutoSize = true
            };

            var linkRepo = new LinkLabel {
                Text = repoUrl,
                LinkColor = Color.FromArgb(90, 180, 255),
                ActiveLinkColor = Color.FromArgb(0, 229, 255),
                Location = new Point(12, 52),
                AutoSize = true
            };
            linkRepo.LinkClicked += (_, _) => OpenUrl(repoUrl);

            var btn = new Button {
                Text = buttonText,
                Size = new Size(146, 32),
                Location = new Point(348, 22),
                BackColor = Color.FromArgb(37, 99, 235),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += async (_, _) => await onInstall();

            panel.Controls.Add(lblName);
            panel.Controls.Add(lblSt);
            panel.Controls.Add(linkRepo);
            panel.Controls.Add(btn);
            Controls.Add(panel);
            return btn;
        }

        private async Task DownloadAndRunReleaseAsync(string displayName, string apiUrl, string preferredSuffix, string fallbackSuffix, string fallbackPageUrl) {
            SetBusy(true, $"Consultando último release oficial de {displayName} en GitHub...");
            try {
                string json = await Http.GetStringAsync(apiUrl);
                using var doc = JsonDocument.Parse(json);
                string downloadUrl = null;
                string fileName = null;

                if (doc.RootElement.TryGetProperty("assets", out var assets)) {
                    foreach (var asset in assets.EnumerateArray()) {
                        string name = asset.GetProperty("name").GetString() ?? "";
                        string url = asset.GetProperty("browser_download_url").GetString();
                        if (name.EndsWith(preferredSuffix, StringComparison.OrdinalIgnoreCase)) {
                            downloadUrl = url;
                            fileName = name;
                            break;
                        }
                        if (downloadUrl == null && name.EndsWith(fallbackSuffix, StringComparison.OrdinalIgnoreCase)) {
                            downloadUrl = url;
                            fileName = name;
                        }
                    }
                }

                if (string.IsNullOrEmpty(downloadUrl)) {
                    SetBusy(false, $"No se encontró instalador automático para {displayName}. Abriendo página oficial...");
                    OpenUrl(fallbackPageUrl);
                    return;
                }

                string tempDir = Path.Combine(Path.GetTempPath(), "PADPlus_Deps");
                Directory.CreateDirectory(tempDir);
                string targetPath = Path.Combine(tempDir, fileName);

                SetBusy(true, $"Descargando {fileName}...");
                byte[] bytes = await Http.GetByteArrayAsync(downloadUrl);
                await File.WriteAllBytesAsync(targetPath, bytes);

                SetBusy(true, $"Ejecutando instalador {fileName}...");
                Process.Start(new ProcessStartInfo(targetPath) { UseShellExecute = true });
                SetBusy(false, $"Instalador de {displayName} iniciado. Reinicia PAD+ al terminar.");
            } catch (Exception ex) {
                string localFallback = FindLocalDriverFallback(displayName);
                if (!string.IsNullOrEmpty(localFallback)) {
                    SetBusy(false, $"Sin conexión ({ex.Message}). Usando instalador local incluido: {Path.GetFileName(localFallback)}");
                    Process.Start(new ProcessStartInfo(localFallback) { UseShellExecute = true });
                } else {
                    SetBusy(false, $"No se pudo descargar {displayName} ({ex.Message}). Abriendo repo oficial...");
                    OpenUrl(fallbackPageUrl);
                }
            }
        }

        private static string FindLocalDriverFallback(string displayName) {
            string driversDir = Path.Combine(AppContext.BaseDirectory, "Drivers");
            if (!Directory.Exists(driversDir)) return null;
            string pattern = displayName.IndexOf("HidHide", StringComparison.OrdinalIgnoreCase) >= 0 ? "HidHide*.exe" : "ViGEmBus*x64.*";
            foreach (var file in Directory.GetFiles(driversDir, pattern)) {
                return file;
            }
            return null;
        }

        private void SetBusy(bool busy, string message) {
            if (IsDisposed) return;
            btnInstallViGEm.Enabled = !busy;
            btnInstallHidHide.Enabled = !busy;
            lblStatus.Text = message;
        }

        private static void OpenUrl(string url) {
            try {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            } catch { }
        }
    }
}
