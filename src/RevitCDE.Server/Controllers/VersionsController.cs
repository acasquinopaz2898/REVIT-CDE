using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RevitCDE.Core.DTOs;
using RevitCDE.Core.Interfaces;
using RevitCDE.Core.Models;

namespace RevitCDE.Server.Controllers
{
    [ApiController]
    public class VersionsController : ControllerBase
    {
        private readonly ICdeRepository _repository;
        private readonly IStorageService _storageService;

        public VersionsController(ICdeRepository repository, IStorageService storageService)
        {
            _repository = repository;
            _storageService = storageService;
        }

        [HttpGet("api/models/{modelId}/versions")]
        public async Task<ActionResult<List<ModelVersionDto>>> GetVersions(string modelId)
        {
            var versions = await _repository.GetVersionsByModelIdAsync(modelId);
            var dtos = versions.Select(v => new ModelVersionDto
            {
                Id = v.Id,
                ModelFileId = v.ModelFileId,
                VersionNumber = v.VersionNumber,
                CommitMessage = v.CommitMessage,
                CreatedBy = v.CreatedBy,
                CreatedAtUtc = v.CreatedAtUtc,
                FileSizeBytes = v.FileSizeBytes,
                ChecksumSha256 = v.ChecksumSha256,
                State = v.State,
                HasWebGeometry = !string.IsNullOrEmpty(v.WebGeometryStoragePath),
                IsPublishedToClient = v.IsPublishedToClient,
                AllowClientDownload = v.AllowClientDownload
            }).ToList();

            return Ok(dtos);
        }

        [HttpGet("api/versions/{versionId}")]
        public async Task<ActionResult<ModelVersionDto>> GetVersionById(string versionId)
        {
            var v = await _repository.GetVersionByIdAsync(versionId);
            if (v == null) return NotFound($"Versión no encontrada: {versionId}");

            var dto = new ModelVersionDto
            {
                Id = v.Id,
                ModelFileId = v.ModelFileId,
                VersionNumber = v.VersionNumber,
                CommitMessage = v.CommitMessage,
                CreatedBy = v.CreatedBy,
                CreatedAtUtc = v.CreatedAtUtc,
                FileSizeBytes = v.FileSizeBytes,
                ChecksumSha256 = v.ChecksumSha256,
                State = v.State,
                HasWebGeometry = !string.IsNullOrEmpty(v.WebGeometryStoragePath),
                IsPublishedToClient = v.IsPublishedToClient,
                AllowClientDownload = v.AllowClientDownload
            };
            return Ok(dto);
        }

        [HttpDelete("api/versions/{versionId}")]
        public async Task<IActionResult> DeleteVersion(string versionId)
        {
            var v = await _repository.GetVersionByIdAsync(versionId);
            if (v == null) return NotFound($"Versión no encontrada: {versionId}");

            if (!string.IsNullOrEmpty(v.StoragePath))
                await _storageService.DeleteFileAsync(v.StoragePath);

            if (!string.IsNullOrEmpty(v.WebGeometryStoragePath))
                await _storageService.DeleteFileAsync(v.WebGeometryStoragePath);

            await _repository.DeleteVersionAsync(versionId);
            return Ok(new { Deleted = true, VersionId = versionId, v.VersionNumber });
        }

        [HttpPost("api/models/{modelId}/versions/upload")]
        [RequestSizeLimit(1073741824)] // 1 GB límite
        public async Task<ActionResult<UploadVersionResultDto>> UploadVersion(
            string modelId,
            IFormFile file,
            IFormFile? webGeometryFile,
            [FromForm] string commitMessage,
            [FromForm] string createdBy,
            [FromForm] string? checksumSha256,
            [FromForm] bool releaseLock = true)
        {
            if (file == null || file.Length == 0)
            {
                return BadRequest("El archivo de modelo es requerido y no puede estar vacío.");
            }

            var model = await _repository.GetModelByIdAsync(modelId);
            if (model == null)
            {
                return NotFound($"El modelo con ID {modelId} no existe.");
            }

            Console.WriteLine($"[CDE-SERVER] Recibiendo subida de versión para '{model.Name}' ({file.Length / (1024.0 * 1024.0):F2} MB) de usuario '{createdBy}'...");

            // Validar bloqueo: Si está bloqueado por otro usuario, no se permite la subida
            if (model.IsLocked && !string.IsNullOrEmpty(model.LockedBy) && model.LockedBy != createdBy)
            {
                return Conflict(new UploadVersionResultDto
                {
                    Success = false,
                    Message = $"No se puede subir la versión. El modelo está bloqueado exclusivamente por {model.LockedBy}."
                });
            }

            // Validación de Seguridad y Calidad ISO 9001:
            // Prohibir sobrescritura cruzada entre especialidades (ej: subir EST sobre ARQ)
            // Se normalizan sufijos de versionado automático (ej. EST_V4 se reconoce como EST)
            string cleanFileName = Path.GetFileName(file.FileName);
            string fileBase = Regex.Replace(Path.GetFileNameWithoutExtension(cleanFileName), @"[_\-\s]+[vV]\d+$", "");
            string modelBase = Regex.Replace(Path.GetFileNameWithoutExtension(model.Name), @"[_\-\s]+[vV]\d+$", "");

            if (!string.Equals(fileBase, modelBase, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new UploadVersionResultDto
                {
                    Success = false,
                    Message = $"Bloqueo de Calidad ISO 9001: El archivo '{cleanFileName}' no coincide con el modelo registrado '{model.Name}'. No se permite sobrescribir un modelo con un archivo de nombre o especialidad diferente."
                });
            }

            int targetVersionNumber = model.CurrentVersionNumber + 1;
            string targetFileName = model.Name;
            string rvtStorageRelative = $"projects/{model.ProjectId}/{model.Id}/v{targetVersionNumber}/{targetFileName}";

            // 1. Guardar archivo principal (.rvt o .ifc) y calcular SHA-256
            string calculatedHash = string.Empty;
            using (var memoryStream = new MemoryStream())
            {
                await file.CopyToAsync(memoryStream);
                memoryStream.Position = 0;

                using (var sha = SHA256.Create())
                {
                    byte[] hashBytes = sha.ComputeHash(memoryStream);
                    calculatedHash = BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
                }

                memoryStream.Position = 0;
                await _storageService.SaveFileAsync(rvtStorageRelative, memoryStream);
            }

            // Verificar integridad si se envió hash
            if (!string.IsNullOrEmpty(checksumSha256) &&
                !string.Equals(checksumSha256, calculatedHash, StringComparison.OrdinalIgnoreCase))
            {
                await _storageService.DeleteFileAsync(rvtStorageRelative);
                return BadRequest("Falla de integridad: El hash SHA-256 enviado no coincide con el archivo recibido.");
            }

            // 2. Procesar geometría web ligera (.glb / .frag)
            string baseName = Path.GetFileNameWithoutExtension(cleanFileName);
            string webStorageRelative = $"projects/{model.ProjectId}/{model.Id}/v{targetVersionNumber}/web/{baseName}.glb";

            if (webGeometryFile != null && webGeometryFile.Length > 0)
            {
                using (var webStream = webGeometryFile.OpenReadStream())
                {
                    await _storageService.SaveFileAsync(webStorageRelative, webStream);
                }
            }

            // 3. Crear registro inmutable de versión
            var newVersion = new ModelVersion
            {
                ModelFileId = modelId,
                CommitMessage = string.IsNullOrWhiteSpace(commitMessage) ? $"Actualización v{targetVersionNumber}" : commitMessage,
                CreatedBy = string.IsNullOrWhiteSpace(createdBy) ? "Usuario CDE" : createdBy,
                FileSizeBytes = file.Length,
                ChecksumSha256 = calculatedHash,
                StoragePath = rvtStorageRelative,
                WebGeometryStoragePath = webStorageRelative,
                State = VersionState.Shared
            };

            var added = await _repository.AddVersionAsync(modelId, newVersion);

            if (releaseLock && model.IsLocked)
            {
                await _repository.ReleaseLockAsync(modelId, createdBy);
            }

            Console.WriteLine($"[CDE-SERVER] ¡ÉXITO! Versión V{added.VersionNumber} guardada y confirmada para '{model.Name}'. Cerrojo liberado={releaseLock}.");

            return Ok(new UploadVersionResultDto
            {
                Success = true,
                Message = $"Versión V{added.VersionNumber} subida y registrada exitosamente.",
                NewVersionNumber = added.VersionNumber,
                Version = new ModelVersionDto
                {
                    Id = added.Id,
                    ModelFileId = added.ModelFileId,
                    VersionNumber = added.VersionNumber,
                    CommitMessage = added.CommitMessage,
                    CreatedBy = added.CreatedBy,
                    CreatedAtUtc = added.CreatedAtUtc,
                    FileSizeBytes = added.FileSizeBytes,
                    ChecksumSha256 = added.ChecksumSha256,
                    State = added.State,
                    HasWebGeometry = true
                }
            });
        }

        [HttpPost("api/models/{modelId}/versions/upload-chunk")]
        [RequestSizeLimit(104857600)] // 100 MB por chunk
        public async Task<IActionResult> UploadVersionChunk(
            string modelId,
            [FromForm] string uploadId,
            [FromForm] string kind,
            [FromForm] int chunkIndex,
            IFormFile chunk)
        {
            if (string.IsNullOrWhiteSpace(uploadId) || chunk == null || chunk.Length == 0)
                return BadRequest("Chunk o uploadId inválido.");

            string safeId = Regex.Replace(uploadId, @"[^a-zA-Z0-9_\-]", "");
            string safeKind = string.Equals(kind, "glb", StringComparison.OrdinalIgnoreCase) ? "glb" : "rvt";
            string chunkDir = Path.Combine(Path.GetTempPath(), "cde_chunks", safeId);
            Directory.CreateDirectory(chunkDir);

            string chunkPath = Path.Combine(chunkDir, $"{safeKind}_{chunkIndex:D6}.part");
            using (var fs = new FileStream(chunkPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await chunk.CopyToAsync(fs);
            }
            return Ok(new { Received = true, ChunkIndex = chunkIndex, Kind = safeKind });
        }

        [HttpPost("api/models/{modelId}/versions/commit-chunks")]
        public async Task<ActionResult<UploadVersionResultDto>> CommitVersionChunks(
            string modelId,
            [FromForm] string uploadId,
            [FromForm] string fileName,
            [FromForm] string commitMessage,
            [FromForm] string createdBy,
            [FromForm] string? checksumSha256,
            [FromForm] bool releaseLock = true)
        {
            var model = await _repository.GetModelByIdAsync(modelId);
            if (model == null) return NotFound($"El modelo con ID {modelId} no existe.");

            if (model.IsLocked && !string.IsNullOrEmpty(model.LockedBy) && model.LockedBy != createdBy)
            {
                return Conflict(new UploadVersionResultDto
                {
                    Success = false,
                    Message = $"No se puede subir la versión. El modelo está bloqueado exclusivamente por {model.LockedBy}."
                });
            }

            string cleanFileName = Path.GetFileName(fileName ?? model.Name);
            string fileBase = Regex.Replace(Path.GetFileNameWithoutExtension(cleanFileName), @"[_\-\s]+[vV]\d+$", "");
            string modelBase = Regex.Replace(Path.GetFileNameWithoutExtension(model.Name), @"[_\-\s]+[vV]\d+$", "");
            if (!string.Equals(fileBase, modelBase, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new UploadVersionResultDto
                {
                    Success = false,
                    Message = $"Bloqueo de Calidad ISO 9001: El archivo '{cleanFileName}' no coincide con '{model.Name}'."
                });
            }

            string safeId = Regex.Replace(uploadId ?? string.Empty, @"[^a-zA-Z0-9_\-]", "");
            string chunkDir = Path.Combine(Path.GetTempPath(), "cde_chunks", safeId);
            if (!Directory.Exists(chunkDir))
                return BadRequest("No se encontraron los fragmentos de la subida.");

            string mergedRvt = Path.Combine(chunkDir, "merged.rvt");
            string mergedGlb = Path.Combine(chunkDir, "merged.glb");

            try
            {
                var rvtParts = Directory.GetFiles(chunkDir, "rvt_*.part").OrderBy(p => p).ToArray();
                if (rvtParts.Length == 0) return BadRequest("No se recibieron fragmentos del archivo principal.");

                using (var outRvt = new FileStream(mergedRvt, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    foreach (var part in rvtParts)
                    {
                        using (var inPart = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            await inPart.CopyToAsync(outRvt);
                        }
                        try { System.IO.File.Delete(part); } catch { }
                    }
                }

                string calculatedHash;
                long rvtLength;
                using (var rvtRead = new FileStream(mergedRvt, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    rvtLength = rvtRead.Length;
                    using var sha = SHA256.Create();
                    byte[] hashBytes = sha.ComputeHash(rvtRead);
                    calculatedHash = BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
                }

                if (!string.IsNullOrEmpty(checksumSha256) &&
                    !string.Equals(checksumSha256, calculatedHash, StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest("Falla de integridad: El hash SHA-256 enviado no coincide con los fragmentos ensamblados.");
                }

                int targetVersionNumber = model.CurrentVersionNumber + 1;
                string rvtStorageRelative = $"projects/{model.ProjectId}/{model.Id}/v{targetVersionNumber}/{model.Name}";

                using (var rvtRead = new FileStream(mergedRvt, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    await _storageService.SaveFileAsync(rvtStorageRelative, rvtRead);
                }
                try { System.IO.File.Delete(mergedRvt); } catch { }

                string baseName = Path.GetFileNameWithoutExtension(cleanFileName);
                string webStorageRelative = $"projects/{model.ProjectId}/{model.Id}/v{targetVersionNumber}/web/{baseName}.glb";
                bool hasWeb = false;

                var glbParts = Directory.GetFiles(chunkDir, "glb_*.part").OrderBy(p => p).ToArray();
                if (glbParts.Length > 0)
                {
                    using (var outGlb = new FileStream(mergedGlb, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        foreach (var part in glbParts)
                        {
                            using (var inPart = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read))
                            {
                                await inPart.CopyToAsync(outGlb);
                            }
                            try { System.IO.File.Delete(part); } catch { }
                        }
                    }
                    using (var glbRead = new FileStream(mergedGlb, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        await _storageService.SaveFileAsync(webStorageRelative, glbRead);
                    }
                    try { System.IO.File.Delete(mergedGlb); } catch { }
                    hasWeb = true;
                }

                var newVersion = new ModelVersion
                {
                    ModelFileId = modelId,
                    CommitMessage = string.IsNullOrWhiteSpace(commitMessage) ? $"Actualización v{targetVersionNumber}" : commitMessage,
                    CreatedBy = string.IsNullOrWhiteSpace(createdBy) ? "Usuario CDE" : createdBy,
                    FileSizeBytes = rvtLength,
                    ChecksumSha256 = calculatedHash,
                    StoragePath = rvtStorageRelative,
                    WebGeometryStoragePath = hasWeb ? webStorageRelative : string.Empty,
                    State = VersionState.Shared
                };

                var added = await _repository.AddVersionAsync(modelId, newVersion);
                if (releaseLock && model.IsLocked)
                    await _repository.ReleaseLockAsync(modelId, createdBy);

                return Ok(new UploadVersionResultDto
                {
                    Success = true,
                    Message = $"Versión V{added.VersionNumber} subida y registrada exitosamente.",
                    NewVersionNumber = added.VersionNumber,
                    Version = new ModelVersionDto
                    {
                        Id = added.Id,
                        ModelFileId = added.ModelFileId,
                        VersionNumber = added.VersionNumber,
                        CommitMessage = added.CommitMessage,
                        CreatedBy = added.CreatedBy,
                        CreatedAtUtc = added.CreatedAtUtc,
                        FileSizeBytes = added.FileSizeBytes,
                        ChecksumSha256 = added.ChecksumSha256,
                        State = added.State,
                        HasWebGeometry = hasWeb,
                        IsPublishedToClient = added.IsPublishedToClient,
                        AllowClientDownload = added.AllowClientDownload
                    }
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CDE-SERVER] Error en CommitVersionChunks: {ex}");
                return StatusCode(500, $"Error ensamblando o guardando archivos en servidor: {ex.Message}");
            }
            finally
            {
                try { if (Directory.Exists(chunkDir)) Directory.Delete(chunkDir, true); } catch { }
            }
        }

        [HttpPost("api/storage/cleanup-orphans")]
        public async Task<IActionResult> CleanupOrphanedStorage([FromServices] IConfiguration config)
        {
            string rootCfg = config["CdeStorage:RootPath"] ?? "cde_storage";
            string storageRoot = Path.IsPathRooted(rootCfg) ? rootCfg : Path.Combine(AppContext.BaseDirectory, rootCfg);
            var projects = await _repository.GetAllProjectsAsync();

            var validPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in projects)
            {
                foreach (var m in p.Models ?? new List<ModelFile>())
                {
                    foreach (var v in m.Versions ?? new List<ModelVersion>())
                    {
                        if (!string.IsNullOrEmpty(v.StoragePath))
                            validPaths.Add(Path.GetFullPath(Path.Combine(storageRoot, v.StoragePath)));
                        if (!string.IsNullOrEmpty(v.WebGeometryStoragePath))
                            validPaths.Add(Path.GetFullPath(Path.Combine(storageRoot, v.WebGeometryStoragePath)));
                    }
                }
            }

            long deletedBytes = 0;
            int deletedFiles = 0;
            string projectsDir = Path.Combine(storageRoot, "projects");
            if (Directory.Exists(projectsDir))
            {
                foreach (var file in Directory.GetFiles(projectsDir, "*", SearchOption.AllDirectories))
                {
                    string full = Path.GetFullPath(file);
                    // Preservar branding y capturas de incidencias
                    if (full.Contains($"{Path.DirectorySeparatorChar}branding{Path.DirectorySeparatorChar}") ||
                        full.Contains($"{Path.DirectorySeparatorChar}issues{Path.DirectorySeparatorChar}"))
                    {
                        continue;
                    }
                    if (!validPaths.Contains(full))
                    {
                        try
                        {
                            deletedBytes += new FileInfo(full).Length;
                            System.IO.File.Delete(full);
                            deletedFiles++;
                        }
                        catch { }
                    }
                }
            }

            string tmpChunks = Path.Combine(Path.GetTempPath(), "cde_chunks");
            if (Directory.Exists(tmpChunks))
            {
                try { Directory.Delete(tmpChunks, true); } catch { }
            }

            long freeMb = 0;
            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(storageRoot)) ?? "/");
                freeMb = drive.AvailableFreeSpace / (1024 * 1024);
            }
            catch { }

            return Ok(new
            {
                DeletedFiles = deletedFiles,
                FreedMb = Math.Round(deletedBytes / (1024.0 * 1024.0), 2),
                AvailableFreeMb = freeMb
            });
        }

        [HttpGet("api/versions/{versionId}/download")]
        public async Task<IActionResult> DownloadRvt(string versionId)
        {
            var version = await _repository.GetVersionByIdAsync(versionId);
            if (version == null) return NotFound($"Versión no encontrada: {versionId}");

            if (!await _storageService.FileExistsAsync(version.StoragePath))
            {
                return NotFound("El archivo físico no se encuentra en el almacenamiento.");
            }

            var stream = await _storageService.GetFileStreamAsync(version.StoragePath);
            string downloadName = Path.GetFileName(version.StoragePath);
            return File(stream, "application/octet-stream", downloadName);
        }

        [HttpGet("api/versions/{versionId}/web-geometry")]
        public async Task<IActionResult> DownloadWebGeometry(string versionId)
        {
            var version = await _repository.GetVersionByIdAsync(versionId);
            if (version == null) return NotFound($"Versión no encontrada: {versionId}");

            if (string.IsNullOrEmpty(version.WebGeometryStoragePath) || !await _storageService.FileExistsAsync(version.WebGeometryStoragePath))
            {
                return NotFound("No existe geometría web 3D optimizada para esta versión.");
            }

            var stream = await _storageService.GetFileStreamAsync(version.WebGeometryStoragePath);
            string ext = Path.GetExtension(version.WebGeometryStoragePath).ToLowerInvariant();
            string contentType = ext == ".glb" ? "model/gltf-binary" : "application/octet-stream";

            return File(stream, contentType, Path.GetFileName(version.WebGeometryStoragePath));
        }
    }
}
