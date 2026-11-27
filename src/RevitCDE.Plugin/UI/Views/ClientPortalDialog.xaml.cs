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
                var list = await _apiClient.GetProjectIssuesAsync(_project.Id);
                LstIssues.ItemsSource = list;
                TxtStatus.Text = $"{list.Count} incidencia(s) sincronizadas.";
            }
            catch (Exception ex)
            {
                TxtStatus.Text = $"Error al cargar incidencias: {ex.Message}";
            }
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

        private async void BtnFocusInRevit_Click(object sender, RoutedEventArgs e)
        {
            var selected = LstIssues.SelectedItem as CdeIssueDto;
            if (selected == null)
            {
                MessageBox.Show("Selecciona una incidencia de la lista.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (string.IsNullOrWhiteSpace(selected.LinkedElementId) || !long.TryParse(selected.LinkedElementId, out long elemIdVal))
            {
                MessageBox.Show("Esta incidencia no tiene un Revit ElementId numérico vinculado.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            Action<UIApplication> focusAction = app =>
            {
                var uidoc = app?.ActiveUIDocument;
                if (uidoc == null) return;
                var eid = new ElementId(elemIdVal);
                if (uidoc.Document.GetElement(eid) != null)
                {
                    uidoc.Selection.SetElementIds(new List<ElementId> { eid });
                    uidoc.ShowElements(eid);
                }
            };

            try
            {
                if (_dispatcher != null) await _dispatcher.RunAsync(focusAction);
                else focusAction(_uiApp);
                TxtStatus.Text = $"Elemento {elemIdVal} enfocado en Revit.";
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo enfocar el elemento en Revit: " + ex.Message, "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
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
