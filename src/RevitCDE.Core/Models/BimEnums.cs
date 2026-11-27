using System;

namespace RevitCDE.Core.Models
{
    /// <summary>
    /// Disciplinas principales de modelado BIM para clasificación y federación.
    /// </summary>
    public enum BimDiscipline
    {
        Architecture = 0,
        Structure = 1,
        MEP = 2,
        Coordination = 3,
        Site = 4,
        Other = 5
    }

    /// <summary>
    /// Estados normativos del contenedor de información conforme a ISO 19650.
    /// </summary>
    public enum VersionState
    {
        /// <summary>
        /// Trabajo en progreso (Work in Progress - Local).
        /// </summary>
        WIP = 0,

        /// <summary>
        /// Compartido con el equipo para federación y coordinación (Shared).
        /// </summary>
        Shared = 1,

        /// <summary>
        /// Hito aprobado formalmente para construcción o entrega (Published).
        /// </summary>
        Published = 2,

        /// <summary>
        /// Versión histórica archivada (Archived).
        /// </summary>
        Archived = 3
    }
}
