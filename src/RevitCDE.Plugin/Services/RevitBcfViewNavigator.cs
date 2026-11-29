using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitCDE.Core.DTOs;

namespace RevitCDE.Plugin.Services
{
    /// <summary>
    /// Conecta incidencias ACC / BCF directamente con el modelo .rvt abierto en Autodesk Revit 2024:
    /// - Crea o activa una vista 3D dedicada (CDE_BCF_#N)
    /// - Posiciona la cámara 3D exacta del BCF (convirtiendo de glTF Y-Up metros a Revit Z-Up pies)
    /// - Aplica Section Box si el BCF tiene planos de corte (o alrededor del elemento vinculado)
    /// - Selecciona y resalta el elemento por ElementId o UniqueId
    /// </summary>
    public static class RevitBcfViewNavigator
    {
        private const double MetersToFeet = 1.0 / 0.3048;

        public static string NavigateToIssueInRevit(UIApplication uiApp, CdeIssueDto issue)
        {
            if (uiApp?.ActiveUIDocument?.Document == null)
                throw new InvalidOperationException("No hay ningún documento .rvt abierto en Revit.");
            if (issue == null)
                throw new ArgumentNullException(nameof(issue));

            UIDocument uidoc = uiApp.ActiveUIDocument;
            Document doc = uidoc.Document;

            // 1. Buscar elemento vinculado (por ElementId numérico o por UniqueId/IfcGuid)
            Element linkedElem = null;
            if (!string.IsNullOrWhiteSpace(issue.LinkedElementId) && long.TryParse(issue.LinkedElementId, out long idVal))
            {
                try { linkedElem = doc.GetElement(new ElementId(idVal)); } catch { }
            }
            if (linkedElem == null && !string.IsNullOrWhiteSpace(issue.LinkedElementGuid))
            {
                try { linkedElem = doc.GetElement(issue.LinkedElementGuid); } catch { }
            }

            // 2. Buscar o crear vista 3D dedicada para la incidencia
            string viewName = $"CDE_BCF_{issue.Number}";
            View3D targetView = new FilteredElementCollector(doc)
                .OfClass(typeof(View3D))
                .Cast<View3D>()
                .FirstOrDefault(v => !v.IsTemplate && string.Equals(v.Name, viewName, StringComparison.OrdinalIgnoreCase));

            using (var tx = new Transaction(doc, $"OpenBIM CDE - Ir a Incidencia #{issue.Number}"))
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

                    bool isPerspective = issue.Viewpoint != null &&
                                         string.Equals(issue.Viewpoint.Projection, "perspective", StringComparison.OrdinalIgnoreCase);

                    targetView = isPerspective
                        ? View3D.CreatePerspective(doc, vft.Id)
                        : View3D.CreateIsometric(doc, vft.Id);

                    try { targetView.Name = viewName; } catch { }
                }

                // 3. Aplicar orientación exacta de cámara si existe Viewpoint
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

                        // Ortogonalizar Up respecto a Forward (requisito estricto de Revit ViewOrientation3D)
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
                            if (targetView.IsLocked) targetView.Unlock();
                            targetView.SetOrientation(new ViewOrientation3D(eye, orthoUp, forward));
                        }
                        catch { }
                    }
                }

                // 4. Aplicar Section Box si el BCF incluye caja de corte, o recortar alrededor del elemento/pin
                if (issue.Viewpoint?.Clipping != null &&
                    string.Equals(issue.Viewpoint.Clipping.Mode, "box", StringComparison.OrdinalIgnoreCase) &&
                    issue.Viewpoint.Clipping.BoxMin != null && issue.Viewpoint.Clipping.BoxMin.Length == 3 &&
                    issue.Viewpoint.Clipping.BoxMax != null && issue.Viewpoint.Clipping.BoxMax.Length == 3)
                {
                    XYZ a = FromGlToRevitFeet(issue.Viewpoint.Clipping.BoxMin);
                    XYZ b = FromGlToRevitFeet(issue.Viewpoint.Clipping.BoxMax);
                    var bb = new BoundingBoxXYZ
                    {
                        Min = new XYZ(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z)),
                        Max = new XYZ(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z))
                    };
                    targetView.SetSectionBox(bb);
                    targetView.IsSectionBoxActive = true;
                }
                else if (linkedElem != null)
                {
                    var elemBb = linkedElem.get_BoundingBox(null);
                    if (elemBb != null)
                    {
                        double pad = 6.0; // ~1.8m alrededor del elemento
                        var cropBb = new BoundingBoxXYZ
                        {
                            Min = new XYZ(elemBb.Min.X - pad, elemBb.Min.Y - pad, elemBb.Min.Z - pad),
                            Max = new XYZ(elemBb.Max.X + pad, elemBb.Max.Y + pad, elemBb.Max.Z + pad)
                        };
                        targetView.SetSectionBox(cropBb);
                        targetView.IsSectionBoxActive = true;
                    }
                }
                else if (issue.PinPosition != null && issue.PinPosition.Length == 3 &&
                         (Math.Abs(issue.PinPosition[0]) > 1e-4 || Math.Abs(issue.PinPosition[1]) > 1e-4 || Math.Abs(issue.PinPosition[2]) > 1e-4))
                {
                    XYZ pin = FromGlToRevitFeet(issue.PinPosition);
                    double pad = 8.0; // ~2.4m alrededor del Pin 3D
                    var cropBb = new BoundingBoxXYZ
                    {
                        Min = new XYZ(pin.X - pad, pin.Y - pad, pin.Z - pad),
                        Max = new XYZ(pin.X + pad, pin.Y + pad, pin.Z + pad)
                    };
                    targetView.SetSectionBox(cropBb);
                    targetView.IsSectionBoxActive = true;
                }

                tx.Commit();
            }

            // 5. Activar vista 3D y seleccionar/enfocar elemento si existe
            uidoc.ActiveView = targetView;

            if (linkedElem != null)
            {
                uidoc.Selection.SetElementIds(new List<ElementId> { linkedElem.Id });
                uidoc.ShowElements(linkedElem.Id);
                return $"Vista '{targetView.Name}' abierta y elemento ID {linkedElem.Id.Value} seleccionado.";
            }

            try
            {
                var openViews = uidoc.GetOpenUIViews();
                var uiv = openViews.FirstOrDefault(v => v.ViewId == targetView.Id);
                uiv?.ZoomToFit();
            }
            catch { }

            return $"Vista 3D '{targetView.Name}' abierta con la cámara y recorte del BCF.";
        }

        // Conversión inversa de glTF/Three.js (Y-Up metros) a Revit interno (Z-Up pies):
        // revitX = glX, revitY = -glZ, revitZ = glY
        private static XYZ FromGlToRevitFeet(double[] gl) =>
            new XYZ(gl[0] * MetersToFeet, -gl[2] * MetersToFeet, gl[1] * MetersToFeet);

        private static XYZ FromGlToRevitVector(double[] gl) =>
            new XYZ(gl[0], -gl[2], gl[1]);
    }
}
