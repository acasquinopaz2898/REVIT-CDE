using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using RevitCDE.Core.DTOs;
using RevitCDE.Core.Interfaces;
using RevitCDE.Core.Models;

namespace RevitCDE.Server.Controllers
{
    /// <summary>
    /// Controlador de acceso, métricas de capacidad y descarga directa de archivos del almacenamiento CDE.
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    public class StorageController : ControllerBase
    {
        private readonly IStorageService _storageService;
        private readonly ICdeRepository _repository;
        private readonly string _storageRoot;
        private readonly long _fallbackVolumeQuotaBytes;

        public StorageController(
            IStorageService storageService,
            ICdeRepository repository,
            IConfiguration config)
        {
            _storageService = storageService;
            _repository = repository;

            string configuredPath = config["CdeStorage:RootPath"] ?? "cde_storage";
            _storageRoot = Path.GetFullPath(
                Path.IsPathRooted(configuredPath)
                    ? configuredPath
                    : Path.Combine(AppContext.BaseDirectory, configuredPath));

            long quotaMb = long.TryParse(config["CdeStorage:VolumeQuotaMb"], out var parsedMb) && parsedMb > 0
                ? parsedMb
                : 500; // Cuota por defecto del volumen Railway (500 MB) si el host reporta el pool completo
            _fallbackVolumeQuotaBytes = quotaMb * 1024L * 1024L;
        }

        [HttpGet("usage")]
        public async Task<ActionResult<StorageUsageDto>> GetStorageUsage()
        {
            long cdeFilesBytes = 0;
            if (Directory.Exists(_storageRoot))
            {
                try
                {
                    foreach (var file in Directory.EnumerateFiles(_storageRoot, "*", SearchOption.AllDirectories))
                    {
                        try { cdeFilesBytes += new FileInfo(file).Length; } catch { }
                    }
                }
                catch { }
            }

            var modelUsedBytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var projects = await _repository.GetAllProjectsAsync();
                foreach (var p in projects)
                {
                    foreach (var m in p.Models ?? new List<ModelFile>())
                    {
                        long modelTotal = 0;
                        string modelDir = Path.Combine(_storageRoot, "projects", p.Id, m.Id);
                        if (Directory.Exists(modelDir))
                        {
                            try
                            {
                                foreach (var f in Directory.EnumerateFiles(modelDir, "*", SearchOption.AllDirectories))
                                {
                                    try { modelTotal += new FileInfo(f).Length; } catch { }
                                }
                            }
                            catch { }
                        }
                        else
                        {
                            foreach (var v in m.Versions ?? new List<ModelVersion>())
                                modelTotal += v.FileSizeBytes;
                        }
                        modelUsedBytes[m.Id] = modelTotal;
                    }
                }
            }
            catch { }

            long totalBytes = _fallbackVolumeQuotaBytes;
            long freeBytes = Math.Max(0, totalBytes - cdeFilesBytes);
            long usedBytes = cdeFilesBytes;

            try
            {
                string normRoot = _storageRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                var drive = DriveInfo.GetDrives()
                    .Where(d => d.IsReady)
                    .OrderByDescending(d => d.RootDirectory.FullName.Length)
                    .FirstOrDefault(d =>
                    {
                        string r = d.RootDirectory.FullName.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                        return normRoot.StartsWith(r, StringComparison.OrdinalIgnoreCase);
                    });

                if (drive != null && drive.TotalSize > 0 && drive.TotalSize <= 20L * 1024L * 1024L * 1024L)
                {
                    totalBytes = drive.TotalSize;
                    freeBytes = drive.AvailableFreeSpace;
                    usedBytes = Math.Max(0, totalBytes - freeBytes);
                }
            }
            catch { }

            return Ok(new StorageUsageDto
            {
                VolumeTotalBytes = totalBytes,
                VolumeUsedBytes = usedBytes,
                VolumeFreeBytes = freeBytes,
                CdeFilesBytes = cdeFilesBytes,
                ModelUsedBytes = modelUsedBytes
            });
        }

        [HttpGet("{**filePath}")]
        public async Task<IActionResult> GetFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return BadRequest();

            bool exists = await _storageService.FileExistsAsync(filePath);
            if (!exists) return NotFound($"Archivo no encontrado en el almacenamiento: {filePath}");

            var stream = await _storageService.GetFileStreamAsync(filePath);
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            string contentType = ext switch
            {
                ".glb" => "model/gltf-binary",
                ".gltf" => "model/gltf+json",
                ".json" => "application/json",
                ".rvt" => "application/octet-stream",
                ".ifc" => "application/octet-stream",
                _ => "application/octet-stream"
            };

            return File(stream, contentType, enableRangeProcessing: true);
        }
    }
}
