using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using RevitCDE.Core.Interfaces;
using RevitCDE.Core.Models;

namespace RevitCDE.Server.Services
{
    /// <summary>
    /// Generador estándar buildingSMART BCF 2.1 (.bcf / .bcfzip).
    /// Convierte automáticamente las coordenadas del visor 3D Web (Three.js Y-Up metros)
    /// al sistema derecho Z-Up de Revit / IFC / Navisworks / ACC.
    /// </summary>
    public class BcfExportService
    {
        private readonly IStorageService _storageService;

        public BcfExportService(IStorageService storageService)
        {
            _storageService = storageService;
        }

        public async Task<byte[]> GenerateBcf21ArchiveAsync(Project project, List<CdeIssue> issues)
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                // 1. bcf.version
                var versionDoc = new XDocument(
                    new XDeclaration("1.0", "UTF-8", null),
                    new XElement("Version",
                        new XAttribute("VersionId", "2.1"),
                        new XElement("DetailedVersion", "2.1"))
                );
                WriteXmlEntry(zip, "bcf.version", versionDoc);

                // 2. project.bcfp
                var projectDoc = new XDocument(
                    new XDeclaration("1.0", "UTF-8", null),
                    new XElement("ProjectExtension",
                        new XElement("Project",
                            new XAttribute("ProjectId", project.Id),
                            new XElement("Name", project.Name ?? "OpenBIM CDE Project")),
                        new XElement("ExtensionSchema", string.Empty))
                );
                WriteXmlEntry(zip, "project.bcfp", projectDoc);

                // 3. Carpetas por cada incidencia (Topic)
                foreach (var issue in issues)
                {
                    string topicGuid = NormalizeGuid(issue.Id);
                    string vpGuid = Guid.NewGuid().ToString();

                    bool hasSnapshot = !string.IsNullOrEmpty(issue.SnapshotStoragePath)
                                       && await _storageService.FileExistsAsync(issue.SnapshotStoragePath);

                    // 3a. markup.bcf
                    var markupDoc = BuildMarkupXml(issue, topicGuid, vpGuid, hasSnapshot);
                    WriteXmlEntry(zip, $"{topicGuid}/markup.bcf", markupDoc);

                    // 3b. viewpoint.bcfv
                    var viewpointDoc = BuildViewpointXml(issue, vpGuid);
                    WriteXmlEntry(zip, $"{topicGuid}/viewpoint.bcfv", viewpointDoc);

                    // 3c. snapshot.png
                    if (hasSnapshot)
                    {
                        using var snapStream = await _storageService.GetFileStreamAsync(issue.SnapshotStoragePath);
                        var snapEntry = zip.CreateEntry($"{topicGuid}/snapshot.png", CompressionLevel.Optimal);
                        using var entryStream = snapEntry.Open();
                        await snapStream.CopyToAsync(entryStream);
                    }
                }
            }

            return ms.ToArray();
        }

        private static XDocument BuildMarkupXml(CdeIssue issue, string topicGuid, string vpGuid, bool hasSnapshot)
        {
            var topicEl = new XElement("Topic",
                new XAttribute("Guid", topicGuid),
                new XAttribute("TopicType", string.IsNullOrWhiteSpace(issue.Type) ? "Issue" : issue.Type),
                new XAttribute("TopicStatus", string.IsNullOrWhiteSpace(issue.Status) ? "Open" : issue.Status),
                new XElement("Title", issue.Title ?? $"Incidencia #{issue.Number}"),
                new XElement("Priority", string.IsNullOrWhiteSpace(issue.Priority) ? "Normal" : issue.Priority),
                new XElement("Index", issue.Number)
            );

            if (issue.Labels != null && issue.Labels.Count > 0)
            {
                foreach (var lbl in issue.Labels)
                {
                    if (!string.IsNullOrWhiteSpace(lbl))
                        topicEl.Add(new XElement("Labels", lbl.Trim()));
                }
            }
            if (!string.IsNullOrWhiteSpace(issue.Discipline))
                topicEl.Add(new XElement("Labels", issue.Discipline));
            if (!string.IsNullOrWhiteSpace(issue.Location))
                topicEl.Add(new XElement("Labels", $"Ubicación: {issue.Location}"));
            if (!string.IsNullOrWhiteSpace(issue.RootCause))
                topicEl.Add(new XElement("Labels", $"Causa: {issue.RootCause}"));

            topicEl.Add(new XElement("CreationDate", issue.CreatedAtUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)));
            topicEl.Add(new XElement("CreationAuthor", string.IsNullOrWhiteSpace(issue.CreatedBy) ? "Cliente" : issue.CreatedBy));
            topicEl.Add(new XElement("ModifiedDate", issue.UpdatedAtUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)));
            topicEl.Add(new XElement("ModifiedAuthor", string.IsNullOrWhiteSpace(issue.CreatedBy) ? "Cliente" : issue.CreatedBy));

            if (issue.DueDateUtc.HasValue)
            {
                topicEl.Add(new XElement("DueDate", issue.DueDateUtc.Value.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)));
            }
            if (!string.IsNullOrWhiteSpace(issue.AssignedTo))
            {
                topicEl.Add(new XElement("AssignedTo", issue.AssignedTo));
            }

            var descBuilder = new StringBuilder(issue.Description ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(issue.Location))
                descBuilder.AppendLine($"\n[Ubicación]: {issue.Location}");
            if (!string.IsNullOrWhiteSpace(issue.RootCause))
                descBuilder.AppendLine($"[Causa raíz]: {issue.RootCause}");
            if (!string.IsNullOrWhiteSpace(issue.LinkedElementName))
                descBuilder.AppendLine($"[Elemento]: {issue.LinkedElementName} (ID: {issue.LinkedElementId})");

            topicEl.Add(new XElement("Description", descBuilder.ToString().Trim()));

            var markupRoot = new XElement("Markup",
                new XElement("Header"),
                topicEl
            );

            // Comentarios
            if (issue.Comments != null)
            {
                foreach (var c in issue.Comments)
                {
                    markupRoot.Add(new XElement("Comment",
                        new XAttribute("Guid", NormalizeGuid(c.Id)),
                        new XElement("Date", c.CreatedAtUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)),
                        new XElement("Author", string.IsNullOrWhiteSpace(c.Author) ? "Usuario" : c.Author),
                        new XElement("Comment", c.Text ?? string.Empty),
                        new XElement("Viewpoint", new XAttribute("Guid", vpGuid))
                    ));
                }
            }

            // Referencia al Viewpoint
            var vpEl = new XElement("Viewpoints",
                new XAttribute("Guid", vpGuid),
                new XElement("Viewpoint", "viewpoint.bcfv")
            );
            if (hasSnapshot)
            {
                vpEl.Add(new XElement("Snapshot", "snapshot.png"));
            }
            markupRoot.Add(vpEl);

            return new XDocument(new XDeclaration("1.0", "UTF-8", null), markupRoot);
        }

        private static XDocument BuildViewpointXml(CdeIssue issue, string vpGuid)
        {
            var vp = issue.Viewpoint ?? new CameraViewpoint();
            double[] posGl = vp.Position != null && vp.Position.Length == 3 ? vp.Position : new double[] { 20, 15, 20 };
            double[] tgtGl = vp.Target != null && vp.Target.Length == 3 ? vp.Target : new double[] { 0, 0, 0 };
            double[] upGl = vp.Up != null && vp.Up.Length == 3 ? vp.Up : new double[] { 0, 1, 0 };

            // Conversión inversa de glTF/Three.js (Y-Up) a Revit/BCF (Z-Up):
            // glTF: X = revitX, Y = revitZ, Z = -revitY  ==>  revitX = X, revitY = -Z, revitZ = Y
            var camPos = ToBcfPoint(posGl);
            var camTgt = ToBcfPoint(tgtGl);
            var camDir = Normalize(new double[] { camTgt[0] - camPos[0], camTgt[1] - camPos[1], camTgt[2] - camPos[2] });
            var camUp = Normalize(ToBcfPoint(upGl));

            var infoRoot = new XElement("VisualizationInfo", new XAttribute("Guid", vpGuid));

            // Components / Selection (ElementId / UniqueId)
            var componentsEl = new XElement("Components");
            if (!string.IsNullOrWhiteSpace(issue.LinkedElementId) || !string.IsNullOrWhiteSpace(issue.LinkedElementGuid))
            {
                var compEl = new XElement("Component");
                if (!string.IsNullOrWhiteSpace(issue.LinkedElementGuid))
                    compEl.Add(new XAttribute("IfcGuid", issue.LinkedElementGuid));
                compEl.Add(new XElement("OriginatingSystem", "Autodesk Revit 2024 (OpenBIM CDE)"));
                if (!string.IsNullOrWhiteSpace(issue.LinkedElementId))
                    compEl.Add(new XElement("AuthoringToolId", issue.LinkedElementId));

                componentsEl.Add(new XElement("Selection", compEl));
            }
            componentsEl.Add(new XElement("Visibility", new XAttribute("DefaultVisibility", "true")));
            infoRoot.Add(componentsEl);

            // Cámara Perspectiva u Ortogonal
            bool isOrtho = string.Equals(vp.Projection, "orthographic", StringComparison.OrdinalIgnoreCase);
            if (isOrtho)
            {
                infoRoot.Add(new XElement("OrthogonalCamera",
                    VecEl("CameraViewPoint", camPos),
                    VecEl("CameraDirection", camDir),
                    VecEl("CameraUpVector", camUp),
                    new XElement("ViewToWorldScale", Fmt(vp.OrthoHeight > 0.1 ? vp.OrthoHeight : 25.0))
                ));
            }
            else
            {
                infoRoot.Add(new XElement("PerspectiveCamera",
                    VecEl("CameraViewPoint", camPos),
                    VecEl("CameraDirection", camDir),
                    VecEl("CameraUpVector", camUp),
                    new XElement("FieldOfView", Fmt(vp.FieldOfView > 5 ? vp.FieldOfView : 45.0))
                ));
            }

            // Línea marcadora del Pin 3D (BCF Lines para señalar exactamente el punto del Pin)
            if (issue.PinPosition != null && issue.PinPosition.Length == 3)
            {
                var pin = ToBcfPoint(issue.PinPosition);
                var pinTop = new double[] { pin[0], pin[1], pin[2] + 0.6 };
                infoRoot.Add(new XElement("Lines",
                    new XElement("Line",
                        VecEl("StartPoint", pin),
                        VecEl("EndPoint", pinTop))
                ));
            }

            // Planos de corte activos (Plano Gumball o Section Box)
            if (vp.Clipping != null && !string.Equals(vp.Clipping.Mode, "none", StringComparison.OrdinalIgnoreCase))
            {
                var cpEl = new XElement("ClippingPlanes");
                if (string.Equals(vp.Clipping.Mode, "plane", StringComparison.OrdinalIgnoreCase) &&
                    vp.Clipping.PlaneNormal != null && vp.Clipping.PlaneNormal.Length == 3)
                {
                    var n = Normalize(ToBcfPoint(vp.Clipping.PlaneNormal));
                    var origin = vp.Clipping.PlaneOrigin != null && vp.Clipping.PlaneOrigin.Length == 3
                        ? ToBcfPoint(vp.Clipping.PlaneOrigin)
                        : new double[] { -n[0] * vp.Clipping.PlaneConstant, -n[1] * vp.Clipping.PlaneConstant, -n[2] * vp.Clipping.PlaneConstant };

                    cpEl.Add(new XElement("ClippingPlane",
                        VecEl("Location", origin),
                        VecEl("Direction", new double[] { -n[0], -n[1], -n[2] })));
                }
                else if (string.Equals(vp.Clipping.Mode, "box", StringComparison.OrdinalIgnoreCase) &&
                         vp.Clipping.BoxMin != null && vp.Clipping.BoxMin.Length == 3 &&
                         vp.Clipping.BoxMax != null && vp.Clipping.BoxMax.Length == 3)
                {
                    var bMin = ToBcfPoint(vp.Clipping.BoxMin);
                    var bMax = ToBcfPoint(vp.Clipping.BoxMax);
                    double minX = Math.Min(bMin[0], bMax[0]), maxX = Math.Max(bMin[0], bMax[0]);
                    double minY = Math.Min(bMin[1], bMax[1]), maxY = Math.Max(bMin[1], bMax[1]);
                    double minZ = Math.Min(bMin[2], bMax[2]), maxZ = Math.Max(bMin[2], bMax[2]);
                    double cx = (minX + maxX) / 2, cy = (minY + maxY) / 2, cz = (minZ + maxZ) / 2;

                    cpEl.Add(MakeClipPlane(new double[] { maxX, cy, cz }, new double[] { 1, 0, 0 }));
                    cpEl.Add(MakeClipPlane(new double[] { minX, cy, cz }, new double[] { -1, 0, 0 }));
                    cpEl.Add(MakeClipPlane(new double[] { cx, maxY, cz }, new double[] { 0, 1, 0 }));
                    cpEl.Add(MakeClipPlane(new double[] { cx, minY, cz }, new double[] { 0, -1, 0 }));
                    cpEl.Add(MakeClipPlane(new double[] { cx, cy, maxZ }, new double[] { 0, 0, 1 }));
                    cpEl.Add(MakeClipPlane(new double[] { cx, cy, minZ }, new double[] { 0, 0, -1 }));
                }

                if (cpEl.HasElements) infoRoot.Add(cpEl);
            }

            return new XDocument(new XDeclaration("1.0", "UTF-8", null), infoRoot);
        }

        private static XElement MakeClipPlane(double[] loc, double[] dir) =>
            new XElement("ClippingPlane", VecEl("Location", loc), VecEl("Direction", dir));

        private static XElement VecEl(string name, double[] v) =>
            new XElement(name,
                new XElement("X", Fmt(v[0])),
                new XElement("Y", Fmt(v[1])),
                new XElement("Z", Fmt(v[2])));

        private static double[] ToBcfPoint(double[] gl) =>
            new double[] { gl[0], -gl[2], gl[1] };

        private static double[] Normalize(double[] v)
        {
            double len = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
            if (len < 1e-8) return new double[] { 0, 1, 0 };
            return new double[] { v[0] / len, v[1] / len, v[2] / len };
        }

        private static string Fmt(double v) =>
            v.ToString("0.######", CultureInfo.InvariantCulture);

        private static string NormalizeGuid(string id)
        {
            if (Guid.TryParse(id, out var g)) return g.ToString("D");
            return Guid.NewGuid().ToString("D");
        }

        private static void WriteXmlEntry(ZipArchive zip, string entryName, XDocument doc)
        {
            var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
            using var s = entry.Open();
            using var sw = new StreamWriter(s, new UTF8Encoding(false));
            doc.Save(sw);
        }
    }
}
