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
        private readonly BcfImportService _bcfImportService;

        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        public ClientPortalController(
            ICdeRepository repository,
            IStorageService storageService,
            ClientAuthService authService,
            BcfExportService bcfService,
            BcfImportService bcfImportService)
        {
            _repository = repository;
            _storageService = storageService;
            _authService = authService;
            _bcfService = bcfService;
            _bcfImportService = bcfImportService;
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
        // 1B. GESTIÓN DE USUARIOS POR PROYECTO (USUARIO + CONTRASEÑA + ROL)
        // =========================================================================

        [HttpGet("api/projects/{projectId}/users")]
        public async Task<ActionResult<List<ProjectUserDto>>> GetProjectUsers(string projectId)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound("Proyecto no encontrado.");

            var users = (project.ClientPortal?.Users ?? new List<ProjectUserAccount>())
                .Select(u => new ProjectUserDto
                {
                    Id = u.Id,
                    Username = u.Username,
                    DisplayName = u.DisplayName,
                    Role = u.Role,
                    CreatedAtUtc = u.CreatedAtUtc
                })
                .OrderBy(u => u.Username)
                .ToList();

            return Ok(users);
        }

        [HttpPost("api/projects/{projectId}/users")]
        public async Task<ActionResult<ProjectUserDto>> UpsertProjectUser(
            string projectId,
            [FromBody] CreateProjectUserRequest req)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound("Proyecto no encontrado.");
            if (string.IsNullOrWhiteSpace(req.Username)) return BadRequest("El nombre de usuario es obligatorio.");

            var cfg = project.ClientPortal ?? new ClientPortalConfig();
            cfg.Users ??= new List<ProjectUserAccount>();

            string uname = req.Username.Trim().ToLowerInvariant();
            var existing = cfg.Users.FirstOrDefault(u => string.Equals(u.Username, uname, StringComparison.OrdinalIgnoreCase));

            if (existing == null)
            {
                if (string.IsNullOrWhiteSpace(req.Password))
                    return BadRequest("La contraseña es obligatoria para crear un usuario nuevo.");

                var (hash, salt) = _authService.HashPassword(req.Password.Trim());
                existing = new ProjectUserAccount
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Username = uname,
                    DisplayName = string.IsNullOrWhiteSpace(req.DisplayName) ? req.Username.Trim() : req.DisplayName.Trim(),
                    Role = string.IsNullOrWhiteSpace(req.Role) ? "Cliente" : req.Role.Trim(),
                    PasswordHash = hash,
                    PasswordSalt = salt,
                    CreatedAtUtc = DateTime.UtcNow
                };
                cfg.Users.Add(existing);
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(req.DisplayName)) existing.DisplayName = req.DisplayName.Trim();
                if (!string.IsNullOrWhiteSpace(req.Role)) existing.Role = req.Role.Trim();
                if (!string.IsNullOrWhiteSpace(req.Password))
                {
                    var (hash, salt) = _authService.HashPassword(req.Password.Trim());
                    existing.PasswordHash = hash;
                    existing.PasswordSalt = salt;
                }
            }

            await _repository.UpdateClientPortalConfigAsync(projectId, cfg);
            return Ok(new ProjectUserDto
            {
                Id = existing.Id,
                Username = existing.Username,
                DisplayName = existing.DisplayName,
                Role = existing.Role,
                CreatedAtUtc = existing.CreatedAtUtc
            });
        }

        [HttpDelete("api/projects/{projectId}/users/{userId}")]
        public async Task<IActionResult> DeleteProjectUser(string projectId, string userId)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound("Proyecto no encontrado.");

            var cfg = project.ClientPortal ?? new ClientPortalConfig();
            cfg.Users ??= new List<ProjectUserAccount>();
            var target = cfg.Users.FirstOrDefault(u => u.Id == userId);
            if (target == null) return NotFound("Usuario no encontrado.");

            cfg.Users.Remove(target);
            await _repository.UpdateClientPortalConfigAsync(projectId, cfg);
            return Ok(new { Deleted = true });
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

            var users = cfg.Users ?? new List<ProjectUserAccount>();
            string viewerName = string.IsNullOrWhiteSpace(req.ViewerName) ? "Cliente" : req.ViewerName.Trim();
            string resolvedUsername = string.Empty;
            string resolvedRole = "Cliente";

            if (users.Count > 0)
            {
                // Autenticación individual por Usuario + Contraseña (con fallback a ViewerName y coincidencia de credencial)
                string rawUser = !string.IsNullOrWhiteSpace(req.Username) ? req.Username : req.ViewerName;
                string uname = (rawUser ?? string.Empty).Trim().ToLowerInvariant();

                var user = users.FirstOrDefault(u =>
                    string.Equals(u.Username, uname, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(u.DisplayName, uname, StringComparison.OrdinalIgnoreCase));

                // Fallback de conveniencia: si solo hay un usuario o el usuario escribió su nombre/apodo
                if (user == null)
                {
                    user = users.FirstOrDefault(u => _authService.VerifyPassword(req.Password ?? string.Empty, u.PasswordHash, u.PasswordSalt));
                }

                if (user == null || !_authService.VerifyPassword(req.Password ?? string.Empty, user.PasswordHash, user.PasswordSalt))
                {
                    return Unauthorized(new ClientLoginResponse
                    {
                        Success = false,
                        Message = "Usuario o contraseña incorrectos. Verifica tus credenciales asignadas."
                    });
                }

                viewerName = !string.IsNullOrWhiteSpace(user.DisplayName) ? user.DisplayName : user.Username;
                resolvedUsername = user.Username;
                resolvedRole = user.Role;
            }
            else
            {
                // Fallback: contraseña única del proyecto (si aún no se han creado usuarios individuales)
                bool requiresPwd = !string.IsNullOrEmpty(cfg.PasswordHash);
                if (requiresPwd && !_authService.VerifyPassword(req.Password ?? string.Empty, cfg.PasswordHash, cfg.PasswordSalt))
                {
                    return Unauthorized(new ClientLoginResponse
                    {
                        Success = false,
                        Message = "Contraseña incorrecta. Verifica con tu coordinador BIM."
                    });
                }
            }

            var (token, expires) = _authService.IssueToken(projectId, viewerName);

            var session = await _repository.StartUserSessionAsync(projectId, new UserSessionLog
            {
                ProjectId = projectId,
                Username = string.IsNullOrWhiteSpace(resolvedUsername) ? viewerName : resolvedUsername,
                DisplayName = viewerName,
                Role = resolvedRole
            });

            return Ok(new ClientLoginResponse
            {
                Success = true,
                Token = token,
                Username = resolvedUsername,
                ViewerName = viewerName,
                Role = resolvedRole,
                SessionId = session?.Id ?? string.Empty,
                ExpiresAtUtc = expires,
                Message = "Acceso autorizado."
            });
        }

        [HttpPost("api/client/projects/{projectId}/logout")]
        public async Task<IActionResult> ClientLogout(
            string projectId,
            [FromQuery] string? sessionId = null,
            [FromBody] ClientLogoutRequest? req = null)
        {
            string sid = !string.IsNullOrWhiteSpace(req?.SessionId) ? req.SessionId : (sessionId ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(sid))
            {
                await _repository.EndUserSessionAsync(projectId, sid);
            }
            return Ok(new { LoggedOut = true });
        }

        [HttpPost("api/client/projects/{projectId}/activity")]
        public async Task<IActionResult> RecordClientActivity(
            string projectId,
            [FromBody] RecordActivityRequest req)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.Summary))
                return BadRequest();

            await _repository.RecordUserActionAsync(
                projectId,
                req.SessionId,
                req.Username,
                req.DisplayName,
                new UserActionEntry
                {
                    ActionType = string.IsNullOrWhiteSpace(req.ActionType) ? "Acción" : req.ActionType.Trim(),
                    Summary = req.Summary.Trim()
                });
            return Ok(new { Recorded = true });
        }

        /// <summary>
        /// Devuelve el registro macro de sesiones (ingreso/salida) y el desglose de acciones.
        /// EXCLUSIVO para el Administrador Principal.
        /// </summary>
        [HttpGet("api/projects/{projectId}/activity-logs")]
        public async Task<ActionResult<List<UserSessionLog>>> GetActivityLogs(string projectId)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound("Proyecto no encontrado.");

            string token = Request.Headers["X-Client-Token"].FirstOrDefault() ?? string.Empty;
            bool isInternalHub = string.Equals(Request.Headers["X-Internal-Hub"].FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase);

            if (!isInternalHub)
            {
                if (!_authService.TryValidateToken(token, projectId, out var tokenPayload) || tokenPayload == null)
                    return Unauthorized("Token de sesión inválido o expirado.");

                string viewerName = tokenPayload.ViewerName ?? string.Empty;

                var users = project.ClientPortal?.Users ?? new List<ProjectUserAccount>();
                var caller = users.FirstOrDefault(u =>
                    string.Equals(u.DisplayName, viewerName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(u.Username, viewerName, StringComparison.OrdinalIgnoreCase));

                bool isAdmin = caller != null &&
                    (caller.Role ?? string.Empty).IndexOf("admin", StringComparison.OrdinalIgnoreCase) >= 0;

                if (!isAdmin)
                    return StatusCode(403, "Acceso denegado: el registro de actividad es exclusivo para el Administrador Principal.");
            }

            var logs = await _repository.GetActivityLogsAsync(projectId);
            return Ok(logs);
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
                var published = versions.Where(v => v.IsPublishedToClient).OrderByDescending(v => v.VersionNumber).ToList();
                // Compatibilidad retroactiva: si ninguna versión ha sido marcada aún, mostrar solo la última existente
                if (published.Count == 0 && versions.Count > 0)
                {
                    var fallbackLatest = versions.OrderByDescending(v => v.VersionNumber).First();
                    published.Add(fallbackLatest);
                }

                var latest = published.FirstOrDefault();
                if (latest == null) continue;

                var verSummaries = published.Select(v => new ClientVersionSummaryDto
                {
                    Id = v.Id,
                    VersionNumber = v.VersionNumber,
                    CommitMessage = v.CommitMessage,
                    CreatedBy = v.CreatedBy,
                    CreatedAtUtc = v.CreatedAtUtc,
                    HasWebGeometry = !string.IsNullOrEmpty(v.WebGeometryStoragePath),
                    StreamGeometryUrl = $"/api/client/projects/{projectId}/geometry/{v.Id}",
                    AllowClientDownload = v.AllowClientDownload,
                    DownloadUrl = v.AllowClientDownload
                        ? $"/api/client/projects/{projectId}/versions/{v.Id}/download"
                        : string.Empty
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
        /// Descarga de archivo .rvt desde el Portal Web: SOLO permitida si el Administrador habilitó
        /// explícitamente AllowClientDownload en esa versión específica.
        /// </summary>
        [HttpGet("api/client/projects/{projectId}/versions/{versionId}/download")]
        public async Task<IActionResult> DownloadClientVersion(
            string projectId,
            string versionId,
            [FromQuery] string? token = null)
        {
            if (!string.IsNullOrWhiteSpace(token) && !Request.Headers.ContainsKey("X-Client-Token"))
            {
                Request.Headers["X-Client-Token"] = token;
            }

            var (ok, _, errorResult) = await ValidateClientAccessAsync(projectId);
            if (!ok) return errorResult!;

            var models = await _repository.GetModelsByProjectIdAsync(projectId);
            ModelFile? ownerModel = null;
            ModelVersion? targetVersion = null;
            foreach (var m in models)
            {
                var v = m.Versions.FirstOrDefault(x => x.Id == versionId);
                if (v != null)
                {
                    ownerModel = m;
                    targetVersion = v;
                    break;
                }
            }

            if (targetVersion == null || ownerModel == null)
                return NotFound("Versión no encontrada en este proyecto.");

            if (!targetVersion.AllowClientDownload)
                return StatusCode(403, "La descarga de esta versión no está habilitada por el Administrador.");

            if (string.IsNullOrEmpty(targetVersion.StoragePath) || !await _storageService.FileExistsAsync(targetVersion.StoragePath))
                return NotFound("El archivo .rvt no se encuentra disponible en el almacenamiento.");

            var stream = await _storageService.GetFileStreamAsync(targetVersion.StoragePath);
            string baseName = Path.GetFileNameWithoutExtension(ownerModel.Name);
            string ext = Path.GetExtension(ownerModel.Name);
            string downloadName = $"{baseName}_V{targetVersion.VersionNumber}{ext}";
            return File(stream, "application/octet-stream", downloadName);
        }

        /// <summary>
        /// Habilita o deshabilita la descarga web de una versión específica para todas las cuentas del proyecto.
        /// Accesible para el Administrador Principal (desde la web) o desde el Plugin de Revit.
        /// </summary>
        [HttpPut("api/projects/{projectId}/versions/{versionId}/client-download")]
        public async Task<IActionResult> SetVersionClientDownload(
            string projectId,
            string versionId,
            [FromBody] SetVersionDownloadRequest req)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound("Proyecto no encontrado.");

            string token = Request.Headers["X-Client-Token"].FirstOrDefault() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(token))
            {
                if (!_authService.TryValidateToken(token, projectId, out var tokenPayload) || tokenPayload == null)
                    return Unauthorized("Token inválido o expirado.");

                var users = project.ClientPortal?.Users ?? new List<ProjectUserAccount>();
                var caller = users.FirstOrDefault(u =>
                    string.Equals(u.DisplayName, tokenPayload.ViewerName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(u.Username, tokenPayload.ViewerName, StringComparison.OrdinalIgnoreCase));
                bool isAdmin = caller != null &&
                    (caller.Role ?? string.Empty).IndexOf("admin", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isAdmin)
                    return StatusCode(403, "Solo el Administrador Principal puede habilitar o deshabilitar descargas.");
            }

            var updated = await _repository.SetVersionClientDownloadAsync(versionId, req?.Allow ?? false);
            if (updated == null) return NotFound("Versión no encontrada.");

            return Ok(new
            {
                versionId = updated.Id,
                versionNumber = updated.VersionNumber,
                allowClientDownload = updated.AllowClientDownload
            });
        }

        /// <summary>
        /// Autoriza o retira la publicación de una versión interna hacia la plataforma del Cliente.
        /// </summary>
        [HttpPut("api/projects/{projectId}/versions/{versionId}/publish-client")]
        public async Task<IActionResult> SetVersionPublishedToClient(
            string projectId,
            string versionId,
            [FromBody] SetVersionPublishRequest req)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound("Proyecto no encontrado.");

            var updated = await _repository.SetVersionPublishedToClientAsync(versionId, req?.Publish ?? false);
            if (updated == null) return NotFound("Versión no encontrada.");

            return Ok(new
            {
                versionId = updated.Id,
                versionNumber = updated.VersionNumber,
                isPublishedToClient = updated.IsPublishedToClient
            });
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
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound("Proyecto no encontrado.");

            var list = await _repository.GetMeasurementsByProjectIdAsync(projectId);

            string? token = Request.Headers["X-Client-Token"].FirstOrDefault();
            if (_authService.TryValidateToken(token, projectId, out var payload) && payload != null)
            {
                var cfg = project.ClientPortal ?? new ClientPortalConfig();
                var user = cfg.Users?.FirstOrDefault(u =>
                    string.Equals(u.Username, payload.ViewerName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(u.DisplayName, payload.ViewerName, StringComparison.OrdinalIgnoreCase));

                string role = user?.Role ?? "Cliente";
                if (string.Equals(role, "Cliente", StringComparison.OrdinalIgnoreCase))
                {
                    list = list.Where(m =>
                        string.Equals(m.CreatedBy, payload.ViewerName, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(m.CreatedBy, user?.DisplayName, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(m.CreatedBy, user?.Username, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(m.CreatedBy, "Cliente", StringComparison.OrdinalIgnoreCase)
                    ).ToList();
                }
            }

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
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound("Proyecto no encontrado.");

            var issues = await _repository.GetIssuesByProjectIdAsync(projectId);

            string? token = Request.Headers["X-Client-Token"].FirstOrDefault();
            if (_authService.TryValidateToken(token, projectId, out var payload) && payload != null)
            {
                var cfg = project.ClientPortal ?? new ClientPortalConfig();
                var user = cfg.Users?.FirstOrDefault(u =>
                    string.Equals(u.Username, payload.ViewerName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(u.DisplayName, payload.ViewerName, StringComparison.OrdinalIgnoreCase));

                string role = user?.Role ?? "Cliente";

                // Si el rol es Cliente: solo ve sus incidencias, las de tipo Observación Cliente o asignadas al cliente
                if (string.Equals(role, "Cliente", StringComparison.OrdinalIgnoreCase))
                {
                    issues = issues.Where(i =>
                        string.Equals(i.CreatedBy, payload.ViewerName, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(i.CreatedBy, user?.DisplayName, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(i.CreatedBy, user?.Username, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(i.CreatedBy, "Cliente", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(i.AssignedTo, payload.ViewerName, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(i.AssignedTo, user?.DisplayName, StringComparison.OrdinalIgnoreCase) ||
                        i.Type.Contains("Cliente", StringComparison.OrdinalIgnoreCase) ||
                        i.Labels.Any(l => l.Contains("Cliente", StringComparison.OrdinalIgnoreCase) || l.Contains("Público", StringComparison.OrdinalIgnoreCase))
                    ).ToList();
                }
                // Si el rol es "Auditor BIM" o "Administrador Principal": ven todo lo del cliente y todo lo del equipo.
            }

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
            string sid = Request.Headers["X-Session-Id"].FirstOrDefault() ?? string.Empty;
            await _repository.RecordUserActionAsync(projectId, sid, string.Empty, saved.CreatedBy, new UserActionEntry
            {
                ActionType = "Incidencia creada",
                Summary = $"Creó Incidencia #{saved.Number}: {saved.Title}"
            });
            return Ok(MapIssueDto(projectId, saved));
        }

        [HttpPut("api/projects/{projectId}/issues/{issueId}")]
        public async Task<ActionResult<CdeIssueDto>> UpdateIssue(
            string projectId,
            string issueId,
            [FromBody] UpdateIssueRequest req)
        {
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
                Labels = req.Labels,
                Viewpoint = req.Viewpoint,
                SnapshotStoragePath = snapshotRelPath
            };

            var updated = await _repository.UpdateIssueAsync(projectId, issueId, patch);
            if (updated == null) return NotFound("Incidencia no encontrada.");
            string sid = Request.Headers["X-Session-Id"].FirstOrDefault() ?? string.Empty;
            string actType = !string.IsNullOrWhiteSpace(req.SnapshotBase64) ? "Recaptura de vista" : "Incidencia editada";
            string actDesc = !string.IsNullOrWhiteSpace(req.SnapshotBase64)
                ? $"Recapturó vista y corte en Incidencia #{updated.Number}: {updated.Title}"
                : $"Editó Incidencia #{updated.Number}: {updated.Title} (Estado: {updated.Status})";
            await _repository.RecordUserActionAsync(projectId, sid, string.Empty, string.Empty, new UserActionEntry
            {
                ActionType = actType,
                Summary = actDesc
            });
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
            string sid = Request.Headers["X-Session-Id"].FirstOrDefault() ?? string.Empty;
            await _repository.RecordUserActionAsync(projectId, sid, string.Empty, saved.Author, new UserActionEntry
            {
                ActionType = "Comentario",
                Summary = $"Comentó en incidencia: \"{saved.Text}\""
            });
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
            string sid = Request.Headers["X-Session-Id"].FirstOrDefault() ?? string.Empty;
            await _repository.RecordUserActionAsync(projectId, sid, string.Empty, string.Empty, new UserActionEntry
            {
                ActionType = "Incidencia eliminada",
                Summary = $"Eliminó Incidencia #{existing.Number}: {existing.Title}"
            });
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
        /// Importa un archivo estándar BCF 2.0 / 2.1 (.bcf / .bcfzip) y registra sus incidencias, vistas y capturas en el proyecto.
        /// </summary>
        [HttpPost("api/projects/{projectId}/issues/import/bcf")]
        [RequestSizeLimit(209715200)] // 200 MB
        public async Task<ActionResult<ImportBcfResultDto>> ImportIssuesFromBcf(
            string projectId,
            IFormFile bcfFile,
            [FromForm] string? importedBy = null)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound("Proyecto no encontrado.");
            if (bcfFile == null || bcfFile.Length == 0) return BadRequest("Seleccione un archivo .bcf o .bcfzip válido.");

            using var stream = bcfFile.OpenReadStream();
            var parsed = await _bcfImportService.ParseBcfArchiveAsync(
                projectId,
                stream,
                string.IsNullOrWhiteSpace(importedBy) ? "Auditor BIM" : importedBy.Trim());

            var savedDtos = new List<CdeIssueDto>();
            foreach (var iss in parsed)
            {
                var saved = await _repository.AddIssueAsync(projectId, iss);
                savedDtos.Add(MapIssueDto(projectId, saved));
            }

            return Ok(new ImportBcfResultDto
            {
                ImportedCount = savedDtos.Count,
                Message = $"{savedDtos.Count} incidencia(s) importada(s) desde {bcfFile.FileName}.",
                Issues = savedDtos
            });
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

            bool requiresPwd = !string.IsNullOrEmpty(cfg.PasswordHash) || (cfg.Users != null && cfg.Users.Count > 0);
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

            bool hasUsers = cfg.Users != null && cfg.Users.Count > 0;
            return new ClientPortalPublicInfoDto
            {
                ProjectId = project.Id,
                Slug = ToSlug(displayTitle, project.Id),
                ProjectCode = project.Code,
                ProjectName = project.Name,
                ProjectDescription = project.Description,
                Enabled = cfg.Enabled,
                RequiresPassword = hasUsers || !string.IsNullOrEmpty(cfg.PasswordHash),
                RequiresUsername = hasUsers,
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
