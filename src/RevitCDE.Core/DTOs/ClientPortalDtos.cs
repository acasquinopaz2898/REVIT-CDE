using System;
using System.Collections.Generic;
using RevitCDE.Core.Models;

namespace RevitCDE.Core.DTOs
{
    public class ClientPortalPublicInfoDto
    {
        public string ProjectId { get; set; } = string.Empty;
        public string Slug { get; set; } = string.Empty;
        public string ProjectCode { get; set; } = string.Empty;
        public string ProjectName { get; set; } = string.Empty;
        public string ProjectDescription { get; set; } = string.Empty;
        public bool Enabled { get; set; }
        public bool RequiresPassword { get; set; }
        public bool RequiresUsername { get; set; }
        public string WelcomeTitle { get; set; } = string.Empty;
        public string Subtitle { get; set; } = string.Empty;
        public bool HasLogo { get; set; }
        public string LogoUrl { get; set; } = string.Empty;
        public BrandingPalette Theme { get; set; } = new BrandingPalette();
        public bool AllowClientIssues { get; set; } = true;
        public bool AllowClientBcfExport { get; set; } = true;
    }

    public class UpdateClientPortalConfigRequest
    {
        public bool Enabled { get; set; } = true;
        /// <summary>Si es null o vacío, se mantiene la contraseña existente (salvo ClearPassword = true).</summary>
        public string NewPassword { get; set; } = string.Empty;
        public bool ClearPassword { get; set; } = false;
        public string ClientWelcomeTitle { get; set; } = string.Empty;
        public string ClientSubtitle { get; set; } = string.Empty;
        public bool AllowClientIssues { get; set; } = true;
        public bool AllowClientBcfExport { get; set; } = true;
        public BrandingPalette CustomTheme { get; set; }
    }

    public class ClientLoginRequest
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string ViewerName { get; set; } = "Cliente";
    }

    public class ClientLoginResponse
    {
        public bool Success { get; set; }
        public string Token { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string ViewerName { get; set; } = "Cliente";
        public string Role { get; set; } = "Cliente";
        public string SessionId { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public DateTime ExpiresAtUtc { get; set; }
    }

    public class ClientLogoutRequest
    {
        public string SessionId { get; set; } = string.Empty;
    }

    public class RecordActivityRequest
    {
        public string SessionId { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string ActionType { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
    }

    public class ProjectUserDto
    {
        public string Id { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Role { get; set; } = "Cliente";
        public DateTime CreatedAtUtc { get; set; }
    }

    public class CreateProjectUserRequest
    {
        public string Username { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Role { get; set; } = "Cliente";
        public string Password { get; set; } = string.Empty;
    }

    public class ImportBcfResultDto
    {
        public int ImportedCount { get; set; }
        public string Message { get; set; } = string.Empty;
        public List<CdeIssueDto> Issues { get; set; } = new List<CdeIssueDto>();
    }

    /// <summary>
    /// Manifiesto de solo visualización para clientes: NUNCA incluye rutas de descarga .rvt.
    /// </summary>
    public class ClientFederationManifestDto
    {
        public string ProjectId { get; set; } = string.Empty;
        public string ProjectCode { get; set; } = string.Empty;
        public string ProjectName { get; set; } = string.Empty;
        public string ProjectDescription { get; set; } = string.Empty;
        public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;
        public ClientPortalPublicInfoDto Portal { get; set; } = new ClientPortalPublicInfoDto();
        public List<ClientModelItemDto> Models { get; set; } = new List<ClientModelItemDto>();
    }

    public class ClientModelItemDto
    {
        public string ModelId { get; set; } = string.Empty;
        public string ModelName { get; set; } = string.Empty;
        public BimDiscipline Discipline { get; set; }
        public int VersionNumber { get; set; }
        public string VersionTag => $"V{VersionNumber}";
        public string ActiveVersionId { get; set; } = string.Empty;
        public string StreamGeometryUrl { get; set; } = string.Empty;
        public DateTime LastUpdatedUtc { get; set; }
        public string CommitMessage { get; set; } = string.Empty;
        public List<ClientVersionSummaryDto> Versions { get; set; } = new List<ClientVersionSummaryDto>();
    }

    public class ClientVersionSummaryDto
    {
        public string Id { get; set; } = string.Empty;
        public int VersionNumber { get; set; }
        public string VersionTag => $"V{VersionNumber}";
        public string CommitMessage { get; set; } = string.Empty;
        public string CreatedBy { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
        public bool HasWebGeometry { get; set; }
        public string StreamGeometryUrl { get; set; } = string.Empty;
        public bool AllowClientDownload { get; set; }
        public string DownloadUrl { get; set; } = string.Empty;
    }

    public class SetVersionDownloadRequest
    {
        public bool Allow { get; set; }
    }

    public class SetVersionPublishRequest
    {
        public bool Publish { get; set; }
    }

    public class CreateMeasurementRequest
    {
        public string Label { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public string Type { get; set; } = "distance";
        public double[] PointA { get; set; } = new double[3];
        public double[] PointB { get; set; } = new double[3];
        public double DistanceMeters { get; set; }
        public string PreferredUnit { get; set; } = "m";
        public CameraViewpoint Camera { get; set; } = new CameraViewpoint();
        public string CreatedBy { get; set; } = "Cliente";
    }

    public class CreateIssueRequest
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Status { get; set; } = "Open";
        public string Type { get; set; } = "Observación Cliente";
        public string Priority { get; set; } = "Media";
        public string AssignedTo { get; set; } = string.Empty;
        public string Discipline { get; set; } = "Arquitectura";
        public string Location { get; set; } = string.Empty;
        public string RootCause { get; set; } = string.Empty;
        public DateTime? DueDateUtc { get; set; }
        public string CreatedBy { get; set; } = "Cliente";
        public double[] PinPosition { get; set; } = new double[3];
        public double[] PinNormal { get; set; } = new double[] { 0, 1, 0 };
        public string LinkedModelId { get; set; } = string.Empty;
        public string LinkedElementId { get; set; } = string.Empty;
        public string LinkedElementGuid { get; set; } = string.Empty;
        public string LinkedElementName { get; set; } = string.Empty;
        public CameraViewpoint Viewpoint { get; set; } = new CameraViewpoint();
        /// <summary>Imagen PNG en formato data:image/png;base64,... capturada desde el visor 3D.</summary>
        public string SnapshotBase64 { get; set; } = string.Empty;
        public List<string> Labels { get; set; } = new List<string>();
    }

    public class UpdateIssueRequest
    {
        public string Title { get; set; }
        public string Description { get; set; }
        public string Status { get; set; }
        public string Type { get; set; }
        public string Priority { get; set; }
        public string AssignedTo { get; set; }
        public string Discipline { get; set; }
        public string Location { get; set; }
        public string RootCause { get; set; }
        public DateTime? DueDateUtc { get; set; }
        public List<string> Labels { get; set; }
        public CameraViewpoint Viewpoint { get; set; }
        public string SnapshotBase64 { get; set; }
    }

    public class AddIssueCommentRequest
    {
        public string Author { get; set; } = "Cliente";
        public string Text { get; set; } = string.Empty;
    }

    public class CdeIssueDto
    {
        public string Id { get; set; } = string.Empty;
        public int Number { get; set; }
        public string ProjectId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Status { get; set; } = "Open";
        public string Type { get; set; } = "Observación Cliente";
        public string Priority { get; set; } = "Media";
        public string AssignedTo { get; set; } = string.Empty;
        public string Discipline { get; set; } = "Arquitectura";
        public string Location { get; set; } = string.Empty;
        public string RootCause { get; set; } = string.Empty;
        public DateTime? DueDateUtc { get; set; }
        public string CreatedBy { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
        public double[] PinPosition { get; set; } = new double[3];
        public double[] PinNormal { get; set; } = new double[] { 0, 1, 0 };
        public string LinkedModelId { get; set; } = string.Empty;
        public string LinkedElementId { get; set; } = string.Empty;
        public string LinkedElementGuid { get; set; } = string.Empty;
        public string LinkedElementName { get; set; } = string.Empty;
        public CameraViewpoint Viewpoint { get; set; } = new CameraViewpoint();
        public bool HasSnapshot { get; set; }
        public string SnapshotUrl { get; set; } = string.Empty;
        public List<IssueComment> Comments { get; set; } = new List<IssueComment>();
        public List<string> Labels { get; set; } = new List<string>();
    }
}
