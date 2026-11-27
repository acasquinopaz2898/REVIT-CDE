using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using RevitCDE.Core.Interfaces;

namespace RevitCDE.Server.Controllers
{
    /// <summary>
    /// Controlador de acceso y descarga directa de archivos del almacenamiento de objetos CDE.
    /// Garantiza tipos MIME correctos para streaming glTF/GLB y descarga de modelos nativos .rvt.
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    public class StorageController : ControllerBase
    {
        private readonly IStorageService _storageService;

        public StorageController(IStorageService storageService)
        {
            _storageService = storageService;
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
