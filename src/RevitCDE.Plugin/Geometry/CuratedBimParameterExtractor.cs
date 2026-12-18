using System;
using System.Collections.Concurrent;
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
    /// Optimizado con whitelist de claves y caché de tipos/nombres para cero latencia en modelos grandes.
    /// </summary>
    internal static class CuratedBimParameterExtractor
    {
        private const double FeetToMeters = 0.3048;
        private const double SqFeetToSqMeters = 0.09290304;
        private const double CuFeetToCuMeters = 0.0283168466;

        private static readonly ConcurrentDictionary<string, string> _normNameCache =
            new ConcurrentDictionary<string, string>(StringComparer.Ordinal);

        private static readonly HashSet<string> _wantedKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "tipo", "material", "material estructural", "structural material",
            "espesor", "anchura", "ancho", "width", "thickness",
            "longitud", "largo", "length",
            "altura", "alto", "height",
            "area", "area neta",
            "codigo", "marca de tipo", "type mark", "marca", "mark",
            "antepecho", "altura de antepecho", "sill height",
            "ubicacion", "ambiente", "habitacion", "location", "nivel", "level",
            "cantidad", "count",
            "tipo de concreto", "concreto", "dosificacion",
            "f'c", "fc", "f c", "resistencia f'c", "resistencia", "concreto f'c",
            "seccion", "dimensiones",
            "peralte", "b", "h",
            "tipo de aligerado", "volumen efectivo", "volumen de concreto", "volumen", "volume"
        };

        private static readonly HashSet<long> _supportedCategories = new HashSet<long>
        {
            (long)BuiltInCategory.OST_Walls,
            (long)BuiltInCategory.OST_Doors,
            (long)BuiltInCategory.OST_Windows,
            (long)BuiltInCategory.OST_CurtainWallPanels,
            (long)BuiltInCategory.OST_Curtain_Systems,
            (long)BuiltInCategory.OST_PlumbingFixtures,
            (long)BuiltInCategory.OST_StairsRailing,
            (long)BuiltInCategory.OST_StructuralFoundation,
            (long)BuiltInCategory.OST_StructuralColumns,
            (long)BuiltInCategory.OST_Columns,
            (long)BuiltInCategory.OST_StructuralFraming,
            (long)BuiltInCategory.OST_Floors,
            (long)BuiltInCategory.OST_Stairs,
            (long)BuiltInCategory.OST_Ramps,
            (long)BuiltInCategory.OST_GenericModel,
            (long)BuiltInCategory.OST_MechanicalEquipment,
            (long)BuiltInCategory.OST_SpecialityEquipment
        };

        public static Dictionary<string, string> Extract(
            Document doc,
            Element elem,
            ElementType elemType,
            Material defaultMat,
            string levelName,
            BoundingBoxXYZ cachedBbox,
            Dictionary<long, Dictionary<string, string>> typeParamCache)
        {
            if (elem?.Category == null) return null;

            long bicVal = elem.Category.Id.Value;
            if (!_supportedCategories.Contains(bicVal)) return null;

            BuiltInCategory bic = (BuiltInCategory)bicVal;
            var props = new Dictionary<string, string>(StringComparer.Ordinal);

            // Caché O(1) de parámetros del ElementType + lectura filtrada por whitelist en instancia
            Dictionary<string, string> typeParams = null;
            if (elemType != null)
            {
                long typeIdVal = elemType.Id.Value;
                if (typeParamCache == null || !typeParamCache.TryGetValue(typeIdVal, out typeParams))
                {
                    typeParams = BuildFilteredParamIndex(elemType.Parameters);
                    if (typeParamCache != null) typeParamCache[typeIdVal] = typeParams;
                }
            }

            var instParams = BuildFilteredParamIndex(elem.Parameters);

            string typeName = elemType?.Name ?? elem.Name ?? string.Empty;
            string familyName = elemType?.FamilyName ?? string.Empty;
            string combinedName = $"{familyName} {typeName}".ToLowerInvariant();
            string explicitMat = FindParam(instParams, typeParams, "material", "material estructural", "structural material");
            string matName = FirstNonEmpty(explicitMat, defaultMat?.Name);
            string resolvedLevel = FirstNonEmpty(FindParam(instParams, typeParams, "nivel", "level"), levelName);

            bool isStructuralWall = bic == BuiltInCategory.OST_Walls &&
                (elem.get_Parameter(BuiltInParameter.WALL_STRUCTURAL_SIGNIFICANT)?.AsInteger() == 1 ||
                 combinedName.Contains("placa") || combinedName.Contains("sostenimiento") || combinedName.Contains("calzadura") ||
                 !string.IsNullOrEmpty(FindParam(instParams, typeParams, "f'c", "fc", "resistencia")));

            switch (bic)
            {
                case BuiltInCategory.OST_Walls when isStructuralWall && !combinedName.Contains("placa"):
                    Put(props, "Tipo", FirstNonEmpty(FindParam(instParams, typeParams, "tipo"), typeName));
                    Put(props, "f'c", FindParam(instParams, typeParams, "f'c", "fc", "resistencia f'c", "resistencia", "concreto f'c"));
                    Put(props, "Espesor", FirstNonEmpty(FindParam(instParams, typeParams, "espesor", "anchura", "width"), FormatWallThickness(elemType)));
                    Put(props, "Longitud", FirstNonEmpty(FindParam(instParams, typeParams, "longitud", "largo", "length"), FormatBuiltinLength(elem, BuiltInParameter.CURVE_ELEM_LENGTH)));
                    Put(props, "Altura", FirstNonEmpty(FindParam(instParams, typeParams, "altura", "alto", "height"), FormatBuiltinLength(elem, BuiltInParameter.WALL_USER_HEIGHT_PARAM)));
                    Put(props, "Nivel", resolvedLevel);
                    Put(props, "Volumen", FirstNonEmpty(FindParam(instParams, typeParams, "volumen", "volume"), FormatBuiltinVolume(elem)));
                    break;

                case BuiltInCategory.OST_Walls:
                    Put(props, "Tipo", FirstNonEmpty(FindParam(instParams, typeParams, "tipo"), typeName));
                    Put(props, "Material", FirstNonEmpty(explicitMat, matName));
                    Put(props, "Espesor", FirstNonEmpty(FindParam(instParams, typeParams, "espesor", "anchura", "width"), FormatWallThickness(elemType)));
                    Put(props, "Longitud", FirstNonEmpty(FindParam(instParams, typeParams, "longitud", "largo", "length"), FormatBuiltinLength(elem, BuiltInParameter.CURVE_ELEM_LENGTH)));
                    Put(props, "Altura", FirstNonEmpty(FindParam(instParams, typeParams, "altura", "alto", "height"), FormatBuiltinLength(elem, BuiltInParameter.WALL_USER_HEIGHT_PARAM)));
                    Put(props, "Nivel", resolvedLevel);
                    Put(props, "Área neta", FirstNonEmpty(FindParam(instParams, typeParams, "area neta", "area"), FormatBuiltinArea(elem)));
                    break;

                case BuiltInCategory.OST_Doors:
                    Put(props, "Código", FirstNonEmpty(FindParam(instParams, typeParams, "codigo", "marca de tipo", "type mark", "marca", "mark"), typeName));
                    Put(props, "Tipo", FirstNonEmpty(FindParam(instParams, typeParams, "tipo"), familyName, typeName));
                    Put(props, "Material", matName);
                    Put(props, "Ancho", FirstNonEmpty(FindParam(instParams, typeParams, "ancho", "anchura", "width"), FormatLengthParam(elem, elemType, BuiltInParameter.DOOR_WIDTH, BuiltInParameter.FAMILY_WIDTH_PARAM)));
                    Put(props, "Altura", FirstNonEmpty(FindParam(instParams, typeParams, "altura", "alto", "height"), FormatLengthParam(elem, elemType, BuiltInParameter.DOOR_HEIGHT, BuiltInParameter.FAMILY_HEIGHT_PARAM)));
                    Put(props, "Nivel", resolvedLevel);
                    Put(props, "Cantidad", FirstNonEmpty(FindParam(instParams, typeParams, "cantidad", "count"), "1"));
                    break;

                case BuiltInCategory.OST_Windows:
                    Put(props, "Código", FirstNonEmpty(FindParam(instParams, typeParams, "codigo", "marca de tipo", "type mark", "marca", "mark"), typeName));
                    Put(props, "Tipo", FirstNonEmpty(FindParam(instParams, typeParams, "tipo"), familyName, typeName));
                    Put(props, "Material", matName);
                    Put(props, "Ancho", FirstNonEmpty(FindParam(instParams, typeParams, "ancho", "anchura", "width"), FormatLengthParam(elem, elemType, BuiltInParameter.WINDOW_WIDTH, BuiltInParameter.FAMILY_WIDTH_PARAM)));
                    Put(props, "Altura", FirstNonEmpty(FindParam(instParams, typeParams, "altura", "alto", "height"), FormatLengthParam(elem, elemType, BuiltInParameter.WINDOW_HEIGHT, BuiltInParameter.FAMILY_HEIGHT_PARAM)));
                    Put(props, "Antepecho", FirstNonEmpty(FindParam(instParams, typeParams, "antepecho", "altura de antepecho", "sill height"), FormatBuiltinLength(elem, BuiltInParameter.INSTANCE_SILL_HEIGHT_PARAM)));
                    Put(props, "Nivel", resolvedLevel);
                    Put(props, "Cantidad", FirstNonEmpty(FindParam(instParams, typeParams, "cantidad", "count"), "1"));
                    break;

                case BuiltInCategory.OST_CurtainWallPanels:
                case BuiltInCategory.OST_Curtain_Systems:
                    Put(props, "Código", FirstNonEmpty(FindParam(instParams, typeParams, "codigo", "marca de tipo", "type mark", "marca", "mark"), typeName));
                    Put(props, "Tipo", FirstNonEmpty(FindParam(instParams, typeParams, "tipo"), typeName));
                    Put(props, "Material", matName);
                    Put(props, "Ancho", FirstNonEmpty(FindParam(instParams, typeParams, "ancho", "anchura", "width"), FormatBuiltinLength(elem, BuiltInParameter.CURTAIN_WALL_PANELS_WIDTH)));
                    Put(props, "Altura", FirstNonEmpty(FindParam(instParams, typeParams, "altura", "alto", "height"), FormatBuiltinLength(elem, BuiltInParameter.CURTAIN_WALL_PANELS_HEIGHT)));
                    Put(props, "Nivel", resolvedLevel);
                    Put(props, "Cantidad", FirstNonEmpty(FindParam(instParams, typeParams, "cantidad", "count"), "1"));
                    break;

                case BuiltInCategory.OST_PlumbingFixtures:
                    Put(props, "Tipo", FirstNonEmpty(FindParam(instParams, typeParams, "tipo"), typeName));
                    Put(props, "Ubicación", FirstNonEmpty(FindParam(instParams, typeParams, "ubicacion", "ambiente", "habitacion", "location"), resolvedLevel));
                    Put(props, "Cantidad", FirstNonEmpty(FindParam(instParams, typeParams, "cantidad", "count"), "1"));
                    break;

                case BuiltInCategory.OST_StairsRailing:
                    Put(props, "Tipo", FirstNonEmpty(FindParam(instParams, typeParams, "tipo"), typeName));
                    Put(props, "Material", matName);
                    Put(props, "Altura", FirstNonEmpty(FindParam(instParams, typeParams, "altura", "alto", "height"), FormatLengthParam(elem, elemType, BuiltInParameter.STAIRS_RAILING_HEIGHT)));
                    Put(props, "Longitud", FirstNonEmpty(FindParam(instParams, typeParams, "longitud", "largo", "length"), FormatBuiltinLength(elem, BuiltInParameter.CURVE_ELEM_LENGTH)));
                    Put(props, "Ubicación", FirstNonEmpty(FindParam(instParams, typeParams, "ubicacion", "location"), resolvedLevel));
                    break;

                case BuiltInCategory.OST_StructuralFoundation:
                    Put(props, "Código", FirstNonEmpty(FindParam(instParams, typeParams, "codigo", "marca de tipo", "type mark", "marca", "mark"), typeName));
                    Put(props, "Tipo de concreto", FirstNonEmpty(FindParam(instParams, typeParams, "tipo de concreto", "concreto", "dosificacion"), matName));
                    Put(props, "f'c / Dosificación", FindParam(instParams, typeParams, "f'c", "fc", "f c", "resistencia f'c", "resistencia", "dosificacion"));
                    Put(props, "Sección", FindParam(instParams, typeParams, "seccion", "dimensiones"));
                    Put(props, "Largo / Longitud", FirstNonEmpty(FindParam(instParams, typeParams, "largo", "longitud", "length"), FormatBuiltinLength(elem, BuiltInParameter.STRUCTURAL_FOUNDATION_LENGTH)));
                    Put(props, "Ancho", FirstNonEmpty(FindParam(instParams, typeParams, "ancho", "width"), FormatBuiltinLength(elem, BuiltInParameter.STRUCTURAL_FOUNDATION_WIDTH)));
                    Put(props, "Peralte / Espesor", FirstNonEmpty(FindParam(instParams, typeParams, "peralte", "espesor", "thickness"), FormatBuiltinLength(elem, BuiltInParameter.FLOOR_ATTR_THICKNESS_PARAM)));
                    Put(props, "Nivel", resolvedLevel);
                    Put(props, "Volumen", FirstNonEmpty(FindParam(instParams, typeParams, "volumen", "volume"), FormatBuiltinVolume(elem)));
                    break;

                case BuiltInCategory.OST_StructuralColumns:
                case BuiltInCategory.OST_Columns:
                    Put(props, "Código", FirstNonEmpty(FindParam(instParams, typeParams, "codigo", "marca de tipo", "type mark", "marca", "mark"), typeName));
                    Put(props, "f'c", FindParam(instParams, typeParams, "f'c", "fc", "f c", "resistencia f'c", "resistencia"));
                    Put(props, "Sección", FirstNonEmpty(FindParam(instParams, typeParams, "seccion", "dimensiones"), typeName));
                    Put(props, "Altura", FirstNonEmpty(FindParam(instParams, typeParams, "altura", "alto", "length", "longitud"), FormatBuiltinLength(elem, BuiltInParameter.INSTANCE_LENGTH_PARAM)));
                    Put(props, "Nivel", resolvedLevel);
                    Put(props, "Volumen", FirstNonEmpty(FindParam(instParams, typeParams, "volumen", "volume"), FormatBuiltinVolume(elem)));
                    break;

                case BuiltInCategory.OST_StructuralFraming:
                    Put(props, "Código", FirstNonEmpty(FindParam(instParams, typeParams, "codigo", "marca de tipo", "type mark", "marca", "mark"), typeName));
                    Put(props, "f'c", FindParam(instParams, typeParams, "f'c", "fc", "f c", "resistencia f'c", "resistencia"));
                    Put(props, "Ancho", FirstNonEmpty(FindParam(instParams, typeParams, "ancho", "b", "width"), FormatLengthParam(elem, elemType, BuiltInParameter.FAMILY_WIDTH_PARAM)));
                    Put(props, "Peralte", FirstNonEmpty(FindParam(instParams, typeParams, "peralte", "h", "alto", "height"), FormatLengthParam(elem, elemType, BuiltInParameter.FAMILY_HEIGHT_PARAM)));
                    Put(props, "Longitud", FirstNonEmpty(FindParam(instParams, typeParams, "longitud", "largo", "length"), FormatBuiltinLength(elem, BuiltInParameter.INSTANCE_LENGTH_PARAM), FormatBuiltinLength(elem, BuiltInParameter.STRUCTURAL_FRAME_CUT_LENGTH)));
                    Put(props, "Nivel", resolvedLevel);
                    Put(props, "Volumen", FirstNonEmpty(FindParam(instParams, typeParams, "volumen", "volume"), FormatBuiltinVolume(elem)));
                    break;

                case BuiltInCategory.OST_Floors:
                    bool isAligerada = combinedName.Contains("aligerad") || combinedName.Contains("vigueta") ||
                                       !string.IsNullOrEmpty(FindParam(instParams, typeParams, "tipo de aligerado", "volumen efectivo"));
                    if (isAligerada)
                        Put(props, "Tipo de aligerado", FirstNonEmpty(FindParam(instParams, typeParams, "tipo de aligerado", "tipo"), typeName));
                    else
                        Put(props, "Tipo", FirstNonEmpty(FindParam(instParams, typeParams, "tipo"), typeName));

                    Put(props, "f'c", FindParam(instParams, typeParams, "f'c", "fc", "f c", "resistencia f'c", "resistencia"));
                    Put(props, "Espesor", FirstNonEmpty(FindParam(instParams, typeParams, "espesor", "thickness"), FormatBuiltinLength(elem, BuiltInParameter.FLOOR_ATTR_THICKNESS_PARAM)));
                    Put(props, "Nivel", resolvedLevel);
                    Put(props, "Área", FirstNonEmpty(FindParam(instParams, typeParams, "area"), FormatBuiltinArea(elem)));
                    Put(props, isAligerada ? "Volumen efectivo" : "Volumen",
                        FirstNonEmpty(FindParam(instParams, typeParams, "volumen efectivo", "volumen de concreto", "volumen", "volume"), FormatBuiltinVolume(elem)));
                    break;

                case BuiltInCategory.OST_Stairs:
                case BuiltInCategory.OST_Ramps:
                    Put(props, "Tipo", FirstNonEmpty(FindParam(instParams, typeParams, "tipo"), typeName));
                    Put(props, "Material", matName);
                    Put(props, "f'c", FindParam(instParams, typeParams, "f'c", "fc", "f c", "resistencia f'c", "resistencia"));
                    Put(props, "Dimensiones", FirstNonEmpty(FindParam(instParams, typeParams, "dimensiones", "ancho", "width"), FormatBoundingDims(cachedBbox)));
                    Put(props, "Nivel", resolvedLevel);
                    Put(props, "Volumen", FirstNonEmpty(FindParam(instParams, typeParams, "volumen", "volume"), FormatBuiltinVolume(elem)));
                    Put(props, "Cantidad", FirstNonEmpty(FindParam(instParams, typeParams, "cantidad", "count"), "1"));
                    break;

                default:
                    // Cisterna, pozo sumidero, bases de equipos, rejillas metálicas (GenericModel / SpecialityEquipment / MechanicalEquipment)
                    Put(props, "Tipo", FirstNonEmpty(FindParam(instParams, typeParams, "tipo"), typeName));
                    Put(props, "Material", matName);
                    Put(props, "f'c", FindParam(instParams, typeParams, "f'c", "fc", "f c", "resistencia f'c", "resistencia"));
                    Put(props, "Dimensiones", FirstNonEmpty(FindParam(instParams, typeParams, "dimensiones"), FormatBoundingDims(cachedBbox)));
                    Put(props, "Nivel", resolvedLevel);
                    Put(props, "Volumen", FirstNonEmpty(FindParam(instParams, typeParams, "volumen", "volume"), FormatBuiltinVolume(elem)));
                    break;
            }

            return props.Count > 0 ? props : null;
        }

        private static Dictionary<string, string> BuildFilteredParamIndex(ParameterSet set)
        {
            if (set == null) return null;
            Dictionary<string, string> dict = null;

            foreach (Parameter p in set)
            {
                if (p == null || p.Definition == null) continue;
                string rawName = p.Definition.Name;
                if (string.IsNullOrEmpty(rawName)) continue;

                string key = GetNormalizedKey(rawName);
                // Filtrar por whitelist ANTES de consultar HasValue o AsValueString()
                if (!_wantedKeys.Contains(key)) continue;
                if (dict != null && dict.ContainsKey(key)) continue;
                if (!p.HasValue) continue;

                string val = null;
                if (p.StorageType == StorageType.String)
                {
                    val = p.AsString();
                }
                else if (p.StorageType == StorageType.Integer)
                {
                    val = p.AsValueString();
                    if (string.IsNullOrWhiteSpace(val))
                        val = p.AsInteger().ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    val = p.AsValueString();
                    if (string.IsNullOrWhiteSpace(val) && p.StorageType == StorageType.Double)
                        val = p.AsDouble().ToString("F2", CultureInfo.InvariantCulture);
                }

                if (!string.IsNullOrWhiteSpace(val))
                {
                    dict ??= new Dictionary<string, string>(StringComparer.Ordinal);
                    dict[key] = val.Trim();
                }
            }

            return dict;
        }

        private static string GetNormalizedKey(string raw)
        {
            return _normNameCache.GetOrAdd(raw, static r =>
            {
                string formD = r.Trim().Replace('_', ' ').ToLowerInvariant().Normalize(NormalizationForm.FormD);
                var sb = new StringBuilder(formD.Length);
                bool prevSpace = false;
                foreach (char c in formD)
                {
                    if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                        continue;
                    if (char.IsWhiteSpace(c))
                    {
                        if (!prevSpace)
                        {
                            sb.Append(' ');
                            prevSpace = true;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                        prevSpace = false;
                    }
                }
                string normalized = sb.ToString().Trim().Normalize(NormalizationForm.FormC);
                if (normalized.StartsWith("mar220 ", StringComparison.Ordinal))
                    normalized = normalized.Substring(7).Trim();
                return normalized;
            });
        }

        private static string FindParam(
            Dictionary<string, string> instParams,
            Dictionary<string, string> typeParams,
            params string[] candidates)
        {
            foreach (string cand in candidates)
            {
                string norm = GetNormalizedKey(cand);
                if (instParams != null && instParams.TryGetValue(norm, out string iv) && !string.IsNullOrWhiteSpace(iv))
                    return iv;
                if (typeParams != null && typeParams.TryGetValue(norm, out string tv) && !string.IsNullOrWhiteSpace(tv))
                    return tv;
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

        private static string FormatBoundingDims(BoundingBoxXYZ bb)
        {
            if (bb == null) return string.Empty;
            double dx = (bb.Max.X - bb.Min.X) * FeetToMeters;
            double dy = (bb.Max.Y - bb.Min.Y) * FeetToMeters;
            double dz = (bb.Max.Z - bb.Min.Z) * FeetToMeters;
            if (dx + dy + dz < 0.01) return string.Empty;
            return $"{dx:F2} × {dy:F2} × {dz:F2} m";
        }
    }
}
