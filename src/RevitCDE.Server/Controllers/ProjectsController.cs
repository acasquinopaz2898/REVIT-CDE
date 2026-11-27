using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using RevitCDE.Core.DTOs;
using RevitCDE.Core.Interfaces;
using RevitCDE.Core.Models;

namespace RevitCDE.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ProjectsController : ControllerBase
    {
        private readonly ICdeRepository _repository;

        public ProjectsController(ICdeRepository repository)
        {
            _repository = repository;
        }

        [HttpGet]
        public async Task<ActionResult<List<ProjectSummaryDto>>> GetAll()
        {
            var projects = await _repository.GetAllProjectsAsync();
            var dtos = projects.Select(p => new ProjectSummaryDto
            {
                Id = p.Id,
                Code = p.Code,
                Name = p.Name,
                Description = p.Description,
                CreatedAtUtc = p.CreatedAtUtc,
                TotalModelsCount = p.Models.Count
            }).ToList();

            return Ok(dtos);
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<Project>> GetById(string id)
        {
            var p = await _repository.GetProjectByIdAsync(id);
            if (p == null) return NotFound($"Proyecto no encontrado: {id}");
            return Ok(p);
        }

        [HttpPost]
        public async Task<ActionResult<Project>> Create([FromBody] CreateProjectRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.Name))
            {
                return BadRequest("El nombre del proyecto es obligatorio.");
            }

            var project = new Project
            {
                Code = string.IsNullOrWhiteSpace(req.Code) ? "PRJ-" + System.DateTime.UtcNow.Ticks.ToString().Substring(12) : req.Code,
                Name = req.Name,
                Description = req.Description,
                CreatedBy = req.CreatedBy
            };

            var created = await _repository.CreateProjectAsync(project);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
        }

        public class UpdateProjectRequest
        {
            public string Name { get; set; } = string.Empty;
            public string? Description { get; set; }
            public string? Code { get; set; }
        }

        [HttpPut("{id}")]
        public async Task<ActionResult<Project>> Update(string id, [FromBody] UpdateProjectRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.Name))
            {
                return BadRequest("El nombre del proyecto es obligatorio.");
            }

            var existing = await _repository.GetProjectByIdAsync(id);
            if (existing == null) return NotFound($"Proyecto no encontrado: {id}");

            var updated = await _repository.UpdateProjectAsync(id, req.Name, req.Description, req.Code);
            return Ok(updated);
        }

        [HttpGet("{id}/models")]
        public async Task<ActionResult<List<ModelFileDto>>> GetModels(string id)
        {
            var models = await _repository.GetModelsByProjectIdAsync(id);
            var dtos = models.Select(m => new ModelFileDto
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
            }).ToList();

            return Ok(dtos);
        }

        [HttpDelete("{id}")]
        public async Task<ActionResult> Delete(string id)
        {
            var p = await _repository.GetProjectByIdAsync(id);
            if (p == null) return NotFound($"Proyecto no encontrado: {id}");

            bool success = await _repository.DeleteProjectAsync(id);
            if (!success) return BadRequest("No se pudo eliminar el proyecto.");

            return Ok(new { Message = $"Proyecto '{p.Name}' eliminado satisfactoriamente del CDE." });
        }
    }
}
