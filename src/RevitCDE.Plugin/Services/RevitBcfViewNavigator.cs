using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitCDE.Core.DTOs;

namespace RevitCDE.Plugin.Services
{
    /// <summary>
    /// Conecta incidencias OpenBIM / BCF directamente con el modelo .rvt abierto en Autodesk Revit 2024:
    /// - Aplica Section Box (Caja de Sección 3D) exacta de la web o alrededor del elemento/pin
    /// - Reutiliza la vista 3D activa o crea una vista isométrica dedicada (CDE_BCF_#N)
    /// - NOTA CRÍTICA REVIT API: Las vistas en perspectiva NO soportan Section Box en Revit; por tanto,
    ///   la vista destino SIEMPRE es isométrica/ortogonal (View3D.CreateIsometric) con Section Box activo.
    /// - Posiciona la cámara y selecciona el elemento en Revit.
    /// </summary>
    public static class RevitBcfViewNavigator
    {
        private const double MetersToFeet = 1.0 / 0.3048;

        public static string NavigateToIssueInRevit(UIApplication uiApp, CdeIssueDto issue, bool preferActiveView = false)
        {
            if (uiApp?.ActiveUIDocument?.Document == null)
                throw new InvalidOperationException("No hay ningún documento .rvt abierto en Revit.");
            if (issue == null)
                throw new ArgumentNullException(nameof(issue));

            UIDocument uidoc = uiApp.ActiveUIDocument;
            Document doc = uidoc.Document;

            // 1. Buscar elemento vinculado (por ElementId numérico o por UniqueId/IfcGuid)
            Element? linkedElem = null;
            if (!string.IsNullOrWhiteSpace(issue.LinkedElementId) && long.TryParse(issue.LinkedElementId, out long idVal))
            {
                try { linkedElem = doc.GetElement(new ElementId(idVal)); } catch { }
            }
            if (linkedElem == null && !string.IsNullOrWhiteSpace(issue.LinkedElementGuid))
            {
                try { linkedElem = doc.GetElement(issue.LinkedElementGuid); } catch { }
            }

            // 2. Determinar vista 3D de destino:
            // Si el usuario prefiere la vista activa y es una View3D no-perspectiva, usarla directamente;
            // de lo contrario, buscar o crear la vista isométrica dedicada CDE_BCF_#N.
            View3D? targetView = null;
            if (preferActiveView && uidoc.ActiveView is View3D current3D && !current3D.IsTemplate && !current3D.IsPerspective)
            {
                targetView = current3D;
            }
            else
            {
                string viewName = $"CDE_BCF_{issue.Number}";
                targetView = new FilteredElementCollector(doc)
                    .OfClass(typeof(View3D))
                    .Cast<View3D>()
                    .FirstOrDefault(v => !v.IsTemplate && string.Equals(v.Name, viewName, StringComparison.OrdinalIgnoreCase));

                // Si la vista existente era perspectiva, eliminarla para crear una isométrica compatible con SectionBox
                if (targetView != null && targetView.IsPerspective)
                {
                    using (var delTx = new Transaction(doc, "OpenBIM CDE - Reemplazar vista perspectiva por isométrica"))
                    {
                        delTx.Start();
                        try { doc.Delete(targetView.Id); } catch { }
                        delTx.Commit();
                    }
                    targetView = null;
                }
            }

            using (var tx = new Transaction(doc, $"OpenBIM CDE - Sincronizar Section Box Incidencia #{issue.Number}"))
            {
                tx.Start();

                if (targetView == null)
                {
                    var vft = new FilteredElementCollector(doc)
                        .OfClass(typeof(ViewFamilyType))
                        .Cast<ViewFamilyType>()
                        .FirstOrDefault(x => x.ViewFamily == ViewFamily.ThreeDimensional);

                    if (vft == null)
                        throw new InvalidOperationException("No se encontró un tipo de Vista 3D en el proyecto de Revit.");

                    // SIEMPRE Isométrica: Revit API requiere vista isométrica para soportar SetSectionBox e IsSectionBoxActive
                    targetView = View3D.CreateIsometric(doc, vft.Id);
                    try { targetView.Name = $"CDE_BCF_{issue.Number}"; } catch { }
                }

                // Desbloquear si estuviera guardada con candado
                try { if (targetView.IsLocked) targetView.Unlock(); } catch { }

                // 3. Orientación de cámara (si existe Viewpoint en el BCF)
                if (issue.Viewpoint != null &&
                    issue.Viewpoint.Position != null && issue.Viewpoint.Position.Length == 3 &&
                    issue.Viewpoint.Target != null && issue.Viewpoint.Target.Length == 3)
                {
                    XYZ eye = FromGlToRevitFeet(issue.Viewpoint.Position);
                    XYZ tgt = FromGlToRevitFeet(issue.Viewpoint.Target);
                    XYZ forward = tgt - eye;

                    if (forward.GetLength() > 1e-4)
                    {
                        forward = forward.Normalize();
                        XYZ rawUp = (issue.Viewpoint.Up != null && issue.Viewpoint.Up.Length == 3)
                            ? FromGlToRevitVector(issue.Viewpoint.Up)
                            : XYZ.BasisZ;

                        if (rawUp.GetLength() < 1e-4) rawUp = XYZ.BasisZ;
                        rawUp = rawUp.Normalize();

                        XYZ right = forward.CrossProduct(rawUp);
                        if (right.GetLength() < 1e-4)
                        {
                            right = forward.CrossProduct(XYZ.BasisX);
                            if (right.GetLength() < 1e-4) right = forward.CrossProduct(XYZ.BasisY);
                        }
                        right = right.Normalize();
                        XYZ orthoUp = right.CrossProduct(forward).Normalize();

                        try
                        {
                            targetView.SetOrientation(new ViewOrientation3D(eye, orthoUp, forward));
                        }
                        catch { }
                    }
                }

                // 4. Calcular y aplicar Section Box (Caja de Sección 3D)
                BoundingBoxXYZ? sectionBb = null;

                // Caso A: El visor web definió una caja de corte exacta (Clipping Box)
                if (issue.Viewpoint?.Clipping != null &&
                    string.Equals(issue.Viewpoint.Clipping.Mode, "box", StringComparison.OrdinalIgnoreCase) &&
                    issue.Viewpoint.Clipping.BoxMin != null && issue.Viewpoint.Clipping.BoxMin.Length == 3 &&
                    issue.Viewpoint.Clipping.BoxMax != null && issue.Viewpoint.Clipping.BoxMax.Length == 3)
                {
                    XYZ p1 = FromGlToRevitFeet(issue.Viewpoint.Clipping.BoxMin);
                    XYZ p2 = FromGlToRevitFeet(issue.Viewpoint.Clipping.BoxMax);

                    double minX = Math.Min(p1.X, p2.X);
                    double maxX = Math.Max(p1.X, p2.X);
                    double minY = Math.Min(p1.Y, p2.Y);
                    double maxY = Math.Max(p1.Y, p2.Y);
                    double minZ = Math.Min(p1.Z, p2.Z);
                    double maxZ = Math.Max(p1.Z, p2.Z);

                    // Margen mínimo de seguridad si la caja viniera colapsada
                    if (maxX - minX < 2.0) { minX -= 2.0; maxX += 2.0; }
                    if (maxY - minY < 2.0) { minY -= 2.0; maxY += 2.0; }
                    if (maxZ - minZ < 2.0) { minZ -= 2.0; maxZ += 2.0; }

                    sectionBb = new BoundingBoxXYZ
                    {
                        Transform = Transform.Identity,
                        Min = new XYZ(minX, minY, minZ),
                        Max = new XYZ(maxX, maxY, maxZ)
                    };
                }
                // Caso B: Recortar alrededor del elemento vinculado
                else if (linkedElem != null)
                {
                    var elemBb = linkedElem.get_BoundingBox(null);
                    if (elemBb != null)
                    {
                        double pad = 5.0; // ~1.5m alrededor del elemento
                        sectionBb = new BoundingBoxXYZ
                        {
                            Transform = Transform.Identity,
                            Min = new XYZ(elemBb.Min.X - pad, elemBb.Min.Y - pad, elemBb.Min.Z - pad),
                            Max = new XYZ(elemBb.Max.X + pad, elemBb.Max.Y + pad, elemBb.Max.Z + pad)
                        };
                    }
                }
                // Caso C: Recortar alrededor de las coordenadas del Pin 3D
                else if (issue.PinPosition != null && issue.PinPosition.Length == 3 &&
                         (Math.Abs(issue.PinPosition[0]) > 1e-4 || Math.Abs(issue.PinPosition[1]) > 1e-4 || Math.Abs(issue.PinPosition[2]) > 1e-4))
                {
                    XYZ pin = FromGlToRevitFeet(issue.PinPosition);
                    double pad = 7.0; // ~2.1m alrededor del Pin 3D
                    sectionBb = new BoundingBoxXYZ
                    {
                        Transform = Transform.Identity,
                        Min = new XYZ(pin.X - pad, pin.Y - pad, pin.Z - pad),
                        Max = new XYZ(pin.X + pad, pin.Y + pad, pin.Z + pad)
                    };
                }

                if (sectionBb != null)
                {
                    targetView.SetSectionBox(sectionBb);
                    targetView.IsSectionBoxActive = true;
                }

                tx.Commit();
            }

            // 5. Activar la vista y seleccionar elemento
            uidoc.ActiveView = targetView;

            if (linkedElem != null)
            {
                try
                {
                    uidoc.Selection.SetElementIds(new List<ElementId> { linkedElem.Id });
                    uidoc.ShowElements(linkedElem.Id);
                }
                catch { }
            }

            try
            {
                var openViews = uidoc.GetOpenUIViews();
                var uiv = openViews.FirstOrDefault(v => v.ViewId == targetView.Id);
                uiv?.ZoomToFit();
            }
            catch { }

            string elemInfo = linkedElem != null ? $" (Elemento ID: {linkedElem.Id.Value})" : "";
            return $"Section Box sincronizado en vista '{targetView.Name}' para Incidencia #{issue.Number}{elemInfo}.";
        }

        // Conversión inversa de glTF/Three.js (Y-Up metros) a Revit interno (Z-Up pies):
        // revitX = glX, revitY = -glZ, revitZ = glY
        public static XYZ FromGlToRevitFeet(double[] gl) =>
            new XYZ(gl[0] * MetersToFeet, -gl[2] * MetersToFeet, gl[1] * MetersToFeet);

        public static XYZ FromGlToRevitVector(double[] gl) =>
            new XYZ(gl[0], -gl[2], gl[1]);
    }
}
