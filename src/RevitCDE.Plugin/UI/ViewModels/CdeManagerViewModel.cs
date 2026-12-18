using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Newtonsoft.Json;
using RevitCDE.Core.DTOs;
using RevitCDE.Core.Models;
using RevitCDE.Plugin.Geometry;
using RevitCDE.Plugin.Services;

namespace RevitCDE.Plugin.UI.ViewModels
{
    public class CdeManagerViewModel : ViewModelBase
    {
        private CdeApiClient _apiClient;
        private readonly UIApplication _uiApp;
        private readonly RevitExternalEventDispatcher? _dispatcher;
        private string? _tempGlbPath = null;

        #region Propiedades Enlazables (Data Binding)

        private string _statusMessage = "Listo para sincronizar con el CDE.";
        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        private bool _isBusy = false;
        public bool IsBusy
        {
            get => _isBusy;
            set => SetProperty(ref _isBusy, value);
        }

        private bool _isUploading = false;
        public bool IsUploading
        {
            get => _isUploading;
            set => SetProperty(ref _isUploading, value);
        }

        private double _uploadProgressPercentage = 0;
        public double UploadProgressPercentage
        {
            get => _uploadProgressPercentage;
            set => SetProperty(ref _uploadProgressPercentage, value);
        }

        private string _uploadProgressDetail = string.Empty;
        public string UploadProgressDetail
        {
            get => _uploadProgressDetail;
            set => SetProperty(ref _uploadProgressDetail, value);
        }

        private ObservableCollection<ProjectSummaryDto> _projects = new ObservableCollection<ProjectSummaryDto>();
        public ObservableCollection<ProjectSummaryDto> Projects
        {
            get => _projects;
            set => SetProperty(ref _projects, value);
        }

        private ProjectSummaryDto _selectedProject;
        public ProjectSummaryDto SelectedProject
        {
            get => _selectedProject;
            set
            {
                if (SetProperty(ref _selectedProject, value))
                {
                    _ = LoadModelsForSelectedProjectAsync();
                }
            }
        }

        private ObservableCollection<ModelFileDto> _models = new ObservableCollection<ModelFileDto>();
        public ObservableCollection<ModelFileDto> Models
        {
            get => _models;
            set => SetProperty(ref _models, value);
        }

        private ModelFileDto _selectedModel;
        public ModelFileDto SelectedModel
        {
            get => _selectedModel;
            set
            {
                if (SetProperty(ref _selectedModel, value))
                {
                    UpdateSelectedModelStorageText();
                    _ = LoadVersionsForSelectedModelAsync();
                }
            }
        }

        private ObservableCollection<ModelVersionDto> _versions = new ObservableCollection<ModelVersionDto>();
        public ObservableCollection<ModelVersionDto> Versions
        {
            get => _versions;
            set => SetProperty(ref _versions, value);
        }

        private ModelVersionDto _selectedVersion;
        public ModelVersionDto SelectedVersion
        {
            get => _selectedVersion;
            set => SetProperty(ref _selectedVersion, value);
        }

        private string _commitNote = string.Empty;
        public string CommitNote
        {
            get => _commitNote;
            set => SetProperty(ref _commitNote, value);
        }

        private string _activeDocumentName = "Ningún modelo abierto";
        public string ActiveDocumentName
        {
            get => _activeDocumentName;
            set => SetProperty(ref _activeDocumentName, value);
        }

        private string _activeDocumentPath = "Archivo no guardado";
        public string ActiveDocumentPath
        {
            get => _activeDocumentPath;
            set => SetProperty(ref _activeDocumentPath, value);
        }

        private PluginStorageUsageDto? _latestStorageUsage = null;

        private string _storageSummaryText = "💾 Espacio CDE: consultando...";
        public string StorageSummaryText
        {
            get => _storageSummaryText;
            set => SetProperty(ref _storageSummaryText, value);
        }

        private string _selectedModelStorageText = string.Empty;
        public string SelectedModelStorageText
        {
            get => _selectedModelStorageText;
            set => SetProperty(ref _selectedModelStorageText, value);
        }

        private double _storageUsedPercent = 0;
        public double StorageUsedPercent
        {
            get => _storageUsedPercent;
            set => SetProperty(ref _storageUsedPercent, value);
        }

        private string _storagePercentText = "0%";
        public string StoragePercentText
        {
            get => _storagePercentText;
            set => SetProperty(ref _storagePercentText, value);
        }

        private string _storageBarColor = "#10B981";
        public string StorageBarColor
        {
            get => _storageBarColor;
            set => SetProperty(ref _storageBarColor, value);
        }

        private string _serverUrl;
        public string ServerUrl
        {
            get => _serverUrl;
            set => SetProperty(ref _serverUrl, value);
        }

        #endregion

        #region Comandos (ICommand)

        public RelayCommand RefreshCommand { get; }
        public RelayCommand ChangeServerUrlCommand { get; }
        public RelayCommand UploadCurrentModelCommand { get; }
        public RelayCommand RegisterActiveModelCommand { get; }
        public RelayCommand DeleteModelCommand { get; }
        public RelayCommand DeleteVersionCommand { get; }
        public RelayCommand LockModelCommand { get; }
        public RelayCommand UnlockModelCommand { get; }
        public RelayCommand OpenInWebCommand { get; }
        public RelayCommand OpenClientPortalManagerCommand { get; }
        public RelayCommand DownloadVersionCommand { get; }
        public RelayCommand UpdatePluginCommand { get; }
        public RelayCommand OpenModelInRevitCommand { get; }
        public RelayCommand OpenSelectedVersionInRevitCommand { get; }
        public RelayCommand TogglePublishToClientCommand { get; }
        public RelayCommand ToggleClientDownloadCommand { get; }

        #endregion

        public CdeManagerViewModel(UIApplication uiApp, RevitExternalEventDispatcher? dispatcher = null, string? serverUrl = null)
        {
            _uiApp = uiApp;
            _dispatcher = dispatcher;
            _serverUrl = !string.IsNullOrWhiteSpace(serverUrl) ? serverUrl : GetConfiguredServerUrl();
            _apiClient = new CdeApiClient(_serverUrl);

            RefreshCommand = new RelayCommand(async () => await LoadProjectsAsync());
            ChangeServerUrlCommand = new RelayCommand(async () => await ChangeServerUrlAsync(), () => !IsBusy);
            UploadCurrentModelCommand = new RelayCommand(async () => await UploadCurrentModelAsync(), () => !IsBusy);
            RegisterActiveModelCommand = new RelayCommand(async () => await RegisterActiveModelAsync(), () => !IsBusy && SelectedProject != null);
            DeleteModelCommand = new RelayCommand(async () => await DeleteSelectedModelAsync(), () => SelectedModel != null && !IsBusy);
            DeleteVersionCommand = new RelayCommand(async () => await DeleteSelectedVersionAsync(), () => SelectedVersion != null && !IsBusy);
            LockModelCommand = new RelayCommand(async () => await LockSelectedModelAsync(), () => SelectedModel != null && !SelectedModel.IsLocked);
            UnlockModelCommand = new RelayCommand(async () => await UnlockSelectedModelAsync(), () => SelectedModel != null && SelectedModel.IsLocked);
            OpenInWebCommand = new RelayCommand(OpenWebFederationViewer);
            OpenClientPortalManagerCommand = new RelayCommand(OpenClientPortalManager, () => SelectedProject != null);
            DownloadVersionCommand = new RelayCommand(async () => await DownloadSelectedVersionAsync(), () => SelectedVersion != null);
            UpdatePluginCommand = new RelayCommand(async () => await UpdatePluginFromCdeAsync(), () => !IsBusy);
            OpenModelInRevitCommand = new RelayCommand(async () => await OpenModelDirectlyInRevitAsync(), () => SelectedModel != null && !IsBusy);
            OpenSelectedVersionInRevitCommand = new RelayCommand(async () => await OpenSelectedVersionDirectlyInRevitAsync(), () => SelectedVersion != null && !IsBusy);
            TogglePublishToClientCommand = new RelayCommand(async () => await TogglePublishSelectedVersionAsync(), () => SelectedProject != null && SelectedVersion != null && !IsBusy);
            ToggleClientDownloadCommand = new RelayCommand(async () => await ToggleDownloadSelectedVersionAsync(), () => SelectedProject != null && SelectedVersion != null && !IsBusy);

            // Refrescar documento activo inicial
            _ = RefreshActiveDocumentInfoAsync();

            // Carga inicial
            _ = LoadProjectsAsync();

            // Verificar actualizaciones disponibles en segundo plano y alertar al usuario
            _ = CheckForUpdatesSilentlyOnStartupAsync();
        }

        public async Task ChangeServerUrlAsync()
        {
            if (string.IsNullOrWhiteSpace(ServerUrl)) return;
            string cleanUrl = ServerUrl.Trim().TrimEnd('/');
            SaveConfiguredServerUrl(cleanUrl);
            _serverUrl = cleanUrl;
            _apiClient = new CdeApiClient(cleanUrl);
            StatusMessage = $"Conectando al servidor {cleanUrl}...";
            await LoadProjectsAsync();
        }

        private static string GetConfiguredServerUrl()
        {
            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string configFile = Path.Combine(appData, "RevitCDE", "settings.json");
                if (File.Exists(configFile))
                {
                    string json = File.ReadAllText(configFile);
                    var dict = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
                    if (dict != null && dict.TryGetValue("ServerUrl", out var url) && !string.IsNullOrWhiteSpace(url))
                    {
                        return url.Trim().TrimEnd('/');
                    }
                }
            }
            catch { }
            return "http://localhost:5000";
        }

        private static void SaveConfiguredServerUrl(string newUrl)
        {
            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string configDir = Path.Combine(appData, "RevitCDE");
                if (!Directory.Exists(configDir)) Directory.CreateDirectory(configDir);
                string configFile = Path.Combine(configDir, "settings.json");
                var dict = new Dictionary<string, string> { { "ServerUrl", newUrl.Trim().TrimEnd('/') } };
                File.WriteAllText(configFile, JsonConvert.SerializeObject(dict, Formatting.Indented));
            }
            catch { }
        }

        public async Task DeleteSelectedModelAsync()
        {
            if (SelectedModel == null) return;
            var res = MessageBox.Show(
                $"¿Estás seguro de que deseas eliminar el modelo '{SelectedModel.Name}' del CDE?\nEsta acción eliminará todas sus versiones registradas.",
                "Confirmar Eliminación",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (res != MessageBoxResult.Yes) return;

            try
            {
                IsBusy = true;
                StatusMessage = $"Eliminando modelo '{SelectedModel.Name}'...";
                bool ok = await _apiClient.DeleteModelAsync(SelectedModel.Id);
                if (ok)
                {
                    StatusMessage = $"Modelo '{SelectedModel.Name}' eliminado satisfactoriamente del CDE.";
                    SelectedModel = null;
                    await LoadModelsForSelectedProjectAsync();
                    await LoadStorageUsageAsync();
                }
                else
                {
                    StatusMessage = "No se pudo eliminar el modelo en el CDE.";
                }
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error al eliminar: {ex.Message}";
            }
            finally
            {
                IsBusy = false;
            }
        }

        public async Task DeleteSelectedVersionAsync()
        {
            if (SelectedVersion == null) return;
            var target = SelectedVersion;
            string modelName = SelectedModel?.Name ?? "el modelo";
            string sizeLabel = target.FileSizeBytes > 0 ? $"{(target.FileSizeBytes / (1024.0 * 1024.0)):F1} MB" : "-";

            var res = MessageBox.Show(
                $"¿Eliminar la versión {target.VersionTag} ({sizeLabel}) de '{modelName}'?\n\n" +
                "Esto borrará su archivo .rvt y su geometría 3D web en el servidor CDE para liberar espacio.",
                "Confirmar Eliminación de Versión",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (res != MessageBoxResult.Yes) return;

            try
            {
                IsBusy = true;
                StatusMessage = $"Eliminando versión {target.VersionTag} de '{modelName}'...";
                bool ok = await _apiClient.DeleteVersionAsync(target.Id);
                if (ok)
                {
                    await LoadVersionsForSelectedModelAsync();
                    await LoadStorageUsageAsync();
                    StatusMessage = $"Versión {target.VersionTag} eliminada y espacio liberado en el servidor.";
                }
                else
                {
                    StatusMessage = $"No se pudo eliminar la versión {target.VersionTag} en el CDE.";
                    MessageBox.Show("El servidor CDE no pudo eliminar la versión seleccionada.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error al eliminar versión: {ex.Message}";
                MessageBox.Show(ex.Message, "Error al eliminar versión", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task LoadStorageUsageAsync()
        {
            try
            {
                var usage = await _apiClient.GetStorageUsageAsync();
                if (usage == null || usage.VolumeTotalBytes <= 0)
                {
                    StorageSummaryText = "💾 Espacio CDE: no disponible";
                    return;
                }

                _latestStorageUsage = usage;
                double totalMb = usage.VolumeTotalBytes / (1024.0 * 1024.0);
                double usedMb = usage.VolumeUsedBytes / (1024.0 * 1024.0);
                double freeMb = usage.VolumeFreeBytes / (1024.0 * 1024.0);
                double pct = Math.Min(100.0, Math.Max(0.0, (usedMb / totalMb) * 100.0));

                StorageUsedPercent = pct;
                StoragePercentText = $"{pct:F0}%";
                StorageBarColor = pct >= 90 ? "#EF4444" : (pct >= 70 ? "#F59E0B" : "#10B981");
                StorageSummaryText = $"💾 Espacio CDE: {usedMb:F1} / {totalMb:F0} MB usados · {freeMb:F1} MB libres";
                UpdateSelectedModelStorageText();
            }
            catch
            {
                StorageSummaryText = "💾 Espacio CDE: no disponible";
            }
        }

        private void UpdateSelectedModelStorageText()
        {
            if (SelectedModel == null || _latestStorageUsage?.ModelUsedBytes == null)
            {
                SelectedModelStorageText = string.Empty;
                return;
            }

            if (_latestStorageUsage.ModelUsedBytes.TryGetValue(SelectedModel.Id, out long modelBytes) && modelBytes > 0)
            {
                double mb = modelBytes / (1024.0 * 1024.0);
                SelectedModelStorageText = $"📦 {SelectedModel.Name}: {mb:F1} MB";
            }
            else
            {
                SelectedModelStorageText = $"📦 {SelectedModel.Name}: 0.0 MB";
            }
        }

        public async Task LoadProjectsAsync()
        {
            try
            {
                IsBusy = true;
                StatusMessage = "Conectando al servidor CDE...";
                var list = await _apiClient.GetProjectsAsync();

                Projects.Clear();
                foreach (var p in list) Projects.Add(p);

                if (Projects.Count > 0)
                {
                    SelectedProject = Projects.First();
                }

                StatusMessage = $"Conectado. {Projects.Count} proyectos disponibles en el CDE.";
                _ = LoadStorageUsageAsync();
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error de conexión con CDE: {ex.Message}";
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task LoadModelsForSelectedProjectAsync()
        {
            if (SelectedProject == null)
            {
                Models.Clear();
                Versions.Clear();
                return;
            }

            try
            {
                IsBusy = true;
                StatusMessage = $"Cargando modelos de '{SelectedProject.Name}'...";

                var list = await _apiClient.GetModelsByProjectAsync(SelectedProject.Id);
                Models.Clear();
                foreach (var m in list) Models.Add(m);

                // Auto-seleccionar si coincide con el documento activo de Revit
                string activeTitle = _uiApp?.ActiveUIDocument?.Document?.Title;
                var match = Models.FirstOrDefault(m =>
                    !string.IsNullOrEmpty(activeTitle) &&
                    m.Name.IndexOf(activeTitle, StringComparison.OrdinalIgnoreCase) >= 0);

                SelectedModel = match ?? Models.FirstOrDefault();
                StatusMessage = $"{Models.Count} modelos en el proyecto.";
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error al obtener modelos: {ex.Message}";
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task LoadVersionsForSelectedModelAsync()
        {
            if (SelectedModel == null)
            {
                Versions.Clear();
                return;
            }

            try
            {
                var list = await _apiClient.GetVersionsByModelAsync(SelectedModel.Id);
                Versions.Clear();
                foreach (var v in list) Versions.Add(v);

                SelectedVersion = Versions.FirstOrDefault();
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error al obtener historial de versiones: {ex.Message}";
            }
        }

        public async Task RegisterActiveModelAsync()
        {
            Document doc = _uiApp?.ActiveUIDocument?.Document;
            if (doc == null)
            {
                System.Windows.MessageBox.Show("No hay ningún documento abierto en Revit.", "CDE Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (SelectedProject == null)
            {
                System.Windows.MessageBox.Show("Por favor selecciona un Proyecto del CDE.", "CDE Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string docTitle = doc.Title;
            var existing = Models.FirstOrDefault(m =>
                string.Equals(m.Name, docTitle, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(Path.GetFileNameWithoutExtension(m.Name), Path.GetFileNameWithoutExtension(docTitle), StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                SelectedModel = existing;
                System.Windows.MessageBox.Show($"El modelo '{existing.Name}' ya está registrado en este proyecto.", "CDE Aviso", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                IsBusy = true;
                BimDiscipline discipline = InferDisciplineFromTitle(docTitle);
                StatusMessage = $"Registrando '{docTitle}' en el proyecto '{SelectedProject.Name}'...";

                var created = await _apiClient.CreateModelAsync(SelectedProject.Id, docTitle, discipline);
                Models.Add(created);
                SelectedModel = created;

                StatusMessage = $"Modelo '{created.Name}' registrado con éxito en el CDE.";
                System.Windows.MessageBox.Show(
                    $"¡Modelo registrado exitosamente en el CDE!\n\n" +
                    $"• Nombre: {created.Name}\n" +
                    $"• Disciplina: {created.DisciplineName}\n" +
                    $"• Proyecto: {SelectedProject.Name}\n\n" +
                    "Ahora puedes ingresar tu Nota de Cambio y presionar 'Subir Versión (Check-in)' para crear la versión V1.",
                    "Registro CDE Exitoso",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error al registrar modelo: {ex.Message}";
                System.Windows.MessageBox.Show(ex.Message, "Error CDE", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private static BimDiscipline InferDisciplineFromTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return BimDiscipline.Architecture;
            string u = title.ToUpperInvariant();
            if (u.Contains("EST") || u.Contains("STR") || u.Contains("EE") || u.Contains("CIMENT"))
                return BimDiscipline.Structure;
            if (u.Contains("MEP") || u.Contains("IIEE") || u.Contains("IISS") || u.Contains("SAN") || u.Contains("ELEC") || u.Contains("HVAC"))
                return BimDiscipline.MEP;
            if (u.Contains("COORD") || u.Contains("FED"))
                return BimDiscipline.Coordination;
            if (u.Contains("SITIO") || u.Contains("TOPO") || u.Contains("SITE"))
                return BimDiscipline.Site;

            return BimDiscipline.Architecture;
        }

        private static string CleanBaseName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            string b = Path.GetFileNameWithoutExtension(name);
            return System.Text.RegularExpressions.Regex.Replace(b, @"[_\-\s]+[vV]\d+$", "").Trim();
        }

        private async Task UploadCurrentModelAsync()
        {
            Document doc = _uiApp?.ActiveUIDocument?.Document;
            if (doc == null)
            {
                System.Windows.MessageBox.Show("No hay ningún documento activo abierto en Revit.", "CDE Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(doc.PathName) || !File.Exists(doc.PathName))
            {
                System.Windows.MessageBox.Show("Por favor guarda el archivo de Revit en disco antes de subir una versión al CDE.", "CDE Aviso", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (SelectedProject == null)
            {
                System.Windows.MessageBox.Show("Por favor selecciona el Proyecto en el CDE donde se registrará la versión.", "CDE Aviso", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Control de Calidad y Seguridad ISO 9001:
            // Prohibir terminantemente actualizar un modelo con un archivo de nombre o especialidad diferente (ej. EST sobre ARQ)
            string docTitle = doc.Title;
            string docClean = CleanBaseName(docTitle);

            // 1. Si hay un modelo seleccionado, verificar que coincida con el documento activo
            if (SelectedModel != null)
            {
                string selectedClean = CleanBaseName(SelectedModel.Name);
                if (!string.Equals(docClean, selectedClean, StringComparison.OrdinalIgnoreCase))
                {
                    // Buscar si existe el modelo correcto en la lista
                    var correctMatch = Models.FirstOrDefault(m =>
                        string.Equals(CleanBaseName(m.Name), docClean, StringComparison.OrdinalIgnoreCase));

                    if (correctMatch != null)
                    {
                        var fix = System.Windows.MessageBox.Show(
                            $"¡Alerta de Seguridad ISO 9001 - Prevención de Sobrescritura!\n\n" +
                            $"El documento activo en Revit es '{docTitle}', pero tenías seleccionado '{SelectedModel.Name}'.\n\n" +
                            $"Para evitar que sobrescribas una especialidad con otra por error, el sistema seleccionará automáticamente '{correctMatch.Name}'.\n\n" +
                            $"¿Deseas continuar subiendo la versión a '{correctMatch.Name}'?",
                            "Validación de Modelo CDE",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Warning);

                        if (fix == MessageBoxResult.Yes)
                        {
                            SelectedModel = correctMatch;
                        }
                        else
                        {
                            return;
                        }
                    }
                    else
                    {
                        // El documento activo no está registrado en este proyecto
                        var askRegister = System.Windows.MessageBox.Show(
                            $"Bloqueo de Seguridad ISO 9001:\n\n" +
                            $"El documento activo en Revit es '{docTitle}', pero el modelo seleccionado en el CDE es '{SelectedModel.Name}'.\n\n" +
                            $"NO se permite sobrescribir '{SelectedModel.Name}' con un archivo diferente.\n\n" +
                            $"¿Deseas registrar '{docTitle}' como un NUEVO modelo en el proyecto '{SelectedProject.Name}'?",
                            "Modelo No Coincidente",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Question);

                        if (askRegister == MessageBoxResult.Yes)
                        {
                            try
                            {
                                BimDiscipline disc = InferDisciplineFromTitle(docTitle);
                                var newModel = await _apiClient.CreateModelAsync(SelectedProject.Id, docTitle, disc);
                                Models.Add(newModel);
                                SelectedModel = newModel;
                            }
                            catch (Exception ex)
                            {
                                System.Windows.MessageBox.Show("Error registrando modelo: " + ex.Message, "Error CDE", MessageBoxButton.OK, MessageBoxImage.Error);
                                return;
                            }
                        }
                        else
                        {
                            return;
                        }
                    }
                }
            }
            else
            {
                // No hay modelo seleccionado: buscar coincidencia o registrar nuevo
                var matchModel = Models.FirstOrDefault(m =>
                    string.Equals(m.Name, docTitle, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(CleanBaseName(m.Name), docClean, StringComparison.OrdinalIgnoreCase));

                if (matchModel != null)
                {
                    SelectedModel = matchModel;
                }
                else
                {
                    var ask = System.Windows.MessageBox.Show(
                        $"El modelo activo '{docTitle}' aún no está registrado en el proyecto '{SelectedProject.Name}'.\n\n" +
                        "¿Deseas registrarlo como un nuevo modelo en el CDE y subirlo como versión V1?",
                        "Registrar Nuevo Modelo en CDE",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);

                    if (ask == MessageBoxResult.Yes)
                    {
                        try
                        {
                            BimDiscipline disc = InferDisciplineFromTitle(docTitle);
                            var newModel = await _apiClient.CreateModelAsync(SelectedProject.Id, docTitle, disc);
                            Models.Add(newModel);
                            SelectedModel = newModel;
                        }
                        catch (Exception ex)
                        {
                            System.Windows.MessageBox.Show("Error registrando modelo: " + ex.Message, "Error CDE", MessageBoxButton.OK, MessageBoxImage.Error);
                            return;
                        }
                    }
                    else
                    {
                        return;
                    }
                }
            }

            if (string.IsNullOrEmpty(doc.PathName) || !File.Exists(doc.PathName))
            {
                System.Windows.MessageBox.Show(
                    "El documento activo no ha sido guardado todavía como un archivo local (.rvt).\n\n" +
                    "Por favor guarde el archivo en Revit antes de registrarlo en el CDE.",
                    "Archivo No Guardado",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            // Verificación final estricta de nombres antes del guardado
            if (!string.Equals(CleanBaseName(doc.PathName), CleanBaseName(SelectedModel.Name), StringComparison.OrdinalIgnoreCase))
            {
                System.Windows.MessageBox.Show(
                    $"Error de Integridad ISO 9001:\n\n" +
                    $"El nombre del archivo local ('{Path.GetFileName(doc.PathName)}') no coincide exactamente con el modelo registrado ('{SelectedModel.Name}').\n\n" +
                    $"Operación abortada para evitar corrupción de modelos.",
                    "Bloqueo de Seguridad",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }

            // Control de Bloqueo Concurrente Estilo BIM 360 / ACC:
            if (SelectedModel.IsLocked && !string.IsNullOrEmpty(SelectedModel.LockedBy))
            {
                if (!string.Equals(SelectedModel.LockedBy, Environment.UserName, StringComparison.OrdinalIgnoreCase))
                {
                    System.Windows.MessageBox.Show(
                        $"¡Bloqueo Concurrente Estilo BIM 360 / ACC!\n\n" +
                        $"El modelo '{SelectedModel.Name}' se encuentra actualmente bloqueado para edición exclusiva por el usuario:\n" +
                        $"👤 {SelectedModel.LockedBy}\n\n" +
                        $"Para prevenir pérdida de información y versiones cruzadas en conflicto, el sistema prohíbe subir versiones mientras otro usuario esté editando.\n\n" +
                        $"Por favor coordina con {SelectedModel.LockedBy} para que suba sus cambios o libere el bloqueo.",
                        "Modelo Bloqueado para Edición",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }
            }

            if (string.IsNullOrWhiteSpace(CommitNote))
            {
                System.Windows.MessageBox.Show("El estándar ISO 9001 requiere ingresar una Nota de Cambio descriptiva para registrar la versión.", "Control de Calidad ISO 9001", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                IsBusy = true;
                IsUploading = true;
                UploadProgressPercentage = 0;
                UploadProgressDetail = "Iniciando proceso...";
                StatusMessage = "Guardando cambios y preparando modelo...";
                _tempGlbPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.glb");

                if (_dispatcher != null)
                {
                    StatusMessage = "Extrayendo geometría 3D OpenBIM en Revit...";
                    UploadProgressDetail = "Extrayendo geometría 3D...";
                    bool okDisp = await _dispatcher.RunAsync(app =>
                    {
                        var d = app.ActiveUIDocument?.Document;
                        if (d != null)
                        {
                            try
                            {
                                if (d.IsModified)
                                {
                                    d.Save();
                                }
                            }
                            catch (Exception exSave)
                            {
                                Debug.WriteLine("[RevitCDE] Aviso al guardar doc: " + exSave.Message);
                            }

                            try
                            {
                                OpenBimGeometryExtractor.ExportDocumentToGlb(d, _tempGlbPath);
                            }
                            catch (Exception exGeom)
                            {
                                Debug.WriteLine("[RevitCDE] Advertencia extrayendo geometría: " + exGeom);
                            }
                        }
                    }, timeoutMs: 240000);

                    if (!okDisp && !File.Exists(_tempGlbPath))
                    {
                        // Fallback directo si el evento externo demoró
                        try
                        {
                            var d = _uiApp?.ActiveUIDocument?.Document;
                            if (d != null) OpenBimGeometryExtractor.ExportDocumentToGlb(d, _tempGlbPath);
                        }
                        catch { }
                    }
                    await Task.Delay(200);
                }
                else
                {
                    try
                    {
                        if (doc.IsModified)
                        {
                            doc.Save();
                            await Task.Delay(200);
                        }
                    }
                    catch (Exception exSave)
                    {
                        Debug.WriteLine("[RevitCDE] Aviso al guardar doc: " + exSave.Message);
                    }

                    try
                    {
                        OpenBimGeometryExtractor.ExportDocumentToGlb(doc, _tempGlbPath);
                    }
                    catch (Exception exGeom)
                    {
                        Debug.WriteLine("[RevitCDE] Advertencia extrayendo geometría: " + exGeom);
                    }
                }

                StatusMessage = "Calculando firma de integridad SHA-256...";
                UploadProgressDetail = "Calculando SHA-256...";

                var progress = new Progress<(long uploadedBytes, long totalBytes)>(p =>
                {
                    if (p.totalBytes > 0)
                    {
                        double pct = (double)p.uploadedBytes / p.totalBytes * 100.0;
                        UploadProgressPercentage = pct;
                        double sentMb = p.uploadedBytes / (1024.0 * 1024.0);
                        double totalMb = p.totalBytes / (1024.0 * 1024.0);
                        UploadProgressDetail = $"{sentMb:F1} MB / {totalMb:F1} MB ({pct:F0}%)";
                        StatusMessage = $"Subiendo a la nube: {sentMb:F1} MB / {totalMb:F1} MB ({pct:F0}%)...";
                    }
                });

                var result = await _apiClient.UploadVersionAsync(
                    SelectedModel.Id,
                    doc.PathName,
                    CommitNote,
                    Environment.UserName,
                    _tempGlbPath,
                    releaseLock: true,
                    progress: progress
                );

                StatusMessage = $"¡Éxito! Versión {result.VersionTag} confirmada e inmutable.";
                CommitNote = string.Empty;

                // Refrescar historial y medidor de espacio
                await LoadModelsForSelectedProjectAsync();
                await LoadVersionsForSelectedModelAsync();
                await LoadStorageUsageAsync();

                System.Windows.MessageBox.Show(
                    $"Se ha registrado exitosamente la versión {result.VersionTag} en el CDE.\n\n" +
                    $"• Modelo: {SelectedModel.Name}\n" +
                    $"• Nota: {result.Version?.CommitMessage}\n" +
                    $"• Hash SHA-256: {result.Version?.ChecksumSha256?.Substring(0, 16)}...\n" +
                    $"• Geometría Web 3D: Generada e integrada (.glb)\n" +
                    $"• Estado: {result.Version?.State}",
                    "CDE - Versión Registrada con Éxito",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error al subir versión: {ex.Message}";
                System.Windows.MessageBox.Show(ex.Message, "Error en Subida", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IsBusy = false;
                IsUploading = false;
                UploadProgressPercentage = 0;
                UploadProgressDetail = string.Empty;
                if (!string.IsNullOrEmpty(_tempGlbPath) && File.Exists(_tempGlbPath))
                {
                    try { File.Delete(_tempGlbPath); } catch { }
                    _tempGlbPath = null;
                }
            }
        }

        private async Task LockSelectedModelAsync()
        {
            if (SelectedModel == null) return;

            try
            {
                IsBusy = true;
                StatusMessage = "Solicitando bloqueo exclusivo de edición...";
                var status = await _apiClient.AcquireLockAsync(
                    SelectedModel.Id,
                    Environment.UserName,
                    Environment.MachineName,
                    "En edición por " + Environment.UserName
                );

                await LoadModelsForSelectedProjectAsync();
                StatusMessage = $"Modelo bloqueado para edición por {Environment.UserName}.";
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error al bloquear: {ex.Message}";
                System.Windows.MessageBox.Show(ex.Message, "Bloqueo Denegado", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task UnlockSelectedModelAsync()
        {
            if (SelectedModel == null) return;

            try
            {
                IsBusy = true;
                StatusMessage = "Liberando bloqueo...";
                await _apiClient.ReleaseLockAsync(SelectedModel.Id, Environment.UserName);
                await LoadModelsForSelectedProjectAsync();
                StatusMessage = "Bloqueo liberado. El modelo está disponible para otros usuarios.";
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error al desbloquear: {ex.Message}";
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task TogglePublishSelectedVersionAsync()
        {
            if (SelectedProject == null || SelectedVersion == null) return;
            var targetId = SelectedVersion.Id;
            var targetTag = SelectedVersion.VersionTag;
            bool nextPublish = !SelectedVersion.IsPublishedToClient;
            try
            {
                IsBusy = true;
                StatusMessage = nextPublish
                    ? $"Publicando {targetTag} hacia el Portal del Cliente..."
                    : $"Retirando {targetTag} del Portal del Cliente...";
                bool ok = await _apiClient.SetVersionPublishedToClientAsync(SelectedProject.Id, targetId, nextPublish);
                if (ok)
                {
                    await LoadVersionsForSelectedModelAsync();
                    SelectedVersion = Versions.FirstOrDefault(v => v.Id == targetId) ?? SelectedVersion;
                    StatusMessage = nextPublish
                        ? $"✅ {targetTag} publicada en la plataforma del Cliente."
                        : $"🔒 {targetTag} retirada a trabajo interno (WIP/Shared).";
                }
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error al cambiar publicación: {ex.Message}";
            }
            finally { IsBusy = false; }
        }

        private async Task ToggleDownloadSelectedVersionAsync()
        {
            if (SelectedProject == null || SelectedVersion == null) return;
            var targetId = SelectedVersion.Id;
            var targetTag = SelectedVersion.VersionTag;
            bool nextAllow = !SelectedVersion.AllowClientDownload;
            try
            {
                IsBusy = true;
                bool ok = await _apiClient.SetVersionClientDownloadAsync(SelectedProject.Id, targetId, nextAllow);
                if (ok)
                {
                    await LoadVersionsForSelectedModelAsync();
                    SelectedVersion = Versions.FirstOrDefault(v => v.Id == targetId) ?? SelectedVersion;
                    StatusMessage = nextAllow
                        ? $"📥 Descarga .rvt HABILITADA en web para {targetTag}."
                        : $"🔒 Descarga .rvt BLOQUEADA en web para {targetTag}.";
                }
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error al cambiar permiso de descarga: {ex.Message}";
            }
            finally { IsBusy = false; }
        }

        private void OpenWebFederationViewer()
        {
            if (SelectedProject == null) return;
            string webUrl = $"{_apiClient.BaseUrl}/federation.html?projectId={Uri.EscapeDataString(SelectedProject.Id)}";

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = webUrl,
                    UseShellExecute = true
                });
            }
            catch
            {
                // Fallback a URL base
                Process.Start(new ProcessStartInfo
                {
                    FileName = _apiClient.BaseUrl,
                    UseShellExecute = true
                });
            }
        }

        private async Task DownloadSelectedVersionAsync()
        {
            if (SelectedVersion == null || SelectedModel == null) return;

            // Validación de Concurrencia BIM 360 si está bloqueado por otro usuario
            if (SelectedModel.IsLocked && !string.IsNullOrEmpty(SelectedModel.LockedBy) &&
                !string.Equals(SelectedModel.LockedBy, Environment.UserName, StringComparison.OrdinalIgnoreCase))
            {
                var warn = System.Windows.MessageBox.Show(
                    $"Aviso de Concurrencia BIM 360:\n\n" +
                    $"El modelo '{SelectedModel.Name}' está actualmente bloqueado para edición por el usuario:\n" +
                    $"👤 {SelectedModel.LockedBy}\n\n" +
                    $"Puedes descargarlo para consultarlo o referenciarlo en modo sólo lectura, pero NO podrás subir nuevas versiones hasta que '{SelectedModel.LockedBy}' libere el archivo.\n\n" +
                    $"¿Deseas descargarlo de todas formas?",
                    "Modelo Bloqueado por Otro Usuario",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (warn != MessageBoxResult.Yes) return;
            }

            bool isLatest = (Versions.FirstOrDefault()?.Id == SelectedVersion.Id);
            string defaultName = isLatest
                ? SelectedModel.Name
                : $"{CleanBaseName(SelectedModel.Name)}_{SelectedVersion.VersionTag}.rvt";

            var dlg = new System.Windows.Forms.SaveFileDialog
            {
                Title = $"Descargar versión {SelectedVersion.VersionTag} de {SelectedModel.Name}",
                FileName = defaultName,
                Filter = "Archivos de Revit (*.rvt)|*.rvt|Todos los archivos (*.*)|*.*"
            };

            if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                try
                {
                    IsBusy = true;
                    StatusMessage = $"Descargando {SelectedVersion.VersionTag}...";
                    await _apiClient.DownloadVersionAsync(SelectedVersion.Id, dlg.FileName);
                    StatusMessage = $"Descarga completa: {Path.GetFileName(dlg.FileName)}";
                    var openChoice = System.Windows.MessageBox.Show(
                        $"Archivo descargado con éxito:\n{dlg.FileName}\n\n¿Deseas abrir este modelo de Revit ahora?",
                        "Descarga CDE Completada",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);

                    if (openChoice == MessageBoxResult.Yes)
                    {
                        // Si no está bloqueado por nadie, ofrecer el bloqueo exclusivo (Check-out estilo BIM 360)
                        if (!SelectedModel.IsLocked)
                        {
                            var lockChoice = System.Windows.MessageBox.Show(
                                $"¿Deseas bloquear este modelo en el CDE para tu edición exclusiva (Check-out estilo BIM 360)?\n\n" +
                                $"• Tus compañeros verán un indicador 🔒 en el CDE y sabrán que estás trabajando en él.\n" +
                                $"• El CDE impedirá que alguien más sobrescriba este archivo mientras trabajas.\n" +
                                $"• El bloqueo se liberará automáticamente en cuanto subas tu nueva versión (Check-in).\n\n" +
                                $"¿Activar bloqueo exclusivo ahora?",
                                "Bloqueo Concurrente BIM 360 (Check-out)",
                                MessageBoxButton.YesNo,
                                MessageBoxImage.Question);

                            if (lockChoice == MessageBoxResult.Yes)
                            {
                                await LockSelectedModelAsync();
                            }
                        }

                        try
                        {
                            Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
                        }
                        catch (Exception exOpen)
                        {
                            Debug.WriteLine("[RevitCDE] Aviso al abrir archivo descargado: " + exOpen.Message);
                        }
                    }
                }
                catch (Exception ex)
                {
                    StatusMessage = $"Error en la descarga: {ex.Message}";
                    System.Windows.MessageBox.Show(ex.Message, "Error de Descarga", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        private async Task CheckForUpdatesSilentlyOnStartupAsync()
        {
            try
            {
                await Task.Delay(2500);
                var updateInfo = await _apiClient.CheckForPluginUpdateAsync();
                if (updateInfo == null) return;

                string localDll = System.Reflection.Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrEmpty(localDll) || !File.Exists(localDll)) return;

                DateTime localBuildUtc = File.GetLastWriteTimeUtc(localDll);
                if (updateInfo.LastBuildTimeUtc > localBuildUtc.AddMinutes(2))
                {
                    await System.Windows.Application.Current.Dispatcher.InvokeAsync(async () =>
                    {
                        var res = System.Windows.MessageBox.Show(
                            $"¡Nueva actualización disponible de OpenBIM CDE!\n\n" +
                            $"• Versión en servidor: {updateInfo.LatestVersion}\n" +
                            $"• Publicada: {updateInfo.LastBuildTimeUtc:dd/MM/yyyy HH:mm} UTC\n" +
                            $"• Novedades: {updateInfo.ReleaseNotes}\n\n" +
                            $"¿Deseas descargar e instalar esta actualización ahora? (No requiere cerrar Revit).",
                            "Actualización Disponible — OpenBIM CDE",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Information);

                        if (res == MessageBoxResult.Yes)
                        {
                            await UpdatePluginFromCdeAsync();
                        }
                    });
                }
            }
            catch { }
        }

        public async Task UpdatePluginFromCdeAsync()
        {
            try
            {
                IsBusy = true;
                StatusMessage = "Consultando servidor CDE por actualizaciones del plugin...";

                var updateInfo = await _apiClient.CheckForPluginUpdateAsync();
                
                var confirm = System.Windows.MessageBox.Show(
                    $"Actualizador de Plugin CDE:\n\n" +
                    $"• Versión en servidor: {updateInfo.LatestVersion}\n" +
                    $"• Fecha de compilación: {updateInfo.LastBuildTimeUtc:dd/MM/yyyy HH:mm:ss} UTC\n" +
                    $"• Novedades: {updateInfo.ReleaseNotes}\n\n" +
                    $"¿Deseas descargar y aplicar esta actualización ahora?\n" +
                    $"Gracias a la arquitectura Hot-Reload, se descargará e instalará directamente sin necesidad de cerrar Revit.",
                    "Actualización de Plugin Disponible",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (confirm != MessageBoxResult.Yes) return;

                StatusMessage = "Descargando paquete de actualización (.zip)...";
                string bundleZip = Path.Combine(Path.GetTempPath(), $"RevitCDE_Update_{Guid.NewGuid():N}.zip");
                await _apiClient.DownloadUpdateBundleAsync(bundleZip);

                StatusMessage = "Instalando binarios en caliente...";
                string appDataCde = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RevitCDE");
                string bundleDir = Path.Combine(appDataCde, "bundle");
                Directory.CreateDirectory(bundleDir);

                using (var archive = ZipFile.OpenRead(bundleZip))
                {
                    foreach (var entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string dest = Path.Combine(bundleDir, entry.FullName);
                        string dir = Path.GetDirectoryName(dest);
                        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                        entry.ExtractToFile(dest, overwrite: true);
                    }
                }
                try { File.Delete(bundleZip); } catch { }

                StatusMessage = "¡Plugin actualizado exitosamente!";
                System.Windows.MessageBox.Show(
                    "¡El plugin OpenBIM CDE fue actualizado exitosamente!\n\n" +
                    "Los nuevos archivos ya se encuentran instalados en tu equipo.\n" +
                    "Para aplicar los cambios de inmediato sin cerrar Revit, presiona el botón 'Recargar (Hot-Reload)' en la pestaña 'Plugins' de la cinta superior.",
                    "Actualización Completada",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error al actualizar plugin: {ex.Message}";
                System.Windows.MessageBox.Show("Error durante la actualización del plugin:\n\n" + ex.Message, "Error CDE", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IsBusy = false;
            }
        }

        public async Task RefreshActiveDocumentInfoAsync()
        {
            try
            {
                if (_dispatcher != null)
                {
                    await _dispatcher.RunAsync(app =>
                    {
                        var d = app.ActiveUIDocument?.Document;
                        ActiveDocumentName = d?.Title ?? "Ningún modelo abierto";
                        ActiveDocumentPath = d?.PathName ?? "Archivo no guardado";
                    });
                }
                else
                {
                    var d = _uiApp?.ActiveUIDocument?.Document;
                    ActiveDocumentName = d?.Title ?? "Ningún modelo abierto";
                    ActiveDocumentPath = d?.PathName ?? "Archivo no guardado";
                }
            }
            catch { }
        }

        public async Task OpenModelDirectlyInRevitAsync()
        {
            if (SelectedModel == null || SelectedProject == null) return;

            // 1. Control de Concurrencia estilo BIM 360 / ACC
            if (SelectedModel.IsLocked && !string.IsNullOrEmpty(SelectedModel.LockedBy) &&
                !string.Equals(SelectedModel.LockedBy, Environment.UserName, StringComparison.OrdinalIgnoreCase))
            {
                var warn = MessageBox.Show(
                    $"Aviso de Concurrencia ACC:\n\n" +
                    $"El modelo '{SelectedModel.Name}' se encuentra actualmente bloqueado para edición por el usuario:\n" +
                    $"👤 {SelectedModel.LockedBy}\n\n" +
                    $"Puedes abrirlo en modo sólo lectura (referencia), pero no podrás subir versiones hasta que se libere el archivo.\n\n" +
                    $"¿Deseas abrirlo de todas formas?",
                    "Modelo en Edición por Otro Usuario",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (warn != MessageBoxResult.Yes) return;
            }
            else if (!SelectedModel.IsLocked)
            {
                // Ofrecer Check-out automático estilo ACC
                var lockChoice = MessageBox.Show(
                    $"Conexión Directa al Proyecto CDE (ACC Style):\n\n" +
                    $"¿Deseas bloquear '{SelectedModel.Name}' para tu edición exclusiva (Check-out estilo ACC)?\n\n" +
                    $"• Tus compañeros verán el candado 🔒 en el CDE y sabrán que estás trabajando en él.\n" +
                    $"• El CDE evitará que nadie sobrescriba este archivo mientras editas.\n" +
                    $"• Cuando termines, presiona 'Subir Versión (Check-in)' y se liberará automáticamente.\n\n" +
                    $"¿Activar bloqueo de edición?",
                    "Check-out de Modelo CDE",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (lockChoice == MessageBoxResult.Yes)
                {
                    await LockSelectedModelAsync();
                }
            }

            try
            {
                IsBusy = true;
                StatusMessage = $"Preparando espacio de trabajo local para '{SelectedModel.Name}'...";

                // Carpeta de Espacio de Trabajo Transparente (Workspace Cache estilo ACC Desktop Connector)
                string cleanProjectName = string.Join("_", SelectedProject.Name.Split(Path.GetInvalidFileNameChars()));
                string workspaceDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "RevitCDE", "Workspace", cleanProjectName);
                Directory.CreateDirectory(workspaceDir);

                string localFilePath = Path.Combine(workspaceDir, SelectedModel.Name);

                // Obtener versiones disponibles
                var versions = await _apiClient.GetVersionsByModelAsync(SelectedModel.Id);
                var latestVersion = versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();

                if (latestVersion == null)
                {
                    MessageBox.Show($"El modelo '{SelectedModel.Name}' aún no tiene ninguna versión registrada para abrir.", "Modelo Vacío", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // Verificar caché local por hash SHA-256
                bool needsDownload = true;
                if (File.Exists(localFilePath))
                {
                    string localHash = string.Empty;
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                    using (var fs = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        byte[] hashBytes = sha.ComputeHash(fs);
                        localHash = BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
                    }

                    if (!string.IsNullOrEmpty(latestVersion.ChecksumSha256) &&
                        string.Equals(localHash, latestVersion.ChecksumSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        needsDownload = false;
                    }
                }

                if (needsDownload)
                {
                    StatusMessage = $"Sincronizando {SelectedModel.Name} (V{latestVersion.VersionNumber}) desde el servidor CDE...";
                    await _apiClient.DownloadVersionAsync(latestVersion.Id, localFilePath);
                }

                StatusMessage = $"Abriendo '{SelectedModel.Name}' en Autodesk Revit...";

                if (_dispatcher != null)
                {
                    await _dispatcher.RunAsync(app =>
                    {
                        app.OpenAndActivateDocument(localFilePath);
                    });
                }
                else
                {
                    _uiApp.OpenAndActivateDocument(localFilePath);
                }

                StatusMessage = $"Modelo '{SelectedModel.Name}' abierto y sincronizado en Revit.";
                await RefreshActiveDocumentInfoAsync();
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error al abrir modelo: {ex.Message}";
                MessageBox.Show("No se pudo abrir el modelo en Revit:\n\n" + ex.Message, "Error CDE", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void OpenClientPortalManager()
        {
            if (SelectedProject == null)
            {
                MessageBox.Show("Selecciona un proyecto primero.", "Portal Cliente", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var dlg = new RevitCDE.Plugin.UI.Views.ClientPortalDialog(_apiClient, SelectedProject, _uiApp, _dispatcher);
            var helper = new System.Windows.Interop.WindowInteropHelper(dlg);
            if (_uiApp?.MainWindowHandle != null && _uiApp.MainWindowHandle != IntPtr.Zero)
            {
                helper.Owner = _uiApp.MainWindowHandle;
            }
            dlg.Show();
        }

        public async Task OpenSelectedVersionDirectlyInRevitAsync()
        {
            if (SelectedModel == null || SelectedProject == null || SelectedVersion == null) return;

            try
            {
                IsBusy = true;
                StatusMessage = $"Preparando versión {SelectedVersion.VersionTag} de '{SelectedModel.Name}'...";

                string cleanProjectName = string.Join("_", SelectedProject.Name.Split(Path.GetInvalidFileNameChars()));
                string workspaceDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "RevitCDE", "Workspace", cleanProjectName, "Historical");
                Directory.CreateDirectory(workspaceDir);

                string baseName = Path.GetFileNameWithoutExtension(SelectedModel.Name);
                string localFilePath = Path.Combine(workspaceDir, $"{baseName}_{SelectedVersion.VersionTag}.rvt");

                bool needsDownload = true;
                if (File.Exists(localFilePath))
                {
                    string localHash = string.Empty;
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                    using (var fs = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        byte[] hashBytes = sha.ComputeHash(fs);
                        localHash = BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
                    }

                    if (!string.IsNullOrEmpty(SelectedVersion.ChecksumSha256) &&
                        string.Equals(localHash, SelectedVersion.ChecksumSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        needsDownload = false;
                    }
                }

                if (needsDownload)
                {
                    StatusMessage = $"Sincronizando {SelectedVersion.VersionTag} desde el CDE...";
                    await _apiClient.DownloadVersionAsync(SelectedVersion.Id, localFilePath);
                }

                StatusMessage = $"Abriendo versión {SelectedVersion.VersionTag} en Revit...";

                if (_dispatcher != null)
                {
                    await _dispatcher.RunAsync(app =>
                    {
                        app.OpenAndActivateDocument(localFilePath);
                    });
                }
                else
                {
                    _uiApp.OpenAndActivateDocument(localFilePath);
                }

                StatusMessage = $"Versión {SelectedVersion.VersionTag} abierta en Revit.";
                await RefreshActiveDocumentInfoAsync();
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error al abrir versión: {ex.Message}";
                MessageBox.Show("No se pudo abrir la versión en Revit:\n\n" + ex.Message, "Error CDE", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IsBusy = false;
            }
        }
    }
}
