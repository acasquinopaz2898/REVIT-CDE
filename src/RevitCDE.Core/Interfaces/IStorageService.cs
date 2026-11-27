using System.IO;
using System.Threading.Tasks;

namespace RevitCDE.Core.Interfaces
{
    /// <summary>
    /// Interfaz del proveedor de almacenamiento de objetos (S3 / MinIO / Almacenamiento Local).
    /// </summary>
    public interface IStorageService
    {
        Task<string> SaveFileAsync(string relativePath, Stream contentStream);
        Task<Stream> GetFileStreamAsync(string relativePath);
        Task<bool> FileExistsAsync(string relativePath);
        Task DeleteFileAsync(string relativePath);
        string GetPublicUrl(string relativePath);
    }
}
