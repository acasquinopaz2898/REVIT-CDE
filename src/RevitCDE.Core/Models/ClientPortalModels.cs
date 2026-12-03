using System;
using System.Collections.Generic;

namespace RevitCDE.Core.Models
{
    /// <summary>
    /// Paleta de colores corporativa extraída de la imagen/logo del cliente o plantilla por defecto.
    /// </summary>
    public class BrandingPalette
    {
        public string PrimaryColor { get; set; } = "#4B6A5E";
        public string SecondaryColor { get; set; } = "#68877B";
        public string AccentColor { get; set; } = "#385549";
        public string SurfaceDark { get; set; } = "#EBEBE6";
        public string SurfaceCard { get; set; } = "#FFFFFF";
        public string TextOnPrimary { get; set; } = "#FFFFFF";
        public bool IsCustomFromLogo { get; set; } = false;
    }

    /// <summary>
    /// Cuenta de usuario individual con contraseña propia para acceder al modelo y gestionar incidencias.
    /// </summary>
    public class ProjectUserAccount
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Username { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        /// <summary>Auditor | Modelador | Cliente</summary>
        public string Role { get; set; } = "Cliente";
        public string PasswordHash { get; set; } = string.Empty;
        public string PasswordSalt { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Configuración por proyecto del Portal de Presentación para Clientes (solo visualización).
    /// </summary>
    public class ClientPortalConfig
    {
        public bool Enabled { get; set; } = true;
        public string PasswordHash { get; set; } = string.Empty;
        public string PasswordSalt { get; set; } = string.Empty;
        public string ClientWelcomeTitle { get; set; } = string.Empty;
        public string ClientSubtitle { get; set; } = "Revisión Interactiva de Avance BIM 3D";
        public string LogoStoragePath { get; set; } = string.Empty;
        public BrandingPalette Theme { get; set; } = new BrandingPalette();
        public bool AllowClientIssues { get; set; } = true;
        public bool AllowClientBcfExport { get; set; } = true;
        public List<ProjectUserAccount> Users { get; set; } = new List<ProjectUserAccount>();
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Estado de plano de corte o Section Box guardado en vistas, mediciones o incidencias.
    /// </summary>
    public class ClippingState
    {
        /// <summary>none | plane | box</summary>
        public string Mode { get; set; } = "none";
        public double[] PlaneNormal { get; set; } = new double[] { 0, -1, 0 };
        public double PlaneConstant { get; set; } = 0;
        public double[] PlaneOrigin { get; set; } = new double[] { 0, 0, 0 };
        public double[] BoxMin { get; set; } = new double[3];
        public double[] BoxMax { get; set; } = new double[3];
    }

    /// <summary>
    /// Punto de vista de cámara 3D (sistema Three.js en metros Y-Up) compatible con conversión a BCF 2.1.
    /// </summary>
    public class CameraViewpoint
    {
        public double[] Position { get; set; } = new double[] { 25, 20, 25 };
        public double[] Target { get; set; } = new double[] { 0, 5, 0 };
        public double[] Up { get; set; } = new double[] { 0, 1, 0 };
        /// <summary>perspective | orthographic</summary>
        public string Projection { get; set; } = "perspective";
        public double FieldOfView { get; set; } = 45.0;
        public double OrthoHeight { get; set; } = 25.0;
        public ClippingState Clipping { get; set; }
        /// <summary>Niveles habilitados en el visor al momento de capturar la vista (null = todos).</summary>
        public List<string> EnabledLevels { get; set; }
        public bool? HideTopLevelCeilings { get; set; }
        public bool? AutoCutUpperLevel { get; set; }
    }

    /// <summary>
    /// Medición guardada con sus puntos 3D, unidad preferida y enfoque de cámara asociado.
    /// </summary>
    public class SavedMeasurement
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string ProjectId { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public string Type { get; set; } = "distance";
        public double[] PointA { get; set; } = new double[3];
        public double[] PointB { get; set; } = new double[3];
        public double DistanceMeters { get; set; }
        public string PreferredUnit { get; set; } = "m";
        public CameraViewpoint Camera { get; set; } = new CameraViewpoint();
        public string CreatedBy { get; set; } = "Cliente";
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Comentario dentro del hilo de una incidencia estilo Autodesk Construction Cloud (ACC).
    /// </summary>
    public class IssueComment
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Author { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Incidencia BIM estilo ACC con Pin 3D, vista guardada, metadatos completos y exportación BCF 2.1.
    /// </summary>
    public class CdeIssue
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public int Number { get; set; }
        public string ProjectId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        /// <summary>Draft | Open | In Progress | In Review | Closed</summary>
        public string Status { get; set; } = "Open";
        /// <summary>Observación Cliente | Diseño | Coordinación | Interferencia | Calidad | Seguridad | RFI</summary>
        public string Type { get; set; } = "Observación Cliente";
        /// <summary>Crítica | Alta | Media | Baja</summary>
        public string Priority { get; set; } = "Media";
        public string AssignedTo { get; set; } = string.Empty;
        public string Discipline { get; set; } = "Arquitectura";
        public string Location { get; set; } = string.Empty;
        public string RootCause { get; set; } = string.Empty;
        public DateTime? DueDateUtc { get; set; }
        public string CreatedBy { get; set; } = "Cliente";
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        public double[] PinPosition { get; set; } = new double[3];
        public double[] PinNormal { get; set; } = new double[] { 0, 1, 0 };

        public string LinkedModelId { get; set; } = string.Empty;
        public string LinkedElementId { get; set; } = string.Empty;
        public string LinkedElementGuid { get; set; } = string.Empty;
        public string LinkedElementName { get; set; } = string.Empty;

        public CameraViewpoint Viewpoint { get; set; } = new CameraViewpoint();
        public string SnapshotStoragePath { get; set; } = string.Empty;
        public List<IssueComment> Comments { get; set; } = new List<IssueComment>();
        public List<string> Labels { get; set; } = new List<string>();
    }

    /// <summary>
    /// Acción individual registrada dentro de una sesión de usuario en el Portal Web CDE.
    /// </summary>
    public class UserActionEntry
    {
        public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
        public string ActionType { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
    }

    /// <summary>
    /// Registro macro de sesión de usuario (ingreso, salida y desglose opcional de acciones).
    /// </summary>
    public class UserSessionLog
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string ProjectId { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Role { get; set; } = "Cliente";
        public DateTime LoginAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? LogoutAtUtc { get; set; }
        public DateTime LastSeenAtUtc { get; set; } = DateTime.UtcNow;
        public List<UserActionEntry> Actions { get; set; } = new List<UserActionEntry>();
    }
}
