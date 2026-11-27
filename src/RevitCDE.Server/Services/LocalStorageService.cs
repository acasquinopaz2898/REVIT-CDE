using System;
using System.IO;
using System.Threading.Tasks;
using RevitCDE.Core.Interfaces;

namespace RevitCDE.Server.Services
{
    /// <summary>
    /// Implementación de almacenamiento local de objetos (emula la jerarquía de buckets S3/MinIO).
    /// </summary>
    public class LocalStorageService : IStorageService
    {
        private readonly string _storageRoot;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public LocalStorageService(IConfiguration config, IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
            string configuredPath = config["CdeStorage:RootPath"] ?? "cde_storage";
            _storageRoot = Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.Combine(AppContext.BaseDirectory, configuredPath);

            if (!Directory.Exists(_storageRoot))
            {
                Directory.CreateDirectory(_storageRoot);
            }
        }

        public async Task<string> SaveFileAsync(string relativePath, Stream contentStream)
        {
            string fullPath = Path.Combine(_storageRoot, relativePath);
            string? dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using (var fileStream = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                await contentStream.CopyToAsync(fileStream);
            }

            return relativePath;
        }

        public Task<Stream> GetFileStreamAsync(string relativePath)
        {
            string fullPath = Path.Combine(_storageRoot, relativePath);
            if (!File.Exists(fullPath))
            {
                throw new FileNotFoundException($"El archivo solicitado no existe en el almacenamiento: {relativePath}");
            }

            Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
            return Task.FromResult(stream);
        }

        public Task<bool> FileExistsAsync(string relativePath)
        {
            string fullPath = Path.Combine(_storageRoot, relativePath);
            return Task.FromResult(File.Exists(fullPath));
        }

        public Task DeleteFileAsync(string relativePath)
        {
            string fullPath = Path.Combine(_storageRoot, relativePath);
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }
            return Task.CompletedTask;
        }

        public string GetPublicUrl(string relativePath)
        {
            var req = _httpContextAccessor.HttpContext?.Request;
            string baseUrl = req != null ? $"{req.Scheme}://{req.Host}" : "http://localhost:5000";
            string sanitized = relativePath.Replace('\\', '/').TrimStart('/');
            return $"{baseUrl}/api/storage/{sanitized}";
        }
    }
}
