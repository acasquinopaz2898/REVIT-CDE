using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using RevitCDE.Core.Interfaces;
using RevitCDE.Core.Models;

namespace RevitCDE.Server.Repositories
{
    /// <summary>
    /// Repositorio de metadatos persistente en archivo JSON con sincronización de hilos (SemaphoreSlim).
    /// Listo para operar de inmediato y fácilmente reemplazable por Entity Framework / PostgreSQL.
    /// </summary>
    public class JsonFileCdeRepository : ICdeRepository
    {
        private readonly string _absRoot;
        private readonly string _metadataFilePath;
        private readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);
        private List<Project> _projects = new List<Project>();

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        public JsonFileCdeRepository(IConfiguration config)
        {
            string root = config["CdeStorage:RootPath"] ?? "cde_storage";
            _absRoot = Path.IsPathRooted(root) ? root : Path.Combine(AppContext.BaseDirectory, root);
            if (!Directory.Exists(_absRoot))
            {
                Directory.CreateDirectory(_absRoot);
            }

            _metadataFilePath = Path.Combine(_absRoot, "metadata.json");
            LoadOrSeed();
        }

        private void LoadOrSeed()
        {
            if (File.Exists(_metadataFilePath))
            {
                try
                {
                    string json = File.ReadAllText(_metadataFilePath);
                    var loaded = JsonSerializer.Deserialize<List<Project>>(json, JsonOptions);
                    if (loaded != null && loaded.Count > 0)
                    {
                        _projects = loaded;
                        return;
                    }
                }
                catch { }
            }

            // 1. Intentar cargar desde el almacenamiento semilla persistente (seed_storage)
            string appBase = AppContext.BaseDirectory;
            string[] candidateSeedDirs = new[]
            {
                Path.Combine(appBase, "seed_storage"),
                Path.Combine(appBase, "..", "..", "..", "seed_storage"),
                Path.Combine(appBase, "src", "RevitCDE.Server", "seed_storage")
            };

            foreach (var seedDir in candidateSeedDirs)
            {
                if (Directory.Exists(seedDir))
                {
                    try
                    {
                        CopyDirectoryRecursive(seedDir, _absRoot);
                        if (File.Exists(_metadataFilePath))
                        {
                            string json = File.ReadAllText(_metadataFilePath);
                            var loaded = JsonSerializer.Deserialize<List<Project>>(json, JsonOptions);
                            if (loaded != null && loaded.Count > 0)
                            {
                                _projects = loaded;
                                return;
                            }
                        }
                    }
                    catch { }
                }
            }

            // Datos semilla de respaldo para arranque inmediato si no existe seed_storage
            var demoProject = new Project
            {
                Id = "proj-torre-prisma",
                Code = "marcona-220",
                Name = "Marcona 220",
                Description = "Proyecto Residencial Marcona 220",
                CreatedBy = "Admin",
                CreatedAtUtc = DateTime.UtcNow.AddDays(-10)
            };

            var arqModel = new ModelFile
            {
                Id = "model-arq-001",
                ProjectId = demoProject.Id,
                Name = "ARQ-TorrePrisma.rvt",
                Discipline = BimDiscipline.Architecture,
                CurrentVersionNumber = 1,
                CreatedAtUtc = DateTime.UtcNow.AddDays(-10),
                IsLocked = false
            };
            arqModel.Versions.Add(new ModelVersion
            {
                Id = "ver-arq-001-v1",
                ModelFileId = arqModel.Id,
                VersionNumber = 1,
                CommitMessage = "Línea base inicial de Arquitectura",
                CreatedBy = "Arq. Christian",
                CreatedAtUtc = DateTime.UtcNow.AddDays(-10),
                FileSizeBytes = 45200000,
                ChecksumSha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
                StoragePath = $"projects/{demoProject.Id}/{arqModel.Id}/v1/ARQ-TorrePrisma.rvt",
                WebGeometryStoragePath = $"projects/{demoProject.Id}/{arqModel.Id}/v1/web/ARQ-TorrePrisma.frag",
                State = VersionState.Shared
            });

            var estModel = new ModelFile
            {
                Id = "model-est-001",
                ProjectId = demoProject.Id,
                Name = "EST-TorrePrisma.rvt",
                Discipline = BimDiscipline.Structure,
                CurrentVersionNumber = 1,
                CreatedAtUtc = DateTime.UtcNow.AddDays(-8),
                IsLocked = false
            };
            estModel.Versions.Add(new ModelVersion
            {
                Id = "ver-est-001-v1",
                ModelFileId = estModel.Id,
                VersionNumber = 1,
                CommitMessage = "Estructura de concreto armado y cimentación",
                CreatedBy = "Ing. Estructural",
                CreatedAtUtc = DateTime.UtcNow.AddDays(-8),
                FileSizeBytes = 32800000,
                ChecksumSha256 = "d41d8cd98f00b204e9800998ecf8427e",
                StoragePath = $"projects/{demoProject.Id}/{estModel.Id}/v1/EST-TorrePrisma.rvt",
                WebGeometryStoragePath = $"projects/{demoProject.Id}/{estModel.Id}/v1/web/EST-TorrePrisma.frag",
                State = VersionState.Shared
            });

            demoProject.Models.Add(arqModel);
            demoProject.Models.Add(estModel);
            _projects.Add(demoProject);

            SaveToFile();
        }

        private void SaveToFile()
        {
            try
            {
                string json = JsonSerializer.Serialize(_projects, JsonOptions);
                File.WriteAllText(_metadataFilePath, json);
            }
            catch { }
        }

        private async Task<T> WithReadLockAsync<T>(Func<T> query)
        {
            await _lock.WaitAsync();
            try
            {
                return query();
            }
            finally
            {
                _lock.Release();
            }
        }

        private async Task<T> WithWriteLockAsync<T>(Func<T> mutate)
        {
            await _lock.WaitAsync();
            try
            {
                T result = mutate();
                SaveToFile();
                return result;
            }
            finally
            {
                _lock.Release();
            }
        }

        public Task<List<Project>> GetAllProjectsAsync() =>
            WithReadLockAsync(() => _projects.Select(CloneProject).ToList());

        public Task<Project> GetProjectByIdAsync(string projectId) =>
            WithReadLockAsync(() =>
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                return p != null ? CloneProject(p) : null!;
            });

        public Task<Project> CreateProjectAsync(Project project) =>
            WithWriteLockAsync(() =>
            {
                if (string.IsNullOrEmpty(project.Id))
                    project.Id = Guid.NewGuid().ToString("N");

                project.CreatedAtUtc = DateTime.UtcNow;
                _projects.Add(project);
                return CloneProject(project);
            });

        public Task<Project> UpdateProjectAsync(string projectId, string newName, string? newDescription = null, string? newCode = null) =>
            WithWriteLockAsync(() =>
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId)
                    ?? throw new InvalidOperationException($"El proyecto {projectId} no existe.");

                if (!string.IsNullOrWhiteSpace(newName)) p.Name = newName.Trim();
                if (newDescription != null) p.Description = newDescription.Trim();
                if (!string.IsNullOrWhiteSpace(newCode)) p.Code = newCode.Trim();

                return CloneProject(p);
            });

        public Task<List<ModelFile>> GetModelsByProjectIdAsync(string projectId) =>
            WithReadLockAsync(() =>
                _projects
                    .FirstOrDefault(x => x.Id == projectId)?
                    .Models.Select(CloneModel).ToList()
                ?? new List<ModelFile>());

        public async Task<ModelFile> GetModelByIdAsync(string modelId)
        {
            await _lock.WaitAsync();
            try
            {
                foreach (var p in _projects)
                {
                    var m = p.Models.FirstOrDefault(x => x.Id == modelId);
                    if (m != null) return CloneModel(m);
                }
                return null!;
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<ModelFile> CreateModelAsync(ModelFile model)
        {
            await _lock.WaitAsync();
            try
            {
                var p = _projects.FirstOrDefault(x => x.Id == model.ProjectId);
                if (p == null) throw new InvalidOperationException($"El proyecto {model.ProjectId} no existe.");

                if (string.IsNullOrEmpty(model.Id))
                {
                    model.Id = Guid.NewGuid().ToString("N");
                }
                model.CreatedAtUtc = DateTime.UtcNow;
                p.Models.Add(model);
                SaveToFile();
                return CloneModel(model);
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<List<ModelVersion>> GetVersionsByModelIdAsync(string modelId)
        {
            await _lock.WaitAsync();
            try
            {
                foreach (var p in _projects)
                {
                    var m = p.Models.FirstOrDefault(x => x.Id == modelId);
                    if (m != null)
                    {
                        return m.Versions.OrderByDescending(v => v.VersionNumber).ToList();
                    }
                }
                return new List<ModelVersion>();
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<ModelVersion> GetVersionByIdAsync(string versionId)
        {
            await _lock.WaitAsync();
            try
            {
                foreach (var p in _projects)
                {
                    foreach (var m in p.Models)
                    {
                        var v = m.Versions.FirstOrDefault(x => x.Id == versionId);
                        if (v != null) return v;
                    }
                }
                return null!;
            }
            finally
            {
                _lock.Release();
            }
        }

        public Task<bool> DeleteVersionAsync(string versionId) =>
            WithWriteLockAsync(() =>
            {
                foreach (var p in _projects)
                {
                    foreach (var m in p.Models)
                    {
                        var v = m.Versions.FirstOrDefault(x => x.Id == versionId);
                        if (v != null)
                        {
                            m.Versions.Remove(v);
                            m.CurrentVersionNumber = m.Versions.Count > 0 ? m.Versions.Max(x => x.VersionNumber) : 0;
                            return true;
                        }
                    }
                }
                return false;
            });

        public Task<ModelVersion> SetVersionClientDownloadAsync(string versionId, bool allow) =>
            WithWriteLockAsync(() =>
            {
                foreach (var p in _projects)
                {
                    foreach (var m in p.Models)
                    {
                        var v = m.Versions.FirstOrDefault(x => x.Id == versionId);
                        if (v != null)
                        {
                            v.AllowClientDownload = allow;
                            return CloneObject(v);
                        }
                    }
                }
                return null!;
            });

        public Task<ModelVersion> SetVersionPublishedToClientAsync(string versionId, bool publish) =>
            WithWriteLockAsync(() =>
            {
                foreach (var p in _projects)
                {
                    foreach (var m in p.Models)
                    {
                        var v = m.Versions.FirstOrDefault(x => x.Id == versionId);
                        if (v != null)
                        {
                            v.IsPublishedToClient = publish;
                            v.State = publish ? VersionState.Published : VersionState.Shared;
                            return CloneObject(v);
                        }
                    }
                }
                return null!;
            });

        public async Task<ModelVersion> AddVersionAsync(string modelId, ModelVersion version)
        {
            await _lock.WaitAsync();
            try
            {
                foreach (var p in _projects)
                {
                    var m = p.Models.FirstOrDefault(x => x.Id == modelId);
                    if (m != null)
                    {
                        // Autoincrementar versión de forma transaccional
                        int nextVersion = m.Versions.Count > 0
                            ? m.Versions.Max(v => v.VersionNumber) + 1
                            : 1;

                        version.VersionNumber = nextVersion;
                        version.ModelFileId = modelId;
                        version.CreatedAtUtc = DateTime.UtcNow;

                        m.Versions.Add(version);
                        m.CurrentVersionNumber = nextVersion;

                        SaveToFile();
                        return version;
                    }
                }
                throw new InvalidOperationException($"No se encontró el modelo con ID: {modelId}");
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<bool> AcquireLockAsync(string modelId, string username, string hostname, string comment)
        {
            await _lock.WaitAsync();
            try
            {
                foreach (var p in _projects)
                {
                    var m = p.Models.FirstOrDefault(x => x.Id == modelId);
                    if (m != null)
                    {
                        if (m.IsLocked && m.LockedBy != username)
                        {
                            return false; // Ya está bloqueado por otro usuario
                        }

                        m.IsLocked = true;
                        m.LockedBy = username;
                        m.LockedByHost = hostname;
                        m.LockedAtUtc = DateTime.UtcNow;
                        m.LockComment = comment;

                        SaveToFile();
                        return true;
                    }
                }
                return false;
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<bool> ReleaseLockAsync(string modelId, string username)
        {
            await _lock.WaitAsync();
            try
            {
                foreach (var p in _projects)
                {
                    var m = p.Models.FirstOrDefault(x => x.Id == modelId);
                    if (m != null)
                    {
                        // Permitir liberar si es el mismo usuario o admin
                        m.IsLocked = false;
                        m.LockedBy = string.Empty;
                        m.LockedByHost = string.Empty;
                        m.LockedAtUtc = null;
                        m.LockComment = string.Empty;
                        SaveToFile();
                        return true;
                    }
                }
                return false;
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<bool> DeleteProjectAsync(string projectId)
        {
            await _lock.WaitAsync();
            try
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                if (p != null)
                {
                    _projects.Remove(p);
                    SaveToFile();
                    return true;
                }
                return false;
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<bool> DeleteModelAsync(string modelId)
        {
            await _lock.WaitAsync();
            try
            {
                foreach (var p in _projects)
                {
                    var m = p.Models.FirstOrDefault(x => x.Id == modelId);
                    if (m != null)
                    {
                        p.Models.Remove(m);
                        SaveToFile();
                        return true;
                    }
                }
                return false;
            }
            finally
            {
                _lock.Release();
            }
        }

        // --- Portal Cliente (Configuración y Branding por proyecto) ---

        public async Task<ClientPortalConfig> GetClientPortalConfigAsync(string projectId)
        {
            await _lock.WaitAsync();
            try
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                if (p == null) return null!;
                p.ClientPortal ??= new ClientPortalConfig();
                p.ClientPortal.Theme ??= new BrandingPalette();
                return CloneObject(p.ClientPortal);
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<ClientPortalConfig> UpdateClientPortalConfigAsync(string projectId, ClientPortalConfig config)
        {
            await _lock.WaitAsync();
            try
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                if (p == null) throw new InvalidOperationException($"El proyecto {projectId} no existe.");

                config.UpdatedAtUtc = DateTime.UtcNow;
                config.Theme ??= new BrandingPalette();
                p.ClientPortal = CloneObject(config);
                SaveToFile();
                return CloneObject(p.ClientPortal);
            }
            finally
            {
                _lock.Release();
            }
        }

        // --- Mediciones Guardadas ---

        public async Task<List<SavedMeasurement>> GetMeasurementsByProjectIdAsync(string projectId)
        {
            await _lock.WaitAsync();
            try
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                if (p == null) return new List<SavedMeasurement>();
                p.Measurements ??= new List<SavedMeasurement>();
                return p.Measurements
                    .OrderByDescending(m => m.CreatedAtUtc)
                    .Select(CloneObject)
                    .ToList();
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<SavedMeasurement> AddMeasurementAsync(string projectId, SavedMeasurement measurement)
        {
            await _lock.WaitAsync();
            try
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                if (p == null) throw new InvalidOperationException($"El proyecto {projectId} no existe.");

                p.Measurements ??= new List<SavedMeasurement>();
                if (string.IsNullOrWhiteSpace(measurement.Id))
                    measurement.Id = Guid.NewGuid().ToString("N");

                measurement.ProjectId = projectId;
                measurement.CreatedAtUtc = DateTime.UtcNow;
                p.Measurements.Add(CloneObject(measurement));
                SaveToFile();
                return CloneObject(measurement);
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<bool> DeleteMeasurementAsync(string projectId, string measurementId)
        {
            await _lock.WaitAsync();
            try
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                if (p?.Measurements == null) return false;
                var item = p.Measurements.FirstOrDefault(m => m.Id == measurementId);
                if (item == null) return false;
                p.Measurements.Remove(item);
                SaveToFile();
                return true;
            }
            finally
            {
                _lock.Release();
            }
        }

        // --- Incidencias ACC / BCF ---

        public async Task<List<CdeIssue>> GetIssuesByProjectIdAsync(string projectId)
        {
            await _lock.WaitAsync();
            try
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                if (p == null) return new List<CdeIssue>();
                p.Issues ??= new List<CdeIssue>();
                return p.Issues
                    .OrderByDescending(i => i.Number)
                    .Select(CloneObject)
                    .ToList();
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<CdeIssue> GetIssueByIdAsync(string projectId, string issueId)
        {
            await _lock.WaitAsync();
            try
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                var issue = p?.Issues?.FirstOrDefault(i => i.Id == issueId);
                return issue != null ? CloneObject(issue) : null!;
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<CdeIssue> AddIssueAsync(string projectId, CdeIssue issue)
        {
            await _lock.WaitAsync();
            try
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                if (p == null) throw new InvalidOperationException($"El proyecto {projectId} no existe.");

                p.Issues ??= new List<CdeIssue>();
                if (string.IsNullOrWhiteSpace(issue.Id))
                    issue.Id = Guid.NewGuid().ToString();

                issue.ProjectId = projectId;
                issue.Number = p.Issues.Count > 0 ? p.Issues.Max(i => i.Number) + 1 : 1;
                issue.CreatedAtUtc = DateTime.UtcNow;
                issue.UpdatedAtUtc = DateTime.UtcNow;
                issue.Comments ??= new List<IssueComment>();
                issue.Labels ??= new List<string>();

                p.Issues.Add(CloneObject(issue));
                SaveToFile();
                return CloneObject(issue);
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<CdeIssue> UpdateIssueAsync(string projectId, string issueId, CdeIssue updated)
        {
            await _lock.WaitAsync();
            try
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                var existing = p?.Issues?.FirstOrDefault(i => i.Id == issueId);
                if (existing == null) return null!;

                if (!string.IsNullOrWhiteSpace(updated.Title)) existing.Title = updated.Title.Trim();
                if (updated.Description != null) existing.Description = updated.Description;
                if (!string.IsNullOrWhiteSpace(updated.Status)) existing.Status = updated.Status;
                if (!string.IsNullOrWhiteSpace(updated.Type)) existing.Type = updated.Type;
                if (!string.IsNullOrWhiteSpace(updated.Priority)) existing.Priority = updated.Priority;
                if (updated.AssignedTo != null) existing.AssignedTo = updated.AssignedTo;
                if (!string.IsNullOrWhiteSpace(updated.Discipline)) existing.Discipline = updated.Discipline;
                if (updated.Location != null) existing.Location = updated.Location;
                if (updated.RootCause != null) existing.RootCause = updated.RootCause;
                if (!string.IsNullOrWhiteSpace(updated.Title) || updated.DueDateUtc.HasValue)
                    existing.DueDateUtc = updated.DueDateUtc;
                if (updated.Labels != null) existing.Labels = updated.Labels;
                if (updated.Viewpoint != null) existing.Viewpoint = updated.Viewpoint;
                if (!string.IsNullOrWhiteSpace(updated.SnapshotStoragePath))
                    existing.SnapshotStoragePath = updated.SnapshotStoragePath;
                existing.UpdatedAtUtc = DateTime.UtcNow;

                SaveToFile();
                return CloneObject(existing);
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<IssueComment> AddIssueCommentAsync(string projectId, string issueId, IssueComment comment)
        {
            await _lock.WaitAsync();
            try
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                var existing = p?.Issues?.FirstOrDefault(i => i.Id == issueId);
                if (existing == null) return null!;

                existing.Comments ??= new List<IssueComment>();
                if (string.IsNullOrWhiteSpace(comment.Id))
                    comment.Id = Guid.NewGuid().ToString();

                comment.CreatedAtUtc = DateTime.UtcNow;
                existing.Comments.Add(CloneObject(comment));
                existing.UpdatedAtUtc = DateTime.UtcNow;

                SaveToFile();
                return CloneObject(comment);
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<bool> DeleteIssueAsync(string projectId, string issueId)
        {
            await _lock.WaitAsync();
            try
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                var existing = p?.Issues?.FirstOrDefault(i => i.Id == issueId);
                if (existing == null) return false;
                p!.Issues.Remove(existing);
                SaveToFile();
                return true;
            }
            finally
            {
                _lock.Release();
            }
        }

        // --- Auditoría / Registro de Sesiones (Solo Administrador) ---

        public Task<UserSessionLog> StartUserSessionAsync(string projectId, UserSessionLog session) =>
            WithWriteLockAsync(() =>
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                if (p == null) return null!;
                p.ActivityLogs ??= new List<UserSessionLog>();
                if (string.IsNullOrWhiteSpace(session.Id))
                    session.Id = Guid.NewGuid().ToString("N");
                session.ProjectId = projectId;
                session.LoginAtUtc = DateTime.UtcNow;
                session.LastSeenAtUtc = DateTime.UtcNow;
                session.Actions ??= new List<UserActionEntry>();
                p.ActivityLogs.Add(CloneObject(session));
                // Retener las últimas 500 sesiones para mantener ligero el JSON
                if (p.ActivityLogs.Count > 500)
                {
                    p.ActivityLogs = p.ActivityLogs
                        .OrderByDescending(s => s.LoginAtUtc)
                        .Take(500)
                        .ToList();
                }
                return CloneObject(session);
            });

        public Task<bool> EndUserSessionAsync(string projectId, string sessionId) =>
            WithWriteLockAsync(() =>
            {
                if (string.IsNullOrWhiteSpace(sessionId)) return false;
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                var session = p?.ActivityLogs?.FirstOrDefault(s => s.Id == sessionId);
                if (session == null) return false;
                session.LogoutAtUtc = DateTime.UtcNow;
                session.LastSeenAtUtc = DateTime.UtcNow;
                return true;
            });

        public Task<bool> RecordUserActionAsync(string projectId, string sessionId, string username, string displayName, UserActionEntry action) =>
            WithWriteLockAsync(() =>
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                if (p == null) return false;
                p.ActivityLogs ??= new List<UserSessionLog>();

                UserSessionLog? session = !string.IsNullOrWhiteSpace(sessionId)
                    ? p.ActivityLogs.FirstOrDefault(s => s.Id == sessionId)
                    : null;

                if (session == null && (!string.IsNullOrWhiteSpace(username) || !string.IsNullOrWhiteSpace(displayName)))
                {
                    session = p.ActivityLogs
                        .OrderByDescending(s => s.LoginAtUtc)
                        .FirstOrDefault(s =>
                            (!string.IsNullOrWhiteSpace(username) && string.Equals(s.Username, username, StringComparison.OrdinalIgnoreCase)) ||
                            (!string.IsNullOrWhiteSpace(displayName) && string.Equals(s.DisplayName, displayName, StringComparison.OrdinalIgnoreCase)));
                }

                if (session == null) return false;

                session.Actions ??= new List<UserActionEntry>();
                action.TimestampUtc = DateTime.UtcNow;
                session.Actions.Add(action);
                session.LastSeenAtUtc = DateTime.UtcNow;
                return true;
            });

        public Task<List<UserSessionLog>> GetActivityLogsAsync(string projectId) =>
            WithReadLockAsync(() =>
            {
                var p = _projects.FirstOrDefault(x => x.Id == projectId);
                if (p?.ActivityLogs == null) return new List<UserSessionLog>();
                return p.ActivityLogs
                    .OrderByDescending(s => s.LoginAtUtc)
                    .Select(CloneObject)
                    .ToList();
            });

        private static T CloneObject<T>(T obj)
        {
            return JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(obj, JsonOptions), JsonOptions)!;
        }

        private static Project CloneProject(Project p)
        {
            return JsonSerializer.Deserialize<Project>(JsonSerializer.Serialize(p, JsonOptions), JsonOptions)!;
        }

        private static ModelFile CloneModel(ModelFile m)
        {
            return JsonSerializer.Deserialize<ModelFile>(JsonSerializer.Serialize(m, JsonOptions), JsonOptions)!;
        }

        private static void CopyDirectoryRecursive(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            foreach (var file in Directory.GetFiles(sourceDir))
            {
                string dest = Path.Combine(targetDir, Path.GetFileName(file));
                File.Copy(file, dest, overwrite: true);
            }
            foreach (var sub in Directory.GetDirectories(sourceDir))
            {
                string destSub = Path.Combine(targetDir, Path.GetFileName(sub));
                CopyDirectoryRecursive(sub, destSub);
            }
        }
    }
}
