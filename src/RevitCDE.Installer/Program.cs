using System;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RevitCDE.Installer
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Permitir modo silencioso si se pasa /silent
            string serverUrl = "https://incl-improvements-lauderdale-stickers.trycloudflare.com";
            bool silent = false;

            foreach (var arg in args)
            {
                if (arg.StartsWith("/url=", StringComparison.OrdinalIgnoreCase))
                {
                    serverUrl = arg.Substring(5).Trim('"', '\'');
                }
                else if (arg.Equals("/silent", StringComparison.OrdinalIgnoreCase))
                {
                    silent = true;
                }
            }

            if (silent)
            {
                var installer = new InstallerLogic(serverUrl);
                var task = installer.InstallAsync(s => { }, p => { });
                task.Wait();
                return;
            }

            Application.Run(new InstallerForm(serverUrl));
        }
    }

    public class InstallerForm : Form
    {
        private TextBox txtServerUrl = null!;
        private TextBox txtRevitPath = null!;
        private ProgressBar progressBar = null!;
        private Label lblStatus = null!;
        private Button btnInstall = null!;
        private Button btnClose = null!;

        public InstallerForm(string defaultServerUrl)
        {
            this.Text = "Instalador de OpenBIM CDE - Autodesk Revit 2024";
            this.Width = 560;
            this.Height = 440;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(24, 24, 27);
            this.ForeColor = Color.FromArgb(244, 244, 245);
            this.Font = new Font("Segoe UI", 9.5f);

            InitializeComponents(defaultServerUrl);
        }

        private void InitializeComponents(string defaultServerUrl)
        {
            // Panel de Cabecera
            Panel headerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 80,
                BackColor = Color.FromArgb(39, 39, 42),
                Padding = new Padding(20, 15, 20, 15)
            };

            Label lblTitle = new Label
            {
                Text = "OpenBIM CDE - Conector Revit 2024",
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                ForeColor = Color.FromArgb(56, 189, 248),
                AutoSize = true,
                Location = new Point(18, 14)
            };

            Label lblSubtitle = new Label
            {
                Text = "Instalador automático para trabajo colaborativo multi-computadora",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Color.FromArgb(161, 161, 170),
                AutoSize = true,
                Location = new Point(20, 42)
            };

            headerPanel.Controls.Add(lblTitle);
            headerPanel.Controls.Add(lblSubtitle);
            this.Controls.Add(headerPanel);

            // Formulario Central
            int top = 95;

            Label lblServer = new Label
            {
                Text = "URL del Servidor CDE (Túnel Cloudflare o Red Local):",
                Location = new Point(24, top),
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(203, 213, 225)
            };
            this.Controls.Add(lblServer);
            top += 22;

            txtServerUrl = new TextBox
            {
                Text = defaultServerUrl,
                Location = new Point(24, top),
                Width = 495,
                Height = 28,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.FromArgb(56, 189, 248),
                BorderStyle = BorderStyle.FixedSingle
            };
            this.Controls.Add(txtServerUrl);
            top += 38;

            Label lblPath = new Label
            {
                Text = "Carpeta de Add-ins de Revit 2024:",
                Location = new Point(24, top),
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(203, 213, 225)
            };
            this.Controls.Add(lblPath);
            top += 22;

            string detectedRevitPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Autodesk", "Revit", "Addins", "2024"
            );

            txtRevitPath = new TextBox
            {
                Text = detectedRevitPath,
                Location = new Point(24, top),
                Width = 495,
                Height = 28,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            this.Controls.Add(txtRevitPath);
            top += 45;

            // Barra de Progreso y Estado
            lblStatus = new Label
            {
                Text = "Listo para iniciar instalación.",
                Location = new Point(24, top),
                Width = 495,
                ForeColor = Color.FromArgb(148, 163, 184),
                Font = new Font("Segoe UI", 8.5f)
            };
            this.Controls.Add(lblStatus);
            top += 22;

            progressBar = new ProgressBar
            {
                Location = new Point(24, top),
                Width = 495,
                Height = 18,
                Style = ProgressBarStyle.Blocks,
                Value = 0
            };
            this.Controls.Add(progressBar);
            top += 35;

            // Botones de acción
            btnInstall = new Button
            {
                Text = "🚀 Instalar Plugin en Revit 2024",
                Location = new Point(140, top),
                Width = 240,
                Height = 38,
                BackColor = Color.FromArgb(37, 99, 235),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnInstall.FlatAppearance.BorderSize = 0;
            btnInstall.Click += async (s, e) => await PerformInstallAsync();
            this.Controls.Add(btnInstall);

            btnClose = new Button
            {
                Text = "Cerrar",
                Location = new Point(390, top),
                Width = 129,
                Height = 38,
                BackColor = Color.FromArgb(39, 39, 42),
                ForeColor = Color.FromArgb(228, 228, 231),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f),
                Cursor = Cursors.Hand
            };
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.Click += (s, e) => this.Close();
            this.Controls.Add(btnClose);
        }

        private async Task PerformInstallAsync()
        {
            string url = txtServerUrl.Text.Trim();
            if (string.IsNullOrEmpty(url))
            {
                MessageBox.Show("Por favor ingresa la URL del Servidor CDE.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            btnInstall.Enabled = false;
            txtServerUrl.Enabled = false;
            txtRevitPath.Enabled = false;

            var logic = new InstallerLogic(url, txtRevitPath.Text.Trim());
            bool success = await logic.InstallAsync(
                msg => {
                    if (InvokeRequired) Invoke(new Action(() => lblStatus.Text = msg));
                    else lblStatus.Text = msg;
                },
                pct => {
                    if (InvokeRequired) Invoke(new Action(() => progressBar.Value = pct));
                    else progressBar.Value = pct;
                }
            );

            if (success)
            {
                lblStatus.Text = "¡Instalación completada exitosamente!";
                lblStatus.ForeColor = Color.FromArgb(52, 211, 153);
                MessageBox.Show(
                    "¡El plugin OpenBIM CDE fue instalado satisfactoriamente!\n\n" +
                    "• Destino: " + txtRevitPath.Text + "\n" +
                    "• Servidor CDE: " + url + "\n\n" +
                    "Ahora abre Autodesk Revit 2024. Encontrarás la pestaña 'Plugins' con el botón 'OpenBIM CDE Hub'.",
                    "Instalación Exitosa",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                this.Close();
            }
            else
            {
                btnInstall.Enabled = true;
                txtServerUrl.Enabled = true;
                txtRevitPath.Enabled = true;
            }
        }
    }

    public class InstallerLogic
    {
        private readonly string _serverUrl;
        private readonly string _revitAddinPath;

        public InstallerLogic(string serverUrl, string? customRevitPath = null)
        {
            _serverUrl = serverUrl.TrimEnd('/');
            _revitAddinPath = !string.IsNullOrEmpty(customRevitPath)
                ? customRevitPath
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Autodesk", "Revit", "Addins", "2024");
        }

        public async Task<bool> InstallAsync(Action<string> statusCallback, Action<int> progressCallback)
        {
            try
            {
                statusCallback?.Invoke("Preparando directorios locales...");
                progressCallback?.Invoke(15);

                string appDataCde = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RevitCDE");
                string bundleDir = Path.Combine(appDataCde, "bundle");

                Directory.CreateDirectory(_revitAddinPath);
                Directory.CreateDirectory(bundleDir);

                // 1. Descargar bundle de actualización desde el CDE Server
                statusCallback?.Invoke("Descargando último paquete de plugin desde el servidor CDE...");
                progressCallback?.Invoke(35);

                string tempZip = Path.Combine(Path.GetTempPath(), $"RevitCDE_Bundle_{Guid.NewGuid():N}.zip");
                string downloadUrl = $"{_serverUrl}/api/updates/bundle.zip";

                using (var client = new WebClient())
                {
                    // Manejar certificados si es necesario y TLS 1.2 / 1.3
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
                    try
                    {
                        await client.DownloadFileTaskAsync(new Uri(downloadUrl), tempZip);
                    }
                    catch (Exception ex)
                    {
                        // Fallback: Si no se pudo descargar desde el servidor, avisar o usar local
                        throw new InvalidOperationException($"No se pudo descargar el paquete desde '{downloadUrl}': {ex.Message}");
                    }
                }

                statusCallback?.Invoke("Extrayendo binarios y dependencias...");
                progressCallback?.Invoke(70);

                if (File.Exists(tempZip))
                {
                    // Descomprimir en bundleDir
                    using (ZipArchive archive = ZipFile.OpenRead(tempZip))
                    {
                        foreach (ZipArchiveEntry entry in archive.Entries)
                        {
                            if (string.IsNullOrEmpty(entry.Name)) continue; // Carpeta
                            string destPath = Path.Combine(bundleDir, entry.FullName);
                            string destDir = Path.GetDirectoryName(destPath);
                            if (!Directory.Exists(destDir)) Directory.CreateDirectory(destDir);
                            entry.ExtractToFile(destPath, overwrite: true);
                        }
                    }
                    try { File.Delete(tempZip); } catch { }
                }

                statusCallback?.Invoke("Registrando archivo .addin en Autodesk Revit 2024...");
                progressCallback?.Invoke(85);

                // Copiar Loader.dll a la carpeta del addin para carga directa
                string loaderSrc = Path.Combine(bundleDir, "RevitCDE.Loader.dll");
                string loaderDst = Path.Combine(_revitAddinPath, "RevitCDE.Loader.dll");
                if (File.Exists(loaderSrc))
                {
                    File.Copy(loaderSrc, loaderDst, overwrite: true);
                }

                // Generar RevitCDE.addin
                string addinContent =
@"<?xml version=""1.0"" encoding=""utf-8""?>
<RevitAddIns>
  <AddIn Type=""Application"">
    <Name>RevitOpenBimCDE</Name>
    <Assembly>" + loaderDst + @"</Assembly>
    <FullClassName>RevitCDE.Loader.CdeHotReloadApplication</FullClassName>
    <AddInId>82D79A2B-3F18-4720-B58A-9A2E73F285D4</AddInId>
    <VendorId>ChristianBIM</VendorId>
    <VendorDescription>OpenBIM Common Data Environment (CDE) with Hot-Reload for Revit 2024</VendorDescription>
  </AddIn>
</RevitAddIns>";

                string addinPath = Path.Combine(_revitAddinPath, "RevitCDE.addin");
                File.WriteAllText(addinPath, addinContent, Encoding.UTF8);

                // Guardar settings.json para que recuerde la URL del servidor
                string settingsPath = Path.Combine(appDataCde, "settings.json");
                string settingsJson = $"{{\"ServerUrl\": \"{_serverUrl}\"}}";
                File.WriteAllText(settingsPath, settingsJson, Encoding.UTF8);

                progressCallback?.Invoke(100);
                statusCallback?.Invoke("¡Instalación exitosa!");
                return true;
            }
            catch (Exception ex)
            {
                statusCallback?.Invoke("Error: " + ex.Message);
                MessageBox.Show("Ocurrió un error durante la instalación:\n\n" + ex.Message, "Error de Instalación", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }
    }
}
