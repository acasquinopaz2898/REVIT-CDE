using System;
using System.IO;
using System.Text;
using System.Windows;
using RevitCDE.Core.DTOs;

namespace RevitCDE.Plugin.Services
{
    /// <summary>
    /// Puente de Subsanación Asistida por IA con Antigravity (rvt-mcp + BIM Harness).
    /// Genera un brief estructurado de 2 pasadas obligatorias:
    ///   1) Pasada de comprensión y diagnóstico SIN modificar el modelo (espera OK explícito).
    ///   2) Tras aprobación, ejecuta la subsanación en Revit vía rvt-mcp y registra automáticamente
    ///      el comentario de subsanación en el servidor CDE.
    /// </summary>
    public static class AntigravityBridgeService
    {
        public static (string prompt, string briefFilePath) BuildAndCopyRemediationBrief(
            string serverBaseUrl,
            ProjectSummaryDto project,
            CdeIssueDto issue,
            string currentUser)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"# Subsanación de Incidencia BIM #{issue.Number} — {project.Name}");
            sb.AppendLine();
            sb.AppendLine("**PROTOCOLO OBLIGATORIO EN 2 PASADAS (NO SALTAR LA PASADA 1):**");
            sb.AppendLine("1. **PASADA 1 — SOLO ANÁLISIS Y VERIFICACIÓN (NO MODIFICAR REVIT TODAVÍA):**");
            sb.AppendLine("   - Usa `rvt-mcp` para inspeccionar el elemento y su entorno real en el modelo abierto de Revit.");
            sb.AppendLine("   - Respeta las reglas del `bim-harness` si aplica.");
            sb.AppendLine("   - Explícame brevemente: (a) qué entendiste de la observación, (b) qué encontraste en el modelo, y (c) qué cambio exacto vas a ejecutar en Revit.");
            sb.AppendLine("   - **DETENTE y espera mi OK explícito antes de editar el modelo.**");
            sb.AppendLine("2. **PASADA 2 — EJECUCIÓN Y TRAZABILIDAD (SOLO TRAS MI OK):**");
            sb.AppendLine("   - Ejecuta la corrección en Revit usando `rvt-mcp` y verifica el resultado.");
            sb.AppendLine("   - Al finalizar, registra automáticamente un comentario de subsanación en el CDE y cambia el estado a `In Review` ejecutando:");
            sb.AppendLine($"     - `POST {serverBaseUrl}/api/projects/{project.Id}/issues/{issue.Id}/comments` con `{{\"author\":\"IA Antigravity ({currentUser})\",\"text\":\"<resumen técnico de la subsanación realizada>\"}}`");
            sb.AppendLine($"     - `PUT {serverBaseUrl}/api/projects/{project.Id}/issues/{issue.Id}` con `{{\"status\":\"In Review\"}}`");
            sb.AppendLine();
            sb.AppendLine("## Datos de la Incidencia / BCF");
            sb.AppendLine($"- **Proyecto:** {project.Name} (`{project.Code}`, ID: `{project.Id}`)");
            sb.AppendLine($"- **Incidencia:** `#{issue.Number}` — **{issue.Title}**");
            sb.AppendLine($"- **Estado actual:** {issue.Status} | **Prioridad:** {issue.Priority} | **Tipo:** {issue.Type}");
            sb.AppendLine($"- **Disciplina:** {issue.Discipline} | **Ubicación / Nivel:** {(string.IsNullOrWhiteSpace(issue.Location) ? "No especificado" : issue.Location)}");
            sb.AppendLine($"- **Asignado a:** {(string.IsNullOrWhiteSpace(issue.AssignedTo) ? "Sin asignar" : issue.AssignedTo)} | **Reportado por:** {issue.CreatedBy}");
            if (!string.IsNullOrWhiteSpace(issue.LinkedElementId))
                sb.AppendLine($"- **Elemento Revit vinculado:** `{issue.LinkedElementId}` ({issue.LinkedElementName})");
            if (!string.IsNullOrWhiteSpace(issue.LinkedElementGuid))
                sb.AppendLine($"- **UniqueId / IfcGuid:** `{issue.LinkedElementGuid}`");
            sb.AppendLine($"- **Descripción:** {(string.IsNullOrWhiteSpace(issue.Description) ? "(Sin descripción adicional)" : issue.Description)}");

            if (issue.Comments != null && issue.Comments.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("## Comentarios previos");
                foreach (var c in issue.Comments)
                {
                    sb.AppendLine($"- **{c.Author}** ({c.CreatedAtUtc:yyyy-MM-dd HH:mm}): {c.Text}");
                }
            }

            string prompt = sb.ToString();

            // Guardar archivo de respaldo en %TEMP%
            string dir = Path.Combine(Path.GetTempPath(), "RevitCDE_AI_Briefs");
            Directory.CreateDirectory(dir);
            string filePath = Path.Combine(dir, $"Issue_{issue.Number}_{issue.Id.Substring(0, Math.Min(8, issue.Id.Length))}.md");
            File.WriteAllText(filePath, prompt, Encoding.UTF8);

            // Copiar al portapapeles para pegar directo en Antigravity (Ctrl+V)
            try { Clipboard.SetText(prompt); } catch { }

            return (prompt, filePath);
        }
    }
}
