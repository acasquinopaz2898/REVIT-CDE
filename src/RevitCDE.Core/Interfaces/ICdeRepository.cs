using System.Collections.Generic;
using System.Threading.Tasks;
using RevitCDE.Core.Models;

namespace RevitCDE.Core.Interfaces
{
    /// <summary>
    /// Repositorio de persistencia del CDE (Proyectos, Modelos, Versiones y Bloqueos).
    /// </summary>
    public interface ICdeRepository
    {
        Task<List<Project>> GetAllProjectsAsync();
        Task<Project> GetProjectByIdAsync(string projectId);
        Task<Project> CreateProjectAsync(Project project);
        Task<Project> UpdateProjectAsync(string projectId, string newName, string newDescription = null, string newCode = null);
        Task<bool> DeleteProjectAsync(string projectId);

        Task<List<ModelFile>> GetModelsByProjectIdAsync(string projectId);
        Task<ModelFile> GetModelByIdAsync(string modelId);
        Task<ModelFile> CreateModelAsync(ModelFile model);
        Task<bool> DeleteModelAsync(string modelId);

        Task<List<ModelVersion>> GetVersionsByModelIdAsync(string modelId);
        Task<ModelVersion> GetVersionByIdAsync(string versionId);
        Task<ModelVersion> AddVersionAsync(string modelId, ModelVersion version);
        Task<bool> DeleteVersionAsync(string versionId);
        Task<ModelVersion> SetVersionClientDownloadAsync(string versionId, bool allow);
        Task<ModelVersion> SetVersionPublishedToClientAsync(string versionId, bool publish);

        Task<bool> AcquireLockAsync(string modelId, string username, string hostname, string comment);
        Task<bool> ReleaseLockAsync(string modelId, string username);

        // --- Portal Cliente (Configuración y Branding por proyecto) ---
        Task<ClientPortalConfig> GetClientPortalConfigAsync(string projectId);
        Task<ClientPortalConfig> UpdateClientPortalConfigAsync(string projectId, ClientPortalConfig config);

        // --- Mediciones Guardadas ---
        Task<List<SavedMeasurement>> GetMeasurementsByProjectIdAsync(string projectId);
        Task<SavedMeasurement> AddMeasurementAsync(string projectId, SavedMeasurement measurement);
        Task<bool> DeleteMeasurementAsync(string projectId, string measurementId);

        // --- Incidencias ACC / BCF ---
        Task<List<CdeIssue>> GetIssuesByProjectIdAsync(string projectId);
        Task<CdeIssue> GetIssueByIdAsync(string projectId, string issueId);
        Task<CdeIssue> AddIssueAsync(string projectId, CdeIssue issue);
        Task<CdeIssue> UpdateIssueAsync(string projectId, string issueId, CdeIssue updated);
        Task<IssueComment> AddIssueCommentAsync(string projectId, string issueId, IssueComment comment);
        Task<bool> DeleteIssueAsync(string projectId, string issueId);

        // --- Auditoría / Registro de Sesiones (Solo Administrador) ---
        Task<UserSessionLog> StartUserSessionAsync(string projectId, UserSessionLog session);
        Task<bool> EndUserSessionAsync(string projectId, string sessionId);
        Task<bool> RecordUserActionAsync(string projectId, string sessionId, string username, string displayName, UserActionEntry action);
        Task<List<UserSessionLog>> GetActivityLogsAsync(string projectId);
    }
}
