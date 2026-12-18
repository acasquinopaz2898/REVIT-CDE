using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RevitCDE.Core.DTOs;
using RevitCDE.Core.Models;

namespace RevitCDE.Plugin.Services
{
    /// <summary>
    /// Cliente HTTP para comunicación entre Autodesk Revit 2024 y el servidor CDE.
    /// Maneja subidas multipart con cálculo de hash SHA-256 e intercambio de DTOs con Newtonsoft.Json nativo de Revit.
    /// </summary>
    public class CdeApiClient
    {
        private static readonly HttpClient _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(10)
        };

        public string BaseUrl { get; set; } = "http://localhost:5000";

        public CdeApiClient(string? baseUrl = null)
        {
            if (!string.IsNullOrEmpty(baseUrl))
            {
                BaseUrl = baseUrl.TrimEnd('/');
            }
        }

        public async Task<List<ProjectSummaryDto>> GetProjectsAsync()
        {
            string url = $"{BaseUrl}/api/projects";
            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<List<ProjectSummaryDto>>(json) ?? new List<ProjectSummaryDto>();
        }

        public async Task<List<ModelFileDto>> GetModelsByProjectAsync(string projectId)
        {
            string url = $"{BaseUrl}/api/projects/{projectId}/models";
            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<List<ModelFileDto>>(json) ?? new List<ModelFileDto>();
        }

        public async Task<ModelFileDto> CreateModelAsync(string projectId, string name, BimDiscipline discipline)
        {
            string url = $"{BaseUrl}/api/models";
            var req = new CreateModelFileRequest
            {
                ProjectId = projectId,
                Name = name,
                Discipline = discipline
            };

            string body = JsonConvert.SerializeObject(req);
            var content = new StringContent(body, Encoding.UTF8, "application/json");

            var response = await _httpClient.PostAsync(url, content);
            string json = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Error al registrar modelo en el CDE: {json}");
            }

            var model = JsonConvert.DeserializeObject<ModelFile>(json)!;
            return new ModelFileDto
            {
                Id = model.Id,
                ProjectId = model.ProjectId,
                Name = model.Name,
                Discipline = model.Discipline,
                CurrentVersionNumber = model.CurrentVersionNumber,
                IsLocked = model.IsLocked,
                LockedBy = model.LockedBy,
                LockedAtUtc = model.LockedAtUtc,
                TotalVersionsCount = model.Versions?.Count ?? 0
            };
        }

        public async Task<bool> DeleteModelAsync(string modelId)
        {
            string url = $"{BaseUrl}/api/models/{modelId}";
            var response = await _httpClient.DeleteAsync(url);
            return response.IsSuccessStatusCode;
        }

        public async Task<bool> DeleteVersionAsync(string versionId)
        {
            string url = $"{BaseUrl}/api/versions/{versionId}";
            var response = await _httpClient.DeleteAsync(url);
            return response.IsSuccessStatusCode;
        }

        public async Task<PluginStorageUsageDto?> GetStorageUsageAsync()
        {
            string url = $"{BaseUrl}/api/storage/usage";
            var response = await _httpClient.GetAsync(url);
            if (!response.IsSuccessStatusCode) return null;
            string json = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<PluginStorageUsageDto>(json);
        }

        public async Task<ProjectSummaryDto> CreateProjectAsync(string name, string code, string description)
        {
            string url = $"{BaseUrl}/api/projects";
            var req = new CreateProjectRequest
            {
                Name = name,
                Code = code,
                Description = description,
                CreatedBy = Environment.UserName
            };
            string body = JsonConvert.SerializeObject(req);
            var content = new StringContent(body, Encoding.UTF8, "application/json");
            var response = await _httpClient.PostAsync(url, content);
            string json = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Error al crear proyecto: {json}");
            }
            var p = JsonConvert.DeserializeObject<Project>(json)!;
            return new ProjectSummaryDto
            {
                Id = p.Id,
                Code = p.Code,
                Name = p.Name,
                Description = p.Description,
                CreatedAtUtc = p.CreatedAtUtc,
                TotalModelsCount = 0
            };
        }

        public async Task<List<ModelVersionDto>> GetVersionsByModelAsync(string modelId)
        {
            string url = $"{BaseUrl}/api/models/{modelId}/versions";
            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<List<ModelVersionDto>>(json) ?? new List<ModelVersionDto>();
        }

        public async Task<LockStatusDto> AcquireLockAsync(string modelId, string username, string hostname, string comment)
        {
            string url = $"{BaseUrl}/api/models/{modelId}/lock";
            var req = new LockRequest
            {
                Username = username,
                Hostname = hostname,
                Comment = comment
            };

            string body = JsonConvert.SerializeObject(req);
            var content = new StringContent(body, Encoding.UTF8, "application/json");

            var response = await _httpClient.PostAsync(url, content);
            string json = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Error al bloquear modelo: {json}");
            }

            return JsonConvert.DeserializeObject<LockStatusDto>(json)!;
        }

        public async Task<bool> ReleaseLockAsync(string modelId, string username)
        {
            string url = $"{BaseUrl}/api/models/{modelId}/unlock?username={Uri.EscapeDataString(username)}";
            var response = await _httpClient.PostAsync(url, null);
            return response.IsSuccessStatusCode;
        }

        /// <summary>
        /// Sube una nueva versión del archivo .rvt con cálculo previo de SHA-256 e incremento de versión.
        /// Transmite opcionalmente la representación geométrica .glb optimizada para visualización web.
        /// Utiliza FileShare.ReadWrite y copia temporal aislada para evitar conflictos de bloqueo con Revit.
        /// </summary>
        public async Task<UploadVersionResultDto> UploadVersionAsync(
            string modelId,
            string rvtFilePath,
            string commitMessage,
            string createdBy,
            string? webGlbFilePath = null,
            bool releaseLock = true,
            IProgress<(long uploadedBytes, long totalBytes)>? progress = null)
        {
            if (!File.Exists(rvtFilePath))
            {
                throw new FileNotFoundException($"El archivo de modelo no existe: {rvtFilePath}");
            }

            // 1. Copiar a un archivo temporal para evitar bloqueos con Autodesk Revit (FileShare.ReadWrite | FileShare.Delete)
            // Se implementa una política de reintentos con backoff progresivo para absorber bloqueos transitorios
            // de guardado en segundo plano de Revit, flush del sistema de archivos y antivirus.
            string tempRvt = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}_{Path.GetFileName(rvtFilePath)}");
            bool copySuccess = false;
            Exception? lastError = null;

            for (int attempt = 1; attempt <= 15; attempt++)
            {
                try
                {
                    using (var src = new FileStream(rvtFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, true))
                    using (var dst = new FileStream(tempRvt, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                    {
                        await src.CopyToAsync(dst);
                    }
                    copySuccess = true;
                    break;
                }
                catch (IOException ioEx)
                {
                    lastError = ioEx;
                    await Task.Delay(250);
                }
                catch (UnauthorizedAccessException uaEx)
                {
                    lastError = uaEx;
                    await Task.Delay(250);
                }
            }

            if (!copySuccess)
            {
                // Fallback: intentar copia directa con File.Copy
                try
                {
                    File.Copy(rvtFilePath, tempRvt, true);
                    copySuccess = true;
                }
                catch (Exception finalEx)
                {
                    throw new IOException(
                        $"No se pudo acceder al archivo '{Path.GetFileName(rvtFilePath)}' porque está siendo utilizado exclusivamente por Revit o el sistema operativo.\n\n" +
                        $"Detalle técnico: {finalEx.Message}\n\n" +
                        $"Sugerencia: Espere 2 segundos tras guardar en Revit y vuelva a presionar 'Subir Versión al CDE'.",
                        lastError ?? finalEx);
                }
            }

            try
            {
                // 2. Calcular hash SHA-256 del archivo temporal para validación de integridad
                string sha256Hash;
                using (var fileStream = File.OpenRead(tempRvt))
                using (var sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(fileStream);
                    sha256Hash = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                }

                long rvtBytes = new FileInfo(tempRvt).Length;
                long glbBytes = (!string.IsNullOrEmpty(webGlbFilePath) && File.Exists(webGlbFilePath))
                    ? new FileInfo(webGlbFilePath).Length
                    : 0;
                long combinedBytes = rvtBytes + glbBytes;

                // Para archivos mayores a 25 MB usar subida por fragmentos de 15 MB (evita límite 413 / timeouts del proxy de Railway)
                if (combinedBytes > 25L * 1024 * 1024)
                {
                    return await UploadInChunksAsync(
                        modelId,
                        Path.GetFileName(rvtFilePath),
                        tempRvt,
                        webGlbFilePath,
                        commitMessage,
                        createdBy,
                        sha256Hash,
                        releaseLock,
                        combinedBytes,
                        progress);
                }

                // 3. Preparar subida multipart directa para archivos pequeños (< 25 MB)
                string url = $"{BaseUrl}/api/models/{modelId}/versions/upload";
                using (var content = new MultipartFormDataContent())
                using (var fileStream = File.OpenRead(tempRvt))
                {
                    var streamContent = new ProgressableStreamContent(fileStream, progress);
                    streamContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

                    string fileName = Path.GetFileName(rvtFilePath);
                    content.Add(streamContent, "file", fileName);

                    // Adjuntar geometría web si está disponible
                    FileStream? glbStream = null;
                    if (!string.IsNullOrEmpty(webGlbFilePath) && File.Exists(webGlbFilePath))
                    {
                        glbStream = File.OpenRead(webGlbFilePath);
                        var glbContent = new StreamContent(glbStream);
                        glbContent.Headers.ContentType = new MediaTypeHeaderValue("model/gltf-binary");
                        content.Add(glbContent, "webGeometryFile", Path.GetFileName(webGlbFilePath));
                    }

                    content.Add(new StringContent(commitMessage ?? string.Empty), "commitMessage");
                    content.Add(new StringContent(createdBy ?? Environment.UserName), "createdBy");
                    content.Add(new StringContent(sha256Hash), "checksumSha256");
                    content.Add(new StringContent(releaseLock.ToString()), "releaseLock");

                    try
                    {
                        var response = await _httpClient.PostAsync(url, content);
                        string responseBody = await response.Content.ReadAsStringAsync();

                        if (!response.IsSuccessStatusCode)
                        {
                            throw new InvalidOperationException($"Error del servidor CDE ({(int)response.StatusCode} {response.ReasonPhrase}): {responseBody}");
                        }

                        return JsonConvert.DeserializeObject<UploadVersionResultDto>(responseBody)!;
                    }
                    finally
                    {
                        glbStream?.Dispose();
                    }
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(tempRvt))
                    {
                        File.Delete(tempRvt);
                    }
                }
                catch { }
            }
        }

        private async Task<UploadVersionResultDto> UploadInChunksAsync(
            string modelId,
            string originalFileName,
            string tempRvtPath,
            string? webGlbPath,
            string commitMessage,
            string createdBy,
            string sha256Hash,
            bool releaseLock,
            long totalBytes,
            IProgress<(long uploadedBytes, long totalBytes)>? progress)
        {
            const int chunkSize = 15 * 1024 * 1024; // 15 MB por chunk
            string uploadId = Guid.NewGuid().ToString("N");
            long uploadedTotal = 0;

            async Task SendFileChunksAsync(string filePath, string kind)
            {
                byte[] buffer = new byte[chunkSize];
                using var fs = File.OpenRead(filePath);
                int chunkIndex = 0;
                int bytesRead;
                while ((bytesRead = await fs.ReadAsync(buffer, 0, buffer.Length)) > 0)
                {
                    string chunkUrl = $"{BaseUrl}/api/models/{modelId}/versions/upload-chunk";
                    using var form = new MultipartFormDataContent();
                    form.Add(new StringContent(uploadId), "uploadId");
                    form.Add(new StringContent(kind), "kind");
                    form.Add(new StringContent(chunkIndex.ToString()), "chunkIndex");
                    var byteContent = new ByteArrayContent(buffer, 0, bytesRead);
                    byteContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                    form.Add(byteContent, "chunk", $"{kind}_{chunkIndex}.part");

                    var resp = await _httpClient.PostAsync(chunkUrl, form);
                    string body = await resp.Content.ReadAsStringAsync();
                    if (!resp.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException($"Error subiendo fragmento {chunkIndex + 1} ({(int)resp.StatusCode} {resp.ReasonPhrase}): {body}");
                    }

                    uploadedTotal += bytesRead;
                    progress?.Report((uploadedTotal, totalBytes));
                    chunkIndex++;
                }
            }

            await SendFileChunksAsync(tempRvtPath, "rvt");

            if (!string.IsNullOrEmpty(webGlbPath) && File.Exists(webGlbPath))
            {
                await SendFileChunksAsync(webGlbPath, "glb");
            }

            string commitUrl = $"{BaseUrl}/api/models/{modelId}/versions/commit-chunks";
            using var commitForm = new MultipartFormDataContent();
            commitForm.Add(new StringContent(uploadId), "uploadId");
            commitForm.Add(new StringContent(originalFileName), "fileName");
            commitForm.Add(new StringContent(commitMessage ?? string.Empty), "commitMessage");
            commitForm.Add(new StringContent(createdBy ?? Environment.UserName), "createdBy");
            commitForm.Add(new StringContent(sha256Hash), "checksumSha256");
            commitForm.Add(new StringContent(releaseLock.ToString()), "releaseLock");

            var commitResp = await _httpClient.PostAsync(commitUrl, commitForm);
            string commitBody = await commitResp.Content.ReadAsStringAsync();
            if (!commitResp.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Error confirmando fragmentos ({(int)commitResp.StatusCode} {commitResp.ReasonPhrase}): {commitBody}");
            }

            return JsonConvert.DeserializeObject<UploadVersionResultDto>(commitBody)!;
        }

        public async Task DownloadVersionAsync(string versionId, string destinationFilePath)
        {
            string url = $"{BaseUrl}/api/versions/{versionId}/download";
            var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();

            string dir = Path.GetDirectoryName(destinationFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using (var httpStream = await response.Content.ReadAsStreamAsync())
            using (var fileStream = new FileStream(destinationFilePath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                await httpStream.CopyToAsync(fileStream);
            }
        }

        public async Task<FederationManifestDto> GetFederationManifestAsync(string projectId)
        {
            string url = $"{BaseUrl}/api/federation/{projectId}";
            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<FederationManifestDto>(json)!;
        }

        public async Task<PluginUpdateInfoDto> CheckForPluginUpdateAsync()
        {
            string url = $"{BaseUrl}/api/updates/check";
            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<PluginUpdateInfoDto>(json)!;
        }

        public async Task DownloadUpdateBundleAsync(string destinationZipPath)
        {
            string url = $"{BaseUrl}/api/updates/bundle.zip";
            var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();

            string dir = Path.GetDirectoryName(destinationZipPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using (var httpStream = await response.Content.ReadAsStreamAsync())
            using (var fileStream = new FileStream(destinationZipPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                await httpStream.CopyToAsync(fileStream);
            }
        }

        // ================= PORTAL CLIENTE, BRANDING E INCIDENCIAS BCF =================

        public async Task<ClientPortalPublicInfoDto> GetClientPortalConfigAsync(string projectId)
        {
            string url = $"{BaseUrl}/api/projects/{projectId}/client-portal";
            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();
            string json = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<ClientPortalPublicInfoDto>(json)!;
        }

        public async Task<ClientPortalPublicInfoDto> UpdateClientPortalConfigAsync(string projectId, UpdateClientPortalConfigRequest req)
        {
            string url = $"{BaseUrl}/api/projects/{projectId}/client-portal";
            string body = JsonConvert.SerializeObject(req);
            var content = new StringContent(body, Encoding.UTF8, "application/json");
            var response = await _httpClient.PutAsync(url, content);
            string json = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Error al guardar configuración del Portal Cliente: {json}");
            }
            return JsonConvert.DeserializeObject<ClientPortalPublicInfoDto>(json)!;
        }

        public async Task RenameProjectAsync(string projectId, string newName)
        {
            if (string.IsNullOrWhiteSpace(newName)) return;
            string url = $"{BaseUrl}/api/projects/{projectId}";
            string body = JsonConvert.SerializeObject(new { name = newName.Trim() });
            var content = new StringContent(body, Encoding.UTF8, "application/json");
            var response = await _httpClient.PutAsync(url, content);
            response.EnsureSuccessStatusCode();
        }

        public async Task<ClientPortalPublicInfoDto> UploadCorporateLogoAsync(string projectId, string logoFilePath, BrandingPalette palette)
        {
            string url = $"{BaseUrl}/api/projects/{projectId}/client-portal/logo";
            using (var form = new MultipartFormDataContent())
            using (var fs = File.OpenRead(logoFilePath))
            {
                var fileContent = new StreamContent(fs);
                form.Add(fileContent, "logoFile", Path.GetFileName(logoFilePath));
                if (palette != null)
                {
                    form.Add(new StringContent(JsonConvert.SerializeObject(palette), Encoding.UTF8, "application/json"), "paletteJson");
                }
                var response = await _httpClient.PostAsync(url, form);
                string json = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException($"Error al subir logo corporativo: {json}");
                }
                return JsonConvert.DeserializeObject<ClientPortalPublicInfoDto>(json)!;
            }
        }

        public async Task<ClientPortalPublicInfoDto> DeleteCorporateLogoAsync(string projectId)
        {
            string url = $"{BaseUrl}/api/projects/{projectId}/client-portal/logo";
            var response = await _httpClient.DeleteAsync(url);
            string json = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Error al restaurar plantilla por defecto: {json}");
            }
            return JsonConvert.DeserializeObject<ClientPortalPublicInfoDto>(json)!;
        }

        public async Task<List<CdeIssueDto>> GetProjectIssuesAsync(string projectId)
        {
            string url = $"{BaseUrl}/api/projects/{projectId}/issues";
            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();
            string json = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<List<CdeIssueDto>>(json) ?? new List<CdeIssueDto>();
        }

        public async Task DownloadProjectBcfAsync(string projectId, string destinationBcfPath)
        {
            string url = $"{BaseUrl}/api/projects/{projectId}/issues/export/bcf";
            var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();

            string dir = Path.GetDirectoryName(destinationBcfPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using (var httpStream = await response.Content.ReadAsStreamAsync())
            using (var fileStream = new FileStream(destinationBcfPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                await httpStream.CopyToAsync(fileStream);
            }
        }

        public async Task<ImportBcfResultDto> ImportProjectBcfAsync(string projectId, string bcfFilePath, string importedBy)
        {
            string url = $"{BaseUrl}/api/projects/{projectId}/issues/import/bcf";
            using (var form = new MultipartFormDataContent())
            using (var fs = File.OpenRead(bcfFilePath))
            {
                form.Add(new StreamContent(fs), "bcfFile", Path.GetFileName(bcfFilePath));
                form.Add(new StringContent(importedBy ?? Environment.UserName), "importedBy");
                var response = await _httpClient.PostAsync(url, form);
                string json = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                    throw new InvalidOperationException($"Error al importar BCF: {json}");
                return JsonConvert.DeserializeObject<ImportBcfResultDto>(json)!;
            }
        }

        public async Task<IssueComment> AddIssueCommentAsync(string projectId, string issueId, string author, string text)
        {
            string url = $"{BaseUrl}/api/projects/{projectId}/issues/{issueId}/comments";
            string body = JsonConvert.SerializeObject(new AddIssueCommentRequest { Author = author, Text = text });
            var response = await _httpClient.PostAsync(url, new StringContent(body, Encoding.UTF8, "application/json"));
            string json = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"Error al agregar comentario: {json}");
            return JsonConvert.DeserializeObject<IssueComment>(json)!;
        }

        public async Task<List<ProjectUserDto>> GetProjectUsersAsync(string projectId)
        {
            string url = $"{BaseUrl}/api/projects/{projectId}/users";
            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();
            string json = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<List<ProjectUserDto>>(json) ?? new List<ProjectUserDto>();
        }

        public async Task<ProjectUserDto> UpsertProjectUserAsync(string projectId, CreateProjectUserRequest req)
        {
            string url = $"{BaseUrl}/api/projects/{projectId}/users";
            string body = JsonConvert.SerializeObject(req);
            var response = await _httpClient.PostAsync(url, new StringContent(body, Encoding.UTF8, "application/json"));
            string json = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"Error al guardar usuario: {json}");
            return JsonConvert.DeserializeObject<ProjectUserDto>(json)!;
        }

        public async Task DeleteProjectUserAsync(string projectId, string userId)
        {
            string url = $"{BaseUrl}/api/projects/{projectId}/users/{userId}";
            var response = await _httpClient.DeleteAsync(url);
            response.EnsureSuccessStatusCode();
        }
        public async Task<bool> SetVersionPublishedToClientAsync(string projectId, string versionId, bool publish)
        {
            var payload = new StringContent(JsonConvert.SerializeObject(new { publish }), Encoding.UTF8, "application/json");
            var res = await _httpClient.PutAsync($"{BaseUrl}/api/projects/{Uri.EscapeDataString(projectId)}/versions/{Uri.EscapeDataString(versionId)}/publish-client", payload);
            return res.IsSuccessStatusCode;
        }

        public async Task<bool> SetVersionClientDownloadAsync(string projectId, string versionId, bool allow)
        {
            var payload = new StringContent(JsonConvert.SerializeObject(new { allow }), Encoding.UTF8, "application/json");
            var res = await _httpClient.PutAsync($"{BaseUrl}/api/projects/{Uri.EscapeDataString(projectId)}/versions/{Uri.EscapeDataString(versionId)}/client-download", payload);
            return res.IsSuccessStatusCode;
        }
    }

    public class PluginStorageUsageDto
    {
        public long VolumeTotalBytes { get; set; }
        public long VolumeUsedBytes { get; set; }
        public long VolumeFreeBytes { get; set; }
        public long CdeFilesBytes { get; set; }
        public Dictionary<string, long> ModelUsedBytes { get; set; } = new Dictionary<string, long>();
    }

    /// <summary>
    /// StreamContent especializado que reporta el progreso de bytes transmitidos en tiempo real.
    /// </summary>
    public class ProgressableStreamContent : HttpContent
    {
        private const int DefaultBufferSize = 65536; // 64 KB
        private readonly Stream _content;
        private readonly int _bufferSize;
        private readonly IProgress<(long uploadedBytes, long totalBytes)>? _progress;

        public ProgressableStreamContent(Stream content, IProgress<(long uploadedBytes, long totalBytes)>? progress, int bufferSize = DefaultBufferSize)
        {
            _content = content ?? throw new ArgumentNullException(nameof(content));
            _progress = progress;
            _bufferSize = bufferSize;
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            byte[] buffer = new byte[_bufferSize];
            long totalLength = _content.Length;
            long uploaded = 0;

            _content.Position = 0;
            int bytesRead;
            while ((bytesRead = await _content.ReadAsync(buffer, 0, buffer.Length)) > 0)
            {
                await stream.WriteAsync(buffer, 0, bytesRead);
                uploaded += bytesRead;
                _progress?.Report((uploaded, totalLength));
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _content.Length;
            return true;
        }
    }
}
