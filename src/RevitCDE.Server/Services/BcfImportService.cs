using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using RevitCDE.Core.Interfaces;
using RevitCDE.Core.Models;

namespace RevitCDE.Server.Services
{
    /// <summary>
    /// Importador estándar buildingSMART BCF 2.0 / 2.1 (.bcf / .bcfzip).
    /// Lee markup.bcf, viewpoint.bcfv (convirtiendo Z-Up de Revit/Navisworks/Solibri a Y-Up de Three.js)
    /// y snapshot.png, guardando cada incidencia en el proyecto del CDE.
    /// </summary>
    public class BcfImportService
    {
        private readonly IStorageService _storageService;

        public BcfImportService(IStorageService storageService)
        {
            _storageService = storageService;
        }

        public async Task<List<CdeIssue>> ParseBcfArchiveAsync(string projectId, Stream bcfStream, string defaultAuthor = "Auditor BIM")
        {
            var imported = new List<CdeIssue>();
            using var zip = new ZipArchive(bcfStream, ZipArchiveMode.Read, leaveOpen: true);

            // Agrupar entradas por carpeta de Topic (ej. "<guid>/markup.bcf")
            var topicFolders = zip.Entries
                .Where(e => e.FullName.Contains('/') && !string.IsNullOrEmpty(e.Name))
                .GroupBy(e => e.FullName.Split('/')[0], StringComparer.OrdinalIgnoreCase);

            foreach (var folder in topicFolders)
            {
                var markupEntry = folder.FirstOrDefault(e => e.Name.Equals("markup.bcf", StringComparison.OrdinalIgnoreCase));
                if (markupEntry == null) continue;

                XDocument markupDoc;
                using (var s = markupEntry.Open())
                {
                    markupDoc = XDocument.Load(s);
                }

                var topicEl = markupDoc.Descendants().FirstOrDefault(x => x.Name.LocalName == "Topic");
                if (topicEl == null) continue;

                string topicGuid = (string?)topicEl.Attribute("Guid") ?? Guid.NewGuid().ToString();
                string topicType = (string?)topicEl.Attribute("TopicType") ?? "Auditoría BCF";
                string topicStatus = NormalizeStatus((string?)topicEl.Attribute("TopicStatus"));

                string title = ChildVal(topicEl, "Title") ?? "Incidencia BCF";
                string desc = ChildVal(topicEl, "Description") ?? string.Empty;
                string priority = NormalizePriority(ChildVal(topicEl, "Priority"));
                string assignedTo = ChildVal(topicEl, "AssignedTo") ?? string.Empty;
                string author = ChildVal(topicEl, "CreationAuthor") ?? defaultAuthor;

                DateTime? dueDate = null;
                string? dueStr = ChildVal(topicEl, "DueDate");
                if (!string.IsNullOrWhiteSpace(dueStr) && DateTime.TryParse(dueStr, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var parsedDue))
                {
                    dueDate = parsedDue;
                }

                var labels = topicEl.Elements()
                    .Where(e => e.Name.LocalName == "Labels" && !string.IsNullOrWhiteSpace(e.Value))
                    .Select(e => e.Value.Trim())
                    .ToList();

                string location = labels.FirstOrDefault(l => l.StartsWith("Ubicación:", StringComparison.OrdinalIgnoreCase))?.Substring(10).Trim() ?? string.Empty;
                string rootCause = labels.FirstOrDefault(l => l.StartsWith("Causa:", StringComparison.OrdinalIgnoreCase))?.Substring(6).Trim() ?? string.Empty;

                // Comentarios
                var comments = new List<IssueComment>();
                foreach (var cEl in markupDoc.Descendants().Where(x => x.Name.LocalName == "Comment" && x.Elements().Any(ch => ch.Name.LocalName == "Comment")))
                {
                    string cText = ChildVal(cEl, "Comment") ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(cText)) continue;
                    string cAuthor = ChildVal(cEl, "Author") ?? author;
                    DateTime cDate = DateTime.UtcNow;
                    string? cDateStr = ChildVal(cEl, "Date");
                    if (!string.IsNullOrWhiteSpace(cDateStr) && DateTime.TryParse(cDateStr, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var pd))
                        cDate = pd;

                    comments.Add(new IssueComment
                    {
                        Id = (string?)cEl.Attribute("Guid") ?? Guid.NewGuid().ToString(),
                        Author = cAuthor,
                        Text = cText,
                        CreatedAtUtc = cDate
                    });
                }

                // Viewpoint (.bcfv)
                var vpEntry = folder.FirstOrDefault(e => e.Name.EndsWith(".bcfv", StringComparison.OrdinalIgnoreCase));
                var viewpoint = new CameraViewpoint();
                double[] pinPosGl = new double[3];
                string linkedElementId = string.Empty;
                string linkedElementGuid = string.Empty;

                if (vpEntry != null)
                {
                    using var vs = vpEntry.Open();
                    var vpDoc = XDocument.Load(vs);
                    ParseViewpointXml(vpDoc, out viewpoint, out pinPosGl, out linkedElementId, out linkedElementGuid);
                }

                // Snapshot (.png / .jpg)
                string snapshotRelPath = string.Empty;
                var snapEntry = folder.FirstOrDefault(e =>
                    e.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                    e.Name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                    e.Name.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase));

                string issueId = Guid.NewGuid().ToString();
                if (snapEntry != null)
                {
                    string ext = Path.GetExtension(snapEntry.Name).ToLowerInvariant();
                    snapshotRelPath = $"projects/{projectId}/issues/{issueId}{ext}";
                    using var ss = snapEntry.Open();
                    await _storageService.SaveFileAsync(snapshotRelPath, ss);
                }

                imported.Add(new CdeIssue
                {
                    Id = issueId,
                    ProjectId = projectId,
                    Title = title.Trim(),
                    Description = desc.Trim(),
                    Status = topicStatus,
                    Type = string.IsNullOrWhiteSpace(topicType) ? "Auditoría BCF" : topicType,
                    Priority = priority,
                    AssignedTo = assignedTo,
                    Discipline = "Coordinación BIM",
                    Location = location,
                    RootCause = rootCause,
                    DueDateUtc = dueDate,
                    CreatedBy = string.IsNullOrWhiteSpace(author) ? defaultAuthor : author,
                    PinPosition = pinPosGl,
                    PinNormal = new double[] { 0, 1, 0 },
                    LinkedElementId = linkedElementId,
                    LinkedElementGuid = linkedElementGuid,
                    LinkedElementName = !string.IsNullOrEmpty(linkedElementId) ? $"Revit ID {linkedElementId}" : string.Empty,
                    Viewpoint = viewpoint,
                    SnapshotStoragePath = snapshotRelPath,
                    Comments = comments,
                    Labels = labels
                });
            }

            return imported;
        }

        private static void ParseViewpointXml(
            XDocument vpDoc,
            out CameraViewpoint vp,
            out double[] pinPosGl,
            out string elemId,
            out string ifcGuid)
        {
            vp = new CameraViewpoint();
            pinPosGl = new double[] { 0, 0, 0 };
            elemId = string.Empty;
            ifcGuid = string.Empty;

            // 1. Selección de componentes (AuthoringToolId / IfcGuid)
            var selComp = vpDoc.Descendants().FirstOrDefault(x => x.Name.LocalName == "Selection")
                ?.Elements().FirstOrDefault(x => x.Name.LocalName == "Component");
            if (selComp != null)
            {
                ifcGuid = (string?)selComp.Attribute("IfcGuid") ?? string.Empty;
                elemId = ChildVal(selComp, "AuthoringToolId") ?? string.Empty;
            }

            // 2. Cámara (Perspectiva u Ortogonal) — BCF está en metros Z-Up -> convertir a glTF Y-Up: (X, Z, -Y)
            var perspEl = vpDoc.Descendants().FirstOrDefault(x => x.Name.LocalName == "PerspectiveCamera");
            var orthoEl = vpDoc.Descendants().FirstOrDefault(x => x.Name.LocalName == "OrthogonalCamera");
            var camEl = perspEl ?? orthoEl;

            if (camEl != null)
            {
                var posBcf = ReadVec(camEl, "CameraViewPoint", new double[] { 20, -20, 15 });
                var dirBcf = ReadVec(camEl, "CameraDirection", new double[] { -1, 1, -0.5 });
                var upBcf = ReadVec(camEl, "CameraUpVector", new double[] { 0, 0, 1 });

                // Target aproximado a 10m en la dirección de la cámara
                var tgtBcf = new double[] { posBcf[0] + dirBcf[0] * 10.0, posBcf[1] + dirBcf[1] * 10.0, posBcf[2] + dirBcf[2] * 10.0 };

                vp.Position = FromBcfPoint(posBcf);
                vp.Target = FromBcfPoint(tgtBcf);
                vp.Up = FromBcfPoint(upBcf);
                vp.Projection = orthoEl != null ? "orthographic" : "perspective";

                if (perspEl != null && double.TryParse(ChildVal(perspEl, "FieldOfView"), NumberStyles.Any, CultureInfo.InvariantCulture, out double fov))
                    vp.FieldOfView = fov;
                if (orthoEl != null && double.TryParse(ChildVal(orthoEl, "ViewToWorldScale"), NumberStyles.Any, CultureInfo.InvariantCulture, out double scale))
                    vp.OrthoHeight = scale;

                // Pin por defecto en el target si no hay <Lines>
                pinPosGl = (double[])vp.Target.Clone();
            }

            // 3. Si hay <Lines>, usar StartPoint de la primera línea como Pin 3D exacto
            var lineEl = vpDoc.Descendants().FirstOrDefault(x => x.Name.LocalName == "Line");
            if (lineEl != null)
            {
                var startBcf = ReadVec(lineEl, "StartPoint", null);
                if (startBcf != null) pinPosGl = FromBcfPoint(startBcf);
            }

            // 4. Planos de corte (ClippingPlanes)
            var cpEls = vpDoc.Descendants().Where(x => x.Name.LocalName == "ClippingPlane").ToList();
            if (cpEls.Count == 1)
            {
                var loc = ReadVec(cpEls[0], "Location", new double[] { 0, 0, 0 });
                var dir = ReadVec(cpEls[0], "Direction", new double[] { 0, 0, 1 });
                var locGl = FromBcfPoint(loc!);
                var dirGl = FromBcfPoint(dir!);
                vp.Clipping = new ClippingState
                {
                    Mode = "plane",
                    PlaneOrigin = locGl,
                    PlaneNormal = new double[] { -dirGl[0], -dirGl[1], -dirGl[2] }
                };
            }
            else if (cpEls.Count >= 6)
            {
                // Reconstruir Section Box desde los 6 planos
                var ptsGl = cpEls.Select(c => FromBcfPoint(ReadVec(c, "Location", new double[] { 0, 0, 0 })!)).ToList();
                vp.Clipping = new ClippingState
                {
                    Mode = "box",
                    BoxMin = new double[] { ptsGl.Min(p => p[0]), ptsGl.Min(p => p[1]), ptsGl.Min(p => p[2]) },
                    BoxMax = new double[] { ptsGl.Max(p => p[0]), ptsGl.Max(p => p[1]), ptsGl.Max(p => p[2]) }
                };
            }
        }

        // Conversión inversa de BCF/Revit (Z-Up) a Three.js/glTF (Y-Up): glX = X, glY = Z, glZ = -Y
        private static double[] FromBcfPoint(double[] bcf) => new double[] { bcf[0], bcf[2], -bcf[1] };

        private static double[]? ReadVec(XElement parent, string name, double[]? fallback)
        {
            var el = parent.Elements().FirstOrDefault(e => e.Name.LocalName == name);
            if (el == null) return fallback;
            double x = ParseD(ChildVal(el, "X"));
            double y = ParseD(ChildVal(el, "Y"));
            double z = ParseD(ChildVal(el, "Z"));
            return new double[] { x, y, z };
        }

        private static double ParseD(string? s) =>
            double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out double v) ? v : 0.0;

        private static string? ChildVal(XElement el, string localName) =>
            el.Elements().FirstOrDefault(x => x.Name.LocalName == localName)?.Value;

        private static string NormalizeStatus(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "Open";
            string s = raw.Trim().ToLowerInvariant();
            if (s.Contains("clos") || s.Contains("cerr")) return "Closed";
            if (s.Contains("prog")) return "In Progress";
            if (s.Contains("rev")) return "In Review";
            if (s.Contains("draft") || s.Contains("borr")) return "Draft";
            return "Open";
        }

        private static string NormalizePriority(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "Media";
            string s = raw.Trim().ToLowerInvariant();
            if (s.Contains("crit")) return "Crítica";
            if (s.Contains("high") || s.Contains("alt")) return "Alta";
            if (s.Contains("low") || s.Contains("baj")) return "Baja";
            return "Media";
        }
    }
}
