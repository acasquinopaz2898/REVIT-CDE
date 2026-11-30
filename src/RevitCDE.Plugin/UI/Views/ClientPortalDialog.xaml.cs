using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Microsoft.Win32;
using RevitCDE.Core.DTOs;
using RevitCDE.Core.Models;
using RevitCDE.Plugin.Services;

namespace RevitCDE.Plugin.UI.Views
{
    public partial class ClientPortalDialog : Window
    {
        private readonly CdeApiClient _apiClient;
        private readonly ProjectSummaryDto _project;
        private readonly UIApplication _uiApp;
        private readonly RevitExternalEventDispatcher _dispatcher;
        private ClientPortalPublicInfoDto _portalInfo;
        private List<CdeIssueDto> _allIssues = new List<CdeIssueDto>();

        public ClientPortalDialog(
            CdeApiClient apiClient,
            ProjectSummaryDto project,
            UIApplication uiApp,
            RevitExternalEventDispatcher dispatcher)
        {
            InitializeComponent();
            _apiClient = apiClient;
            _project = project;
            _uiApp = uiApp;
            _dispatcher = dispatcher;

            TxtHeaderProject.Text = $"Portal Cliente — {_project.Name} ({_project.Code})";
            TxtClientUrl.Text = $"{_apiClient.BaseUrl}/client.html?projectId={Uri.EscapeDataString(_project.Id)}";

            Loaded += async (s, e) =>
            {
                await LoadPortalConfigAsync();
                await LoadIssuesAsync();
                await LoadUsersAsync();
            };
        }

        private async Task LoadPortalConfigAsync()
        {
            try
            {
                TxtStatus.Text = "Cargando configuración del Portal Cliente...";
                _portalInfo = await _apiClient.GetClientPortalConfigAsync(_project.Id);
                BindPortalInfo(_portalInfo);
                TxtStatus.Text = "Configuración cargada.";
            }
            catch (Exception ex)
            {
                TxtStatus.Text = $"Error al cargar configuración: {ex.Message}";
            }
        }

        private void BindPortalInfo(ClientPortalPublicInfoDto info)
        {
            if (info == null) return;
            if (!string.IsNullOrWhiteSpace(info.Slug))
            {
                TxtClientUrl.Text = $"{_apiClient.BaseUrl}/p/{Uri.EscapeDataString(info.Slug)}";
            }
            ChkEnabled.IsChecked = info.Enabled;
            TxtWelcomeTitle.Text = info.WelcomeTitle ?? _project.Name;
            TxtSubtitle.Text = info.Subtitle ?? "Revisión Interactiva de Avance BIM 3D";
            TxtPwdStatus.Text = info.RequiresPassword
                ? "Estado: 🔒 Protegido con contraseña"
                : "Estado: 🔓 Sin contraseña (acceso libre con enlace)";
            TxtPwdStatus.Foreground = info.RequiresPassword
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36));

            ApplyThemeSwatches(info.Theme);

            if (info.HasLogo && !string.IsNullOrEmpty(info.LogoUrl))
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(_apiClient.BaseUrl + info.LogoUrl, UriKind.Absolute);
                    bmp.EndInit();
                    ImgLogoPreview.Source = bmp;
                    ImgLogoPreview.Visibility = System.Windows.Visibility.Visible;
                    TxtNoLogo.Visibility = System.Windows.Visibility.Collapsed;
                }
                catch { }
            }
            else
            {
                ImgLogoPreview.Source = null;
                ImgLogoPreview.Visibility = System.Windows.Visibility.Collapsed;
                TxtNoLogo.Visibility = System.Windows.Visibility.Visible;
            }
        }

        private void ApplyThemeSwatches(BrandingPalette theme)
        {
            theme = theme ?? new BrandingPalette();
            SwatchPrimary.Background = ParseBrush(theme.PrimaryColor, "#2563EB");
            SwatchSecondary.Background = ParseBrush(theme.SecondaryColor, "#0EA5E9");
            SwatchAccent.Background = ParseBrush(theme.AccentColor, "#38BDF8");
            SwatchSurface.Background = ParseBrush(theme.SurfaceDark, "#0B1120");
            TxtPaletteInfo.Text = theme.IsCustomFromLogo
                ? $"Paleta extraída del logo ({theme.PrimaryColor} / {theme.SecondaryColor})"
                : "Plantilla arquitectónica por defecto activa";
        }

        private static SolidColorBrush ParseBrush(string hex, string fallback)
        {
            try
            {
                return (SolidColorBrush)new BrushConverter().ConvertFromString(string.IsNullOrWhiteSpace(hex) ? fallback : hex);
            }
            catch
            {
                return (SolidColorBrush)new BrushConverter().ConvertFromString(fallback);
            }
        }

        private async Task LoadIssuesAsync()
        {
            try
            {
                _allIssues = await _apiClient.GetProjectIssuesAsync(_project.Id);
                ApplyIssuesFilter();
                TxtStatus.Text = $"{_allIssues.Count} incidencia(s) sincronizadas.";
            }
            catch (Exception ex)
            {
                TxtStatus.Text = $"Error al cargar incidencias: {ex.Message}";
            }
        }

        private void ApplyIssuesFilter()
        {
            if (ChkOnlyMyIssues != null && ChkOnlyMyIssues.IsChecked == true)
            {
                string me = Environment.UserName ?? string.Empty;
                LstIssues.ItemsSource = _allIssues.FindAll(i =>
                    (!string.IsNullOrEmpty(i.CreatedBy) && i.CreatedBy.IndexOf(me, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (!string.IsNullOrEmpty(i.AssignedTo) && i.AssignedTo.IndexOf(me, StringComparison.OrdinalIgnoreCase) >= 0));
            }
            else
            {
                LstIssues.ItemsSource = _allIssues;
            }
        }

        private void ChkOnlyMyIssues_Changed(object sender, RoutedEventArgs e) => ApplyIssuesFilter();

        private void LstIssues_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            var sel = LstIssues.SelectedItem as CdeIssueDto;
            if (sel == null)
            {
                TxtIssueDetailTitle.Text = "Selecciona una incidencia";
                TxtIssueDetailMeta.Text = string.Empty;
                TxtIssueDetailDesc.Text = string.Empty;
                ImgIssueSnapshot.Source = null;
                return;
            }

            TxtIssueDetailTitle.Text = $"#{sel.Number} · {sel.Title}";
            TxtIssueDetailMeta.Text = $"Estado: {sel.Status} | Prioridad: {sel.Priority}\nNivel: {sel.Location} | Asignado: {sel.AssignedTo}\nRevit ID: {sel.LinkedElementId}";
            TxtIssueDetailDesc.Text = sel.Description ?? string.Empty;

            if (sel.HasSnapshot && !string.IsNullOrWhiteSpace(sel.SnapshotUrl))
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(_apiClient.BaseUrl + sel.SnapshotUrl, UriKind.Absolute);
                    bmp.EndInit();
                    ImgIssueSnapshot.Source = bmp;
                }
                catch { ImgIssueSnapshot.Source = null; }
            }
            else
            {
                ImgIssueSnapshot.Source = null;
            }
        }

        private async Task LoadUsersAsync()
        {
            try
            {
                var users = await _apiClient.GetProjectUsersAsync(_project.Id);
                LstUsers.ItemsSource = users;
            }
            catch { }
        }

        private async void BtnSaveConfig_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                TxtStatus.Text = "Guardando configuración de acceso...";
                string newTitle = TxtWelcomeTitle.Text.Trim();
                if (!string.IsNullOrWhiteSpace(newTitle) && !string.Equals(newTitle, _project.Name, StringComparison.Ordinal))
                {
                    await _apiClient.RenameProjectAsync(_project.Id, newTitle);
                    _project.Name = newTitle;
                    TxtHeaderProject.Text = $"Portal Cliente — {_project.Name} ({_project.Code})";
                }

                var req = new UpdateClientPortalConfigRequest
                {
                    Enabled = ChkEnabled.IsChecked == true,
                    NewPassword = PwdNewPassword.Password ?? string.Empty,
                    ClearPassword = false,
                    ClientWelcomeTitle = newTitle,
                    ClientSubtitle = TxtSubtitle.Text.Trim(),
                    AllowClientIssues = true,
                    AllowClientBcfExport = true
                };

                _portalInfo = await _apiClient.UpdateClientPortalConfigAsync(_project.Id, req);
                PwdNewPassword.Clear();
                BindPortalInfo(_portalInfo);
                TxtStatus.Text = "¡Configuración y contraseña guardadas exitosamente!";
                MessageBox.Show("Configuración del Portal Cliente actualizada correctamente.", "Portal Cliente", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                TxtStatus.Text = $"Error: {ex.Message}";
                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void BtnClearPassword_Click(object sender, RoutedEventArgs e)
        {
            var confirm = MessageBox.Show("¿Quitar la contraseña de acceso para este proyecto?", "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                var req = new UpdateClientPortalConfigRequest
                {
                    Enabled = ChkEnabled.IsChecked == true,
                    ClearPassword = true,
                    ClientWelcomeTitle = TxtWelcomeTitle.Text.Trim(),
                    ClientSubtitle = TxtSubtitle.Text.Trim(),
                    AllowClientIssues = true,
                    AllowClientBcfExport = true
                };
                _portalInfo = await _apiClient.UpdateClientPortalConfigAsync(_project.Id, req);
                BindPortalInfo(_portalInfo);
                TxtStatus.Text = "Contraseña eliminada.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void BtnUploadLogo_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Seleccionar Imagen Corporativa / Logo",
                Filter = "Imágenes (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp"
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                TxtStatus.Text = "Analizando colores corporativos y subiendo logo...";
                var extractedPalette = BrandingPaletteExtractor.ExtractFromImageFile(dlg.FileName);
                _portalInfo = await _apiClient.UploadCorporateLogoAsync(_project.Id, dlg.FileName, extractedPalette);
                BindPortalInfo(_portalInfo);
                TxtStatus.Text = $"Logo subido y paleta corporativa aplicada ({extractedPalette.PrimaryColor}).";
            }
            catch (Exception ex)
            {
                TxtStatus.Text = $"Error al subir logo: {ex.Message}";
                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void BtnResetLogo_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                TxtStatus.Text = "Restaurando plantilla por defecto...";
                _portalInfo = await _apiClient.DeleteCorporateLogoAsync(_project.Id);
                BindPortalInfo(_portalInfo);
                TxtStatus.Text = "Plantilla por defecto restaurada.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnCopyLink_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(TxtClientUrl.Text);
                TxtStatus.Text = "Enlace copiado al portapapeles.";
            }
            catch { }
        }

        private void BtnOpenPortal_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = TxtClientUrl.Text, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error al abrir navegador", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void BtnRefreshIssues_Click(object sender, RoutedEventArgs e)
        {
            await LoadIssuesAsync();
        }

        private async void BtnImportBcf_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Importar Incidencias desde archivo BCF 2.0 / 2.1",
                Filter = "Archivos BCF (*.bcf;*.bcfzip)|*.bcf;*.bcfzip"
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                TxtStatus.Text = "Importando archivo BCF al proyecto...";
                var res = await _apiClient.ImportProjectBcfAsync(_project.Id, dlg.FileName, Environment.UserName);
                await LoadIssuesAsync();
                TxtStatus.Text = res.Message;
                MessageBox.Show(res.Message, "Importación BCF Exitosa", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                TxtStatus.Text = $"Error al importar BCF: {ex.Message}";
                MessageBox.Show(ex.Message, "Error BCF", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void BtnSyncSectionBoxActive_Click(object sender, RoutedEventArgs e)
        {
            await ExecuteNavigationAsync(preferActiveView: true);
        }

        private async void BtnOpenIssueViewInRevit_Click(object sender, RoutedEventArgs e)
        {
            await ExecuteNavigationAsync(preferActiveView: false);
        }

        private async void LstIssues_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            await ExecuteNavigationAsync(preferActiveView: true);
        }

        private async Task ExecuteNavigationAsync(bool preferActiveView)
        {
            var selected = LstIssues.SelectedItem as CdeIssueDto;
            if (selected == null)
            {
                MessageBox.Show("Selecciona una incidencia de la lista.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string resultMsg = string.Empty;
            Action<UIApplication> navAction = app =>
            {
                resultMsg = RevitBcfViewNavigator.NavigateToIssueInRevit(app, selected, preferActiveView: preferActiveView);
            };

            try
            {
                TxtStatus.Text = $"Sincronizando Section Box de Incidencia #{selected.Number}...";
                if (_dispatcher != null)
                {
                    bool ok = await _dispatcher.RunAsync(navAction, timeoutMs: 15000);
                    if (!ok)
                    {
                        // Fallback de ejecución directa en el contexto UI activo
                        try { navAction(_uiApp); } catch { }
                    }
                }
                else
                {
                    navAction(_uiApp);
                }
                TxtStatus.Text = string.IsNullOrWhiteSpace(resultMsg) ? $"Section Box aplicado para Incidencia #{selected.Number}." : resultMsg;
            }
            catch (Exception ex)
            {
                TxtStatus.Text = $"Error al sincronizar: {ex.Message}";
                MessageBox.Show("No se pudo sincronizar el Section Box en Revit:\n\n" + ex.Message, "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BtnRemediateWithAi_Click(object sender, RoutedEventArgs e)
        {
            var selected = LstIssues.SelectedItem as CdeIssueDto;
            if (selected == null)
            {
                MessageBox.Show("Selecciona primero la incidencia que deseas subsanar con Antigravity.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var (_, briefPath) = AntigravityBridgeService.BuildAndCopyRemediationBrief(
                _apiClient.BaseUrl, _project, selected, Environment.UserName);

            TxtStatus.Text = $"Brief IA copiado al portapapeles para Incidencia #{selected.Number}.";
            MessageBox.Show(
                $"¡Brief de subsanación para Incidencia #{selected.Number} copiado al portapapeles!\n\n" +
                $"• Archivo guardado: {briefPath}\n" +
                $"• Protocolo incluido: Antigravity primero analizará el modelo en Revit (vía rvt-mcp), te explicará qué entendió y ESPERARÁ TU OK antes de modificar nada.\n" +
                $"• Tras tu aprobación, ejecutará el cambio y dejará el comentario automático en el CDE.\n\n" +
                $"Solo ve al chat de Antigravity y presiona Ctrl + V.",
                "Listo para Subsanar con Antigravity (IA)",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private async void BtnAddQuickComment_Click(object sender, RoutedEventArgs e)
        {
            var selected = LstIssues.SelectedItem as CdeIssueDto;
            string txt = TxtQuickComment.Text.Trim();
            if (selected == null || string.IsNullOrWhiteSpace(txt)) return;

            try
            {
                await _apiClient.AddIssueCommentAsync(_project.Id, selected.Id, Environment.UserName, txt);
                TxtQuickComment.Clear();
                await LoadIssuesAsync();
                TxtStatus.Text = $"Comentario publicado en Incidencia #{selected.Number}.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void BtnSaveUser_Click(object sender, RoutedEventArgs e)
        {
            string username = TxtUserUsername.Text.Trim();
            if (string.IsNullOrWhiteSpace(username))
            {
                MessageBox.Show("Ingresa un nombre de usuario.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                string role = (CmbUserRole.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "Cliente";
                await _apiClient.UpsertProjectUserAsync(_project.Id, new CreateProjectUserRequest
                {
                    Username = username,
                    DisplayName = TxtUserDisplayName.Text.Trim(),
                    Role = role,
                    Password = PwdUserPassword.Password ?? string.Empty
                });
                TxtUserUsername.Clear();
                TxtUserDisplayName.Clear();
                PwdUserPassword.Clear();
                await LoadUsersAsync();
                await LoadPortalConfigAsync();
                TxtStatus.Text = $"Usuario '{username}' guardado.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error al guardar usuario", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void BtnDeleteUser_Click(object sender, RoutedEventArgs e)
        {
            var sel = LstUsers.SelectedItem as ProjectUserDto;
            if (sel == null) return;
            if (MessageBox.Show($"¿Eliminar el acceso del usuario '{sel.Username}'?", "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            try
            {
                await _apiClient.DeleteProjectUserAsync(_project.Id, sel.Id);
                await LoadUsersAsync();
                await LoadPortalConfigAsync();
                TxtStatus.Text = $"Usuario '{sel.Username}' eliminado.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void BtnExportBcf_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Title = "Exportar Incidencias en formato estándar BCF 2.1",
                Filter = "BCF 2.1 (*.bcf)|*.bcf|BCF Zip (*.bcfzip)|*.bcfzip",
                FileName = $"{_project.Code}_Incidencias_{DateTime.Now:yyyyMMdd}.bcf"
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                TxtStatus.Text = "Generando y descargando archivo BCF 2.1...";
                await _apiClient.DownloadProjectBcfAsync(_project.Id, dlg.FileName);
                TxtStatus.Text = $"BCF exportado en: {dlg.FileName}";
                MessageBox.Show($"Incidencias exportadas exitosamente en formato estándar buildingSMART BCF 2.1:\n\n{dlg.FileName}",
                    "Exportación BCF Completada", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                TxtStatus.Text = $"Error al exportar BCF: {ex.Message}";
                MessageBox.Show(ex.Message, "Error BCF", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }
}
