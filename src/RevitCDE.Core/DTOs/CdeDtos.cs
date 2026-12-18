using System;
using System.Collections.Generic;
using RevitCDE.Core.Models;

namespace RevitCDE.Core.DTOs
{
    public class ProjectSummaryDto
    {
        public string Id { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
        public int TotalModelsCount { get; set; }
    }

    public class CreateProjectRequest
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string CreatedBy { get; set; } = "Usuario Revit";
    }

    public class ModelFileDto
    {
        public string Id { get; set; } = string.Empty;
        public string ProjectId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public BimDiscipline Discipline { get; set; }
        public string DisciplineName => Discipline.ToString();
        public int CurrentVersionNumber { get; set; }
        public string CurrentVersionTag => $"V{CurrentVersionNumber}";
        public bool IsLocked { get; set; }
        public string LockedBy { get; set; } = string.Empty;
        public DateTime? LockedAtUtc { get; set; }
        public int TotalVersionsCount { get; set; }
    }

    public class CreateModelFileRequest
    {
        public string ProjectId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public BimDiscipline Discipline { get; set; } = BimDiscipline.Architecture;
    }

    public class ModelVersionDto
    {
        public string Id { get; set; } = string.Empty;
        public string ModelFileId { get; set; } = string.Empty;
        public int VersionNumber { get; set; }
        public string VersionTag => $"V{VersionNumber}";
        public string CommitMessage { get; set; } = string.Empty;
        public string CreatedBy { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
        public long FileSizeBytes { get; set; }
        public string FileSizeText => FileSizeBytes > 0 ? $"{(FileSizeBytes / (1024.0 * 1024.0)):F1} MB" : "-";
        public string ChecksumSha256 { get; set; } = string.Empty;
        public VersionState State { get; set; }
        public bool HasWebGeometry { get; set; }
        public bool IsPublishedToClient { get; set; }
        public bool AllowClientDownload { get; set; }
    }

    public class PluginUpdateInfoDto
    {
        public string LatestVersion { get; set; } = string.Empty;
        public DateTime LastBuildTimeUtc { get; set; }
        public string DownloadUrl { get; set; } = string.Empty;
        public string InstallerUrl { get; set; } = string.Empty;
        public string ReleaseNotes { get; set; } = string.Empty;
    }

    public class UploadVersionMetadata
    {
        public string ModelFileId { get; set; } = string.Empty;
        public string CommitMessage { get; set; } = string.Empty;
        public string CreatedBy { get; set; } = string.Empty;
        public string ChecksumSha256 { get; set; } = string.Empty;
        public VersionState State { get; set; } = VersionState.Shared;
        public bool ReleaseLockOnSuccess { get; set; } = true;
    }

    public class UploadVersionResultDto
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public int NewVersionNumber { get; set; }
        public string VersionTag => $"V{NewVersionNumber}";
        public ModelVersionDto Version { get; set; }
    }

    public class LockRequest
    {
        public string Username { get; set; } = string.Empty;
        public string Hostname { get; set; } = string.Empty;
        public string Comment { get; set; } = string.Empty;
    }

    public class LockStatusDto
    {
        public bool IsLocked { get; set; }
        public string LockedBy { get; set; } = string.Empty;
        public DateTime? LockedAtUtc { get; set; }
        public string Comment { get; set; } = string.Empty;
    }

    /// <summary>
    /// Manifiesto para el visor web 3D: Contiene todos los modelos que forman la federación activa.
    /// </summary>
    public class FederationManifestDto
    {
        public string ProjectId { get; set; } = string.Empty;
        public string ProjectName { get; set; } = string.Empty;
        public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;
        public List<FederatedModelItemDto> Models { get; set; } = new List<FederatedModelItemDto>();
    }

    public class FederatedModelItemDto
    {
        public string ModelId { get; set; } = string.Empty;
        public string ModelName { get; set; } = string.Empty;
        public BimDiscipline Discipline { get; set; }
        public int VersionNumber { get; set; }
        public string VersionTag => $"V{VersionNumber}";
        public string WebGeometryUrl { get; set; } = string.Empty;
        public string RvtDownloadUrl { get; set; } = string.Empty;
        public string ChecksumSha256 { get; set; } = string.Empty;
        public bool IsLocked { get; set; }
        public string LockedBy { get; set; } = string.Empty;
        public DateTime? LockedAtUtc { get; set; }
        public List<ModelVersionDto> Versions { get; set; } = new List<ModelVersionDto>();
    }

    public class StorageUsageDto
    {
        public long VolumeTotalBytes { get; set; }
        public long VolumeUsedBytes { get; set; }
        public long VolumeFreeBytes { get; set; }
        public long CdeFilesBytes { get; set; }
        public Dictionary<string, long> ModelUsedBytes { get; set; } = new Dictionary<string, long>();
    }
}
