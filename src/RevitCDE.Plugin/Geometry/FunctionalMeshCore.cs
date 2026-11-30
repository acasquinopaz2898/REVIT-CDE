using System;
using System.Collections.Generic;
using System.Linq;

namespace RevitCDE.Plugin.Geometry
{
    /// <summary>
    /// Núcleo funcional puro (Functional Core) para transformación matemática de mallas BIM a glTF 2.0.
    /// Sin dependencias de RevitAPI ni mutación de estado compartido: 100% paralelizable con PLINQ.
    /// </summary>
    internal static class FunctionalMeshCore
    {
        internal readonly struct Vec3
        {
            public readonly double X;
            public readonly double Y;
            public readonly double Z;

            public Vec3(double x, double y, double z)
            {
                X = x;
                Y = y;
                Z = z;
            }

            public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static Vec3 operator -(Vec3 a) => new Vec3(-a.X, -a.Y, -a.Z);

            public Vec3 Cross(Vec3 o) => new Vec3(
                Y * o.Z - Z * o.Y,
                Z * o.X - X * o.Z,
                X * o.Y - Y * o.X);

            public double Dot(Vec3 o) => X * o.X + Y * o.Y + Z * o.Z;

            public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

            public Vec3 NormalizeOrDefault()
            {
                double len = Length;
                return len > 1e-9 ? new Vec3(X / len, Y / len, Z / len) : new Vec3(0, 0, 1);
            }
        }

        /// <summary>
        /// Snapshot inmutable de una cara triangulada capturada en el hilo UI de Revit.
        /// </summary>
        internal readonly struct RawFaceSnapshot
        {
            public readonly string BatchKey;
            public readonly int ElemIdx;
            public readonly Vec3[] WorldVertices;
            public readonly uint[] Indices;
            public readonly bool IsPlanar;
            public readonly Vec3? PlanarNormal;

            public RawFaceSnapshot(
                string batchKey,
                int elemIdx,
                Vec3[] worldVertices,
                uint[] indices,
                bool isPlanar,
                Vec3? planarNormal)
            {
                BatchKey = batchKey;
                ElemIdx = elemIdx;
                WorldVertices = worldVertices;
                Indices = indices;
                IsPlanar = isPlanar;
                PlanarNormal = planarNormal;
            }
        }

        /// <summary>
        /// Resultado inmutable de la transformación matemática pura de una cara a coordenadas glTF (Y-up, metros).
        /// </summary>
        internal readonly struct ComputedFaceMesh
        {
            public readonly string BatchKey;
            public readonly int ElemIdx;
            public readonly float[] Positions;
            public readonly float[] Normals;
            public readonly uint[] LocalIndices;
            public readonly int TriangleCount;

            public ComputedFaceMesh(
                string batchKey,
                int elemIdx,
                float[] positions,
                float[] normals,
                uint[] localIndices,
                int triangleCount)
            {
                BatchKey = batchKey;
                ElemIdx = elemIdx;
                Positions = positions;
                Normals = normals;
                LocalIndices = localIndices;
                TriangleCount = triangleCount;
            }
        }

        /// <summary>
        /// Ejecuta la transformación matemática de todas las caras en paralelo (Multi-Core PLINQ),
        /// preservando el orden determinista de elementos para los rangos de selección (ElemRanges).
        /// </summary>
        internal static ComputedFaceMesh[] ProcessFacesInParallel(
            IReadOnlyList<RawFaceSnapshot> snapshots,
            double feetToMeters)
        {
            if (snapshots.Count == 0) return Array.Empty<ComputedFaceMesh>();

            // Para lotes muy pequeños evitamos el overhead de particionado PLINQ
            if (snapshots.Count < 128)
            {
                var singleThread = new ComputedFaceMesh[snapshots.Count];
                for (int i = 0; i < snapshots.Count; i++)
                {
                    singleThread[i] = ComputeFaceMesh(snapshots[i], feetToMeters);
                }
                return singleThread;
            }

            return snapshots
                .AsParallel()
                .AsOrdered()
                .WithDegreeOfParallelism(Environment.ProcessorCount)
                .Select(face => ComputeFaceMesh(face, feetToMeters))
                .ToArray();
        }

        /// <summary>
        /// Función pura: calcula posiciones en metros (Y-up) y normales suaves o planas sin estado compartido.
        /// </summary>
        internal static ComputedFaceMesh ComputeFaceMesh(RawFaceSnapshot face, double feetToMeters)
        {
            Vec3[] verts = face.WorldVertices;
            uint[] indices = face.Indices;
            int vCount = verts.Length;
            int tCount = indices.Length / 3;

            var positions = new float[vCount * 3];
            var normals = new float[vCount * 3];

            // 1. Conversión pura de vértices: Revit (Feet, Z-up) -> glTF (Meters, Y-up: X, Z, -Y)
            for (int i = 0; i < vCount; i++)
            {
                Vec3 p = verts[i];
                int o = i * 3;
                positions[o]     = (float)(p.X * feetToMeters);
                positions[o + 1] = (float)(p.Z * feetToMeters);
                positions[o + 2] = (float)(-p.Y * feetToMeters);
            }

            // 2. Cálculo puro de normales
            if (face.IsPlanar)
            {
                Vec3 useNorm = ResolvePlanarNormal(verts, indices, face.PlanarNormal);
                float nx = (float)useNorm.X;
                float ny = (float)useNorm.Z;
                float nz = (float)(-useNorm.Y);

                for (int i = 0; i < vCount; i++)
                {
                    int o = i * 3;
                    normals[o]     = nx;
                    normals[o + 1] = ny;
                    normals[o + 2] = nz;
                }
            }
            else
            {
                var snX = new double[vCount];
                var snY = new double[vCount];
                var snZ = new double[vCount];

                for (int t = 0; t < tCount; t++)
                {
                    int b = t * 3;
                    int i0 = (int)indices[b];
                    int i1 = (int)indices[b + 1];
                    int i2 = (int)indices[b + 2];

                    Vec3 c = (verts[i1] - verts[i0]).Cross(verts[i2] - verts[i0]);
                    snX[i0] += c.X; snY[i0] += c.Y; snZ[i0] += c.Z;
                    snX[i1] += c.X; snY[i1] += c.Y; snZ[i1] += c.Z;
                    snX[i2] += c.X; snY[i2] += c.Y; snZ[i2] += c.Z;
                }

                for (int i = 0; i < vCount; i++)
                {
                    Vec3 n = new Vec3(snX[i], snY[i], snZ[i]).NormalizeOrDefault();
                    int o = i * 3;
                    normals[o]     = (float)n.X;
                    normals[o + 1] = (float)n.Z;
                    normals[o + 2] = (float)(-n.Y);
                }
            }

            return new ComputedFaceMesh(face.BatchKey, face.ElemIdx, positions, normals, indices, tCount);
        }

        private static Vec3 ResolvePlanarNormal(Vec3[] verts, uint[] indices, Vec3? planarNormal)
        {
            Vec3 c = (verts[indices[1]] - verts[indices[0]]).Cross(verts[indices[2]] - verts[indices[0]]);

            if (!planarNormal.HasValue)
                return c.NormalizeOrDefault();

            Vec3 n = planarNormal.Value;
            return n.Dot(c) < 0 ? -n : n;
        }
    }
}
