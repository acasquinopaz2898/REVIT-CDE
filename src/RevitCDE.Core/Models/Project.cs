using System;
using System.Collections.Generic;

namespace RevitCDE.Core.Models
{
    /// <summary>
    /// Representa un Proyecto o Contenedor Maestro en el CDE.
    /// </summary>
    public class Project
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public string CreatedBy { get; set; } = "System";

        /// <summary>
        /// Lista de modelos (.rvt) que pertenecen a este proyecto.
        /// </summary>
        public List<ModelFile> Models { get; set; } = new List<ModelFile>();

        /// <summary>
        /// Configuración del Portal Cliente (contraseña, logo corporativo y paleta).
        /// </summary>
        public ClientPortalConfig ClientPortal { get; set; } = new ClientPortalConfig();

        /// <summary>
        /// Mediciones 3D guardadas con su enfoque de cámara.
        /// </summary>
        public List<SavedMeasurement> Measurements { get; set; } = new List<SavedMeasurement>();

        /// <summary>
        /// Incidencias estilo ACC con pin 3D, vistas y soporte BCF 2.1.
        /// </summary>
        public List<CdeIssue> Issues { get; set; } = new List<CdeIssue>();

        /// <summary>
        /// Registro de sesiones de usuarios (ingreso, salida y acciones) visible solo para el Administrador Principal.
        /// </summary>
        public List<UserSessionLog> ActivityLogs { get; set; } = new List<UserSessionLog>();
    }
}
