using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using RevitCDE.Core.DTOs;
using RevitCDE.Core.Interfaces;

namespace RevitCDE.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class FederationController : ControllerBase
    {
        private readonly ICdeRepository _repository;
        private readonly IStorageService _storageService;

        public FederationController(ICdeRepository repository, IStorageService storageService)
        {
            _repository = repository;
            _storageService = storageService;
        }

        /// <summary>
        /// Obtiene el manifiesto de federación para el proyecto especificado.
        /// Retorna la última versión activa de cada modelo (o versiones específicas) lista para cargar en el visor 3D Web.
        /// </summary>
        [HttpGet("{projectId}")]
        public async Task<ActionResult<FederationManifestDto>> GetFederationManifest(string projectId)
        {
            var project = await _repository.GetProjectByIdAsync(projectId);
            if (project == null) return NotFound($"Proyecto no encontrado: {projectId}");

            var models = await _repository.GetModelsByProjectIdAsync(projectId);

            var manifest = new FederationManifestDto
            {
                ProjectId = project.Id,
                ProjectName = project.Name,
                GeneratedAtUtc = DateTime.UtcNow,
                Models = new List<FederatedModelItemDto>()
            };

            foreach (var m in models)
            {
                var versions = await _repository.GetVersionsByModelIdAsync(m.Id);
                var latestVersion = versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();

                if (latestVersion != null)
                {
                    string webGeometryUrl = _storageService.GetPublicUrl(latestVersion.WebGeometryStoragePath);
                    string rvtUrl = $"/api/versions/{latestVersion.Id}/download";

                    var versionDtos = versions.OrderByDescending(v => v.VersionNumber).Select(v => new ModelVersionDto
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

                    manifest.Models.Add(new FederatedModelItemDto
                    {
                        ModelId = m.Id,
                        ModelName = m.Name,
                        Discipline = m.Discipline,
                        VersionNumber = latestVersion.VersionNumber,
                        WebGeometryUrl = webGeometryUrl,
                        RvtDownloadUrl = rvtUrl,
                        ChecksumSha256 = latestVersion.ChecksumSha256,
                        IsLocked = m.IsLocked,
                        LockedBy = m.LockedBy,
                        LockedAtUtc = m.LockedAtUtc,
                        Versions = versionDtos
                    });
                }
            }

            return Ok(manifest);
        }
    }
}
