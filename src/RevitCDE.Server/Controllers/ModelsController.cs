using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using RevitCDE.Core.DTOs;
using RevitCDE.Core.Interfaces;
using RevitCDE.Core.Models;

namespace RevitCDE.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ModelsController : ControllerBase
    {
        private readonly ICdeRepository _repository;
        private readonly IStorageService _storageService;

        public ModelsController(ICdeRepository repository, IStorageService storageService)
        {
            _repository = repository;
            _storageService = storageService;
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<ModelFileDto>> GetById(string id)
        {
            var m = await _repository.GetModelByIdAsync(id);
            if (m == null) return NotFound($"Modelo no encontrado: {id}");

            var dto = new ModelFileDto
            {
                Id = m.Id,
                ProjectId = m.ProjectId,
                Name = m.Name,
                Discipline = m.Discipline,
                CurrentVersionNumber = m.CurrentVersionNumber,
                IsLocked = m.IsLocked,
                LockedBy = m.LockedBy,
                LockedAtUtc = m.LockedAtUtc,
                TotalVersionsCount = m.Versions.Count
            };
            return Ok(dto);
        }

        [HttpPost]
        public async Task<ActionResult<ModelFile>> Create([FromBody] CreateModelFileRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.Name))
            {
                return BadRequest("El nombre del archivo de modelo es obligatorio.");
            }

            var model = new ModelFile
            {
                ProjectId = req.ProjectId,
                Name = req.Name.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase) ? req.Name : req.Name + ".rvt",
                Discipline = req.Discipline
            };

            var created = await _repository.CreateModelAsync(model);
            return Ok(created);
        }

        [HttpPost("{id}/lock")]
        public async Task<ActionResult<LockStatusDto>> AcquireLock(string id, [FromBody] LockRequest req)
        {
            var m = await _repository.GetModelByIdAsync(id);
            if (m == null) return NotFound($"Modelo no encontrado: {id}");

            bool success = await _repository.AcquireLockAsync(id, req.Username, req.Hostname, req.Comment);
            if (!success)
            {
                return Conflict(new LockStatusDto
                {
                    IsLocked = true,
                    LockedBy = m.LockedBy,
                    LockedAtUtc = m.LockedAtUtc,
                    Comment = $"El modelo ya se encuentra bloqueado exclusivamente por {m.LockedBy}."
                });
            }

            return Ok(new LockStatusDto
            {
                IsLocked = true,
                LockedBy = req.Username,
                LockedAtUtc = DateTime.UtcNow,
                Comment = "Bloqueo concedido satisfactoriamente."
            });
        }

        [HttpPost("{id}/unlock")]
        public async Task<ActionResult> ReleaseLock(string id, [FromQuery] string username)
        {
            bool success = await _repository.ReleaseLockAsync(id, username);
            if (!success)
            {
                return BadRequest("No se pudo liberar el bloqueo.");
            }
            return Ok(new { Message = "Modelo desbloqueado satisfactoriamente." });
        }

        [HttpDelete("{id}")]
        public async Task<ActionResult> Delete(string id)
        {
            var m = await _repository.GetModelByIdAsync(id);
            if (m == null) return NotFound($"Modelo no encontrado: {id}");

            if (m.Versions != null)
            {
                foreach (var v in m.Versions)
                {
                    if (!string.IsNullOrEmpty(v.StoragePath))
                        await _storageService.DeleteFileAsync(v.StoragePath);
                    if (!string.IsNullOrEmpty(v.WebGeometryStoragePath))
                        await _storageService.DeleteFileAsync(v.WebGeometryStoragePath);
                }
            }

            bool success = await _repository.DeleteModelAsync(id);
            if (!success) return BadRequest("No se pudo eliminar el modelo.");

            return Ok(new { Message = $"Modelo '{m.Name}' y sus archivos eliminados satisfactoriamente del CDE." });
        }
    }
}
