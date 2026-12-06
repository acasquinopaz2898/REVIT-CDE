using System;

namespace RevitCDE.Core.Models
{
    /// <summary>
    /// Representa una versión inmutable e histórica de un modelo (V1, V2, V3...).
    /// </summary>
    public class ModelVersion
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string ModelFileId { get; set; } = string.Empty;

        /// <summary>
        /// Número secuencial de versión (1 para V1, 2 para V2, etc.).
        /// </summary>
        public int VersionNumber { get; set; }

        public string VersionTag => $"V{VersionNumber}";

        /// <summary>
        /// Nota de cambio o descripción del hito ingresada por el usuario (Requisito ISO 9001).
        /// </summary>
        public string CommitMessage { get; set; } = string.Empty;

        public string CreatedBy { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Tamaño en bytes del archivo .rvt en esta versión.
        /// </summary>
        public long FileSizeBytes { get; set; }

        /// <summary>
        /// Hash criptográfico SHA-256 para validación de integridad inmutable.
        /// </summary>
        public string ChecksumSha256 { get; set; } = string.Empty;

        /// <summary>
        /// Ruta relativa del archivo .rvt en el almacenamiento (S3 / Local).
        /// </summary>
        public string StoragePath { get; set; } = string.Empty;

        /// <summary>
        /// Ruta relativa de la representación ligera OpenBIM (Fragments / glTF) para el visor web.
        /// </summary>
        public string WebGeometryStoragePath { get; set; } = string.Empty;

        /// <summary>
        /// Estado ISO 19650 (Shared, Published, Archived).
        /// </summary>
        public VersionState State { get; set; } = VersionState.Shared;

        /// <summary>
        /// Si es true, permite descargar el .rvt de esta versión específica desde el Portal Web.
        /// </summary>
        public bool AllowClientDownload { get; set; } = false;

        /// <summary>
        /// Si es true, esta versión está autorizada y publicada en la plataforma del Cliente.
        /// Si es false, permanece como versión interna de trabajo (WIP/Shared) oculta al cliente.
        /// </summary>
        public bool IsPublishedToClient { get; set; } = false;
    }
}
