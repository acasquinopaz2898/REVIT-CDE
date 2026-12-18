using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;

namespace RevitCDE.Plugin.Geometry
{
    /// <summary>
    /// Extrae ÚNICAMENTE los parámetros principales solicitados por Arquitectura y Estructuras
    /// según la tabla normativa del proyecto, leyendo tanto parámetros compartidos/de proyecto
    /// añadidos al .rvt como parámetros nativos de Revit (instancia y tipo).
    /// </summary>
    internal static class CuratedBimParameterExtractor
    {
        private const double FeetToMeters = 0.3048;
        private const double SqFeetToSqMeters = 0.09290304;
        private const double CuFeetToCuMeters = 0.0283168466;

        public static Dictionary<string, string> Extract(
            Document doc,
            Element elem,
            ElementType elemType,
            Material defaultMat,
            string levelName)
        {
            var props = new Dictionary<string, string>(StringComparer.Ordinal);
            if (elem?.Category == null) return props;

            // Construir índice normalizado de parámetros de instancia + tipo (O(P))
            var paramIndex = BuildNormalizedParameterIndex(elem, elemType);

            BuiltInCategory bic = BuiltInCategory.INVALID;
            try { bic = (BuiltInCategory)elem.Category.Id.Value; } catch { }

            string catName = elem.Category.Name ?? string.Empty;
            string typeName = elemType?.Name ?? elem.Name ?? string.Empty;
            string familyName = elemType?.FamilyName ?? string.Empty;
            string combinedName = $"{familyName} {typeName}".ToLowerInvariant();
            string matName = defaultMat?.Name ?? FindParam(paramIndex, "material", "material estructural", "structural material");

            bool isStructuralWall = bic == BuiltInCategory.OST_Walls &&
                (elem.get_Parameter(BuiltInParameter.WALL_STRUCTURAL_SIGNIFICANT)?.AsInteger() == 1 ||
                 combinedName.Contains("placa") || combinedName.Contains("sostenimiento") || combinedName.Contains("calzadura") ||
                 !string.IsNullOrEmpty(FindParam(paramIndex, "f'c", "fc", "resistencia")));

            switch (bic)
            {
                case BuiltInCategory.OST_Walls when isStructuralWall && !combinedName.Contains("placa"):
                    // Muros de sostenimiento y calzaduras
                    Put(props, "Tipo", FirstNonEmpty(FindParam(paramIndex, "tipo"), typeName));
                    Put(props, "f'c", FindParam(paramIndex, "f'c", "fc", "resistencia f'c", "resistencia", "concreto f'c"));
                    Put(props, "Espesor", FirstNonEmpty(FindParam(paramIndex, "espesor", "anchura", "width"), FormatWallThickness(elemType)));
                    Put(props, "Longitud", FirstNonEmpty(FindParam(paramIndex, "longitud", "largo", "length"), FormatBuiltinLength(elem, BuiltInParameter.CURVE_ELEM_LENGTH)));
                    Put(props, "Altura", FirstNonEmpty(FindParam(paramIndex, "altura", "alto", "height"), FormatBuiltinLength(elem, BuiltInParameter.WALL_USER_HEIGHT_PARAM)));
                    Put(props, "Nivel", levelName);
                    Put(props, "Volumen", FirstNonEmpty(FindParam(paramIndex, "volumen", "volume"), FormatBuiltinVolume(elem)));
                    break;

                case BuiltInCategory.OST_Walls:
                    // Muros y tabiquería (ARQ)
                    Put(props, "Tipo", FirstNonEmpty(FindParam(paramIndex, "tipo"), typeName));
                    Put(props, "Material", FirstNonEmpty(matName, FindParam(paramIndex, "material")));
                    Put(props, "Espesor", FirstNonEmpty(FindParam(paramIndex, "espesor", "anchura", "width"), FormatWallThickness(elemType)));
                    Put(props, "Longitud", FirstNonEmpty(FindParam(paramIndex, "longitud", "largo", "length"), FormatBuiltinLength(elem, BuiltInParameter.CURVE_ELEM_LENGTH)));
                    Put(props, "Altura", FirstNonEmpty(FindParam(paramIndex, "altura", "alto", "height"), FormatBuiltinLength(elem, BuiltInParameter.WALL_USER_HEIGHT_PARAM)));
                    Put(props, "Nivel", levelName);
                    Put(props, "Área neta", FirstNonEmpty(FindParam(paramIndex, "area neta", "área neta", "area", "área"), FormatBuiltinArea(elem)));
                    break;

                case BuiltInCategory.OST_Doors:
                    // Puertas / Portones y puertas metálicas
                    Put(props, "Código", FirstNonEmpty(FindParam(paramIndex, "codigo", "código", "marca de tipo", "type mark", "marca", "mark"), typeName));
                    Put(props, "Tipo", FirstNonEmpty(FindParam(paramIndex, "tipo"), familyName, typeName));
                    Put(props, "Material", matName);
                    Put(props, "Ancho", FirstNonEmpty(FindParam(paramIndex, "ancho", "anchura", "width"), FormatLengthParam(elem, elemType, BuiltInParameter.DOOR_WIDTH, BuiltInParameter.FAMILY_WIDTH_PARAM)));
                    Put(props, "Altura", FirstNonEmpty(FindParam(paramIndex, "altura", "alto", "height"), FormatLengthParam(elem, elemType, BuiltInParameter.DOOR_HEIGHT, BuiltInParameter.FAMILY_HEIGHT_PARAM)));
                    Put(props, "Nivel", levelName);
                    Put(props, "Cantidad", FirstNonEmpty(FindParam(paramIndex, "cantidad", "count"), "1"));
                    break;

                case BuiltInCategory.OST_Windows:
                    // Ventanas
                    Put(props, "Código", FirstNonEmpty(FindParam(paramIndex, "codigo", "código", "marca de tipo", "type mark", "marca", "mark"), typeName));
                    Put(props, "Tipo", FirstNonEmpty(FindParam(paramIndex, "tipo"), familyName, typeName));
                    Put(props, "Material", matName);
                    Put(props, "Ancho", FirstNonEmpty(FindParam(paramIndex, "ancho", "anchura", "width"), FormatLengthParam(elem, elemType, BuiltInParameter.WINDOW_WIDTH, BuiltInParameter.FAMILY_WIDTH_PARAM)));
                    Put(props, "Altura", FirstNonEmpty(FindParam(paramIndex, "altura", "alto", "height"), FormatLengthParam(elem, elemType, BuiltInParameter.WINDOW_HEIGHT, BuiltInParameter.FAMILY_HEIGHT_PARAM)));
                    Put(props, "Antepecho", FirstNonEmpty(FindParam(paramIndex, "antepecho", "altura de antepecho", "sill height"), FormatBuiltinLength(elem, BuiltInParameter.INSTANCE_SILL_HEIGHT_PARAM)));
                    Put(props, "Nivel", levelName);
                    Put(props, "Cantidad", FirstNonEmpty(FindParam(paramIndex, "cantidad", "count"), "1"));
                    break;

                case BuiltInCategory.OST_CurtainWallPanels:
                case BuiltInCategory.OST_Curtain_Systems:
                    // Mamparas
                    Put(props, "Código", FirstNonEmpty(FindParam(paramIndex, "codigo", "código", "marca de tipo", "type mark", "marca", "mark"), typeName));
                    Put(props, "Tipo", FirstNonEmpty(FindParam(paramIndex, "tipo"), typeName));
                    Put(props, "Material", matName);
                    Put(props, "Ancho", FirstNonEmpty(FindParam(paramIndex, "ancho", "anchura", "width"), FormatBuiltinLength(elem, BuiltInParameter.CURTAIN_WALL_PANELS_WIDTH)));
                    Put(props, "Altura", FirstNonEmpty(FindParam(paramIndex, "altura", "alto", "height"), FormatBuiltinLength(elem, BuiltInParameter.CURTAIN_WALL_PANELS_HEIGHT)));
                    Put(props, "Nivel", levelName);
                    Put(props, "Cantidad", FirstNonEmpty(FindParam(paramIndex, "cantidad", "count"), "1"));
                    break;

                case BuiltInCategory.OST_PlumbingFixtures:
                    // Aparatos sanitarios representados
                    Put(props, "Tipo", FirstNonEmpty(FindParam(paramIndex, "tipo"), typeName));
                    Put(props, "Ubicación", FirstNonEmpty(FindParam(paramIndex, "ubicacion", "ubicación", "ambiente", "habitacion", "habitación", "location"), levelName));
                    Put(props, "Cantidad", FirstNonEmpty(FindParam(paramIndex, "cantidad", "count"), "1"));
                    break;

                case BuiltInCategory.OST_StairsRailing:
                    // Barandas y pasamanos
                    Put(props, "Tipo", FirstNonEmpty(FindParam(paramIndex, "tipo"), typeName));
                    Put(props, "Material", matName);
                    Put(props, "Altura", FirstNonEmpty(FindParam(paramIndex, "altura", "alto", "height"), FormatLengthParam(elem, elemType, BuiltInParameter.STAIRS_RAILING_HEIGHT)));
                    Put(props, "Longitud", FirstNonEmpty(FindParam(paramIndex, "longitud", "largo", "length"), FormatBuiltinLength(elem, BuiltInParameter.CURVE_ELEM_LENGTH)));
                    Put(props, "Ubicación", FirstNonEmpty(FindParam(paramIndex, "ubicacion", "ubicación", "location"), levelName));
                    break;

                case BuiltInCategory.OST_StructuralFoundation:
                    // Solados, falsas zapatas, zapatas, plateas, cimientos corridos y vigas de cimentación
                    Put(props, "Código", FirstNonEmpty(FindParam(paramIndex, "codigo", "código", "marca de tipo", "type mark", "marca", "mark"), typeName));
                    Put(props, "Tipo de concreto", FirstNonEmpty(FindParam(paramIndex, "tipo de concreto", "concreto", "dosificacion", "dosificación"), matName));
                    Put(props, "f'c / Dosificación", FindParam(paramIndex, "f'c", "fc", "resistencia f'c", "resistencia", "dosificacion", "dosificación"));
                    Put(props, "Sección", FindParam(paramIndex, "seccion", "sección", "dimensiones"));
                    Put(props, "Largo / Longitud", FirstNonEmpty(FindParam(paramIndex, "largo", "longitud", "length"), FormatBuiltinLength(elem, BuiltInParameter.STRUCTURAL_FOUNDATION_LENGTH)));
                    Put(props, "Ancho", FirstNonEmpty(FindParam(paramIndex, "ancho", "width"), FormatBuiltinLength(elem, BuiltInParameter.STRUCTURAL_FOUNDATION_WIDTH)));
                    Put(props, "Peralte / Espesor", FirstNonEmpty(FindParam(paramIndex, "peralte", "espesor", "thickness"), FormatBuiltinLength(elem, BuiltInParameter.FLOOR_ATTR_THICKNESS_PARAM)));
                    Put(props, "Nivel", levelName);
                    Put(props, "Volumen", FirstNonEmpty(FindParam(paramIndex, "volumen", "volume"), FormatBuiltinVolume(elem)));
                    break;

                case BuiltInCategory.OST_StructuralColumns:
                case BuiltInCategory.OST_Columns:
                    // Columnas y placas
                    Put(props, "Código", FirstNonEmpty(FindParam(paramIndex, "codigo", "código", "marca de tipo", "type mark", "marca", "mark"), typeName));
                    Put(props, "f'c", FindParam(paramIndex, "f'c", "fc", "resistencia f'c", "resistencia"));
                    Put(props, "Sección", FirstNonEmpty(FindParam(paramIndex, "seccion", "sección", "dimensiones"), typeName));
                    Put(props, "Altura", FirstNonEmpty(FindParam(paramIndex, "altura", "alto", "length", "longitud"), FormatBuiltinLength(elem, BuiltInParameter.INSTANCE_LENGTH_PARAM)));
                    Put(props, "Nivel", levelName);
                    Put(props, "Volumen", FirstNonEmpty(FindParam(paramIndex, "volumen", "volume"), FormatBuiltinVolume(elem)));
                    break;

                case BuiltInCategory.OST_StructuralFraming:
                    // Vigas
                    Put(props, "Código", FirstNonEmpty(FindParam(paramIndex, "codigo", "código", "marca de tipo", "type mark", "marca", "mark"), typeName));
                    Put(props, "f'c", FindParam(paramIndex, "f'c", "fc", "resistencia f'c", "resistencia"));
                    Put(props, "Ancho", FirstNonEmpty(FindParam(paramIndex, "ancho", "b", "width"), FormatLengthParam(elem, elemType, BuiltInParameter.FAMILY_WIDTH_PARAM)));
                    Put(props, "Peralte", FirstNonEmpty(FindParam(paramIndex, "peralte", "h", "alto", "height"), FormatLengthParam(elem, elemType, BuiltInParameter.FAMILY_HEIGHT_PARAM)));
                    Put(props, "Longitud", FirstNonEmpty(FindParam(paramIndex, "longitud", "largo", "length"), FormatBuiltinLength(elem, BuiltInParameter.INSTANCE_LENGTH_PARAM), FormatBuiltinLength(elem, BuiltInParameter.STRUCTURAL_FRAME_CUT_LENGTH)));
                    Put(props, "Nivel", levelName);
                    Put(props, "Volumen", FirstNonEmpty(FindParam(paramIndex, "volumen", "volume"), FormatBuiltinVolume(elem)));
                    break;

                case BuiltInCategory.OST_Floors:
                    // Losas macizas y losas aligeradas
                    bool isAligerada = combinedName.Contains("aligerad") || combinedName.Contains("vigueta") ||
                                       !string.IsNullOrEmpty(FindParam(paramIndex, "tipo de aligerado", "volumen efectivo"));
                    if (isAligerada)
                        Put(props, "Tipo de aligerado", FirstNonEmpty(FindParam(paramIndex, "tipo de aligerado", "tipo"), typeName));
                    else
                        Put(props, "Tipo", FirstNonEmpty(FindParam(paramIndex, "tipo"), typeName));

                    Put(props, "f'c", FindParam(paramIndex, "f'c", "fc", "resistencia f'c", "resistencia"));
                    Put(props, "Espesor", FirstNonEmpty(FindParam(paramIndex, "espesor", "thickness"), FormatBuiltinLength(elem, BuiltInParameter.FLOOR_ATTR_THICKNESS_PARAM)));
                    Put(props, "Nivel", levelName);
                    Put(props, "Área", FirstNonEmpty(FindParam(paramIndex, "area", "área"), FormatBuiltinArea(elem)));
                    Put(props, isAligerada ? "Volumen efectivo" : "Volumen",
                        FirstNonEmpty(FindParam(paramIndex, "volumen efectivo", "volumen de concreto", "volumen", "volume"), FormatBuiltinVolume(elem)));
                    break;

                case BuiltInCategory.OST_Stairs:
                case BuiltInCategory.OST_Ramps:
                    // Escaleras de concreto / Rejillas y escaleras metálicas
                    Put(props, "Tipo", FirstNonEmpty(FindParam(paramIndex, "tipo"), typeName));
                    Put(props, "Material", matName);
                    Put(props, "f'c", FindParam(paramIndex, "f'c", "fc", "resistencia f'c", "resistencia"));
                    Put(props, "Dimensiones", FirstNonEmpty(FindParam(paramIndex, "dimensiones", "ancho", "width"), FormatBoundingDims(elem)));
                    Put(props, "Nivel", levelName);
                    Put(props, "Volumen", FirstNonEmpty(FindParam(paramIndex, "volumen", "volume"), FormatBuiltinVolume(elem)));
                    Put(props, "Cantidad", FirstNonEmpty(FindParam(paramIndex, "cantidad", "count"), "1"));
                    break;

                default:
                    // Cisterna, pozo sumidero, bases de equipos, rejillas metálicas u otros modelos genéricos
                    Put(props, "Tipo", FirstNonEmpty(FindParam(paramIndex, "tipo"), typeName));
                    Put(props, "Material", matName);
                    Put(props, "f'c", FindParam(paramIndex, "f'c", "fc", "resistencia f'c", "resistencia"));
                    Put(props, "Dimensiones", FirstNonEmpty(FindParam(paramIndex, "dimensiones"), FormatBoundingDims(elem)));
                    Put(props, "Nivel", levelName);
                    Put(props, "Volumen", FirstNonEmpty(FindParam(paramIndex, "volumen", "volume"), FormatBuiltinVolume(elem)));
                    break;
            }

            return props;
        }

        private static Dictionary<string, string> BuildNormalizedParameterIndex(Element elem, ElementType elemType)
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal);

            void Ingest(ParameterSet set)
            {
                if (set == null) return;
                foreach (Parameter p in set)
                {
                    if (p == null || !p.HasValue || p.Definition == null) continue;
                    string key = NormalizeKey(p.Definition.Name);
                    if (string.IsNullOrEmpty(key) || dict.ContainsKey(key)) continue;

                    string val = p.AsValueString();
                    if (string.IsNullOrWhiteSpace(val))
                    {
                        val = p.StorageType switch
                        {
                            StorageType.String => p.AsString(),
                            StorageType.Integer => p.AsInteger().ToString(CultureInfo.InvariantCulture),
                            StorageType.Double => p.AsDouble().ToString("F2", CultureInfo.InvariantCulture),
                            _ => null
                        };
                    }
                    if (!string.IsNullOrWhiteSpace(val))
                    {
                        dict[key] = val.Trim();
                    }
                }
            }

            Ingest(elem.Parameters);
            if (elemType != null) Ingest(elemType.Parameters);
            return dict;
        }

        private static string NormalizeKey(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string formD = raw.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(formD.Length);
            foreach (char c in formD)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        private static string FindParam(Dictionary<string, string> index, params string[] candidates)
        {
            foreach (string cand in candidates)
            {
                string norm = NormalizeKey(cand);
                if (index.TryGetValue(norm, out string val) && !string.IsNullOrWhiteSpace(val))
                    return val;
            }
            return string.Empty;
        }

        private static void Put(Dictionary<string, string> target, string label, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                target[label] = value.Trim();
        }

        private static string FirstNonEmpty(params string[] values) =>
            values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? string.Empty;

        private static string FormatWallThickness(ElementType et)
        {
            if (et is WallType wt)
                return $"{(wt.Width * FeetToMeters):F2} m";
            return string.Empty;
        }

        private static string FormatBuiltinLength(Element elem, BuiltInParameter bip)
        {
            try
            {
                Parameter p = elem?.get_Parameter(bip);
                if (p != null && p.HasValue && p.StorageType == StorageType.Double)
                {
                    string vs = p.AsValueString();
                    return !string.IsNullOrWhiteSpace(vs) ? vs : $"{(p.AsDouble() * FeetToMeters):F2} m";
                }
            }
            catch { }
            return string.Empty;
        }

        private static string FormatLengthParam(Element elem, ElementType elemType, params BuiltInParameter[] bips)
        {
            foreach (var bip in bips)
            {
                string s = FormatBuiltinLength(elem, bip);
                if (!string.IsNullOrEmpty(s)) return s;
                if (elemType != null)
                {
                    s = FormatBuiltinLength(elemType, bip);
                    if (!string.IsNullOrEmpty(s)) return s;
                }
            }
            return string.Empty;
        }

        private static string FormatBuiltinArea(Element elem)
        {
            try
            {
                Parameter p = elem?.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED);
                if (p != null && p.HasValue && p.StorageType == StorageType.Double)
                {
                    double m2 = p.AsDouble() * SqFeetToSqMeters;
                    if (m2 > 1e-4) return $"{m2:F2} m²";
                }
            }
            catch { }
            return string.Empty;
        }

        private static string FormatBuiltinVolume(Element elem)
        {
            try
            {
                Parameter p = elem?.get_Parameter(BuiltInParameter.HOST_VOLUME_COMPUTED);
                if (p != null && p.HasValue && p.StorageType == StorageType.Double)
                {
                    double m3 = p.AsDouble() * CuFeetToCuMeters;
                    if (m3 > 1e-5) return $"{m3:F2} m³";
                }
            }
            catch { }
            return string.Empty;
        }

        private static string FormatBoundingDims(Element elem)
        {
            try
            {
                var bb = elem?.get_BoundingBox(null);
                if (bb == null) return string.Empty;
                double dx = (bb.Max.X - bb.Min.X) * FeetToMeters;
                double dy = (bb.Max.Y - bb.Min.Y) * FeetToMeters;
                double dz = (bb.Max.Z - bb.Min.Z) * FeetToMeters;
                if (dx + dy + dz < 0.01) return string.Empty;
                return $"{dx:F2} × {dy:F2} × {dz:F2} m";
            }
            catch { return string.Empty; }
        }
    }
}
