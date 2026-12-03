#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Nyangrak.EditorTools
{
    /// <summary>
    /// 절차적 스컬프팅 메시 팩토리.
    /// 큐브/캡슐 프리미티브 대신 유기적인 곡면을 가진 메시를 런타임 없이 에디터에서 생성하고,
    /// Assets/Art/Meshes/*.asset 으로 저장해 모든 캐릭터/프롭이 재사용한다.
    ///
    /// - 모든 표면은 파라메트릭 곡면(라테/스윕/리본)으로 만들고, 삼각형마다 외향 힌트를 검사해
    ///   와인딩이 뒤집히지 않도록 보정한다(Unity 왼손 좌표계 / 시계방향 프론트면).
    /// - 생성 후 RecalculateNormals / RecalculateBounds / RecalculateTangents 를 호출한다.
    /// </summary>
    public static class NyangrakMeshFactory
    {
        private const string MeshFolder = "Assets/Art/Meshes";

        private static readonly Dictionary<string, Mesh> MeshCache = new Dictionary<string, Mesh>();

        private static readonly Dictionary<string, Func<MeshBuilder>> BuilderMap =
            new Dictionary<string, Func<MeshBuilder>>
            {
                { "CatTorso", BuildCatTorsoMesh },
                { "BossTorso", BuildBossTorsoMesh },
                { "CatHead", BuildCatHeadMesh },
                { "CatEar", BuildCatEarMesh },
                { "CatLimb", BuildCatLimbMesh },
                { "CatTail", BuildCatTailMesh },
                { "PollockFish", BuildPollockFishMesh },
                { "TrashBag", BuildTrashBagMesh },
                { "TrafficCone", BuildTrafficConeMesh },
                { "BottleCap", BuildBottleCapMesh },
                { "Scarf", BuildScarfMesh },
                { "TorusChain", BuildTorusChainMesh },
                { "CatenaryCable", BuildCatenaryCableMesh },
                { "WavyFlag", BuildWavyFlagMesh },
                { "AcFanBlade", BuildAcFanBladeMesh }
            };

        // =====================================================================
        //  PUBLIC API
        // =====================================================================

        /// <summary>모든 메시를 일괄 생성/갱신한다. forceRegenerate=true면 기존 에셋을 다시 스컬프팅한다.</summary>
        public static void EnsureAllMeshes(bool forceRegenerate = false)
        {
            EnsureMeshFolder();

            int rebuilt = 0;
            foreach (KeyValuePair<string, Func<MeshBuilder>> entry in BuilderMap)
            {
                GetOrCreate(entry.Key, forceRegenerate);
                rebuilt++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[NyangrakMeshFactory] " + rebuilt + " procedural meshes ensured in " + MeshFolder +
                      (forceRegenerate ? " (force regenerated)" : string.Empty));
        }

        [MenuItem("Nyangrak/Regenerate Procedural Meshes")]
        private static void RegenerateAllFromMenu()
        {
            EnsureAllMeshes(true);
        }

        public static Mesh GetCatTorsoMesh() { return GetOrCreate("CatTorso"); }
        public static Mesh GetBossTorsoMesh() { return GetOrCreate("BossTorso"); }
        public static Mesh GetCatHeadMesh() { return GetOrCreate("CatHead"); }
        public static Mesh GetCatEarMesh() { return GetOrCreate("CatEar"); }
        public static Mesh GetCatLimbMesh() { return GetOrCreate("CatLimb"); }
        public static Mesh GetCatTailMesh() { return GetOrCreate("CatTail"); }
        public static Mesh GetPollockFishMesh() { return GetOrCreate("PollockFish"); }
        public static Mesh GetTrashBagMesh() { return GetOrCreate("TrashBag"); }
        public static Mesh GetTrafficConeMesh() { return GetOrCreate("TrafficCone"); }
        public static Mesh GetBottleCapMesh() { return GetOrCreate("BottleCap"); }
        public static Mesh GetScarfMesh() { return GetOrCreate("Scarf"); }
        public static Mesh GetTorusChainMesh() { return GetOrCreate("TorusChain"); }
        public static Mesh GetCatenaryCableMesh() { return GetOrCreate("CatenaryCable"); }
        public static Mesh GetWavyFlagMesh() { return GetOrCreate("WavyFlag"); }
        public static Mesh GetAcFanBladeMesh() { return GetOrCreate("AcFanBlade"); }

        // =====================================================================
        //  ASSET PIPELINE
        // =====================================================================

        private static Mesh GetOrCreate(string meshName, bool force = false)
        {
            if (!force && MeshCache.TryGetValue(meshName, out Mesh cached) && cached != null)
            {
                return cached;
            }

            EnsureMeshFolder();
            string path = MeshFolder + "/" + meshName + ".asset";

            if (!force)
            {
                Mesh loaded = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (loaded != null)
                {
                    MeshCache[meshName] = loaded;
                    return loaded;
                }
            }

            if (!BuilderMap.TryGetValue(meshName, out Func<MeshBuilder> builder))
            {
                throw new InvalidOperationException("Unknown Nyangrak mesh: " + meshName);
            }

            MeshBuilder mb = builder();
            Mesh generated = mb.ToMesh(meshName);
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);

            if (existing != null)
            {
                // GUID를 유지해서 씬/프리팹의 참조가 끊기지 않게 한다.
                EditorUtility.CopySerialized(generated, existing);
                UnityEngine.Object.DestroyImmediate(generated);
                existing.name = meshName;
                EditorUtility.SetDirty(existing);
                generated = existing;
            }
            else
            {
                AssetDatabase.CreateAsset(generated, path);
            }

            MeshCache[meshName] = generated;
            return generated;
        }

        private static void EnsureMeshFolder()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Art"))
            {
                AssetDatabase.CreateFolder("Assets", "Art");
            }
            if (!AssetDatabase.IsValidFolder(MeshFolder))
            {
                AssetDatabase.CreateFolder("Assets/Art", "Meshes");
                AssetDatabase.Refresh();
            }
        }

        // =====================================================================
        //  MESH BUILDER
        // =====================================================================

        private sealed class MeshBuilder
        {
            public readonly List<Vector3> Positions = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<int> Indices = new List<int>();

            public int Add(Vector3 position, Vector2 uv)
            {
                Positions.Add(position);
                Uvs.Add(uv);
                return Positions.Count - 1;
            }

            /// <summary>
            /// 외향 힌트와 반대 방향이면 두 꼭짓점을 바꿔 항상 바깥을 향하는 와인딩을 만든다.
            /// </summary>
            public void Tri(int a, int b, int c, Vector3 outward)
            {
                Vector3 pa = Positions[a];
                Vector3 pb = Positions[b];
                Vector3 pc = Positions[c];
                Vector3 n = Vector3.Cross(pb - pa, pc - pa);
                if (n.sqrMagnitude < 1e-14f)
                {
                    return;
                }
                if (Vector3.Dot(n, outward) < 0f)
                {
                    int swap = b;
                    b = c;
                    c = swap;
                }
                Indices.Add(a);
                Indices.Add(b);
                Indices.Add(c);
            }

            /// <summary>a,b,c,d = (u,v), (u+1,v), (u,v+1), (u+1,v+1)</summary>
            /// <summary>a,b,c,d = (u,v), (u+1,v), (u,v+1), (u+1,v+1)</summary>
            public void Quad(int a, int b, int c, int d, Vector3 outward)
            {
                Tri(a, b, c, outward);
                Tri(b, d, c, outward);
            }

            public void CapRing(int ringBase, int segments, float y, float xc, float zc, bool pointUp, Vector3 hint)
            {
                int center = Add(new Vector3(xc, y, zc), new Vector2(0.5f, pointUp ? 1f : 0f));
                for (int j = 0; j < segments; j++)
                {
                    Tri(center, ringBase + j, ringBase + j + 1, hint);
                }
            }

            public Mesh ToMesh(string name)
            {
                Mesh draft = new Mesh { name = name };
                if (Positions.Count > 65000)
                {
                    draft.indexFormat = IndexFormat.UInt32;
                }
                draft.SetVertices(Positions);
                draft.SetTriangles(Indices, 0, true);
                draft.SetUVs(0, Uvs);
                draft.RecalculateNormals();
                draft.RecalculateBounds();

                Mesh smooth = ApplySmoothingAngle(draft, name, 42f);
                smooth.RecalculateBounds();
                smooth.RecalculateTangents();
                UnityEngine.Object.DestroyImmediate(draft);
                return smooth;
            }

            /// <summary>
            /// 각도 기반 스무딩: 꼭짓점 노멀을 인접 면들의 평균으로 계산하되,
            /// 42도 이상 꺾인 면은 별도 버텍스로 분리한다.
            /// → UV 심은 매끈하게 이어지고, 90도 모서리(캡/테두리/지느러미)는 칼같이 유지된다.
            /// </summary>
            private static Mesh ApplySmoothingAngle(Mesh source, string name, float angleDegrees)
            {
                Vector3[] vertices = source.vertices;
                Vector3[] sourceNormals = source.normals;
                Vector2[] uvs = source.uv;
                int[] triangles = source.triangles;

                int vertexCount = vertices.Length;
                int triangleCount = triangles.Length / 3;
                if (vertexCount == 0 || triangleCount == 0)
                {
                    return source;
                }

                Vector3[] faceNormals = new Vector3[triangleCount];
                for (int f = 0; f < triangleCount; f++)
                {
                    Vector3 a = vertices[triangles[f * 3]];
                    Vector3 b = vertices[triangles[f * 3 + 1]];
                    Vector3 c = vertices[triangles[f * 3 + 2]];
                    Vector3 n = Vector3.Cross(b - a, c - a);
                    float m = n.magnitude;
                    faceNormals[f] = m > 1e-12f ? n / m : Vector3.zero;
                }

                // 위치 기준으로 버텍스 그룹화 (UV 심 중복 병합)
                Dictionary<Vector3Int, int> groupOf = new Dictionary<Vector3Int, int>(vertexCount);
                int[] groupOfVertex = new int[vertexCount];
                List<List<int>> groupVertices = new List<List<int>>();
                for (int i = 0; i < vertexCount; i++)
                {
                    Vector3Int key = new Vector3Int(
                        Mathf.RoundToInt(vertices[i].x * 10000f),
                        Mathf.RoundToInt(vertices[i].y * 10000f),
                        Mathf.RoundToInt(vertices[i].z * 10000f));
                    if (!groupOf.TryGetValue(key, out int group))
                    {
                        group = groupVertices.Count;
                        groupOf.Add(key, group);
                        groupVertices.Add(new List<int>());
                    }
                    groupOfVertex[i] = group;
                    groupVertices[group].Add(i);
                }

                // 그룹(위치)별 인접 면 수집 — 해당 코너를 실제로 공유하는 삼각형만.
                List<int>[] groupFaces = new List<int>[groupVertices.Count];
                for (int g = 0; g < groupFaces.Length; g++)
                {
                    groupFaces[g] = new List<int>(6);
                }

                // 같은 위치의 버텍스 그룹은 UV 심이어도 동일한 면 집합을 공유해야 한다.
                List<int>[] groupCornerVertices = new List<int>[groupVertices.Count];
                for (int g = 0; g < groupCornerVertices.Length; g++)
                {
                    groupCornerVertices[g] = groupVertices[g];
                }

                for (int f = 0; f < triangleCount; f++)
                {
                    if (faceNormals[f].sqrMagnitude < 1e-12f)
                    {
                        continue;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        int g = groupOfVertex[triangles[f * 3 + k]];
                        List<int> list = groupFaces[g];
                        if (!list.Contains(f))
                        {
                            list.Add(f);
                        }
                    }
                }

                float cosLimit = Mathf.Cos(angleDegrees * Mathf.Deg2Rad);

                // 그룹별로 인접 면을 노멀 유사도 기준 클러스터로 묶는다.
                // 클러스터 인덱스는 전역이지만, 매핑은 반드시 (그룹, 면) 쌍으로 저장해야 한다.
                Dictionary<long, int> clusterOfGroupFace = new Dictionary<long, int>(triangleCount * 3);
                List<Vector3> clusterNormals = new List<Vector3>();
                List<int> groupClusterStart = new List<int>();
                List<int> groupClusterCount = new List<int>();

                for (int g = 0; g < groupFaces.Length; g++)
                {
                    List<int> faces = groupFaces[g];
                    groupClusterStart.Add(clusterNormals.Count);
                    int start = clusterNormals.Count;

                    for (int i = 0; i < faces.Count; i++)
                    {
                        int f = faces[i];
                        Vector3 fn = faceNormals[f];
                        int found = -1;
                        float best = cosLimit;
                        for (int c = start; c < clusterNormals.Count; c++)
                        {
                            float dot = Vector3.Dot(fn, clusterNormals[c]);
                            if (dot >= best)
                            {
                                best = dot;
                                found = c;
                            }
                        }
                        if (found < 0)
                        {
                            found = clusterNormals.Count;
                            clusterNormals.Add(fn);
                        }
                        else
                        {
                            clusterNormals[found] = (clusterNormals[found] + fn).normalized;
                        }

                        long faceKey = ((long)g << 32) ^ (uint)f;
                        clusterOfGroupFace[faceKey] = found;
                    }

                    groupClusterCount.Add(clusterNormals.Count - start);
                }

                // 클러스터별 스무딩 노멀 = 클러스터에 속한 면 노멀의 합
                Vector3[] smoothNormals = new Vector3[clusterNormals.Count];
                for (int g = 0; g < groupFaces.Length; g++)
                {
                    List<int> faces = groupFaces[g];
                    int start = groupClusterStart[g];
                    int count = groupClusterCount[g];
                    for (int c = start; c < start + count; c++)
                    {
                        smoothNormals[c] = Vector3.zero;
                    }
                    for (int i = 0; i < faces.Count; i++)
                    {
                        int f = faces[i];
                        if (clusterOfGroupFace.TryGetValue(((long)g << 32) ^ (uint)f, out int c))
                        {
                            smoothNormals[c] += faceNormals[f];
                        }
                    }
                    for (int c = start; c < start + count; c++)
                    {
                        smoothNormals[c] = smoothNormals[c].sqrMagnitude > 1e-12f
                            ? smoothNormals[c].normalized
                            : Vector3.up;
                    }
                }

                List<Vector3> outVertices = new List<Vector3>(vertexCount);
                List<Vector3> outNormals = new List<Vector3>(vertexCount);
                List<Vector2> outUvs = new List<Vector2>(vertexCount);
                List<int> outTriangles = new List<int>(triangles.Length);
                Dictionary<long, int> cornerMap = new Dictionary<long, int>(vertexCount);

                for (int f = 0; f < triangleCount; f++)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        int v = triangles[f * 3 + k];
                        int g = groupOfVertex[v];

                        if (!clusterOfGroupFace.TryGetValue(((long)g << 32) ^ (uint)f, out int cluster))
                        {
                            cluster = 0;
                        }

                        long key = ((long)g << 32) ^ (uint)cluster;
                        if (!cornerMap.TryGetValue(key, out int index))
                        {
                            index = outVertices.Count;
                            outVertices.Add(vertices[v]);
                            outNormals.Add(smoothNormals.Length > cluster ? smoothNormals[cluster] : Vector3.up);
                            outUvs.Add(v < uvs.Length ? uvs[v] : Vector2.zero);
                            cornerMap.Add(key, index);
                        }
                        outTriangles.Add(index);
                    }
                }

                Mesh result = new Mesh { name = name };
                if (outVertices.Count > 65000)
                {
                    result.indexFormat = IndexFormat.UInt32;
                }
                result.SetVertices(outVertices);
                result.SetTriangles(outTriangles, 0, true);
                result.SetUVs(0, outUvs);
                result.SetNormals(outNormals);
                return result;
            }
        }

        // =====================================================================
        //  MATH / CURVE HELPERS
        // =====================================================================

        private static float SignedPow(float value, float power)
        {
            float magnitude = Mathf.Pow(Mathf.Abs(value), power);
            return value < 0f ? -magnitude : magnitude;
        }

        private static float Gauss(float value, float center, float sigma)
        {
            float d = (value - center) / sigma;
            return Mathf.Exp(-d * d);
        }

        private static float SmoothStep01(float edge0, float edge1, float value)
        {
            float t = Mathf.Clamp01((value - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * ((2f * p1) +
                           (-p0 + p2) * t +
                           (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                           (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        private static float CatmullRom(float p0, float p1, float p2, float p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * ((2f * p1) +
                           (-p0 + p2) * t +
                           (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                           (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        /// <summary>컨트롤 포인트를 지나는 부드러운 샘플 목록(구간당 subdiv개).</summary>
        private static List<Vector3> SampleCurve(IList<Vector3> points, int subdivisionsPerSegment)
        {
            List<Vector3> result = new List<Vector3>();
            int n = points.Count;
            if (n < 2)
            {
                result.AddRange(points);
                return result;
            }

            for (int i = 0; i < n - 1; i++)
            {
                Vector3 p0 = points[Mathf.Max(0, i - 1)];
                Vector3 p1 = points[i];
                Vector3 p2 = points[i + 1];
                Vector3 p3 = points[Mathf.Min(n - 1, i + 2)];
                int steps = Mathf.Max(1, subdivisionsPerSegment);
                for (int s = 0; s < steps; s++)
                {
                    result.Add(CatmullRom(p0, p1, p2, p3, s / (float)steps));
                }
            }
            result.Add(points[n - 1]);
            return result;
        }

        /// <summary>키 배열을 t(0~1)로 부드럽게 보간한다.</summary>
        private static float SampleKeys(IList<float> keys, float t)
        {
            if (keys.Count == 0)
            {
                return 0f;
            }
            if (keys.Count == 1)
            {
                return keys[0];
            }

            float f = Mathf.Clamp01(t) * (keys.Count - 1);
            int i = Mathf.Min(keys.Count - 2, Mathf.FloorToInt(f));
            float local = f - i;
            local = local * local * (3f - 2f * local);
            return Mathf.Lerp(keys[i], keys[i + 1], local);
        }

        // =====================================================================
        //  PROFILES & LATHE
        // =====================================================================

        private struct LatheRing
        {
            public float Y;
            public float Rx;
            public float Rz;
            public float Xc;
            public float Zc;

            public LatheRing(float y, float rx, float rz, float xc = 0f, float zc = 0f)
            {
                Y = y;
                Rx = rx;
                Rz = rz;
                Xc = xc;
                Zc = zc;
            }
        }

        /// <summary>키 프로필을 Catmull-Rom으로 세분화한다. 각진 실루엣을 없애는 핵심.</summary>
        private static List<LatheRing> SmoothProfile(IList<LatheRing> keys, int subdivisions)
        {
            List<LatheRing> result = new List<LatheRing>();
            int n = keys.Count;
            if (n < 2)
            {
                result.AddRange(keys);
                return result;
            }

            int sub = Mathf.Max(1, subdivisions);
            for (int i = 0; i < n - 1; i++)
            {
                LatheRing p0 = keys[Mathf.Max(0, i - 1)];
                LatheRing p1 = keys[i];
                LatheRing p2 = keys[i + 1];
                LatheRing p3 = keys[Mathf.Min(n - 1, i + 2)];
                for (int s = 0; s < sub; s++)
                {
                    float t = s / (float)sub;
                    result.Add(new LatheRing(
                        CatmullRom(p0.Y, p1.Y, p2.Y, p3.Y, t),
                        Mathf.Max(0.0015f, CatmullRom(p0.Rx, p1.Rx, p2.Rx, p3.Rx, t)),
                        Mathf.Max(0.0015f, CatmullRom(p0.Rz, p1.Rz, p2.Rz, p3.Rz, t)),
                        CatmullRom(p0.Xc, p1.Xc, p2.Xc, p3.Xc, t),
                        CatmullRom(p0.Zc, p1.Zc, p2.Zc, p3.Zc, t)));
                }
            }
            result.Add(keys[n - 1]);
            return result;
        }

        /// <summary>
        /// Y축 회전체. radialMod(theta, t)로 표면을 밀고 당겨 주름/볼륨을 준다.
        /// </summary>
        private static void AddLathe(
            MeshBuilder mb,
            IList<LatheRing> rings,
            int segments,
            bool capBottom,
            bool capTop,
            Func<float, float, float> radialMod = null)
        {
            int ringCount = rings.Count;
            if (ringCount < 2)
            {
                return;
            }

            int[] baseIndex = new int[ringCount];
            float[] vCoord = new float[ringCount];

            float total = 0f;
            for (int i = 1; i < ringCount; i++)
            {
                LatheRing a = rings[i - 1];
                LatheRing b = rings[i];
                total += Mathf.Sqrt((b.Y - a.Y) * (b.Y - a.Y) +
                                    (b.Rx - a.Rx) * (b.Rx - a.Rx) +
                                    (b.Rz - a.Rz) * (b.Rz - a.Rz));
                vCoord[i] = total;
            }
            if (total > 1e-5f)
            {
                for (int i = 0; i < ringCount; i++)
                {
                    vCoord[i] /= total;
                }
            }

            for (int i = 0; i < ringCount; i++)
            {
                LatheRing ring = rings[i];
                baseIndex[i] = mb.Positions.Count;
                float t = i / (float)(ringCount - 1);
                // UV 심을 위해 마지막 열은 첫 열을 u=1로 복제한다(뒤집힌 텍스처 줄무늬 방지).
                for (int j = 0; j <= segments; j++)
                {
                    float theta = j / (float)segments * Mathf.PI * 2f;
                    float mod = radialMod != null ? radialMod(theta, t) : 1f;
                    Vector3 p = new Vector3(
                        ring.Xc + ring.Rx * mod * Mathf.Cos(theta),
                        ring.Y,
                        ring.Zc + ring.Rz * mod * Mathf.Sin(theta));
                    mb.Add(p, new Vector2(j / (float)segments, vCoord[i]));
                }
            }

            for (int i = 0; i < ringCount - 1; i++)
            {
                int iPrev = Mathf.Max(0, i - 1);
                int iNext = Mathf.Min(ringCount - 1, i + 1);
                float dr = (rings[iNext].Rx + rings[iNext].Rz) * 0.5f -
                           (rings[iPrev].Rx + rings[iPrev].Rz) * 0.5f;
                float dy = rings[iNext].Y - rings[iPrev].Y;
                float midTheta = (0.5f / segments) * Mathf.PI * 2f;
                Vector3 radial = new Vector3(Mathf.Cos(midTheta), 0f, Mathf.Sin(midTheta));
                Vector3 hint = radial * dy + Vector3.up * (-dr);
                if (hint.sqrMagnitude < 1e-8f)
                {
                    hint = radial;
                }

                for (int j = 0; j < segments; j++)
                {
                    int a = baseIndex[i] + j;
                    int b = baseIndex[i + 1] + j;
                    int c = baseIndex[i] + j + 1;
                    int d = baseIndex[i + 1] + j + 1;
                    float theta = (j + 0.5f) / segments * Mathf.PI * 2f;
                    Vector3 columnHint = new Vector3(Mathf.Cos(theta), 0f, Mathf.Sin(theta)) * dy +
                                         Vector3.up * (-dr);
                    if (columnHint.sqrMagnitude < 1e-8f)
                    {
                        columnHint = hint;
                    }
                    mb.Quad(a, b, c, d, columnHint);
                }
            }

            if (capBottom)
            {
                int center = mb.Add(new Vector3(rings[0].Xc, rings[0].Y, rings[0].Zc), new Vector2(0.5f, 0f));
                for (int j = 0; j < segments; j++)
                {
                    mb.Tri(center, baseIndex[0] + j, baseIndex[0] + j + 1, Vector3.down);
                }
            }

            if (capTop)
            {
                int last = ringCount - 1;
                int center = mb.Add(new Vector3(rings[last].Xc, rings[last].Y, rings[last].Zc), new Vector2(0.5f, 1f));
                for (int j = 0; j < segments; j++)
                {
                    mb.Tri(center, baseIndex[last] + j, baseIndex[last] + j + 1, Vector3.up);
                }
            }
        }

        // =====================================================================
        //  SWEPT TUBE (organic limbs, tails, fish body, fins)
        // =====================================================================

        private static void AddSweep(
            MeshBuilder mb,
            IList<Vector3> centers,
            IList<Vector2> radii,
            int segments,
            bool roundStart,
            bool roundEnd,
            float powerX = 1f,
            float powerZ = 1f,
            Func<float, float, float> extra = null,
            Vector3 upReference = default(Vector3),
            float capDepth = 1f)
        {
            int n = centers.Count;
            if (n < 2)
            {
                return;
            }

            Vector3[] tangents = new Vector3[n];
            Vector3[] sides = new Vector3[n];
            Vector3[] ups = new Vector3[n];

            for (int i = 0; i < n; i++)
            {
                Vector3 prev = centers[Mathf.Max(0, i - 1)];
                Vector3 next = centers[Mathf.Min(n - 1, i + 1)];
                Vector3 t = next - prev;
                tangents[i] = t.sqrMagnitude > 1e-10f ? t.normalized : Vector3.up;
            }

            Vector3 reference = upReference.sqrMagnitude > 1e-6f ? upReference.normalized : Vector3.forward;
            Vector3 side0 = Vector3.Cross(reference, tangents[0]);
            if (side0.sqrMagnitude < 1e-6f)
            {
                side0 = Vector3.Cross(Vector3.up, tangents[0]);
            }
            if (side0.sqrMagnitude < 1e-6f)
            {
                side0 = Vector3.Cross(Vector3.right, tangents[0]);
            }
            sides[0] = side0.normalized;
            ups[0] = Vector3.Cross(tangents[0], sides[0]).normalized;

            for (int i = 1; i < n; i++)
            {
                Quaternion rotation = Quaternion.FromToRotation(tangents[i - 1], tangents[i]);
                Vector3 s = rotation * sides[i - 1];
                s -= tangents[i] * Vector3.Dot(s, tangents[i]);
                if (s.sqrMagnitude < 1e-8f)
                {
                    s = sides[i - 1];
                }
                sides[i] = s.normalized;
                ups[i] = Vector3.Cross(tangents[i], sides[i]).normalized;
            }

            float[] vCoord = new float[n];
            float total = 0f;
            for (int i = 1; i < n; i++)
            {
                total += Vector3.Distance(centers[i - 1], centers[i]);
                vCoord[i] = total;
            }
            if (total > 1e-5f)
            {
                for (int i = 0; i < n; i++)
                {
                    vCoord[i] /= total;
                }
            }

            int[] baseIndex = new int[n];
            for (int i = 0; i < n; i++)
            {
                baseIndex[i] = mb.Positions.Count;
                float t = i / (float)(n - 1);
                for (int j = 0; j <= segments; j++)
                {
                    float theta = j / (float)segments * Mathf.PI * 2f;
                    float thickness = extra != null ? extra(theta, t) : 1f;
                    float cx = Mathf.Cos(theta);
                    float sz = Mathf.Sin(theta);
                    float sx = SignedPow(cx, powerX);
                    float sy = SignedPow(sz, powerZ);
                    Vector3 p = centers[i] +
                                sides[i] * (radii[i].x * thickness * sx) +
                                ups[i] * (radii[i].y * thickness * sy);
                    mb.Add(p, new Vector2(j / (float)segments, vCoord[i]));
                }
            }

            for (int i = 0; i < n - 1; i++)
            {
                for (int j = 0; j < segments; j++)
                {
                    float theta = (j + 0.5f) / segments * Mathf.PI * 2f;
                    Vector3 hint = sides[i] * Mathf.Cos(theta) + ups[i] * Mathf.Sin(theta);
                    int a = baseIndex[i] + j;
                    int b = baseIndex[i + 1] + j;
                    int c = baseIndex[i] + j + 1;
                    int d = baseIndex[i + 1] + j + 1;
                    mb.Quad(a, b, c, d, hint);
                }
            }

            if (roundStart)
            {
                AddSweepCap(mb, centers[0], -tangents[0], sides[0], ups[0], radii[0], segments,
                    powerX, powerZ, extra != null ? extra(0f, 0f) : 1f, baseIndex[0], 0f, capDepth);
            }
            if (roundEnd)
            {
                AddSweepCap(mb, centers[n - 1], tangents[n - 1], sides[n - 1], ups[n - 1], radii[n - 1],
                    segments, powerX, powerZ, extra != null ? extra(0f, 1f) : 1f, baseIndex[n - 1], 1f, capDepth);
            }
        }

        private static void AddSweepCap(
            MeshBuilder mb,
            Vector3 center,
            Vector3 axis,
            Vector3 side,
            Vector3 up,
            Vector2 radius,
            int segments,
            float powerX,
            float powerZ,
            float extra,
            int boundaryBase,
            float boundaryV,
            float capDepth)
        {
            const int capRings = 2;
            float axialRadius = (radius.x + radius.y) * 0.5f * 0.92f * Mathf.Max(0.6f, capDepth);
            int previousBase = boundaryBase;

            for (int k = 1; k <= capRings; k++)
            {
                float angle = (k / (float)(capRings + 1)) * Mathf.PI * 0.5f;
                float ringScale = Mathf.Cos(angle);
                Vector3 offset = axis * (axialRadius * Mathf.Sin(angle));
                int ringBase = mb.Positions.Count;

                for (int j = 0; j <= segments; j++)
                {
                    float theta = j / (float)segments * Mathf.PI * 2f;
                    float cx = Mathf.Cos(theta);
                    float sz = Mathf.Sin(theta);
                    float sx = SignedPow(cx, powerX);
                    float sy = SignedPow(sz, powerZ);
                    Vector3 p = center + offset +
                                side * (radius.x * extra * ringScale * sx) +
                                up * (radius.y * extra * ringScale * sy);
                    mb.Add(p, new Vector2(j / (float)segments, boundaryV + (k / (float)(capRings + 1)) * 0.06f));
                }

                for (int j = 0; j < segments; j++)
                {
                    float theta = (j + 0.5f) / segments * Mathf.PI * 2f;
                    Vector3 radialHint = side * Mathf.Cos(theta) + up * Mathf.Sin(theta);
                    Vector3 hint = radialHint * Mathf.Cos(angle) + axis * Mathf.Sin(angle);
                    mb.Quad(previousBase + j, previousBase + j + 1, ringBase + j, ringBase + j + 1, hint);
                }

                previousBase = ringBase;
            }

            Vector3 pole = center + axis * (axialRadius * 0.55f);
            int poleIndex = mb.Add(pole, new Vector2(0.5f, boundaryV + 0.1f));
            for (int j = 0; j < segments; j++)
            {
                mb.Tri(poleIndex, previousBase + j, previousBase + j + 1, axis);
            }
        }

        // =====================================================================
        //  RING TUBE (closed necklaces / scarves)
        // =====================================================================

        private static void AddRingTube(
            MeshBuilder mb,
            Func<float, Vector3> path,
            Func<float, Vector2> radii,
            int majorSegments,
            int tubeSegments)
        {
            int[] ringBase = new int[majorSegments];
            for (int i = 0; i < majorSegments; i++)
            {
                float t = i / (float)majorSegments;
                float theta = t * Mathf.PI * 2f;
                Vector3 center = path(t);
                Vector2 r = radii(t);
                Vector3 radial = new Vector3(Mathf.Cos(theta), 0f, Mathf.Sin(theta));
                ringBase[i] = mb.Positions.Count;
                for (int j = 0; j < tubeSegments; j++)
                {
                    float phi = j / (float)tubeSegments * Mathf.PI * 2f;
                    Vector3 p = center +
                                radial * (r.x * Mathf.Cos(phi)) +
                                Vector3.up * (r.y * Mathf.Sin(phi));
                    mb.Add(p, new Vector2(i / (float)majorSegments, j / (float)tubeSegments));
                }
            }

            for (int i = 0; i < majorSegments; i++)
            {
                int next = (i + 1) % majorSegments;
                float midTheta = (i + 0.5f) / majorSegments * Mathf.PI * 2f;
                Vector3 radial = new Vector3(Mathf.Cos(midTheta), 0f, Mathf.Sin(midTheta));
                for (int j = 0; j < tubeSegments; j++)
                {
                    int j2 = (j + 1) % tubeSegments;
                    float phi = (j + 0.5f) / tubeSegments * Mathf.PI * 2f;
                    Vector3 hint = radial * Mathf.Cos(phi) + Vector3.up * Mathf.Sin(phi);
                    mb.Quad(ringBase[i] + j, ringBase[next] + j, ringBase[i] + j2, ringBase[next] + j2, hint);
                }
            }
        }

        // =====================================================================
        //  ELLIPSOID (knots, hubs, round details)
        // =====================================================================

        private static void AddEllipsoid(
            MeshBuilder mb,
            Vector3 center,
            Vector3 radius,
            int segments,
            int rings,
            Func<Vector3, Vector3> deform = null)
        {
            Vector3 topPoint = center + new Vector3(0f, radius.y, 0f);
            Vector3 bottomPoint = center + new Vector3(0f, -radius.y, 0f);
            if (deform != null)
            {
                topPoint = deform(topPoint);
                bottomPoint = deform(bottomPoint);
            }
            int top = mb.Add(topPoint, new Vector2(0.5f, 1f));
            int bottom = mb.Add(bottomPoint, new Vector2(0.5f, 0f));

            int[] ringBase = new int[rings - 1];
            for (int i = 1; i < rings; i++)
            {
                float phi = Mathf.PI * i / rings;
                float sp = Mathf.Sin(phi);
                float cp = Mathf.Cos(phi);
                ringBase[i - 1] = mb.Positions.Count;
                for (int j = 0; j <= segments; j++)
                {
                    float theta = j / (float)segments * Mathf.PI * 2f;
                    Vector3 local = new Vector3(radius.x * sp * Mathf.Cos(theta),
                                                radius.y * cp,
                                                radius.z * sp * Mathf.Sin(theta));
                    Vector3 p = center + local;
                    if (deform != null)
                    {
                        p = deform(p);
                    }
                    Vector3 hint = local;
                    hint.y *= Mathf.Max(0.2f, radius.x / Mathf.Max(0.001f, radius.y) * 0.35f);
                    mb.Add(p, new Vector2(j / (float)segments, 1f - i / (float)rings));
                }
            }

            for (int j = 0; j < segments; j++)
            {
                mb.Tri(top, ringBase[0] + j, ringBase[0] + j + 1, Vector3.up);
            }

            for (int i = 0; i < rings - 2; i++)
            {
                for (int j = 0; j < segments; j++)
                {
                    int a = ringBase[i] + j;
                    int b = ringBase[i + 1] + j;
                    int c = ringBase[i] + j + 1;
                    int d = ringBase[i + 1] + j + 1;
                    Vector3 hint = (mb.Positions[a] + mb.Positions[c] + mb.Positions[b] + mb.Positions[d]) * 0.25f - center;
                    if (hint.sqrMagnitude < 1e-8f)
                    {
                        hint = Vector3.up;
                    }
                    mb.Quad(a, b, c, d, hint);
                }
            }

            int lastRing = rings - 2;
            for (int j = 0; j < segments; j++)
            {
                mb.Tri(bottom, ringBase[lastRing] + j, ringBase[lastRing] + j + 1, Vector3.down);
            }
        }

        // =====================================================================
        //  CLOTH PATCH (double-sided thin surface with a flat rim)
        // =====================================================================

        /// <summary>
        /// 파라메트릭 곡면을 두께를 가진 양면 천 조각으로 만든다. 앞/뒷면 + 테두리 리본까지
        /// 닫힌 셸이라 어떤 각도에서도 구멍이나 뒤집힌 면이 보이지 않는다.
        /// </summary>
        private static void AddClothPatch(
            MeshBuilder mb,
            Func<float, float, Vector3> surface,
            int uSegments,
            int vSegments,
            float thickness,
            Vector3 normalReference)
        {
            int uCount = uSegments + 1;
            int vCount = vSegments + 1;
            const float eps = 0.01f;

            Vector3[] points = new Vector3[uCount * vCount];
            Vector3[] normals = new Vector3[uCount * vCount];
            Vector3 reference = normalReference.sqrMagnitude > 1e-8f ? normalReference.normalized : Vector3.forward;

            for (int i = 0; i < uCount; i++)
            {
                float u = i / (float)uSegments;
                for (int j = 0; j < vCount; j++)
                {
                    float v = j / (float)vSegments;
                    Vector3 p = surface(u, v);
                    Vector3 du = surface(Mathf.Min(1f, u + eps), v) - surface(Mathf.Max(0f, u - eps), v);
                    Vector3 dv = surface(u, Mathf.Min(1f, v + eps)) - surface(u, Mathf.Max(0f, v - eps));
                    Vector3 n = Vector3.Cross(du, dv);

                    // Unity의 Vector3.Normalize()는 크기 1e-5 미만이면 영벡터를 돌려주므로
                    // 직접 정규화한다(얇은 천의 두께가 사라지는 문제 방지).
                    float magnitude = n.magnitude;
                    if (magnitude > 1e-9f)
                    {
                        n /= magnitude;
                    }
                    else
                    {
                        n = reference;
                    }
                    if (Vector3.Dot(n, reference) < 0f)
                    {
                        n = -n;
                    }
                    points[i * vCount + j] = p;
                    normals[i * vCount + j] = n;
                }
            }

            int frontBase = mb.Positions.Count;
            int backBase = frontBase + uCount * vCount;

            for (int i = 0; i < uCount; i++)
            {
                for (int j = 0; j < vCount; j++)
                {
                    int k = i * vCount + j;
                    mb.Add(points[k] + normals[k] * (thickness * 0.5f),
                        new Vector2(i / (float)uSegments, j / (float)vSegments));
                }
            }
            for (int i = 0; i < uCount; i++)
            {
                for (int j = 0; j < vCount; j++)
                {
                    int k = i * vCount + j;
                    mb.Add(points[k] - normals[k] * (thickness * 0.5f),
                        new Vector2(i / (float)uSegments, j / (float)vSegments));
                }
            }

            // 뒤쪽 면: 앞면과 반대 방향 힌트. (같은 코너의 노멀을 써야 부호가 올바르다)
            Vector3[] oppositeNormals = new Vector3[normals.Length];
            for (int i = 0; i < normals.Length; i++)
            {
                oppositeNormals[i] = -normals[i];
            }

            for (int i = 0; i < uSegments; i++)
            {
                for (int j = 0; j < vSegments; j++)
                {
                    int a = frontBase + i * vCount + j;
                    int b = frontBase + (i + 1) * vCount + j;
                    int c = frontBase + i * vCount + j + 1;
                    int d = frontBase + (i + 1) * vCount + j + 1;
                    mb.Quad(a, b, c, d, normals[i * vCount + j]);

                    int a2 = backBase + i * vCount + j;
                    int b2 = backBase + (i + 1) * vCount + j;
                    int c2 = backBase + i * vCount + j + 1;
                    int d2 = backBase + (i + 1) * vCount + j + 1;
                    mb.Quad(a2, b2, c2, d2, oppositeNormals[i * vCount + j]);
                }
            }

            // 테두리 리본: 패치 중심에서 바깥으로 향하는 힌트로 닫아 두께가 보이게 한다.
            Vector3 patchCenter = Vector3.zero;
            int sampleCount = 0;
            for (int i = 0; i < uCount; i += Mathf.Max(1, uSegments / 4))
            {
                for (int j = 0; j < vCount; j += Mathf.Max(1, vSegments / 4))
                {
                    patchCenter += points[i * vCount + j];
                    sampleCount++;
                }
            }
            patchCenter /= Mathf.Max(1, sampleCount);

            AddRimEdge(mb, uSegments, vSegments, frontBase, backBase, patchCenter, 0, 0, 1);
            AddRimEdge(mb, uSegments, vSegments, frontBase, backBase, patchCenter, 0, uSegments, 1);
            AddRimEdge(mb, uSegments, vSegments, frontBase, backBase, patchCenter, 1, 0, 1);
            AddRimEdge(mb, uSegments, vSegments, frontBase, backBase, patchCenter, 1, vSegments, 1);
        }

        private static void AddRimEdge(
            MeshBuilder mb,
            int uSegments,
            int vSegments,
            int frontBase,
            int backBase,
            Vector3 patchCenter,
            int edge,
            int fixedIndex,
            int direction)
        {
            // edge 0 = u 경계(i 고정, j 변화), edge 1 = v 경계(j 고정, i 변화)
            int count = edge == 0 ? vSegments : uSegments;
            int vCount = vSegments + 1;
            _ = patchCenter;
            _ = direction;

            // 경계에서 표면 안쪽으로 한 칸 들어간 인덱스
            int iIn = edge == 0
                ? Mathf.Clamp(fixedIndex + (fixedIndex == 0 ? 1 : -1), 0, uSegments)
                : 0;
            int jIn = edge == 1
                ? Mathf.Clamp(fixedIndex + (fixedIndex == 0 ? 1 : -1), 0, vSegments)
                : 0;

            for (int s = 0; s < count; s++)
            {
                int i0, j0, i1, j1;
                if (edge == 0)
                {
                    i0 = fixedIndex;
                    i1 = fixedIndex;
                    j0 = s;
                    j1 = s + 1;
                    iIn = fixedIndex + (fixedIndex == 0 ? 1 : -1);
                    iIn = Mathf.Clamp(iIn, 0, uSegments);
                    jIn = j0;
                }
                else
                {
                    i0 = s;
                    i1 = s + 1;
                    j0 = fixedIndex;
                    j1 = fixedIndex;
                    iIn = i0;
                    jIn = fixedIndex + (fixedIndex == 0 ? 1 : -1);
                    jIn = Mathf.Clamp(jIn, 0, vSegments);
                }

                int f0 = frontBase + i0 * vCount + j0;
                int f1 = frontBase + i1 * vCount + j1;
                int b0 = backBase + i0 * vCount + j0;
                int b1 = backBase + i1 * vCount + j1;
                int interior = frontBase + iIn * vCount + jIn;

                Vector3 edgeMid = (mb.Positions[f0] + mb.Positions[f1]) * 0.5f;
                Vector3 along = mb.Positions[f1] - mb.Positions[f0];
                Vector3 outward = edgeMid - mb.Positions[interior];
                Vector3 alongDir = along.sqrMagnitude > 1e-12f ? along.normalized : Vector3.up;
                outward -= alongDir * Vector3.Dot(outward, alongDir);

                if (outward.sqrMagnitude < 1e-10f)
                {
                    // 퇴화한 경우: 두 표면을 잇는 두께 방향과 경계 방향의 외적을 사용
                    outward = Vector3.Cross(alongDir, mb.Positions[f0] - mb.Positions[b0]);
                }
                if (outward.sqrMagnitude < 1e-10f)
                {
                    continue;
                }
                outward.Normalize();

                mb.Quad(f0, f1, b0, b1, outward);
            }
        }

        // =====================================================================
        //  POLLOCK FISH — 북어포 몽둥이: 손잡이 y=0 → 몸통 → V자 갈라진 꼬리, y=1.18
        // =====================================================================

        private static MeshBuilder BuildPollockFishMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            const int bodySegments = 40;

            // 주 몸통: 가는 손잡이 → 납작하고 통통한 생선 몸통 → 목
            List<Vector3> centers = new List<Vector3>();
            List<Vector2> radii = new List<Vector2>();
            const int bodyLevels = 40;

            for (int i = 0; i <= bodyLevels; i++)
            {
                float t = i / (float)bodyLevels;
                // 손잡이 피벗이 정확히 y=0에 오도록 캡 두께만큼 미리 당긴다.
                float y = Mathf.Lerp(0.025f, 0.86f, t);
                float width;
                float depth;

                if (t < 0.22f)
                {
                    // 손잡이: 가늘고 둥글게
                    float k = t / 0.22f;
                    width = Mathf.Lerp(0.030f, 0.062f, k * k);
                    depth = width * 1.05f;
                }
                else
                {
                    // 몸통: 아래로 갈수록 납작하고 넓은 북어 실루엣
                    float k = Mathf.InverseLerp(0.22f, 1f, t);
                    width = 0.062f + Mathf.Sin(k * Mathf.PI) * 0.092f + k * 0.018f;
                    depth = 0.058f + Mathf.Sin(k * Mathf.PI) * 0.030f;
                    width *= 1f + Gauss(k, 0.62f, 0.16f) * 0.08f;
                }

                centers.Add(new Vector3(0f, y, 0f));
                // side=-Z(등/배 방향)에 depth, up=+X(좌우)에 width
                radii.Add(new Vector2(depth, width));
            }

            Func<float, float, float> fishShape = (theta, t) =>
            {
                // side=+Z가 등/배 방향이므로 cos(theta)가 +Z(등)를 가리킨다.
                float dorsal = Mathf.Max(0f, Mathf.Cos(theta));    // +Z (등)
                float belly = Mathf.Max(0f, -Mathf.Cos(theta));    // -Z (배)
                float ridgeMask = Mathf.Clamp01((t - 0.20f) / 0.18f);
                return 1f + dorsal * ridgeMask * 0.10f + belly * ridgeMask * 0.05f;
            };

            // upReference=+X → side=+Z, up=+X. 즉 Z축 단면은 넓고(등/배), X축 단면은 좁은(옆면) 납작한 생선.
            // radii = (side반경 Z, up반경 X) 순서이므로 (depth, width)로 넣는다.
            AddSweep(mb, centers, radii, bodySegments, true, true, 1f, 1f, fishShape, Vector3.right);

            // 가슴/등 지느러미 (얇은 곡면 삼각형)
            AddFishFin(mb, new Vector3(0.055f, 0.48f, 0.01f), new Vector3(0.175f, 0.62f, -0.02f), new Vector3(0.05f, 0.39f, -0.01f), Vector3.right);
            AddFishFin(mb, new Vector3(-0.055f, 0.48f, 0.01f), new Vector3(-0.175f, 0.62f, -0.02f), new Vector3(-0.05f, 0.39f, -0.01f), Vector3.left);
            AddFishFin(mb, new Vector3(0.0f, 0.66f, -0.055f), new Vector3(0f, 0.78f, -0.20f), new Vector3(0f, 0.55f, -0.055f), Vector3.back);

            // 꼬리지느러미: 위/아래 두 갈래로 갈라진 V자 (끝이 y=1.18)
            AddFishFin(mb, new Vector3(0.0f, 0.845f, 0f), new Vector3(0.165f, 1.18f, -0.03f), new Vector3(-0.010f, 0.90f, 0.005f), Vector3.forward);
            AddFishFin(mb, new Vector3(0.0f, 0.845f, 0f), new Vector3(-0.165f, 1.18f, -0.03f), new Vector3(0.010f, 0.90f, 0.005f), Vector3.forward);

            return mb;
        }

        /// <summary>세 점으로 만드는 얇은 이중면 지느러미.</summary>
        private static void AddFishFin(MeshBuilder mb, Vector3 a, Vector3 tip, Vector3 b, Vector3 normalHint)
        {
            Vector3 n = normalHint.normalized;
            float thickness = 0.008f;
            int front = mb.Positions.Count;
            mb.Add(a + n * thickness, new Vector2(0f, 0f));
            mb.Add(tip + n * thickness, new Vector2(0.5f, 1f));
            mb.Add(b + n * thickness, new Vector2(1f, 0f));
            int back = mb.Positions.Count;
            mb.Add(a - n * thickness, new Vector2(0f, 0f));
            mb.Add(tip - n * thickness, new Vector2(0.5f, 1f));
            mb.Add(b - n * thickness, new Vector2(1f, 0f));

            mb.Tri(front, front + 1, front + 2, n);
            mb.Tri(back, back + 1, back + 2, -n);

            // 가장자리 셸
            AddFinRim(mb, front, back, 0, 1, n);
            AddFinRim(mb, front, back, 1, 2, n);
            AddFinRim(mb, front, back, 2, 0, n);
        }

        private static void AddFinRim(MeshBuilder mb, int front, int back, int a, int b, Vector3 normalHint)
        {
            Vector3 center = (mb.Positions[front] + mb.Positions[front + 1] + mb.Positions[front + 2]) / 3f;
            Vector3 edgeCenter = (mb.Positions[front + a] + mb.Positions[front + b]) * 0.5f;
            Vector3 outward = (edgeCenter - center).normalized;
            mb.Quad(front + a, front + b, back + a, back + b, outward);
        }

        // =====================================================================
        //  TRASH BAG — 바닥이 퍼지고 주름진 표면, 졸라맨 목 + 삐죽 솟은 매듭, 높이 0.86
        // =====================================================================

        private static MeshBuilder BuildTrashBagMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            const int segments = 48;

            // 깃대 쪽은 고정, 바깥으로 갈수록 크게 펄럭인다.
            List<LatheRing> keys = new List<LatheRing>
            {
                new LatheRing(0.000f, 0.196f, 0.186f),
                new LatheRing(0.020f, 0.260f, 0.246f),
                new LatheRing(0.060f, 0.300f, 0.286f),
                new LatheRing(0.140f, 0.322f, 0.305f),
                new LatheRing(0.240f, 0.328f, 0.310f),
                new LatheRing(0.340f, 0.322f, 0.304f),
                new LatheRing(0.440f, 0.308f, 0.292f),
                new LatheRing(0.540f, 0.286f, 0.272f),
                new LatheRing(0.630f, 0.248f, 0.236f),
                new LatheRing(0.700f, 0.192f, 0.184f),
                new LatheRing(0.745f, 0.120f, 0.116f),
                new LatheRing(0.758f, 0.070f, 0.068f)
            };

            List<LatheRing> rings = SmoothProfile(keys, 4);

            Func<float, float, float> wrinkle = (theta, t) =>
            {
                float bodyMask = SmoothStep01(0.02f, 0.12f, t) * (1f - SmoothStep01(0.66f, 0.80f, t));
                float wobble = Mathf.Sin(theta * 5f + t * 11f) * 0.045f +
                               Mathf.Sin(theta * 9f - t * 17f + 1.3f) * 0.022f +
                               Mathf.Cos(theta * 2f + t * 6f) * 0.030f;
                float sag = Gauss(t, 0.44f, 0.16f) * Mathf.Sin(theta * 3f + 0.7f) * 0.035f;
                return 1f + (wobble + sag) * bodyMask;
            };

            AddLathe(mb, rings, segments, true, true, wrinkle);

            // 졸라맨 목 위의 삐죽 솟은 묶음 매듭 (옆으로 비틀린 자연스러운 형태)
            List<Vector3> knotCenters = new List<Vector3>
            {
                new Vector3(0f, 0.752f, 0f),
                new Vector3(0.010f, 0.792f, -0.004f),
                new Vector3(0.020f, 0.832f, -0.008f),
                new Vector3(0.014f, 0.862f, -0.006f)
            };
            List<Vector2> knotRadii = new List<Vector2>
            {
                new Vector2(0.072f, 0.070f),
                new Vector2(0.060f, 0.058f),
                new Vector2(0.044f, 0.042f),
                new Vector2(0.026f, 0.024f)
            };
            AddSweep(mb, knotCenters, knotRadii, 24, true, true, 1f, 1f, null, Vector3.forward, 0.75f);

            // 삐죽삐죽 튀어나온 비닐 끝 3갈래 (높이 0.86)
            AddBagTie(mb, new Vector3(0.02f, 0.80f, 0f), new Vector3(0.095f, 0.855f, 0.045f), 0.028f);
            AddBagTie(mb, new Vector3(-0.02f, 0.79f, 0.01f), new Vector3(-0.085f, 0.848f, -0.05f), 0.025f);
            AddBagTie(mb, new Vector3(0f, 0.81f, -0.015f), new Vector3(0.015f, 0.858f, -0.085f), 0.023f);

            return mb;
        }

        private static void AddBagTie(MeshBuilder mb, Vector3 root, Vector3 tip, float radius)
        {
            List<Vector3> centers = new List<Vector3>
            {
                root,
                Vector3.Lerp(root, tip, 0.45f) + new Vector3(0f, 0.012f, 0f),
                tip
            };
            List<Vector2> radii = new List<Vector2>
            {
                new Vector2(radius, radius * 0.45f),
                new Vector2(radius * 0.72f, radius * 0.32f),
                new Vector2(radius * 0.16f, radius * 0.08f)
            };
            AddSweep(mb, centers, radii, 12, true, true, 1f, 1f, null, Vector3.forward);
        }

        // =====================================================================
        //  TRAFFIC CONE — 0.56 사각 받침 + 매끄러운 원뿔(높이 0.85, 평평한 꼭대기)
        // =====================================================================

        private static MeshBuilder BuildTrafficConeMesh()
        {
            MeshBuilder mb = new MeshBuilder();

            // 사각 받침대: 위로 갈수록 살짝 좁아지는 4각 슬래브(라바콘의 각진 베이스)
            AddConeBase(mb, 0.56f, 0.07f, 0.052f);

            // 원뿔: 받침대에서 부드럽게 이어져 좁아지는 몸통 → 살짝 평평한 꼭대기
            List<LatheRing> keys = new List<LatheRing>
            {
                new LatheRing(0.062f, 0.252f, 0.252f),
                new LatheRing(0.074f, 0.238f, 0.238f),
                new LatheRing(0.110f, 0.216f, 0.216f),
                new LatheRing(0.180f, 0.188f, 0.188f),
                new LatheRing(0.300f, 0.150f, 0.150f),
                new LatheRing(0.450f, 0.108f, 0.108f),
                new LatheRing(0.600f, 0.072f, 0.072f),
                new LatheRing(0.740f, 0.046f, 0.046f),
                new LatheRing(0.830f, 0.034f, 0.034f),
                new LatheRing(0.850f, 0.031f, 0.031f)
            };

            List<LatheRing> rings = SmoothProfile(keys, 3);

            // 반사 띠를 위한 살짝 오목한 홈 (0.36~0.46 구간)
            Func<float, float, float> grooves = (theta, t) =>
            {
                float band1 = Gauss(t, 0.34f, 0.035f);
                float band2 = Gauss(t, 0.52f, 0.032f);
                float ripple = Mathf.Sin(theta * 3f) * 0.004f;
                return 1f - (band1 + band2) * 0.055f + ripple;
            };

            AddLathe(mb, rings, 48, true, true, grooves);
            return mb;
        }

        /// <summary>모서리가 살짝 둥근 정사각 받침대(라바콘 베이스). 위쪽은 원뿔과 자연스럽게 겹친다.</summary>
        private static void AddConeBase(MeshBuilder mb, float width, float height, float radius)
        {
            const int segments = 48;
            const int levels = 5;
            float half = width * 0.5f;

            List<LatheRing> rings = new List<LatheRing>();
            for (int i = 0; i <= levels; i++)
            {
                float t = i / (float)levels;
                float y = height * t;
                float shrink = Mathf.Lerp(1f, 0.965f, t);
                rings.Add(new LatheRing(y, half * shrink, half * shrink));
            }

            // 수퍼엘립스 계수로 사각 단면을 만든다(모서리만 살짝 둥글게).
            Func<float, float, float> square = (theta, t) =>
            {
                float c = Mathf.Abs(Mathf.Cos(theta));
                float s = Mathf.Abs(Mathf.Sin(theta));
                float super = Mathf.Pow(Mathf.Pow(c, 8f) + Mathf.Pow(s, 8f), -1f / 8f);
                float round = Mathf.Lerp(0.94f, 1f, t);
                return Mathf.Lerp(1f, super, round);
            };

            AddLathe(mb, rings, segments, true, true, square);
            _ = radius;
        }

        /// <summary>모서리가 둥근 박스(받침대, 뚜껑 테두리 등).</summary>
        private static void AddRoundedBox(MeshBuilder mb, Vector3 center, Vector3 size, float radius, int cornerSegments)
        {
            // 구(球)를 박스 크기로 늘리고 모서리 반경만 남기는 방식:
            // superellipsoid 지수로 각진 정도를 조절한다.
            const int seg = 24;
            const int rings = 12;
            Vector3 half = size * 0.5f;
            // radius가 클수록 모서리가 둥글고(구에 가까움), 작을수록 각진 박스.
            float sharp = Mathf.Lerp(12f, 2.2f, Mathf.Clamp01(radius / Mathf.Max(0.001f, Mathf.Min(half.x, half.z))));

            Vector3 Deform(Vector3 p)
            {
                Vector3 local = p - center;
                Vector3 n = new Vector3(local.x / half.x, local.y / half.y, local.z / half.z);
                n = new Vector3(
                    Mathf.Sign(n.x) * Mathf.Pow(Mathf.Abs(n.x), sharp * 0.5f),
                    Mathf.Sign(n.y) * Mathf.Pow(Mathf.Abs(n.y), sharp * 0.5f),
                    Mathf.Sign(n.z) * Mathf.Pow(Mathf.Abs(n.z), sharp * 0.5f));
                return center + new Vector3(n.x * half.x, n.y * half.y, n.z * half.z);
            }

            AddEllipsoid(mb, center, half, seg, rings, Deform);
        }

        // =====================================================================
        //  BOTTLE CAP — 반경 0.26, 높이 0.10, 18개 물결 주름 크림프 (속이 빈 금속 캡)
        // =====================================================================

        private static MeshBuilder BuildBottleCapMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            const int flutes = 18;
            const int segments = flutes * 8;

            // 닫힌 단면 루프: 상판 중앙 → 상판 → 테두리 → 바깥 스커트 → 말린 끝 →
            // 안쪽 스커트 → 안쪽 천장 → 다시 중앙. 실제 병뚜껑처럼 속이 비어 있다.
            List<LatheRing> keys = new List<LatheRing>
            {
                new LatheRing(0.000f, 0.252f, 0.252f),   // 바깥 아래 모서리
                new LatheRing(0.020f, 0.256f, 0.256f),
                new LatheRing(0.050f, 0.257f, 0.257f),
                new LatheRing(0.078f, 0.254f, 0.254f),
                new LatheRing(0.094f, 0.245f, 0.245f),
                new LatheRing(0.100f, 0.230f, 0.230f),   // 상단 둥근 테
                new LatheRing(0.096f, 0.222f, 0.222f),
                new LatheRing(0.070f, 0.216f, 0.216f),
                new LatheRing(0.030f, 0.210f, 0.210f),
                new LatheRing(0.004f, 0.204f, 0.204f)    // 아래로 살짝 말린 끝
            };

            List<LatheRing> rings = SmoothProfile(keys, 3);

            Func<float, float, float> crimp = (theta, t) =>
            {
                // 병뚜껑 옆면(스커트) 전체에 18개의 물결 주름
                float skirtMask = SmoothStep01(0.06f, 0.18f, t) * (1f - SmoothStep01(0.84f, 1f, t));
                float flute = Mathf.Cos(theta * flutes);
                float crisp = SignedPow(flute, 0.55f);
                return 1f + crisp * 0.030f * skirtMask;
            };

            AddLathe(mb, rings, segments, true, true, crimp);
            return mb;
        }

        /// <summary>단면 루프를 닫아 만드는 회전체(속이 빈 컵/캡/링).</summary>
        private static void AddLatheLoop(
            MeshBuilder mb,
            IList<LatheRing> rings,
            int segments,
            Func<float, float, float> radialMod = null)
        {
            int ringCount = rings.Count;
            if (ringCount < 3)
            {
                return;
            }

            int[] baseIndex = new int[ringCount];
            float[] vCoord = new float[ringCount];
            for (int i = 0; i < ringCount; i++)
            {
                baseIndex[i] = mb.Positions.Count;
                vCoord[i] = i / (float)ringCount;
                LatheRing ring = rings[i];
                for (int j = 0; j <= segments; j++)
                {
                    float theta = j / (float)segments * Mathf.PI * 2f;
                    float mod = radialMod != null ? radialMod(theta, i / (float)(ringCount - 1)) : 1f;
                    Vector3 p = new Vector3(
                        ring.Xc + ring.Rx * mod * Mathf.Cos(theta),
                        ring.Y,
                        ring.Zc + ring.Rz * mod * Mathf.Sin(theta));
                    mb.Add(p, new Vector2(j / (float)segments, vCoord[i]));
                }
            }

            for (int i = 0; i < ringCount; i++)
            {
                int next = (i + 1) % ringCount;
                LatheRing a = rings[i];
                LatheRing b = rings[next];
                float midTheta = (0.5f / segments) * Mathf.PI * 2f;
                Vector3 radial = new Vector3(Mathf.Cos(midTheta), 0f, Mathf.Sin(midTheta));

                // 단면 진행 방향의 법선: 단면 접선을 +90도 회전하면 항상 재질 바깥을 향한다.
                float dr = ((b.Rx + b.Rz) - (a.Rx + a.Rz)) * 0.5f;
                float dy = b.Y - a.Y;
                Vector3 hint = -radial * dy + Vector3.up * dr;
                if (hint.sqrMagnitude < 1e-10f)
                {
                    hint = radial;
                }

                for (int j = 0; j < segments; j++)
                {
                    int a0 = baseIndex[i] + j;
                    int b0 = baseIndex[next] + j;
                    int a1 = baseIndex[i] + j + 1;
                    int b1 = baseIndex[next] + j + 1;
                    mb.Quad(a0, b0, a1, b1, hint);
                }
            }
        }


        // =====================================================================
        //  SCARF — 목을 감싸는 도톰한 링(반경 ~0.27) + 등 뒤(-Z)로 나풀거리는 2가닥
        // =====================================================================

        private static MeshBuilder BuildScarfMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            const int majorSegments = 56;
            const int tubeSegments = 18;

            // 목 링: 앞쪽은 살짝 처지고 뒤쪽은 목덜미를 감싸며 올라간다.
            Func<float, Vector3> path = t =>
            {
                float theta = t * Mathf.PI * 2f;
                float y = 0.008f * Mathf.Sin(theta) + 0.012f;
                return new Vector3(Mathf.Cos(theta) * 0.268f, y, Mathf.Sin(theta) * 0.268f);
            };

            Func<float, Vector2> radii = t =>
            {
                float theta = t * Mathf.PI * 2f;
                float back = Mathf.Max(0f, -Mathf.Sin(theta));
                float front = Mathf.Max(0f, Mathf.Sin(theta));
                float thickness = 0.052f - front * 0.008f;
                float drop = 0.062f + back * 0.026f + front * 0.012f;
                return new Vector2(thickness, drop);
            };

            AddRingTube(mb, path, radii, majorSegments, tubeSegments);

            // 매듭(앞 왼쪽) + 두 가닥 천 꼬리
            Vector3 knot = new Vector3(-0.185f, 0.020f, 0.195f);
            AddEllipsoid(mb,
                knot,
                new Vector3(0.062f, 0.052f, 0.050f),
                18, 10,
                p =>
                {
                    Vector3 d = p - knot;
                    d.z += Mathf.Cos(d.x * 55f) * 0.006f;
                    return knot + d;
                });

            AddScarfTail(mb, knot + new Vector3(0f, -0.012f, 0f), 1f);
            AddScarfTail(mb, knot + new Vector3(-0.006f, -0.006f, -0.02f), -0.72f);

            return mb;
        }

        /// <summary>매듭에서 -Z로 나풀거리는 두 갈래 천. dirSign으로 좌우로 갈라진다.</summary>
        private static void AddScarfTail(MeshBuilder mb, Vector3 root, float dirSign)
        {
            Vector3 Surface(float u, float v)
            {
                // u = 길이(0~1), v = 폭(0~1)
                float length = Mathf.Lerp(0.10f, 0.42f, u);
                float spread = Mathf.Lerp(0.045f, 0.13f, u);
                float flutter = Mathf.Sin(u * 5.2f - 0.6f) * 0.030f * u;
                float twist = v * u * 0.55f;

                Vector3 center = root +
                                 new Vector3(dirSign * (0.02f + u * 0.055f), -u * 0.30f, -length * 0.80f);
                center.y += flutter;
                center.x += Mathf.Sin(u * 3.1f) * 0.035f * dirSign;

                Vector3 across = new Vector3(Mathf.Cos(twist) * dirSign, Mathf.Sin(twist) * 0.35f, 0f);
                Vector3 wobble = new Vector3(
                    Mathf.Sin(u * 8f + v * 3f) * 0.012f * u,
                    0f,
                    Mathf.Cos(u * 6f + v * 5f) * 0.016f * u);

                return center + across * ((v - 0.5f) * spread * 2f) + wobble;
            }

            AddClothPatch(mb, Surface, 14, 6, 0.014f, Vector3.forward);
        }

        // =====================================================================
        //  TORUS CHAIN — 뚱호의 굵은 금목걸이 (반경 0.36, 튜브 0.075, 마디 볼록)
        // =====================================================================

        private static MeshBuilder BuildTorusChainMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            const int majorSegments = 72;
            const int tubeSegments = 20;
            const int links = 12;

            // 목걸이는 앞쪽(+Z)이 살짝 아래로 처지도록 기울인다.
            Func<float, Vector3> path = t =>
            {
                float theta = t * Mathf.PI * 2f;
                float x = Mathf.Cos(theta) * 0.36f;
                float z = Mathf.Sin(theta) * 0.33f;
                float y = -0.030f + Mathf.Sin(theta) * 0.035f - Mathf.Cos(theta * 2f) * 0.012f;
                return new Vector3(x, y, z);
            };

            Func<float, Vector2> radii = t =>
            {
                // 12개 마디: 링크가 볼록하게 이어지는 체인 느낌
                float linkPhase = t * Mathf.PI * 2f * links;
                float bulge = 0.5f + 0.5f * Mathf.Cos(linkPhase);
                bulge = Mathf.Pow(bulge, 1.6f);
                float tube = 0.052f + bulge * 0.026f;
                return new Vector2(tube, tube * 0.92f);
            };

            AddRingTube(mb, path, radii, majorSegments, tubeSegments);

            // 앞쪽 펜던트: 작은 금 원판(뚱호의 위엄)
            Vector3 pendant = path(0.25f) + new Vector3(0f, -0.055f, 0f);
            List<LatheRing> pendantRings = new List<LatheRing>
            {
                new LatheRing(pendant.y - 0.012f, 0.062f, 0.062f, pendant.x, pendant.z),
                new LatheRing(pendant.y - 0.004f, 0.072f, 0.072f, pendant.x, pendant.z),
                new LatheRing(pendant.y + 0.010f, 0.068f, 0.068f, pendant.x, pendant.z),
                new LatheRing(pendant.y + 0.018f, 0.040f, 0.040f, pendant.x, pendant.z)
            };
            AddLathe(mb, SmoothProfile(pendantRings, 2), 24, true, true, null);

            return mb;
        }

        // =====================================================================
        //  CATENARY CABLE — X -0.5~+0.5, 중앙 -Y 0.14 처짐, 반경 0.008
        // =====================================================================

        private static MeshBuilder BuildCatenaryCableMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            const int segments = 10;
            const int lengthSamples = 48;
            const float halfSpan = 0.5f;
            const float sag = 0.14f;
            const float radius = 0.008f;

            // 실제 카테너리(cosh) 곡선을 정규화해 사용한다.
            float a = 0.30f;
            float coshHalf = (float)Math.Cosh(halfSpan / a);

            List<Vector3> centers = new List<Vector3>();
            List<Vector2> radii = new List<Vector2>();
            for (int i = 0; i <= lengthSamples; i++)
            {
                float t = i / (float)lengthSamples;
                float x = Mathf.Lerp(-halfSpan, halfSpan, t);
                float normalized = ((float)Math.Cosh(x / a) - 1f) / Mathf.Max(1e-5f, coshHalf - 1f);
                float y = -sag * normalized;
                centers.Add(new Vector3(x, y, 0f));
                radii.Add(new Vector2(radius, radius));
            }

            AddSweep(mb, centers, radii, segments, true, true, 1f, 1f, null, Vector3.forward);
            return mb;
        }

        // =====================================================================
        //  WAVY FLAG — X 0~0.72, Y -0.22~+0.22, 사인파 펄럭임, 두께 0.02
        // =====================================================================

        private static MeshBuilder BuildWavyFlagMesh()
        {
            MeshBuilder mb = new MeshBuilder();

            Vector3 Surface(float u, float v)
            {
                float x = u * 0.72f;
                float y = Mathf.Lerp(-0.22f, 0.22f, v);

                // 깃대 쪽은 고정, 바깥으로 갈수록 크게 펄럭인다.
                float flutterMask = u * u;
                float wave1 = Mathf.Sin(u * 7.4f - 0.4f) * 0.052f;
                float wave2 = Mathf.Cos(u * 4.1f + v * 3.6f) * 0.030f;
                float z = (wave1 + wave2) * flutterMask;

                // 위/아래 가장자리가 살짝 말리는 제브라 효과
                float edgeCurl = (v - 0.5f) * (v - 0.5f) * 0.14f;
                z -= edgeCurl * u;

                // 오른쪽 끝이 살짝 뾰족해지는 제비꼬리 실루엣
                float tipTaper = 1f - Mathf.Abs(v - 0.5f) * 0.18f * u;
                x *= tipTaper;

                return new Vector3(x, y, z);
            }

            AddClothPatch(mb, Surface, 30, 14, 0.02f, Vector3.forward);
            return mb;
        }

        // =====================================================================
        //  AC FAN BLADE — 허브 + 비틀린 3엽 프로펠러 (반경 ~0.27, Z축 회전)
        // =====================================================================

        private static MeshBuilder BuildAcFanBladeMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            const int bladeCount = 3;

            // 중앙 허브 (원판이 XY 평면에 놓이도록 Z축을 회전축으로 사용하는 형태)
            MeshBuilder hub = new MeshBuilder();
            AddLathe(hub, new List<LatheRing>
            {
                new LatheRing(-0.026f, 0.040f, 0.040f),
                new LatheRing(-0.018f, 0.062f, 0.062f),
                new LatheRing(-0.004f, 0.072f, 0.072f),
                new LatheRing(0.010f, 0.066f, 0.066f),
                new LatheRing(0.022f, 0.040f, 0.040f),
                new LatheRing(0.028f, 0.014f, 0.014f)
            }, 28, true, true, null);

            for (int i = 0; i < hub.Positions.Count; i++)
            {
                Vector3 p = hub.Positions[i];
                // Y-up 원반을 X축 기준 -90도 회전해 Z축 회전용 원판으로 만든다.
                mb.Add(new Vector3(p.x, p.z, -p.y), hub.Uvs[i]);
            }
            for (int i = 0; i < hub.Indices.Count; i += 3)
            {
                int a = hub.Indices[i];
                int b = hub.Indices[i + 1];
                int c = hub.Indices[i + 2];
                Vector3 pa = hub.Positions[a];
                Vector3 pb = hub.Positions[b];
                Vector3 pc = hub.Positions[c];
                pa = new Vector3(pa.x, pa.z, -pa.y);
                pb = new Vector3(pb.x, pb.z, -pb.y);
                pc = new Vector3(pc.x, pc.z, -pc.y);
                Vector3 outward = (pa + pb + pc) / 3f;
                mb.Tri(a, b, c, outward);
            }

            for (int blade = 0; blade < bladeCount; blade++)
            {
                float bladePhase = blade * Mathf.PI * 2f / bladeCount;
                AddFanBlade(mb, bladePhase);
            }

            return mb;
        }

        private static void AddFanBlade(MeshBuilder mb, float phase)
        {
            Vector3 Surface(float u, float v)
            {
                // u: 허브(0) → 날개 끝(1), v: 앞전(0) → 뒷전(1)
                float radius = Mathf.Lerp(0.040f, 0.264f, Mathf.Pow(u, 0.86f));
                // 날개 끝으로 갈수록 얇아지되 0까지 가지 않게(퇴화 삼각형 방지)
            float chord = Mathf.Sin(Mathf.Pow(u, 0.78f) * Mathf.PI) * 0.135f + 0.016f;
                float sweep = u * 0.16f + u * u * 0.10f;

                // 비틀림(pitch): 뿌리는 높은 피치, 끝으로 갈수록 완만
                float pitch = Mathf.Lerp(0.52f, 0.20f, u);
                float thicknessWave = Mathf.Sin(v * Mathf.PI) * 0.022f;

                float angle = phase + sweep;
                Vector3 radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                Vector3 tangent = new Vector3(-Mathf.Sin(angle), Mathf.Cos(angle), 0f);

                float across = (v - 0.5f) * chord;
                Vector3 flat = radial * radius + tangent * across;
                float z = Mathf.Sin(pitch) * across + thicknessWave + u * 0.006f;

                // 날개 윗면을 살짝 볼록(에어포일)하게
                z += Mathf.Cos((v - 0.5f) * Mathf.PI) * 0.008f * u;

                return new Vector3(flat.x, flat.y, z);
            }

            AddClothPatch(mb, Surface, 16, 8, 0.012f, Vector3.forward);
        }

        private static MeshBuilder BuildCatTorsoMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            const int segments = 48;

            List<LatheRing> keys = new List<LatheRing>
            {
                new LatheRing(0.000f, 0.150f, 0.135f, 0f, -0.010f),
                new LatheRing(0.080f, 0.225f, 0.205f, 0f, -0.012f),
                new LatheRing(0.16f, 0.275f, 0.252f, 0f, -0.010f),
                new LatheRing(0.26f, 0.300f, 0.275f, 0f, -0.006f),
                new LatheRing(0.38f, 0.296f, 0.272f, 0f, 0f),
                new LatheRing(0.50f, 0.266f, 0.246f, 0f, 0.006f),   // 허리 살짝 잘록
                new LatheRing(0.62f, 0.290f, 0.262f, 0f, 0.004f),
                new LatheRing(0.74f, 0.315f, 0.278f, 0f, 0f),        // 어깨 폭 0.63
                new LatheRing(0.84f, 0.296f, 0.262f, 0f, -0.004f),
                new LatheRing(0.92f, 0.240f, 0.214f, 0f, -0.008f),
                new LatheRing(0.97f, 0.170f, 0.152f, 0f, -0.010f),
                new LatheRing(1.000f, 0.110f, 0.100f, 0f, -0.010f)
            };

            List<LatheRing> rings = SmoothProfile(keys, 4);

            Func<float, float, float> belly = (theta, t) =>
            {
                float front = Mathf.Max(0f, Mathf.Sin(theta));               // +Z
                float back = Mathf.Max(0f, -Mathf.Sin(theta));
                float bellyMask = Gauss(t, 0.33f, 0.20f);
                float chestMask = Gauss(t, 0.70f, 0.14f);
                float shoulderBias = Gauss(t, 0.76f, 0.10f);
                float widthBias = Gauss(t, 0.74f, 0.12f);
                float mod = 1f;
                mod += front * bellyMask * 0.22f;                             // 앞배 볼록
                mod += front * chestMask * 0.05f;
                mod += back * bellyMask * 0.07f;                              // 등 근육
                mod += Mathf.Abs(Mathf.Cos(theta)) * widthBias * 0.045f;      // 어깨 폭 보강
                mod -= front * Gauss(t, 0.55f, 0.06f) * 0.05f;                // 허리 앞쪽 오목
                mod -= back * shoulderBias * 0.02f;
                return mod;
            };

            AddLathe(mb, rings, segments, true, true, belly);
            return mb;
        }

        /// <summary>회전체의 위/아래를 정확히 닫는 캡. 마지막 링의 버텍스를 그대로 재사용해 구멍이 남지 않는다.</summary>
        private static void AddLatheCaps(
            MeshBuilder mb,
            IList<LatheRing> rings,
            int segments,
            int ringBase,
            bool bottom,
            bool top,
            float radialModTop = 1f)
        {
            if (rings.Count < 2)
            {
                return;
            }

            if (bottom)
            {
                LatheRing ring = rings[0];
                int center = mb.Add(new Vector3(ring.Xc, ring.Y, ring.Zc), new Vector2(0.5f, 0f));
                for (int j = 0; j < segments; j++)
                {
                    mb.Tri(center, ringBase + j, ringBase + j + 1, Vector3.down);
                }
            }

            if (top)
            {
                LatheRing ring = rings[rings.Count - 1];
                int topBase = ringBase + (rings.Count - 1) * (segments + 1);
                int center = mb.Add(new Vector3(ring.Xc, ring.Y, ring.Zc), new Vector2(0.5f, 1f));
                _ = radialModTop;
                for (int j = 0; j < segments; j++)
                {
                    mb.Tri(center, topBase + j, topBase + j + 1, Vector3.up);
                }
            }
        }

        private static MeshBuilder BuildBossTorsoMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            const int segments = 56;

            List<LatheRing> keys = new List<LatheRing>
            {
                new LatheRing(0.000f, 0.150f, 0.138f, 0f, -0.015f),
                new LatheRing(0.10f, 0.300f, 0.268f, 0f, -0.020f),
                new LatheRing(0.20f, 0.365f, 0.330f, 0f, -0.022f),
                new LatheRing(0.32f, 0.392f, 0.362f, 0f, -0.018f),
                new LatheRing(0.44f, 0.380f, 0.352f, 0f, -0.010f),
                new LatheRing(0.54f, 0.362f, 0.336f, 0f, 0f),        // 허리(덜 잘록)
                new LatheRing(0.66f, 0.394f, 0.356f, 0f, 0.004f),
                new LatheRing(0.78f, 0.428f, 0.372f, 0f, 0.004f),     // 떡대 어깨 0.856
                new LatheRing(0.90f, 0.410f, 0.352f, 0f, -0.004f),
                new LatheRing(0.99f, 0.330f, 0.288f, 0f, -0.012f),
                new LatheRing(1.05f, 0.235f, 0.208f, 0f, -0.018f),
                new LatheRing(1.08f, 0.150f, 0.135f, 0f, -0.020f)
            };

            List<LatheRing> rings = SmoothProfile(keys, 4);

            Func<float, float, float> belly = (theta, t) =>
            {
                float front = Mathf.Max(0f, Mathf.Sin(theta));
                float back = Mathf.Max(0f, -Mathf.Sin(theta));
                float side = Mathf.Abs(Mathf.Cos(theta));
                float gutMask = Gauss(t, 0.36f, 0.19f);
                float chestMask = Gauss(t, 0.72f, 0.13f);
                float mod = 1f;
                mod += front * gutMask * 0.34f;                      // 묵직하게 튀어나온 뱃살
                mod += front * Gauss(t, 0.50f, 0.09f) * 0.10f;       // 배 아래 접힘
                mod += front * chestMask * 0.07f;
                mod += back * gutMask * 0.10f;
                mod += side * Gauss(t, 0.78f, 0.11f) * 0.05f;
                mod += front * Gauss(t, 0.28f, 0.10f) * 0.05f;
                mod -= front * Gauss(t, 0.62f, 0.05f) * 0.04f;
                return mod;
            };

            AddLathe(mb, rings, segments, true, true, belly);
            return mb;
        }

        // =====================================================================
        //  CAT HEAD — 폭 0.74, 볼털(cheek tufts), 주둥이(+Z), 둥근 정수리
        // =====================================================================

        private static MeshBuilder BuildCatHeadMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            const int segments = 64;
            const int rings = 40;

            // UV 구(球)를 변형: 타원체 + 볼털 + 주둥이 + 턱 + 이마
            Vector3 Deform(Vector3 p)
            {
                Vector3 q = p;
                float nx = q.x / 0.37f;
                float ny = q.y / 0.315f;
                float nz = q.z / 0.335f;

                // 아래쪽 볼(±X, 하단) 복슬복슬 털 뭉치 — 부드러운 체적 변형만 사용한다.
                // (고주파 사인 요철은 노멀에 각진 줄무늬를 만들어 제거)
                float cheekL = Gauss(q.x, -0.300f, 0.095f) * Gauss(q.y, -0.075f, 0.12f) * Gauss(q.z, 0.09f, 0.17f);
                float cheekR = Gauss(q.x, 0.300f, 0.095f) * Gauss(q.y, -0.075f, 0.12f) * Gauss(q.z, 0.09f, 0.17f);
                q.x += (cheekL - cheekR) * -0.078f;
                q.z += (cheekL + cheekR) * 0.030f;
                q.y -= (cheekL + cheekR) * 0.012f;

                // 볼 아래쪽을 살짝 늘어뜨려 털 뭉치의 무게감을 준다(저주파).
                float tuftMask = Mathf.Max(cheekL, cheekR);
                q.y -= tuftMask * tuftMask * 0.030f;

                // 앞 주둥이 융기
                float muzzle = Gauss(q.x, 0f, 0.115f) * Gauss(q.y, -0.075f, 0.075f) * Mathf.Max(0f, nz);
                q.z += muzzle * 0.058f;
                q.y -= muzzle * 0.012f;

                // 턱 끝
                float chin = Gauss(q.x, 0f, 0.10f) * Gauss(q.y, -0.215f, 0.07f) * Mathf.Max(0f, q.z);
                q.z += chin * 0.028f;

                // 이마/정수리 살짝 평평하게
                float crown = Mathf.Max(0f, ny);
                q.y -= crown * crown * crown * 0.018f;

                // 뒤통수 볼륨
                float backSkull = Gauss(q.z, -0.30f, 0.12f);
                q.z -= backSkull * 0.012f;

                return q;
            }

            // 폭 0.74(반경 0.37)에 맞춘 최종 스케일. 변형으로 넓어진 볼도 함께 정규화한다.
            AddEllipsoid(mb, Vector3.zero, new Vector3(0.315f, 0.315f, 0.335f), segments, rings, Deform);
            return mb;
        }

        // =====================================================================
        //  CAT EAR — 높이 0.30, 뾰족하고 뒤는 볼록 / 앞(+Z)은 오목한 곡면 삼각뿔
        // =====================================================================

        private static MeshBuilder BuildCatEarMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            const int baseSegments = 26;
            const int levels = 22;
            // 캡 두께까지 포함해 전체 높이가 0.30이 되도록 중심선을 살짝 낮춘다.
            const float height = 0.255f;

            // 바닥 링을 타원형으로, 위로 갈수록 뾰족하게 모으고 살짝 뒤로 젖힌다.
            List<Vector3> centers = new List<Vector3>();
            List<Vector2> radii = new List<Vector2>();
            for (int i = 0; i <= levels; i++)
            {
                float t = i / (float)levels;
                // 뾰족하되 끝에서 급격히 0이 되지 않는 완만한 테이퍼(각진 패싯 방지)
                float taper = Mathf.Lerp(1f, 0.30f, Mathf.Pow(t, 0.78f));
                taper *= 1f - 0.55f * Mathf.Pow(t, 4.5f);
                taper = Mathf.Max(0.09f, taper);
                float eased = Mathf.Pow(t, 0.92f);
                centers.Add(new Vector3(0f, height * eased, -0.048f * t * t));
                // side는 -Z(앞뒤 두께), up은 +X(좌우 폭)이므로 (두께, 폭) 순서로 넣는다.
                radii.Add(new Vector2(0.050f * taper,
                                      0.108f * taper * (1f - 0.12f * t)));
            }

            // 앞면(-Z 쪽은 오목, +Z 쪽은 볼록)을 만드는 비대칭 스케일.
            // side=+Z, up=+X 이므로 theta=0(+Z 앞)이 그대로 앞쪽이다.
            Func<float, float, float> shell = (theta, t) =>
            {
                float front = Mathf.Cos(theta);            // +1 = 앞쪽(+Z)
                return 1f - Mathf.Max(0f, front) * 0.30f * (1f - t);
            };

            // 양끝을 닫아 완전한 셸로 만든다(뾰족한 끝도 캡으로 마감).
            AddSweep(mb, centers, radii, baseSegments, true, true, 1f, 1f, shell, Vector3.right, 0.75f);
            return mb;
        }

        // =====================================================================
        //  CAT LIMB — 어깨 y=0 → 발 y=-0.54, 솜방망이 앞발(+Z)
        // =====================================================================

        private static MeshBuilder BuildCatLimbMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            const int segments = 32;
            const int levels = 26;

            List<Vector3> centers = new List<Vector3>();
            List<Vector2> radii = new List<Vector2>();
            for (int i = 0; i <= levels; i++)
            {
                float t = i / (float)levels;
                // 캡 두께를 미리 빼서 전체 높이가 정확히 0.54가 되게 한다.
                float y = -0.434f * t;

                // 중간이 살짝 가늘고 끝이 통통한 프로필
                float width = 0.083f;
                width += Gauss(t, 0.05f, 0.14f) * 0.028f;   // 어깨/고관절 둥글게
                width -= Gauss(t, 0.45f, 0.18f) * 0.014f;   // 중간 가늘게
                width += Gauss(t, 0.95f, 0.13f) * 0.036f;   // 발 통통

                float depth = width * 1.02f;
                float forward = Gauss(t, 0.96f, 0.12f) * 0.034f;  // 앞발 돌출
                centers.Add(new Vector3(0f, y, forward));
                radii.Add(new Vector2(width, depth));
            }

            Func<float, float, float> paw = (theta, t) =>
            {
                // AddSweep의 upReference=+X에서 side = cross(+X, T) = +Z 이므로
                // 앞발(+Z)은 cos(theta) > 0 방향이다.
                float front = Mathf.Max(0f, Mathf.Cos(theta));
                float pawMask = Gauss(t, 0.93f, 0.10f);
                return 1f + front * pawMask * 0.16f;         // 발바닥 볼록
            };

            // 관절/발 끝의 둥근 캡은 얕게(0.45) 만들어 전체 길이 0.54를 정확히 지킨다.
            AddSweep(mb, centers, radii, segments, true, true, 1f, 1f, paw, Vector3.right, 0.45f);
            return mb;
        }

        // =====================================================================
        //  CAT TAIL — S자 스윕 튜브, (0,0,0) → -Z → +Y, 길이 ~0.82
        // =====================================================================

        private static MeshBuilder BuildCatTailMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            const int segments = 24;

            List<Vector3> keys = new List<Vector3>
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(0f, -0.01f, -0.14f),
                new Vector3(0.01f, 0.02f, -0.30f),
                new Vector3(0.02f, 0.11f, -0.44f),
                new Vector3(0f, 0.25f, -0.53f),
                new Vector3(-0.03f, 0.41f, -0.52f),
                new Vector3(-0.05f, 0.54f, -0.42f),
                new Vector3(-0.04f, 0.585f, -0.315f)
            };

            // Catmull-Rom으로 촘촘히 샘플링 후 호 길이 기준으로 재배치
            List<Vector3> raw = SampleCurve(keys, 14);
            List<Vector3> centers = ResampleByArcLength(raw, 58, out float totalLength);

            List<Vector2> radii = new List<Vector2>();
            for (int i = 0; i < centers.Count; i++)
            {
                float t = i / (float)(centers.Count - 1);
                float r = 0.060f;
                r += Gauss(t, 0.05f, 0.12f) * 0.020f;      // 뿌리 두툼
                r -= Gauss(t, 0.55f, 0.20f) * 0.010f;
                r += Gauss(t, 0.96f, 0.10f) * 0.016f;      // 복슬한 끝
                radii.Add(new Vector2(r, r * 1.02f));
            }

            Func<float, float, float> fluff = (theta, t) =>
            {
                float endMask = Gauss(t, 0.93f, 0.09f);
                return 1f + Mathf.Sin(theta * 7f + t * 20f) * 0.05f * endMask;
            };

            AddSweep(mb, centers, radii, segments, true, true, 1f, 1f, fluff, Vector3.right);
            return mb;
        }

        /// <summary>폴리라인을 균등 호 길이로 다시 샘플링한다.</summary>
        private static List<Vector3> ResampleByArcLength(IList<Vector3> points, int count, out float totalLength)
        {
            List<Vector3> result = new List<Vector3>(count);
            int n = points.Count;
            if (n < 2 || count < 2)
            {
                result.AddRange(points);
                totalLength = 0f;
                return result;
            }

            float[] cumulative = new float[n];
            for (int i = 1; i < n; i++)
            {
                cumulative[i] = cumulative[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            }
            totalLength = cumulative[n - 1];

            if (totalLength < 1e-6f)
            {
                for (int i = 0; i < count; i++)
                {
                    result.Add(points[0]);
                }
                return result;
            }

            int seg = 1;
            for (int i = 0; i < count; i++)
            {
                float target = totalLength * (i / (float)(count - 1));
                while (seg < n - 1 && cumulative[seg] < target)
                {
                    seg++;
                }
                float segStart = cumulative[seg - 1];
                float segLength = Mathf.Max(1e-6f, cumulative[seg] - segStart);
                float local = Mathf.Clamp01((target - segStart) / segLength);
                result.Add(Vector3.Lerp(points[seg - 1], points[seg], local));
            }
            return result;
        }
    }
}
#endif
