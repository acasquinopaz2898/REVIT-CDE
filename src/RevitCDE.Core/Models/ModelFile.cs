using System;
using System.Collections.Generic;

namespace RevitCDE.Core.Models
{
    /// <summary>
    /// Representa un archivo de modelo Revit dentro del CDE (ej. ARQ-TorreA.rvt).
    /// Mantiene el puntero a la versión activa y el estado de bloqueo de concurrencia.
    /// </summary>
    public class ModelFile
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string ProjectId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public BimDiscipline Discipline { get; set; } = BimDiscipline.Architecture;
        public int CurrentVersionNumber { get; set; } = 0;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        #region Control de Bloqueo de Concurrencia (Check-out)

        /// <summary>
        /// Indica si el modelo se encuentra actualmente bloqueado por un usuario para edición exclusiva.
        /// </summary>
        public bool IsLocked { get; set; } = false;

        public string LockedBy { get; set; } = string.Empty;
        public string LockedByHost { get; set; } = string.Empty;
        public DateTime? LockedAtUtc { get; set; }
        public string LockComment { get; set; } = string.Empty;

        #endregion

        /// <summary>
        /// Historial inmutable de versiones de este archivo.
        /// </summary>
        public List<ModelVersion> Versions { get; set; } = new List<ModelVersion>();
    }
}
