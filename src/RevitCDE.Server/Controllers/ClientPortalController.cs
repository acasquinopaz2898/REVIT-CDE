using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RevitCDE.Core.DTOs;
using RevitCDE.Core.Interfaces;
using RevitCDE.Core.Models;
using RevitCDE.Server.Services;

namespace RevitCDE.Server.Controllers
{
    /// <summary>
    /// Controlador del Portal de Presentación para Clientes (solo visualización),
    /// Branding corporativo, Mediciones guardadas e Incidencias ACC con exportación BCF 2.1.
    /// </summary>
    [ApiController]
    public class ClientPortalController : ControllerBase
    {
        private readonly ICdeRepository _repository;
        private readonly IStorageService _storageService;
        private readonly ClientAuthService _authService;
        private readonly BcfExportService _bcfService;

        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        public ClientPortalController(
            ICdeRepository repository,
            IStorageService storageService,
            ClientAuthService authService,
            BcfExportService bcfService)
        {
            _repository = repository;
            _storageService = storageService;
            _authService = authService;
            _bcfService = bcfService;
        }

        // =========================================================================
        // 1. ADMINISTRACIÓN DEL PORTAL CLIENTE (Revit Plugin / Equipo Interno CDE)
        // =========================================================================

        [HttpGet("api/projects/{projectId}/client-portal")]
        public async Task<ActionResult<ClientPortalPublicInfoDto>> GetPortalConfigAdmin(string projectId)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound($"Proyecto no encontrado: {projectId}");

            return Ok(BuildPublicInfo(project));
        }

        [HttpPut("api/projects/{projectId}/client-portal")]
        public async Task<ActionResult<ClientPortalPublicInfoDto>> UpdatePortalConfigAdmin(
            string projectId,
            [FromBody] UpdateClientPortalConfigRequest req)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound($"Proyecto no encontrado: {projectId}");

            var cfg = project.ClientPortal ?? new ClientPortalConfig();
            cfg.Enabled = req.Enabled;

            if (req.ClearPassword)
            {
                cfg.PasswordHash = string.Empty;
                cfg.PasswordSalt = string.Empty;
            }
            else if (!string.IsNullOrWhiteSpace(req.NewPassword))
            {
                var (hash, salt) = _authService.HashPassword(req.NewPassword.Trim());
                cfg.PasswordHash = hash;
                cfg.PasswordSalt = salt;
            }

            if (req.ClientWelcomeTitle != null) cfg.ClientWelcomeTitle = req.ClientWelcomeTitle.Trim();
            if (req.ClientSubtitle != null) cfg.ClientSubtitle = req.ClientSubtitle.Trim();
            cfg.AllowClientIssues = req.AllowClientIssues;
            cfg.AllowClientBcfExport = req.AllowClientBcfExport;

            if (req.CustomTheme != null)
            {
                cfg.Theme = req.CustomTheme;
            }
            cfg.Theme ??= new BrandingPalette();

            await _repository.UpdateClientPortalConfigAsync(projectId, cfg);
            project.ClientPortal = cfg;
            return Ok(BuildPublicInfo(project));
        }

        [HttpPost("api/projects/{projectId}/client-portal/logo")]
        public async Task<ActionResult<ClientPortalPublicInfoDto>> UploadCorporateLogo(
            string projectId,
            IFormFile logoFile,
            [FromForm] string? paletteJson = null)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound($"Proyecto no encontrado: {projectId}");
            if (logoFile == null || logoFile.Length == 0) return BadRequest("Debe seleccionar una imagen corporativa.");

            string ext = Path.GetExtension(logoFile.FileName).ToLowerInvariant();
            string[] allowed = { ".png", ".jpg", ".jpeg", ".webp", ".svg", ".bmp" };
            if (!allowed.Contains(ext))
                return BadRequest("Formato no soportado. Use PNG, JPG, WEBP o SVG.");

            string relPath = $"projects/{projectId}/branding/corporate_logo{ext}";
            using (var stream = logoFile.OpenReadStream())
            {
                await _storageService.SaveFileAsync(relPath, stream);
            }

            var cfg = project.ClientPortal ?? new ClientPortalConfig();
            cfg.LogoStoragePath = relPath;

            if (!string.IsNullOrWhiteSpace(paletteJson))
            {
                try
                {
                    var parsed = JsonSerializer.Deserialize<BrandingPalette>(paletteJson, JsonOpts);
                    if (parsed != null)
                    {
                        parsed.IsCustomFromLogo = true;
                        cfg.Theme = parsed;
                    }
                }
                catch { }
            }

            await _repository.UpdateClientPortalConfigAsync(projectId, cfg);
            project.ClientPortal = cfg;
            return Ok(BuildPublicInfo(project));
        }

        [HttpDelete("api/projects/{projectId}/client-portal/logo")]
        public async Task<ActionResult<ClientPortalPublicInfoDto>> DeleteCorporateLogo(string projectId)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound($"Proyecto no encontrado: {projectId}");

            var cfg = project.ClientPortal ?? new ClientPortalConfig();
            if (!string.IsNullOrEmpty(cfg.LogoStoragePath))
            {
                await _storageService.DeleteFileAsync(cfg.LogoStoragePath);
            }

            cfg.LogoStoragePath = string.Empty;
            cfg.Theme = new BrandingPalette(); // Restaura plantilla por defecto
            await _repository.UpdateClientPortalConfigAsync(projectId, cfg);

            project.ClientPortal = cfg;
            return Ok(BuildPublicInfo(project));
        }

        // =========================================================================
        // 2. ACCESO PÚBLICO + LOGIN + STREAM SOLO VISUALIZACIÓN PARA CLIENTES
        // =========================================================================

        /// <summary>
        /// Resuelve una URL amigable (/p/nombre-del-proyecto) o código a su ProjectId real.
        /// </summary>
        [HttpGet("api/client/resolve/{slugOrId}")]
        public async Task<ActionResult> ResolveProjectSlug(string slugOrId)
        {
            if (string.IsNullOrWhiteSpace(slugOrId)) return BadRequest("Identificador vacío.");
            string target = slugOrId.Trim();
            string targetSlug = ToSlug(target);

            var all = await _repository.GetAllProjectsAsync();
            var match = all.FirstOrDefault(p =>
                string.Equals(p.Id, target, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.Code, target, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ToSlug(p.ClientPortal?.ClientWelcomeTitle), targetSlug, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ToSlug(p.Name), targetSlug, StringComparison.OrdinalIgnoreCase));

            if (match == null) return NotFound($"Proyecto no encontrado para '{slugOrId}'.");

            string effectiveTitle = !string.IsNullOrWhiteSpace(match.ClientPortal?.ClientWelcomeTitle)
                ? match.ClientPortal!.ClientWelcomeTitle
                : match.Name;

            return Ok(new
            {
                projectId = match.Id,
                slug = ToSlug(effectiveTitle, match.Id),
                projectName = match.Name
            });
        }

        [HttpGet("api/client/projects/{projectId}/info")]
        public async Task<ActionResult<ClientPortalPublicInfoDto>> GetClientPublicInfo(string projectId)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound("Proyecto no encontrado.");
            return Ok(BuildPublicInfo(project));
        }

        [HttpGet("api/client/projects/{projectId}/logo")]
        public async Task<IActionResult> GetCorporateLogo(string projectId)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            string logoPath = project?.ClientPortal?.LogoStoragePath ?? string.Empty;
            if (string.IsNullOrEmpty(logoPath) || !await _storageService.FileExistsAsync(logoPath))
                return NotFound();

            var stream = await _storageService.GetFileStreamAsync(logoPath);
            string ext = Path.GetExtension(logoPath).ToLowerInvariant();
            string contentType = ext switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                ".svg" => "image/svg+xml",
                ".bmp" => "image/bmp",
                _ => "application/octet-stream"
            };
            Response.Headers["Cache-Control"] = "no-cache";
            return File(stream, contentType);
        }

        [HttpPost("api/client/projects/{projectId}/login")]
        public async Task<ActionResult<ClientLoginResponse>> ClientLogin(
            string projectId,
            [FromBody] ClientLoginRequest req)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound(new ClientLoginResponse { Success = false, Message = "Proyecto no encontrado." });

            var cfg = project.ClientPortal ?? new ClientPortalConfig();
            if (!cfg.Enabled)
            {
                return StatusCode(403, new ClientLoginResponse
                {
                    Success = false,
                    Message = "El Portal Cliente está desactivado para este proyecto."
                });
            }

            bool requiresPwd = !string.IsNullOrEmpty(cfg.PasswordHash);
            if (requiresPwd && !_authService.VerifyPassword(req.Password ?? string.Empty, cfg.PasswordHash, cfg.PasswordSalt))
            {
                return Unauthorized(new ClientLoginResponse
                {
                    Success = false,
                    Message = "Contraseña incorrecta. Verifica con tu coordinador BIM."
                });
            }

            string viewerName = string.IsNullOrWhiteSpace(req.ViewerName) ? "Cliente" : req.ViewerName.Trim();
            var (token, expires) = _authService.IssueToken(projectId, viewerName);

            return Ok(new ClientLoginResponse
            {
                Success = true,
                Token = token,
                ViewerName = viewerName,
                ExpiresAtUtc = expires,
                Message = "Acceso autorizado en modo solo visualización."
            });
        }

        /// <summary>
        /// Manifiesto de federación exclusivo para clientes: NUNCA incluye URLs de descarga .rvt.
        /// </summary>
        [HttpGet("api/client/projects/{projectId}/manifest")]
        public async Task<ActionResult<ClientFederationManifestDto>> GetClientManifest(string projectId)
        {
            var (ok, project, errorResult) = await ValidateClientAccessAsync(projectId);
            if (!ok) return errorResult!;

            var models = await _repository.GetModelsByProjectIdAsync(projectId);
            var manifest = new ClientFederationManifestDto
            {
                ProjectId = project!.Id,
                ProjectCode = project.Code,
                ProjectName = project.Name,
                ProjectDescription = project.Description,
                GeneratedAtUtc = DateTime.UtcNow,
                Portal = BuildPublicInfo(project),
                Models = new List<ClientModelItemDto>()
            };

            foreach (var m in models)
            {
                var versions = await _repository.GetVersionsByModelIdAsync(m.Id);
                var latest = versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
                if (latest == null) continue;

                var verSummaries = versions.OrderByDescending(v => v.VersionNumber).Select(v => new ClientVersionSummaryDto
                {
                    Id = v.Id,
                    VersionNumber = v.VersionNumber,
                    CommitMessage = v.CommitMessage,
                    CreatedBy = v.CreatedBy,
                    CreatedAtUtc = v.CreatedAtUtc,
                    HasWebGeometry = !string.IsNullOrEmpty(v.WebGeometryStoragePath),
                    StreamGeometryUrl = $"/api/client/projects/{projectId}/geometry/{v.Id}"
                }).ToList();

                manifest.Models.Add(new ClientModelItemDto
                {
                    ModelId = m.Id,
                    ModelName = m.Name,
                    Discipline = m.Discipline,
                    VersionNumber = latest.VersionNumber,
                    ActiveVersionId = latest.Id,
                    StreamGeometryUrl = $"/api/client/projects/{projectId}/geometry/{latest.Id}",
                    LastUpdatedUtc = latest.CreatedAtUtc,
                    CommitMessage = latest.CommitMessage,
                    Versions = verSummaries
                });
            }

            return Ok(manifest);
        }

        /// <summary>
        /// Entrega únicamente la geometría web 3D (.glb) en modo inline para el visor del cliente.
        /// Bloquea cualquier acceso a archivos nativos .rvt o modelos de otros proyectos.
        /// </summary>
        [HttpGet("api/client/projects/{projectId}/geometry/{versionId}")]
        public async Task<IActionResult> StreamClientGeometry(string projectId, string versionId)
        {
            var (ok, project, errorResult) = await ValidateClientAccessAsync(projectId);
            if (!ok) return errorResult!;

            // Verificar estrictamente que la versión pertenezca a este proyecto
            var models = await _repository.GetModelsByProjectIdAsync(projectId);
            ModelVersion? matchedVersion = null;
            foreach (var m in models)
            {
                var versions = await _repository.GetVersionsByModelIdAsync(m.Id);
                matchedVersion = versions.FirstOrDefault(v => v.Id == versionId);
                if (matchedVersion != null) break;
            }

            if (matchedVersion == null)
                return NotFound("Versión no encontrada en este proyecto.");

            if (string.IsNullOrEmpty(matchedVersion.WebGeometryStoragePath) ||
                !await _storageService.FileExistsAsync(matchedVersion.WebGeometryStoragePath))
            {
                return NotFound("Este modelo aún no tiene geometría 3D web generada.");
            }

            var stream = await _storageService.GetFileStreamAsync(matchedVersion.WebGeometryStoragePath);
            Response.Headers["Content-Disposition"] = "inline";
            Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(stream, "model/gltf-binary");
        }

        // =========================================================================
        // 3. MEDICIONES GUARDADAS (CON CÁMARA Y UNIDADES)
        // =========================================================================

        [HttpGet("api/projects/{projectId}/measurements")]
        public async Task<ActionResult<List<SavedMeasurement>>> GetMeasurements(string projectId)
        {
            var list = await _repository.GetMeasurementsByProjectIdAsync(projectId);
            return Ok(list);
        }

        [HttpPost("api/projects/{projectId}/measurements")]
        public async Task<ActionResult<SavedMeasurement>> CreateMeasurement(
            string projectId,
            [FromBody] CreateMeasurementRequest req)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound("Proyecto no encontrado.");

            var m = new SavedMeasurement
            {
                ProjectId = projectId,
                Label = string.IsNullOrWhiteSpace(req.Label) ? $"Medición {DateTime.Now:HH:mm:ss}" : req.Label.Trim(),
                Notes = req.Notes ?? string.Empty,
                Type = string.IsNullOrWhiteSpace(req.Type) ? "distance" : req.Type,
                PointA = req.PointA ?? new double[3],
                PointB = req.PointB ?? new double[3],
                DistanceMeters = req.DistanceMeters,
                PreferredUnit = string.IsNullOrWhiteSpace(req.PreferredUnit) ? "m" : req.PreferredUnit,
                Camera = req.Camera ?? new CameraViewpoint(),
                CreatedBy = string.IsNullOrWhiteSpace(req.CreatedBy) ? "Cliente" : req.CreatedBy.Trim()
            };

            var saved = await _repository.AddMeasurementAsync(projectId, m);
            return Ok(saved);
        }

        [HttpDelete("api/projects/{projectId}/measurements/{measurementId}")]
        public async Task<IActionResult> DeleteMeasurement(string projectId, string measurementId)
        {
            bool deleted = await _repository.DeleteMeasurementAsync(projectId, measurementId);
            if (!deleted) return NotFound();
            return Ok(new { Deleted = true });
        }

        // =========================================================================
        // 4. INCIDENCIAS ESTILO ACC + EXPORTACIÓN BCF 2.1
        // =========================================================================

        [HttpGet("api/projects/{projectId}/issues")]
        public async Task<ActionResult<List<CdeIssueDto>>> GetIssues(string projectId)
        {
            var issues = await _repository.GetIssuesByProjectIdAsync(projectId);
            var dtos = issues.Select(i => MapIssueDto(projectId, i)).ToList();
            return Ok(dtos);
        }

        [HttpPost("api/projects/{projectId}/issues")]
        public async Task<ActionResult<CdeIssueDto>> CreateIssue(
            string projectId,
            [FromBody] CreateIssueRequest req)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound("Proyecto no encontrado.");
            if (string.IsNullOrWhiteSpace(req.Title)) return BadRequest("El título de la incidencia es obligatorio.");

            string issueId = Guid.NewGuid().ToString();
            string snapshotRelPath = string.Empty;

            if (!string.IsNullOrWhiteSpace(req.SnapshotBase64))
            {
                try
                {
                    string b64 = req.SnapshotBase64;
                    int commaIdx = b64.IndexOf(',');
                    if (commaIdx >= 0) b64 = b64.Substring(commaIdx + 1);
                    byte[] pngBytes = Convert.FromBase64String(b64);
                    snapshotRelPath = $"projects/{projectId}/issues/{issueId}.png";
                    using var ms = new MemoryStream(pngBytes);
                    await _storageService.SaveFileAsync(snapshotRelPath, ms);
                }
                catch { }
            }

            var issue = new CdeIssue
            {
                Id = issueId,
                ProjectId = projectId,
                Title = req.Title.Trim(),
                Description = req.Description ?? string.Empty,
                Status = string.IsNullOrWhiteSpace(req.Status) ? "Open" : req.Status,
                Type = string.IsNullOrWhiteSpace(req.Type) ? "Observación Cliente" : req.Type,
                Priority = string.IsNullOrWhiteSpace(req.Priority) ? "Media" : req.Priority,
                AssignedTo = req.AssignedTo ?? string.Empty,
                Discipline = string.IsNullOrWhiteSpace(req.Discipline) ? "Arquitectura" : req.Discipline,
                Location = req.Location ?? string.Empty,
                RootCause = req.RootCause ?? string.Empty,
                DueDateUtc = req.DueDateUtc,
                CreatedBy = string.IsNullOrWhiteSpace(req.CreatedBy) ? "Cliente" : req.CreatedBy.Trim(),
                PinPosition = req.PinPosition ?? new double[3],
                PinNormal = req.PinNormal ?? new double[] { 0, 1, 0 },
                LinkedModelId = req.LinkedModelId ?? string.Empty,
                LinkedElementId = req.LinkedElementId ?? string.Empty,
                LinkedElementGuid = req.LinkedElementGuid ?? string.Empty,
                LinkedElementName = req.LinkedElementName ?? string.Empty,
                Viewpoint = req.Viewpoint ?? new CameraViewpoint(),
                SnapshotStoragePath = snapshotRelPath,
                Labels = req.Labels ?? new List<string>()
            };

            var saved = await _repository.AddIssueAsync(projectId, issue);
            return Ok(MapIssueDto(projectId, saved));
        }

        [HttpPut("api/projects/{projectId}/issues/{issueId}")]
        public async Task<ActionResult<CdeIssueDto>> UpdateIssue(
            string projectId,
            string issueId,
            [FromBody] UpdateIssueRequest req)
        {
            var patch = new CdeIssue
            {
                Title = req.Title ?? string.Empty,
                Description = req.Description,
                Status = req.Status ?? string.Empty,
                Type = req.Type ?? string.Empty,
                Priority = req.Priority ?? string.Empty,
                AssignedTo = req.AssignedTo,
                Discipline = req.Discipline ?? string.Empty,
                Location = req.Location,
                RootCause = req.RootCause,
                DueDateUtc = req.DueDateUtc,
                Labels = req.Labels
            };

            var updated = await _repository.UpdateIssueAsync(projectId, issueId, patch);
            if (updated == null) return NotFound("Incidencia no encontrada.");
            return Ok(MapIssueDto(projectId, updated));
        }

        [HttpPost("api/projects/{projectId}/issues/{issueId}/comments")]
        public async Task<ActionResult<IssueComment>> AddComment(
            string projectId,
            string issueId,
            [FromBody] AddIssueCommentRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.Text))
                return BadRequest("El comentario no puede estar vacío.");

            var comment = new IssueComment
            {
                Author = string.IsNullOrWhiteSpace(req.Author) ? "Cliente" : req.Author.Trim(),
                Text = req.Text.Trim()
            };

            var saved = await _repository.AddIssueCommentAsync(projectId, issueId, comment);
            if (saved == null) return NotFound("Incidencia no encontrada.");
            return Ok(saved);
        }

        [HttpDelete("api/projects/{projectId}/issues/{issueId}")]
        public async Task<IActionResult> DeleteIssue(string projectId, string issueId)
        {
            var existing = await _repository.GetIssueByIdAsync(projectId, issueId);
            if (existing == null) return NotFound();
            if (!string.IsNullOrEmpty(existing.SnapshotStoragePath))
            {
                await _storageService.DeleteFileAsync(existing.SnapshotStoragePath);
            }
            await _repository.DeleteIssueAsync(projectId, issueId);
            return Ok(new { Deleted = true });
        }

        [HttpGet("api/projects/{projectId}/issues/{issueId}/snapshot")]
        public async Task<IActionResult> GetIssueSnapshot(string projectId, string issueId)
        {
            var issue = await _repository.GetIssueByIdAsync(projectId, issueId);
            if (issue == null || string.IsNullOrEmpty(issue.SnapshotStoragePath) ||
                !await _storageService.FileExistsAsync(issue.SnapshotStoragePath))
            {
                return NotFound();
            }

            var stream = await _storageService.GetFileStreamAsync(issue.SnapshotStoragePath);
            return File(stream, "image/png");
        }

        /// <summary>
        /// Exporta todas las incidencias del proyecto en formato estándar buildingSMART BCF 2.1 (.bcf).
        /// </summary>
        [HttpGet("api/projects/{projectId}/issues/export/bcf")]
        public async Task<IActionResult> ExportIssuesToBcf(string projectId, [FromQuery] string? status = null)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound("Proyecto no encontrado.");

            var issues = await _repository.GetIssuesByProjectIdAsync(projectId);
            if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                issues = issues.Where(i => string.Equals(i.Status, status, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            byte[] bcfBytes = await _bcfService.GenerateBcf21ArchiveAsync(project, issues);
            string safeCode = string.IsNullOrWhiteSpace(project.Code) ? project.Id : project.Code;
            string fileName = $"{safeCode}_Incidencias_{DateTime.UtcNow:yyyyMMdd_HHmm}.bcf";

            return File(bcfBytes, "application/octet-stream", fileName);
        }

        // =========================================================================
        // HELPERS PRIVADOS
        // =========================================================================

        private async Task<(bool ok, Project? project, ActionResult? error)> ValidateClientAccessAsync(string projectId)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return (false, null, NotFound("Proyecto no encontrado."));

            var cfg = project.ClientPortal ?? new ClientPortalConfig();
            if (!cfg.Enabled)
                return (false, null, StatusCode(403, "El Portal Cliente está desactivado para este proyecto."));

            bool requiresPwd = !string.IsNullOrEmpty(cfg.PasswordHash);
            if (!requiresPwd)
                return (true, project, null);

            string? token = Request.Headers["X-Client-Token"].FirstOrDefault();
            if (string.IsNullOrEmpty(token))
                token = Request.Query["token"].FirstOrDefault();

            if (!_authService.TryValidateToken(token, projectId, out _))
                return (false, null, Unauthorized("Sesión de cliente inválida o expirada. Ingrese la contraseña del proyecto."));

            return (true, project, null);
        }

        private static string ToSlug(string? text, string fallback = "proyecto")
        {
            if (string.IsNullOrWhiteSpace(text)) return fallback;
            string normalized = text.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (char ch in normalized)
            {
                var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
                if (cat != UnicodeCategory.NonSpacingMark) sb.Append(ch);
            }
            string clean = sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
            clean = Regex.Replace(clean, @"[^a-z0-9]+", "-").Trim('-');
            return string.IsNullOrWhiteSpace(clean) ? fallback : clean;
        }

        private static ClientPortalPublicInfoDto BuildPublicInfo(Project project)
        {
            var cfg = project.ClientPortal ?? new ClientPortalConfig();
            bool hasLogo = !string.IsNullOrEmpty(cfg.LogoStoragePath);
            string displayTitle = string.IsNullOrWhiteSpace(cfg.ClientWelcomeTitle) ? project.Name : cfg.ClientWelcomeTitle;

            return new ClientPortalPublicInfoDto
            {
                ProjectId = project.Id,
                Slug = ToSlug(displayTitle, project.Id),
                ProjectCode = project.Code,
                ProjectName = project.Name,
                ProjectDescription = project.Description,
                Enabled = cfg.Enabled,
                RequiresPassword = !string.IsNullOrEmpty(cfg.PasswordHash),
                WelcomeTitle = displayTitle,
                Subtitle = string.IsNullOrWhiteSpace(cfg.ClientSubtitle) ? "Revisión Interactiva de Avance BIM 3D" : cfg.ClientSubtitle,
                HasLogo = hasLogo,
                LogoUrl = hasLogo ? $"/api/client/projects/{project.Id}/logo?v={cfg.UpdatedAtUtc.Ticks}" : string.Empty,
                Theme = cfg.Theme ?? new BrandingPalette(),
                AllowClientIssues = cfg.AllowClientIssues,
                AllowClientBcfExport = cfg.AllowClientBcfExport
            };
        }

        private static CdeIssueDto MapIssueDto(string projectId, CdeIssue i)
        {
            bool hasSnap = !string.IsNullOrEmpty(i.SnapshotStoragePath);
            return new CdeIssueDto
            {
                Id = i.Id,
                Number = i.Number,
                ProjectId = projectId,
                Title = i.Title,
                Description = i.Description,
                Status = i.Status,
                Type = i.Type,
                Priority = i.Priority,
                AssignedTo = i.AssignedTo,
                Discipline = i.Discipline,
                Location = i.Location,
                RootCause = i.RootCause,
                DueDateUtc = i.DueDateUtc,
                CreatedBy = i.CreatedBy,
                CreatedAtUtc = i.CreatedAtUtc,
                UpdatedAtUtc = i.UpdatedAtUtc,
                PinPosition = i.PinPosition ?? new double[3],
                PinNormal = i.PinNormal ?? new double[] { 0, 1, 0 },
                LinkedModelId = i.LinkedModelId ?? string.Empty,
                LinkedElementId = i.LinkedElementId ?? string.Empty,
                LinkedElementGuid = i.LinkedElementGuid ?? string.Empty,
                LinkedElementName = i.LinkedElementName ?? string.Empty,
                Viewpoint = i.Viewpoint ?? new CameraViewpoint(),
                HasSnapshot = hasSnap,
                SnapshotUrl = hasSnap ? $"/api/projects/{projectId}/issues/{i.Id}/snapshot" : string.Empty,
                Comments = i.Comments ?? new List<IssueComment>(),
                Labels = i.Labels ?? new List<string>()
            };
        }
    }
}
