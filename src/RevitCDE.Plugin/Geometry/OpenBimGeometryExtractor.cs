using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Newtonsoft.Json;

namespace RevitCDE.Plugin.Geometry
{
    /// <summary>
    /// Extractor OpenBIM v2 de geometría nativa de Revit a glTF 2.0 binario (GLB).
    /// - Normales suaves en caras curvas (cilindros, tuberías, muros curvos) y exactas en caras planas.
    /// - Batching optimizado por (Nivel, GrupoCategoría, Material) para mantener 60 FPS.
    /// - Metadatos BIM embebidos en glTF extras: Niveles ordenados por elevación y tabla de elementos
    ///   con rangos de triángulos para selección individual (Shift+Click), aislamiento,
    ///   control inteligente por niveles sin obstrucciones y exportación BCF con ElementId/UniqueId.
    /// </summary>
    public static class OpenBimGeometryExtractor
    {
        private const double FeetToMeters = 0.3048;

        public class LevelMeta
        {
            [JsonProperty("name")] public string Name { get; set; } = string.Empty;
            [JsonProperty("elevation")] public double Elevation { get; set; }
        }

        public class ElementMeta
        {
            [JsonProperty("id")] public string Id { get; set; } = string.Empty;
            [JsonProperty("uid")] public string UniqueId { get; set; } = string.Empty;
            [JsonProperty("name")] public string Name { get; set; } = string.Empty;
            [JsonProperty("cat")] public string Category { get; set; } = string.Empty;
            [JsonProperty("catGroup")] public string CatGroup { get; set; } = string.Empty;
            [JsonProperty("fam")] public string Family { get; set; } = string.Empty;
            [JsonProperty("type")] public string TypeName { get; set; } = string.Empty;
            [JsonProperty("lvl")] public string LevelName { get; set; } = string.Empty;
            [JsonProperty("lvlElev")] public double LevelElevation { get; set; }
            [JsonProperty("minY")] public double MinY { get; set; }
            [JsonProperty("maxY")] public double MaxY { get; set; }
        }

        public class CategoryMeshData
        {
            public string Name { get; set; } = "Default";
            public string LevelName { get; set; } = "Sin Nivel";
            public double LevelElevation { get; set; } = 0.0;
            public string CatGroup { get; set; } = "Other";
            public string MaterialName { get; set; } = "Default";
            public float[] BaseColor { get; set; } = new float[] { 0.8f, 0.8f, 0.8f, 1.0f };
            public float Metallic { get; set; } = 0.05f;
            public float Roughness { get; set; } = 0.7f;
            public string AlphaMode { get; set; } = "OPAQUE";
            public List<float> Positions { get; } = new List<float>();
            public List<float> Normals { get; } = new List<float>();
            public List<uint> Indices { get; } = new List<uint>();
            /// <summary>Tripletas planas: [startTri, triCount, elemIdx, ...]</summary>
            public List<int> ElemRanges { get; } = new List<int>();

            public void AppendElemRange(int startTri, int triCount, int elemIdx)
            {
                if (triCount <= 0) return;
                int count = ElemRanges.Count;
                if (count >= 3 && ElemRanges[count - 1] == elemIdx &&
                    ElemRanges[count - 3] + ElemRanges[count - 2] == startTri)
                {
                    ElemRanges[count - 2] += triCount;
                }
                else
                {
                    ElemRanges.Add(startTri);
                    ElemRanges.Add(triCount);
                    ElemRanges.Add(elemIdx);
                }
            }
        }

        private class CatBufferInfo
        {
            public int PosOffset { get; set; }
            public int PosLen { get; set; }
            public int NormOffset { get; set; }
            public int NormLen { get; set; }
            public int IdxOffset { get; set; }
            public int IdxLen { get; set; }
            public float MinX { get; set; }
            public float MinY { get; set; }
            public float MinZ { get; set; }
            public float MaxX { get; set; }
            public float MaxY { get; set; }
            public float MaxZ { get; set; }
            public int VertCount { get; set; }
            public int IdxCount { get; set; }
        }

        public static string ExportDocumentToGlb(Document doc, string outputGlbPath)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));

            // 1. Recolectar y ordenar todos los Niveles del modelo Revit
            var revitLevels = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.Elevation)
                .ToList();

            var levelMetas = revitLevels
                .Select(l => new LevelMeta
                {
                    Name = l.Name,
                    Elevation = Math.Round(l.Elevation * FeetToMeters, 3)
                })
                .ToList();

            var levelById = new Dictionary<long, Level>();
            foreach (var lv in revitLevels)
            {
                levelById[lv.Id.Value] = lv;
            }

            // 2. Contenedores de mallas indexados por (Nivel + CatGroup + Material)
            var meshContainers = new Dictionary<string, CategoryMeshData>(StringComparer.OrdinalIgnoreCase);
            var elementsMeta = new List<ElementMeta>();

            var options = new Options
            {
                ComputeReferences = false,
                DetailLevel = ViewDetailLevel.Medium,
                IncludeNonVisibleObjects = false
            };

            var typeCache = new Dictionary<long, ElementType>();
            var matCache = new Dictionary<long, Material>();

            var collector = new FilteredElementCollector(doc)
                .WhereElementIsNotElementType();

            foreach (var elem in collector)
            {
                if (elem.Category == null) continue;
                if (elem.Category.CategoryType != CategoryType.Model) continue;
                if (elem.ViewSpecific) continue;

                // Saltar armaduras (Rebar) que generan cientos de miles de triángulos y bloquean el visor web
                long catIdVal = elem.Category.Id.Value;
                if (catIdVal == (long)BuiltInCategory.OST_Rebar || catIdVal == (long)BuiltInCategory.OST_FabricReinforcement)
                    continue;

                GeometryElement geomElem = null;
                try { geomElem = elem.get_Geometry(options); } catch { }
                if (geomElem == null) continue;

                string catGroup = ClassifyCategory(elem.Category);
                ElementId defaultElemMatId = GetElementDefaultMaterialId(doc, elem);

                // Resolver nivel del elemento usando parámetros reales de Revit + fallback por elevación
                var (lvlName, lvlElevMeters) = ResolveElementLevel(doc, elem, revitLevels, levelById);

                // Calcular bounding box vertical en metros (Y-Up)
                double minY = lvlElevMeters;
                double maxY = lvlElevMeters;
                try
                {
                    var bb = elem.get_BoundingBox(null);
                    if (bb != null)
                    {
                        minY = Math.Round(bb.Min.Z * FeetToMeters, 3);
                        maxY = Math.Round(bb.Max.Z * FeetToMeters, 3);
                    }
                }
                catch { }

                string familyName = string.Empty;
                string typeName = string.Empty;
                try
                {
                    ElementId typeId = elem.GetTypeId();
                    if (typeId != null && typeId != ElementId.InvalidElementId)
                    {
                        if (!typeCache.TryGetValue(typeId.Value, out var et))
                        {
                            et = doc.GetElement(typeId) as ElementType;
                            typeCache[typeId.Value] = et;
                        }
                        if (et != null)
                        {
                            familyName = et.FamilyName ?? string.Empty;
                            typeName = et.Name ?? string.Empty;
                        }
                    }
                }
                catch { }

                int elemIdx = elementsMeta.Count;
                var elemMeta = new ElementMeta
                {
                    Id = elem.Id.Value.ToString(CultureInfo.InvariantCulture),
                    UniqueId = elem.UniqueId ?? string.Empty,
                    Name = elem.Name ?? elem.Category.Name ?? "Elemento",
                    Category = elem.Category.Name ?? catGroup,
                    CatGroup = catGroup,
                    Family = familyName,
                    TypeName = typeName,
                    LevelName = lvlName,
                    LevelElevation = Math.Round(lvlElevMeters, 3),
                    MinY = minY,
                    MaxY = maxY
                };

                int trianglesAdded = ExtractGeometryElement(
                    doc, geomElem, elem, defaultElemMatId, catGroup,
                    lvlName, lvlElevMeters, elemIdx, meshContainers, matCache, Transform.Identity);

                if (trianglesAdded > 0)
                {
                    elementsMeta.Add(elemMeta);
                }
            }

            var activeMeshes = meshContainers.Values.Where(m => m.Positions.Count > 0).ToList();

            if (activeMeshes.Count == 0)
            {
                var fallback = new CategoryMeshData
                {
                    Name = "Walls_Default",
                    LevelName = levelMetas.FirstOrDefault()?.Name ?? "Nivel 1",
                    LevelElevation = levelMetas.FirstOrDefault()?.Elevation ?? 0.0,
                    CatGroup = "Walls",
                    MaterialName = "Default",
                    BaseColor = new float[] { 0.90f, 0.90f, 0.92f, 1.0f },
                    Roughness = 0.85f
                };
                CreateFallbackCube(fallback);
                activeMeshes.Add(fallback);
            }

            WriteMultiCategoryGlb(activeMeshes, levelMetas, elementsMeta, outputGlbPath);
            return outputGlbPath;
        }

        private static (string name, double elevationMeters) ResolveElementLevel(
            Document doc,
            Element elem,
            List<Level> sortedLevels,
            Dictionary<long, Level> levelById)
        {
            // 1. Propiedad directa LevelId
            try
            {
                if (elem.LevelId != null && elem.LevelId != ElementId.InvalidElementId &&
                    levelById.TryGetValue(elem.LevelId.Value, out var directLvl))
                {
                    return (directLvl.Name, directLvl.Elevation * FeetToMeters);
                }
            }
            catch { }

            // 2. Parámetros estándar de nivel según categoría en Revit
            BuiltInParameter[] levelParams = new[]
            {
                BuiltInParameter.FAMILY_LEVEL_PARAM,
                BuiltInParameter.SCHEDULE_LEVEL_PARAM,
                BuiltInParameter.WALL_BASE_CONSTRAINT,
                BuiltInParameter.LEVEL_PARAM,
                BuiltInParameter.ROOF_BASE_LEVEL_PARAM,
                BuiltInParameter.STAIRS_BASE_LEVEL_PARAM,
                BuiltInParameter.RBS_START_LEVEL_PARAM,
                BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM,
                BuiltInParameter.FAMILY_BASE_LEVEL_PARAM
            };

            foreach (var bip in levelParams)
            {
                try
                {
                    Parameter p = elem.get_Parameter(bip);
                    if (p != null && p.HasValue && p.StorageType == StorageType.ElementId)
                    {
                        ElementId id = p.AsElementId();
                        if (id != null && id != ElementId.InvalidElementId &&
                            levelById.TryGetValue(id.Value, out var paramLvl))
                        {
                            return (paramLvl.Name, paramLvl.Elevation * FeetToMeters);
                        }
                    }
                }
                catch { }
            }

            // 3. Fallback geométrico por elevación mínima del BoundingBox respecto a los niveles
            if (sortedLevels.Count > 0)
            {
                try
                {
                    var bb = elem.get_BoundingBox(null);
                    if (bb != null)
                    {
                        double minZ = bb.Min.Z;
                        Level best = sortedLevels[0];
                        foreach (var lv in sortedLevels)
                        {
                            if (lv.Elevation <= minZ + 1.0) // tolerancia ~30cm (1 ft)
                                best = lv;
                            else
                                break;
                        }
                        return (best.Name, best.Elevation * FeetToMeters);
                    }
                }
                catch { }
                return (sortedLevels[0].Name, sortedLevels[0].Elevation * FeetToMeters);
            }

            return ("Nivel General", 0.0);
        }

        private static float[] GetDefaultCategoryColor(string catName)
        {
            switch (catName)
            {
                case "Walls": return new float[] { 0.90f, 0.90f, 0.92f, 1.0f };
                case "Ceilings": return new float[] { 0.94f, 0.94f, 0.95f, 1.0f };
                case "Doors": return new float[] { 0.55f, 0.35f, 0.18f, 1.0f };
                case "Windows": return new float[] { 0.30f, 0.65f, 0.90f, 0.42f };
                case "Floors": return new float[] { 0.75f, 0.77f, 0.80f, 1.0f };
                case "Roofs": return new float[] { 0.38f, 0.42f, 0.47f, 1.0f };
                case "Structural": return new float[] { 0.68f, 0.71f, 0.75f, 1.0f };
                case "Stairs": return new float[] { 0.72f, 0.74f, 0.77f, 1.0f };
                case "MEP": return new float[] { 0.20f, 0.60f, 0.85f, 1.0f };
                case "Furniture": return new float[] { 0.65f, 0.56f, 0.46f, 1.0f };
                default: return new float[] { 0.62f, 0.65f, 0.69f, 1.0f };
            }
        }

        private static ElementId GetElementDefaultMaterialId(Document doc, Element elem)
        {
            if (elem == null) return ElementId.InvalidElementId;

            try
            {
                var matIds = elem.GetMaterialIds(false);
                if (matIds != null && matIds.Count > 0)
                {
                    foreach (var id in matIds)
                    {
                        if (id != null && id != ElementId.InvalidElementId)
                            return id;
                    }
                }
            }
            catch { }

            try
            {
                Parameter p = elem.get_Parameter(BuiltInParameter.STRUCTURAL_MATERIAL_PARAM)
                           ?? elem.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);
                if (p != null && p.HasValue && p.AsElementId() != ElementId.InvalidElementId)
                {
                    return p.AsElementId();
                }
            }
            catch { }

            try
            {
                if (elem is Wall wall)
                {
                    var wt = doc.GetElement(wall.GetTypeId()) as WallType;
                    var cs = wt?.GetCompoundStructure();
                    if (cs != null)
                    {
                        foreach (var layer in cs.GetLayers())
                        {
                            if (layer.MaterialId != ElementId.InvalidElementId)
                                return layer.MaterialId;
                        }
                    }
                }
                else if (elem is Floor floor)
                {
                    var ft = doc.GetElement(floor.GetTypeId()) as FloorType;
                    var cs = ft?.GetCompoundStructure();
                    if (cs != null)
                    {
                        foreach (var layer in cs.GetLayers())
                        {
                            if (layer.MaterialId != ElementId.InvalidElementId)
                                return layer.MaterialId;
                        }
                    }
                }
            }
            catch { }

            try
            {
                if (elem.Category != null && elem.Category.Material != null)
                {
                    return elem.Category.Material.Id;
                }
            }
            catch { }

            return ElementId.InvalidElementId;
        }

        private static CategoryMeshData GetOrCreateBatchMesh(
            Document doc,
            ElementId matId,
            string catGroup,
            string levelName,
            double levelElevMeters,
            Dictionary<string, CategoryMeshData> meshContainers,
            Dictionary<long, Material> matCache)
        {
            Material mat = null;
            if (matId != null && matId != ElementId.InvalidElementId)
            {
                if (!matCache.TryGetValue(matId.Value, out mat))
                {
                    try { mat = doc.GetElement(matId) as Material; } catch { }
                    matCache[matId.Value] = mat;
                }
            }

            string matKey = mat != null ? $"m{mat.Id.Value}" : $"c_{catGroup}";
            // Separar Ceilings y Roofs en su propio grupo para poder ocultarlos limpiamente en vista de planta por nivel
            string structuralBucket = (catGroup == "Ceilings" || catGroup == "Roofs") ? catGroup : "Body";
            string key = $"{levelName}__{structuralBucket}__{matKey}";

            if (meshContainers.TryGetValue(key, out var existing))
            {
                return existing;
            }

            var newMesh = new CategoryMeshData
            {
                LevelName = levelName,
                LevelElevation = Math.Round(levelElevMeters, 3),
                CatGroup = catGroup
            };

            string safeLvl = Regex.Replace(levelName ?? "Lvl", @"[^\w\-]", "_");

            if (mat != null)
            {
                string rawName = mat.Name ?? "Material";
                string safeName = Regex.Replace(rawName, @"[^\w\-]", "_");
                newMesh.MaterialName = rawName;
                newMesh.Name = $"{safeLvl}_{catGroup}_{safeName}";

                float r = 0.8f, g = 0.8f, b = 0.8f, a = 1.0f;
                Autodesk.Revit.DB.Color c = null;
                try { c = mat.Color; } catch { }

                if (c != null && c.IsValid)
                {
                    r = c.Red / 255.0f;
                    g = c.Green / 255.0f;
                    b = c.Blue / 255.0f;
                }
                else
                {
                    var defCol = GetDefaultCategoryColor(catGroup);
                    r = defCol[0]; g = defCol[1]; b = defCol[2];
                }

                string lower = rawName.ToLowerInvariant();
                bool isBlackIntentional = lower.Contains("negro") || lower.Contains("black") || lower.Contains("asfalt") || lower.Contains("carbon");
                if (r < 0.04f && g < 0.04f && b < 0.04f && !isBlackIntentional)
                {
                    var defCol = GetDefaultCategoryColor(catGroup);
                    r = defCol[0]; g = defCol[1]; b = defCol[2];
                }

                int transp = 0;
                try { transp = mat.Transparency; } catch { }
                if (transp > 0)
                {
                    a = Math.Max(0.10f, (100 - transp) / 100.0f);
                    newMesh.AlphaMode = "BLEND";
                }

                float metallic = 0.04f;
                float roughness = 0.72f;

                try
                {
                    if (mat.Shininess > 0)
                    {
                        roughness = Math.Max(0.12f, 1.0f - (mat.Shininess / 128.0f) * 0.65f);
                    }
                }
                catch { }

                if (lower.Contains("metal") || lower.Contains("acero") || lower.Contains("steel") || lower.Contains("alumin") || lower.Contains("hierro") || lower.Contains("cobre") || lower.Contains("bronze"))
                {
                    metallic = 0.60f;
                    roughness = 0.32f;
                }
                else if (lower.Contains("vidrio") || lower.Contains("glass") || lower.Contains("cristal") || catGroup == "Windows")
                {
                    metallic = 0.08f;
                    roughness = 0.08f;
                    if (a >= 0.99f)
                    {
                        a = 0.38f;
                        newMesh.AlphaMode = "BLEND";
                    }
                }
                else if (lower.Contains("madera") || lower.Contains("wood") || lower.Contains("roble") || lower.Contains("cedro") || lower.Contains("pino") || catGroup == "Doors")
                {
                    roughness = 0.55f;
                    metallic = 0.02f;
                }
                else if (lower.Contains("concreto") || lower.Contains("hormigon") || lower.Contains("concrete") || catGroup == "Structural")
                {
                    roughness = 0.80f;
                    metallic = 0.04f;
                }

                newMesh.BaseColor = new float[] { r, g, b, a };
                newMesh.Metallic = metallic;
                newMesh.Roughness = roughness;
            }
            else
            {
                newMesh.MaterialName = catGroup;
                newMesh.Name = $"{safeLvl}_{catGroup}";
                newMesh.BaseColor = GetDefaultCategoryColor(catGroup);
                if (catGroup == "Windows")
                {
                    newMesh.AlphaMode = "BLEND";
                    newMesh.Roughness = 0.10f;
                }
                else if (catGroup == "Doors")
                {
                    newMesh.Roughness = 0.55f;
                }
            }

            meshContainers[key] = newMesh;
            return newMesh;
        }

        private static string ClassifyCategory(Category category)
        {
            if (category == null) return "Other";

            BuiltInCategory bic = BuiltInCategory.INVALID;
            try { bic = (BuiltInCategory)category.Id.Value; } catch { }

            switch (bic)
            {
                case BuiltInCategory.OST_StructuralFoundation:
                case BuiltInCategory.OST_StructuralColumns:
                case BuiltInCategory.OST_StructuralFraming:
                case BuiltInCategory.OST_Columns:
                case BuiltInCategory.OST_Rebar:
                case BuiltInCategory.OST_Coupler:
                case BuiltInCategory.OST_StructuralFramingSystem:
                    return "Structural";

                case BuiltInCategory.OST_Ceilings:
                    return "Ceilings";

                case BuiltInCategory.OST_Roofs:
                case BuiltInCategory.OST_RoofSoffit:
                case BuiltInCategory.OST_Fascia:
                    return "Roofs";

                case BuiltInCategory.OST_Walls:
                    return "Walls";

                case BuiltInCategory.OST_Doors:
                case BuiltInCategory.OST_CurtainWallMullions:
                case BuiltInCategory.OST_Casework:
                    return "Doors";

                case BuiltInCategory.OST_Windows:
                case BuiltInCategory.OST_CurtainWallPanels:
                    return "Windows";

                case BuiltInCategory.OST_Stairs:
                case BuiltInCategory.OST_Ramps:
                case BuiltInCategory.OST_StairsRailing:
                    return "Stairs";

                case BuiltInCategory.OST_Floors:
                case BuiltInCategory.OST_EdgeSlab:
                case BuiltInCategory.OST_Toposolid:
                case BuiltInCategory.OST_Topography:
                case BuiltInCategory.OST_Site:
                    return "Floors";

                case BuiltInCategory.OST_Furniture:
                case BuiltInCategory.OST_FurnitureSystems:
                case BuiltInCategory.OST_GenericModel:
                    return "Furniture";

                case BuiltInCategory.OST_PipeCurves:
                case BuiltInCategory.OST_PipeFitting:
                case BuiltInCategory.OST_PipeAccessory:
                case BuiltInCategory.OST_FlexPipeCurves:
                case BuiltInCategory.OST_Sprinklers:
                case BuiltInCategory.OST_PlumbingFixtures:
                case BuiltInCategory.OST_DuctCurves:
                case BuiltInCategory.OST_DuctFitting:
                case BuiltInCategory.OST_DuctAccessory:
                case BuiltInCategory.OST_DuctTerminal:
                case BuiltInCategory.OST_FlexDuctCurves:
                case BuiltInCategory.OST_CableTray:
                case BuiltInCategory.OST_CableTrayFitting:
                case BuiltInCategory.OST_Conduit:
                case BuiltInCategory.OST_ConduitFitting:
                case BuiltInCategory.OST_MechanicalEquipment:
                case BuiltInCategory.OST_ElectricalEquipment:
                case BuiltInCategory.OST_ElectricalFixtures:
                case BuiltInCategory.OST_LightingFixtures:
                    return "MEP";

                default:
                    return "Other";
            }
        }

        private static int ExtractGeometryElement(
            Document doc,
            GeometryElement geomElem,
            Element elem,
            ElementId defaultElemMatId,
            string catGroup,
            string levelName,
            double levelElevMeters,
            int elemIdx,
            Dictionary<string, CategoryMeshData> meshContainers,
            Dictionary<long, Material> matCache,
            Transform currentTransform)
        {
            if (geomElem == null) return 0;
            int totalTris = 0;

            foreach (GeometryObject geomObj in geomElem)
            {
                if (geomObj is Solid solid && solid.Faces.Size > 0 && solid.Volume > 1e-4)
                {
                    totalTris += ExtractSolid(doc, solid, elem, defaultElemMatId, catGroup, levelName, levelElevMeters, elemIdx, meshContainers, matCache, currentTransform);
                }
                else if (geomObj is GeometryInstance instance)
                {
                    Transform instanceTransform = currentTransform.Multiply(instance.Transform);

                    bool extractedAny = false;
                    try
                    {
                        GeometryElement instanceGeom = instance.GetInstanceGeometry();
                        if (instanceGeom != null && ContainsSolids(instanceGeom))
                        {
                            totalTris += ExtractGeometryElement(doc, instanceGeom, elem, defaultElemMatId, catGroup, levelName, levelElevMeters, elemIdx, meshContainers, matCache, currentTransform);
                            extractedAny = true;
                        }
                    }
                    catch { }

                    if (!extractedAny)
                    {
                        try
                        {
                            GeometryElement symbolGeom = instance.GetSymbolGeometry();
                            if (symbolGeom != null)
                            {
                                totalTris += ExtractGeometryElement(doc, symbolGeom, elem, defaultElemMatId, catGroup, levelName, levelElevMeters, elemIdx, meshContainers, matCache, instanceTransform);
                            }
                        }
                        catch { }
                    }
                }
            }

            return totalTris;
        }

        private static bool ContainsSolids(GeometryElement geom)
        {
            if (geom == null) return false;
            foreach (var obj in geom)
            {
                if (obj is Solid s && s.Faces.Size > 0 && s.Volume > 1e-4) return true;
                if (obj is GeometryInstance) return true;
            }
            return false;
        }

        private static int ExtractSolid(
            Document doc,
            Solid solid,
            Element elem,
            ElementId defaultElemMatId,
            string catGroup,
            string levelName,
            double levelElevMeters,
            int elemIdx,
            Dictionary<string, CategoryMeshData> meshContainers,
            Dictionary<long, Material> matCache,
            Transform transform)
        {
            int addedTris = 0;

            foreach (Face face in solid.Faces)
            {
                ElementId faceMatId = face.MaterialElementId;
                if (faceMatId == null || faceMatId == ElementId.InvalidElementId)
                {
                    faceMatId = defaultElemMatId;
                }

                CategoryMeshData targetMesh = GetOrCreateBatchMesh(doc, faceMatId, catGroup, levelName, levelElevMeters, meshContainers, matCache);

                // Nivel de detalle 0.25: rápido y ligero sin perder suavidad en curvas
                Mesh revitMesh = null;
                try { revitMesh = face.Triangulate(0.25); }
                catch { revitMesh = face.Triangulate(); }

                if (revitMesh == null || revitMesh.NumTriangles == 0) continue;

                int vCount = revitMesh.Vertices.Count;
                int tCount = revitMesh.NumTriangles;
                bool isPlanar = face is PlanarFace;

                // Transformar vértices de la cara una sola vez (O(V) en lugar de O(3*T))
                var wVerts = new XYZ[vCount];
                for (int i = 0; i < vCount; i++)
                {
                    wVerts[i] = transform.OfPoint(revitMesh.Vertices[i]);
                }

                XYZ planarNorm = null;
                if (isPlanar)
                {
                    try
                    {
                        var pf = (PlanarFace)face;
                        var n = transform.OfVector(pf.FaceNormal);
                        if (n.GetLength() > 1e-6) planarNorm = n.Normalize();
                    }
                    catch { }
                }

                // Normales suaves en caras curvas mediante promedio ponderado en C# puro (1000x más rápido que face.Project)
                double[] snX = null, snY = null, snZ = null;
                if (!isPlanar)
                {
                    snX = new double[vCount];
                    snY = new double[vCount];
                    snZ = new double[vCount];

                    for (int t = 0; t < tCount; t++)
                    {
                        MeshTriangle tri = revitMesh.get_Triangle(t);
                        int i0 = (int)tri.get_Index(0);
                        int i1 = (int)tri.get_Index(1);
                        int i2 = (int)tri.get_Index(2);
                        XYZ e1 = wVerts[i1] - wVerts[i0];
                        XYZ e2 = wVerts[i2] - wVerts[i0];
                        XYZ c = e1.CrossProduct(e2); // Ponderado por área del triángulo
                        snX[i0] += c.X; snY[i0] += c.Y; snZ[i0] += c.Z;
                        snX[i1] += c.X; snY[i1] += c.Y; snZ[i1] += c.Z;
                        snX[i2] += c.X; snY[i2] += c.Y; snZ[i2] += c.Z;
                    }
                }

                int startTri = targetMesh.Indices.Count / 3;
                int faceTris = 0;

                if (!isPlanar)
                {
                    // Vértices compartidos por índice (reduce tamaño del GLB a casi la mitad)
                    uint baseVertIdx = (uint)(targetMesh.Positions.Count / 3);
                    for (int i = 0; i < vCount; i++)
                    {
                        double nx = snX[i], ny = snY[i], nz = snZ[i];
                        double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                        if (len > 1e-9) { nx /= len; ny /= len; nz /= len; }
                        else { nx = 0; ny = 0; nz = 1; }
                        AddVertexRaw(targetMesh, wVerts[i], nx, ny, nz);
                    }

                    for (int t = 0; t < tCount; t++)
                    {
                        MeshTriangle tri = revitMesh.get_Triangle(t);
                        targetMesh.Indices.Add(baseVertIdx + tri.get_Index(0));
                        targetMesh.Indices.Add(baseVertIdx + tri.get_Index(1));
                        targetMesh.Indices.Add(baseVertIdx + tri.get_Index(2));
                        faceTris++;
                    }
                }
                else
                {
                    // Cara plana: una única normal exacta compartida por todos los vértices de la cara
                    XYZ useNorm = planarNorm;
                    if (useNorm == null)
                    {
                        MeshTriangle tri0 = revitMesh.get_Triangle(0);
                        XYZ c = (wVerts[(int)tri0.get_Index(1)] - wVerts[(int)tri0.get_Index(0)])
                            .CrossProduct(wVerts[(int)tri0.get_Index(2)] - wVerts[(int)tri0.get_Index(0)]);
                        useNorm = c.GetLength() > 1e-9 ? c.Normalize() : new XYZ(0, 0, 1);
                    }
                    else
                    {
                        MeshTriangle tri0 = revitMesh.get_Triangle(0);
                        XYZ c = (wVerts[(int)tri0.get_Index(1)] - wVerts[(int)tri0.get_Index(0)])
                            .CrossProduct(wVerts[(int)tri0.get_Index(2)] - wVerts[(int)tri0.get_Index(0)]);
                        if (useNorm.DotProduct(c) < 0) useNorm = -useNorm;
                    }

                    uint baseVertIdx = (uint)(targetMesh.Positions.Count / 3);
                    for (int i = 0; i < vCount; i++)
                    {
                        AddVertexRaw(targetMesh, wVerts[i], useNorm.X, useNorm.Y, useNorm.Z);
                    }

                    for (int t = 0; t < tCount; t++)
                    {
                        MeshTriangle tri = revitMesh.get_Triangle(t);
                        targetMesh.Indices.Add(baseVertIdx + tri.get_Index(0));
                        targetMesh.Indices.Add(baseVertIdx + tri.get_Index(1));
                        targetMesh.Indices.Add(baseVertIdx + tri.get_Index(2));
                        faceTris++;
                    }
                }

                if (faceTris > 0)
                {
                    targetMesh.AppendElemRange(startTri, faceTris, elemIdx);
                    addedTris += faceTris;
                }
            }

            return addedTris;
        }

        private static void AddVertexRaw(CategoryMeshData mesh, XYZ p, double nx, double ny, double nz)
        {
            mesh.Positions.Add((float)(p.X * FeetToMeters));
            mesh.Positions.Add((float)(p.Z * FeetToMeters));
            mesh.Positions.Add((float)(-p.Y * FeetToMeters));
            mesh.Normals.Add((float)nx);
            mesh.Normals.Add((float)nz);
            mesh.Normals.Add((float)(-ny));
        }

        private static void CreateFallbackCube(CategoryMeshData mesh)
        {
            float s = 2.0f;
            float[] verts = new float[]
            {
                -s,0,-s,  s,0,-s,  s,s*2,-s, -s,s*2,-s,
                -s,0, s,  s,0, s,  s,s*2, s, -s,s*2, s
            };
            mesh.Positions.AddRange(verts);
            for (int i = 0; i < verts.Length; i += 3)
            {
                mesh.Normals.Add(0); mesh.Normals.Add(1); mesh.Normals.Add(0);
            }
            uint[] idx = new uint[]
            {
                0,1,2, 0,2,3, 4,6,5, 4,7,6, 0,4,5, 0,5,1,
                1,5,6, 1,6,2, 2,6,7, 2,7,3, 3,7,4, 3,4,0
            };
            mesh.Indices.AddRange(idx);
        }

        private static void WriteMultiCategoryGlb(
            List<CategoryMeshData> categories,
            List<LevelMeta> levels,
            List<ElementMeta> elements,
            string outputGlbPath)
        {
            string dir = Path.GetDirectoryName(outputGlbPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var binStream = new MemoryStream();
            var bufferInfos = new List<CatBufferInfo>();

            foreach (var cat in categories)
            {
                var info = new CatBufferInfo();
                byte[] posBytes = new byte[cat.Positions.Count * sizeof(float)];
                Buffer.BlockCopy(cat.Positions.ToArray(), 0, posBytes, 0, posBytes.Length);

                byte[] normBytes = new byte[cat.Normals.Count * sizeof(float)];
                Buffer.BlockCopy(cat.Normals.ToArray(), 0, normBytes, 0, normBytes.Length);

                byte[] idxBytes = new byte[cat.Indices.Count * sizeof(uint)];
                Buffer.BlockCopy(cat.Indices.ToArray(), 0, idxBytes, 0, idxBytes.Length);

                info.PosOffset = (int)binStream.Length;
                info.PosLen = posBytes.Length;
                binStream.Write(posBytes, 0, posBytes.Length);

                info.NormOffset = (int)binStream.Length;
                info.NormLen = normBytes.Length;
                binStream.Write(normBytes, 0, normBytes.Length);

                info.IdxOffset = (int)binStream.Length;
                info.IdxLen = idxBytes.Length;
                binStream.Write(idxBytes, 0, idxBytes.Length);

                float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
                float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
                for (int i = 0; i < cat.Positions.Count; i += 3)
                {
                    minX = Math.Min(minX, cat.Positions[i]);
                    maxX = Math.Max(maxX, cat.Positions[i]);
                    minY = Math.Min(minY, cat.Positions[i + 1]);
                    maxY = Math.Max(maxY, cat.Positions[i + 1]);
                    minZ = Math.Min(minZ, cat.Positions[i + 2]);
                    maxZ = Math.Max(maxZ, cat.Positions[i + 2]);
                }
                info.MinX = minX; info.MinY = minY; info.MinZ = minZ;
                info.MaxX = maxX; info.MaxY = maxY; info.MaxZ = maxZ;
                info.VertCount = cat.Positions.Count / 3;
                info.IdxCount = cat.Indices.Count;

                bufferInfos.Add(info);
            }

            while (binStream.Length % 4 != 0) binStream.WriteByte(0);
            byte[] binBuffer = binStream.ToArray();
            binStream.Dispose();
            int paddedBinLen = binBuffer.Length;

            var nodesJson = new StringBuilder();
            var meshesJson = new StringBuilder();
            var materialsJson = new StringBuilder();
            var accessorsJson = new StringBuilder();
            var bufferViewsJson = new StringBuilder();
            var sceneNodes = new StringBuilder();

            for (int k = 0; k < categories.Count; k++)
            {
                var cat = categories[k];
                var info = bufferInfos[k];

                if (k > 0)
                {
                    nodesJson.Append(",");
                    meshesJson.Append(",");
                    materialsJson.Append(",");
                    accessorsJson.Append(",");
                    bufferViewsJson.Append(",");
                    sceneNodes.Append(",");
                }

                sceneNodes.Append(k);

                string safeName = Regex.Replace(cat.Name ?? $"Mesh_{k}", @"[^\w\-]", "_");
                string nodeExtrasJson = JsonConvert.SerializeObject(new
                {
                    levelName = cat.LevelName,
                    levelElevation = cat.LevelElevation,
                    catGroup = cat.CatGroup,
                    materialName = cat.MaterialName,
                    elemRanges = cat.ElemRanges
                });

                nodesJson.Append($@"{{ ""name"": ""{safeName}"", ""mesh"": {k}, ""extras"": {nodeExtrasJson} }}");

                string alpha = cat.AlphaMode == "BLEND" ? @", ""alphaMode"": ""BLEND""" : "";
                materialsJson.Append($@"{{
  ""name"": ""Mat_{safeName}"",
  ""doubleSided"": true,
  ""pbrMetallicRoughness"": {{
    ""baseColorFactor"": [{cat.BaseColor[0].ToString("F2", CultureInfo.InvariantCulture)}, {cat.BaseColor[1].ToString("F2", CultureInfo.InvariantCulture)}, {cat.BaseColor[2].ToString("F2", CultureInfo.InvariantCulture)}, {cat.BaseColor[3].ToString("F2", CultureInfo.InvariantCulture)}],
    ""metallicFactor"": {cat.Metallic.ToString("F2", CultureInfo.InvariantCulture)},
    ""roughnessFactor"": {cat.Roughness.ToString("F2", CultureInfo.InvariantCulture)}
  }}{alpha}
}}");

                int accPos = k * 3;
                int accNorm = k * 3 + 1;
                int accIdx = k * 3 + 2;
                meshesJson.Append($@"{{
  ""name"": ""Mesh_{safeName}"",
  ""primitives"": [
    {{
      ""attributes"": {{ ""POSITION"": {accPos}, ""NORMAL"": {accNorm} }},
      ""indices"": {accIdx},
      ""material"": {k}
    }}
  ]
}}");

                int bvPos = k * 3;
                int bvNorm = k * 3 + 1;
                int bvIdx = k * 3 + 2;

                bufferViewsJson.Append($@"{{ ""buffer"": 0, ""byteOffset"": {info.PosOffset}, ""byteLength"": {info.PosLen}, ""target"": 34962 }},");
                bufferViewsJson.Append($@"{{ ""buffer"": 0, ""byteOffset"": {info.NormOffset}, ""byteLength"": {info.NormLen}, ""target"": 34962 }},");
                bufferViewsJson.Append($@"{{ ""buffer"": 0, ""byteOffset"": {info.IdxOffset}, ""byteLength"": {info.IdxLen}, ""target"": 34963 }}");

                accessorsJson.Append($@"{{ ""bufferView"": {bvPos}, ""componentType"": 5126, ""count"": {info.VertCount}, ""type"": ""VEC3"", ""max"": [{info.MaxX.ToString("F3", CultureInfo.InvariantCulture)},{info.MaxY.ToString("F3", CultureInfo.InvariantCulture)},{info.MaxZ.ToString("F3", CultureInfo.InvariantCulture)}], ""min"": [{info.MinX.ToString("F3", CultureInfo.InvariantCulture)},{info.MinY.ToString("F3", CultureInfo.InvariantCulture)},{info.MinZ.ToString("F3", CultureInfo.InvariantCulture)}] }},");
                accessorsJson.Append($@"{{ ""bufferView"": {bvNorm}, ""componentType"": 5126, ""count"": {info.VertCount}, ""type"": ""VEC3"" }},");
                accessorsJson.Append($@"{{ ""bufferView"": {bvIdx}, ""componentType"": 5125, ""count"": {info.IdxCount}, ""type"": ""SCALAR"" }}");
            }

            string assetExtrasJson = JsonConvert.SerializeObject(new
            {
                cdeSchemaVersion = 2,
                levels = levels,
                elements = elements
            });

            string gltfJson = $@"{{
  ""asset"": {{ ""version"": ""2.0"", ""generator"": ""RevitOpenBimCDE_v2"", ""extras"": {assetExtrasJson} }},
  ""scene"": 0,
  ""scenes"": [ {{ ""nodes"": [ {sceneNodes} ] }} ],
  ""nodes"": [ {nodesJson} ],
  ""meshes"": [ {meshesJson} ],
  ""materials"": [ {materialsJson} ],
  ""accessors"": [ {accessorsJson} ],
  ""bufferViews"": [ {bufferViewsJson} ],
  ""buffers"": [ {{ ""byteLength"": {paddedBinLen} }} ]
}}";

            byte[] jsonBytes = Encoding.UTF8.GetBytes(gltfJson);
            int jsonPadding = (4 - (jsonBytes.Length % 4)) % 4;
            int paddedJsonLen = jsonBytes.Length + jsonPadding;

            byte[] paddedJson = new byte[paddedJsonLen];
            Buffer.BlockCopy(jsonBytes, 0, paddedJson, 0, jsonBytes.Length);
            for (int p = jsonBytes.Length; p < paddedJsonLen; p++) paddedJson[p] = 0x20;

            int totalGlbLength = 12 + (8 + paddedJsonLen) + (8 + paddedBinLen);

            using (var fs = new FileStream(outputGlbPath, FileMode.Create, FileAccess.Write))
            using (var writer = new BinaryWriter(fs))
            {
                writer.Write(0x46546C67); // "glTF"
                writer.Write((uint)2);
                writer.Write((uint)totalGlbLength);

                writer.Write((uint)paddedJsonLen);
                writer.Write(0x4E4F534A); // "JSON"
                writer.Write(paddedJson);

                writer.Write((uint)paddedBinLen);
                writer.Write(0x004E4942); // "BIN\0"
                writer.Write(binBuffer);
            }
        }
    }
}
