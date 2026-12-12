using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Nyangrak.Editor
{
    /// <summary>
    /// Generates true anthropomorphic bipedal cat body meshes (3-head-tall Palico / Puss-in-Boots proportions)
    /// with StrayGodHand/CatFur-compatible UV1 (bindPos) & UV2 (bindNormal) mappings, plus extracts the
    /// high-quality skinned Kitty_001 head (skull, jaw, ears) cleanly so head and bipedal body blend as one seamless cat!
    /// </summary>
    public static class NyangrakBipedalCatMeshFactory
    {
        private const string MeshFolder = "Assets/Art/Meshes";
        private const string HeadOnlyAssetPath = "Assets/Art/StrayCat/Meshes/Kitty_HeadOnly.asset";

        private static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Art")) AssetDatabase.CreateFolder("Assets", "Art");
            if (!AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.CreateFolder("Assets/Art", "Meshes");
        }

        private static long EdgeKey(int u, int v) => ((long)u << 32) | (uint)v;

        /// <summary>Adds u->v as a boundary edge when no triangle owns the opposite v->u edge.</summary>
        private static void AddBoundaryEdge(HashSet<long> directed, List<int> boundary, int u, int v)
        {
            if (directed.Contains(EdgeKey(v, u))) return;
            boundary.Add(u);
            boundary.Add(v);
        }

        private static Mesh SaveOrUpdateMesh(Mesh mesh, string path)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                existing.Clear();
                existing.indexFormat = mesh.indexFormat;
                existing.vertices = mesh.vertices;
                existing.normals = mesh.normals;
                existing.uv = mesh.uv;
                List<Vector3> uv1 = new List<Vector3>();
                List<Vector3> uv2 = new List<Vector3>();
                mesh.GetUVs(1, uv1);
                mesh.GetUVs(2, uv2);
                if (uv1.Count > 0) existing.SetUVs(1, uv1);
                if (uv2.Count > 0) existing.SetUVs(2, uv2);
                existing.triangles = mesh.triangles;
                if (mesh.boneWeights != null && mesh.boneWeights.Length == mesh.vertexCount)
                {
                    existing.boneWeights = mesh.boneWeights;
                    existing.bindposes = mesh.bindposes;
                }
                existing.RecalculateBounds();
                Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>
        /// Extracts ONLY the head/ears/jaw/upper-neck triangles from Kitty_001.fbx while preserving
        /// exact boneWeights, bindposes, UV1 (bindPos), and UV2 (bindNormal) for StrayGodHand/CatFur.
        /// </summary>
        public static Mesh GetKittyHeadOnlyMesh(string fbxPath)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbx == null)
            {
                Debug.LogError("[NyangrakBipedalCatMeshFactory] FBX not found: " + fbxPath);
                return null;
            }

            SkinnedMeshRenderer smr = fbx.GetComponentInChildren<SkinnedMeshRenderer>();
            if (smr == null || smr.sharedMesh == null)
            {
                Debug.LogError("[NyangrakBipedalCatMeshFactory] SkinnedMeshRenderer missing in " + fbxPath);
                return null;
            }

            Mesh src = smr.sharedMesh;
            Transform[] bones = smr.bones;
            HashSet<int> headBoneIndices = new HashSet<int>();
            int neckBoneIndex = -1;
            int skullBoneIndex = -1;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) continue;
                string bn = bones[i].name;
                if (bn == NyangrakRigNames.BoneSkull || bn == NyangrakRigNames.BoneJaw ||
                    bn == NyangrakRigNames.BoneEarLeft || bn == NyangrakRigNames.BoneEarRight)
                {
                    headBoneIndices.Add(i);
                    if (bn == NyangrakRigNames.BoneSkull && skullBoneIndex < 0) skullBoneIndex = i;
                }
                else if (bn == NyangrakRigNames.BoneNeck)
                    neckBoneIndex = i;
            }

            Vector3[] srcVerts = src.vertices;
            Vector3[] srcNormals = src.normals;
            Vector2[] srcUvs = src.uv;
            BoneWeight[] srcWeights = src.boneWeights;
            int[] srcTris = src.triangles;

            bool[] isHeadVert = new bool[srcVerts.Length];
            for (int i = 0; i < srcVerts.Length; i++)
            {
                Vector3 v = srcVerts[i];
                float hw = 0f;
                float nw = 0f;
                if (srcWeights != null && i < srcWeights.Length)
                {
                    BoneWeight w = srcWeights[i];
                    if (headBoneIndices.Contains(w.boneIndex0)) hw += w.weight0;
                    if (headBoneIndices.Contains(w.boneIndex1)) hw += w.weight1;
                    if (headBoneIndices.Contains(w.boneIndex2)) hw += w.weight2;
                    if (headBoneIndices.Contains(w.boneIndex3)) hw += w.weight3;

                    if (w.boneIndex0 == neckBoneIndex) nw += w.weight0;
                    if (w.boneIndex1 == neckBoneIndex) nw += w.weight1;
                }

                // Keep all skull/jaw/ear vertices plus clean upper neck collar ring
                if (hw >= 0.40f || (nw >= 0.40f && v.z >= 0.115f && v.y >= 0.182f))
                {
                    isHeadVert[i] = true;
                }
            }

            List<int> keptTris = new List<int>(srcTris.Length / 3);
            Dictionary<int, int> remap = new Dictionary<int, int>();
            List<Vector3> outVerts = new List<Vector3>();
            List<Vector3> outNormals = new List<Vector3>();
            List<Vector2> outUvs = new List<Vector2>();
            List<Vector3> outBindPos = new List<Vector3>();
            List<Vector3> outBindNorm = new List<Vector3>();
            List<BoneWeight> outWeights = new List<BoneWeight>();

            int RemapVert(int oldIdx)
            {
                if (remap.TryGetValue(oldIdx, out int newIdx)) return newIdx;
                newIdx = outVerts.Count;
                remap[oldIdx] = newIdx;
                outVerts.Add(srcVerts[oldIdx]);
                outNormals.Add(oldIdx < srcNormals.Length ? srcNormals[oldIdx] : Vector3.up);
                outUvs.Add(oldIdx < srcUvs.Length ? srcUvs[oldIdx] : Vector2.zero);
                outBindPos.Add(srcVerts[oldIdx]);
                outBindNorm.Add(oldIdx < srcNormals.Length ? srcNormals[oldIdx] : Vector3.up);
                if (srcWeights != null && oldIdx < srcWeights.Length)
                    outWeights.Add(srcWeights[oldIdx]);
                return newIdx;
            }

            for (int t = 0; t < srcTris.Length; t += 3)
            {
                int a = srcTris[t];
                int b = srcTris[t + 1];
                int c = srcTris[t + 2];
                int count = (isHeadVert[a] ? 1 : 0) + (isHeadVert[b] ? 1 : 0) + (isHeadVert[c] ? 1 : 0);
                if (count >= 2)
                {
                    if (srcVerts[a].z >= 0.098f && srcVerts[b].z >= 0.098f && srcVerts[c].z >= 0.098f)
                    {
                        keptTris.Add(RemapVert(a));
                        keptTris.Add(RemapVert(b));
                        keptTris.Add(RemapVert(c));
                    }
                }
            }

            // ------------------------------------------------------------------
            // Seal the open rear skull seam (the head-only extraction leaves the
            // back of the head as an open boundary, which reads as a hole).
            // Collect directed edges and keep only those without an opposite twin.
            // ------------------------------------------------------------------
            HashSet<long> directedEdges = new HashSet<long>();
            for (int i = 0; i < keptTris.Count; i += 3)
            {
                directedEdges.Add(EdgeKey(keptTris[i], keptTris[i + 1]));
                directedEdges.Add(EdgeKey(keptTris[i + 1], keptTris[i + 2]));
                directedEdges.Add(EdgeKey(keptTris[i + 2], keptTris[i]));
            }

            List<int> boundaryEdges = new List<int>();
            for (int i = 0; i < keptTris.Count; i += 3)
            {
                AddBoundaryEdge(directedEdges, boundaryEdges, keptTris[i], keptTris[i + 1]);
                AddBoundaryEdge(directedEdges, boundaryEdges, keptTris[i + 1], keptTris[i + 2]);
                AddBoundaryEdge(directedEdges, boundaryEdges, keptTris[i + 2], keptTris[i]);
            }

            if (boundaryEdges.Count > 0)
            {
                Vector3 avgPos = Vector3.zero;
                int uniqueCount = 0;
                HashSet<int> counted = new HashSet<int>();
                for (int i = 0; i < boundaryEdges.Count; i++)
                {
                    int v = boundaryEdges[i];
                    if (!counted.Add(v)) continue;
                    avgPos += outVerts[v];
                    uniqueCount++;
                }
                if (uniqueCount > 0) avgPos /= uniqueCount;

                Vector3 capPos = avgPos + new Vector3(0f, 0.008f, -0.015f);
                int capIndex = outVerts.Count;
                outVerts.Add(capPos);
                outNormals.Add(Vector3.back);
                outUvs.Add(Vector2.zero);
                outBindPos.Add(capPos);
                outBindNorm.Add(Vector3.back);

                BoneWeight capWeight = new BoneWeight();
                int capBone = skullBoneIndex >= 0 ? skullBoneIndex : 0;
                capWeight.boneIndex0 = capBone;
                capWeight.weight0 = 1f;
                outWeights.Add(capWeight);

                // Reverse winding so the cap faces outward and closes the seam.
                for (int i = 0; i < boundaryEdges.Count; i += 2)
                {
                    keptTris.Add(boundaryEdges[i + 1]);
                    keptTris.Add(boundaryEdges[i]);
                    keptTris.Add(capIndex);
                }
            }

            Mesh headMesh = new Mesh { name = "Kitty_HeadOnly" };
            headMesh.SetVertices(outVerts);
            headMesh.SetNormals(outNormals);
            headMesh.SetUVs(0, outUvs);
            headMesh.SetUVs(1, outBindPos);
            headMesh.SetUVs(2, outBindNorm);
            headMesh.SetTriangles(keptTris, 0);
            if (outWeights.Count == outVerts.Count)
            {
                headMesh.boneWeights = outWeights.ToArray();
                headMesh.bindposes = src.bindposes;
            }
            headMesh.RecalculateBounds();
            return SaveOrUpdateMesh(headMesh, HeadOnlyAssetPath);
        }

        /// <summary>
        /// Organic pear-shaped anthropomorphic bipedal cat torso (y: 0.00 pelvis bottom -> 0.52 neck top).
        /// Maps UV1 into CatFur torso/chest/belly space so stripes + fluffy white chest/belly appear seamlessly!
        /// </summary>
        public static Mesh GetBipedalTorsoMesh()
        {
            EnsureFolder();
            const int rings = 20;
            const int segs = 28;
            const float height = 0.52f;

            List<Vector3> verts = new List<Vector3>();
            List<Vector3> bindPos = new List<Vector3>();
            List<int> tris = new List<int>();

            for (int r = 0; r <= rings; r++)
            {
                float v = (float)r / rings; // 0 = bottom of hips, 1 = top of neck
                float y = v * height;

                // Cute, stout, naturally bipedal pear-shaped profile:
                // rounded bottom -> soft chubby belly -> slight waist taper -> confident chest -> smooth neck
                float rx, rz, zOffset;
                if (v < 0.14f)
                {
                    float u = v / 0.14f;
                    float dome = Mathf.Sin(u * Mathf.PI * 0.5f);
                    rx = Mathf.Lerp(0.01f, 0.175f, dome);
                    rz = Mathf.Lerp(0.01f, 0.155f, dome);
                    zOffset = 0.005f * u;
                }
                else if (v < 0.52f)
                {
                    float u = (v - 0.14f) / 0.38f;
                    float bellyBulge = Mathf.Sin(u * Mathf.PI) * 0.020f;
                    rx = Mathf.Lerp(0.175f, 0.158f, u) + bellyBulge * 0.65f;
                    rz = Mathf.Lerp(0.155f, 0.140f, u) + bellyBulge;
                    zOffset = 0.005f + Mathf.Sin(u * Mathf.PI) * 0.018f;
                }
                else if (v < 0.84f)
                {
                    float u = (v - 0.52f) / 0.32f;
                    float chestFull = Mathf.Sin(u * Mathf.PI) * 0.022f;
                    rx = Mathf.Lerp(0.158f, 0.152f, u) + chestFull * 0.9f;
                    rz = Mathf.Lerp(0.140f, 0.132f, u) + chestFull * 0.7f;
                    zOffset = 0.005f + chestFull * 0.5f;
                }
                else
                {
                    // Smooth taper into neck under the Kitty head
                    float u = (v - 0.84f) / 0.16f;
                    rx = Mathf.Lerp(0.152f, 0.088f, Mathf.SmoothStep(0f, 1f, u));
                    rz = Mathf.Lerp(0.132f, 0.086f, Mathf.SmoothStep(0f, 1f, u));
                    zOffset = Mathf.Lerp(0.005f, 0.002f, u);
                }

                for (int s = 0; s <= segs; s++)
                {
                    float a = (float)s / segs * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a);
                    float sa = Mathf.Sin(a);
                    // sa = +1 is front (+Z), ca = +1 is right (+X)
                    float x = ca * rx;
                    float z = sa * rz + zOffset;
                    verts.Add(new Vector3(x, y, z));

                    // Map into CatFur bind-pose space:
                    // Front (+Z) -> chest (v > 0.48) & belly (v <= 0.48) so white bib & tummy paint naturally!
                    // Sides & back -> torso stripe bands wrapping cleanly horizontally around the waist/back!
                    float frontness = Mathf.Clamp01(sa);
                    float bx = ca * 0.055f;
                    float bz = Mathf.Lerp(-0.14f, 0.098f, v);
                    float by;
                    if (frontness > 0.32f && Mathf.Abs(ca) < 0.72f)
                    {
                        // Continuous fluffy white chest bib + tummy front!
                        bz = v > 0.50f ? 0.096f : Mathf.Lerp(-0.08f, 0.06f, v * 2f);
                        by = v > 0.50f ? 0.150f : 0.085f;
                        bx = ca * 0.036f;
                    }
                    else
                    {
                        by = Mathf.Lerp(0.22f, 0.155f, frontness);
                    }
                    bindPos.Add(new Vector3(bx, by, bz));
                }
            }

            int stride = segs + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int i0 = r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            return FinalizeFurMesh("BipedalCatTorso", verts, bindPos, tris, $"{MeshFolder}/BipedalCatTorso.asset");
        }

        /// <summary>
        /// Rounded bipedal cat upper arm (origin at shoulder joint, extends down -Y to -0.21m).
        /// </summary>
        public static Mesh GetBipedalUpperArmMesh()
        {
            EnsureFolder();
            return BuildTaperedLimbMesh(
                "BipedalCatUpperArm",
                $"{MeshFolder}/BipedalCatUpperArm.asset",
                length: 0.21f,
                topRadius: 0.068f,
                midRadius: 0.058f,
                botRadius: 0.052f,
                pawTipRadius: 0f,
                isPawAtBottom: false,
                bindYTop: 0.155f,
                bindYBot: 0.105f);
        }

        /// <summary>
        /// Bipedal cat forearm ending in a plump, adorable rounded cat paw / boxing mitt (origin at elbow, extends down -Y to -0.22m).
        /// Bottom paw maps into CatFur paws zone (y < 0.04) for automatic white mittens!
        /// </summary>
        public static Mesh GetBipedalForearmPawMesh()
        {
            EnsureFolder();
            return BuildTaperedLimbMesh(
                "BipedalCatForearmPaw",
                $"{MeshFolder}/BipedalCatForearmPaw.asset",
                length: 0.22f,
                topRadius: 0.054f,
                midRadius: 0.048f,
                botRadius: 0.046f,
                pawTipRadius: 0.064f,
                isPawAtBottom: true,
                bindYTop: 0.105f,
                bindYBot: 0.015f);
        }

        /// <summary>
        /// Plump bipedal cat thigh (origin at hip joint, extends down -Y to -0.25m).
        /// </summary>
        public static Mesh GetBipedalThighMesh()
        {
            EnsureFolder();
            return BuildTaperedLimbMesh(
                "BipedalCatThigh",
                $"{MeshFolder}/BipedalCatThigh.asset",
                length: 0.25f,
                topRadius: 0.088f,
                midRadius: 0.074f,
                botRadius: 0.060f,
                pawTipRadius: 0f,
                isPawAtBottom: false,
                bindYTop: 0.165f,
                bindYBot: 0.105f);
        }

        /// <summary>
        /// Bipedal cat lower leg + sturdy forward-facing cute cat foot resting cleanly at y = -0.27m!
        /// Foot maps into CatFur paws zone (y < 0.04) for automatic white socks!
        /// </summary>
        public static Mesh GetBipedalShinFootMesh()
        {
            EnsureFolder();
            const int rings = 18;
            const int segs = 22;
            const float totalLen = 0.27f;

            List<Vector3> verts = new List<Vector3>();
            List<Vector3> bindPos = new List<Vector3>();
            List<int> tris = new List<int>();

            for (int r = 0; r <= rings; r++)
            {
                float t = (float)r / rings; // 0 = knee (y=+0.03), 1 = sole bottom (y=-0.27)
                float y;
                float rx, rz, zShift;

                if (t < 0.12f)
                {
                    // Rounded knee cap dome above joint
                    float u = t / 0.12f;
                    float dome = Mathf.Sin(u * Mathf.PI * 0.5f);
                    y = Mathf.Lerp(0.048f, 0.0f, u);
                    rx = Mathf.Lerp(0.008f, 0.058f, dome);
                    rz = rx;
                    zShift = 0f;
                }
                else if (t < 0.72f)
                {
                    // Clean tapered shin
                    float u = (t - 0.12f) / 0.60f;
                    y = Mathf.Lerp(0.0f, -0.205f, u);
                    rx = Mathf.Lerp(0.058f, 0.048f, u);
                    rz = Mathf.Lerp(0.058f, 0.050f, u);
                    zShift = Mathf.Lerp(0f, 0.008f, u);
                }
                else if (t < 0.94f)
                {
                    // Plump forward-extended cat paw/foot!
                    float u = (t - 0.72f) / 0.22f;
                    float bulge = Mathf.Sin(u * Mathf.PI);
                    y = Mathf.Lerp(-0.205f, -totalLen, u);
                    rx = Mathf.Lerp(0.050f, 0.068f, u) + bulge * 0.008f;
                    rz = Mathf.Lerp(0.056f, 0.098f, u) + bulge * 0.012f;
                    zShift = Mathf.Lerp(0.008f, 0.048f, u);
                }
                else
                {
                    // Flat grounded sole closing cleanly at y = -totalLen
                    float u = (t - 0.94f) / 0.06f;
                    y = -totalLen;
                    rx = Mathf.Lerp(0.066f, 0.006f, u);
                    rz = Mathf.Lerp(0.094f, 0.006f, u);
                    zShift = 0.048f;
                }

                float by = Mathf.Lerp(0.11f, 0.012f, t);

                for (int s = 0; s <= segs; s++)
                {
                    float a = (float)s / segs * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a);
                    float sa = Mathf.Sin(a);
                    verts.Add(new Vector3(ca * rx, y, sa * rz + zShift));
                    bindPos.Add(new Vector3(0.045f + ca * 0.012f, by, -0.10f + sa * 0.015f));
                }
            }

            int stride = segs + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int i0 = r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            return FinalizeFurMesh("BipedalCatShinFoot", verts, bindPos, tris, $"{MeshFolder}/BipedalCatShinFoot.asset");
        }

        /// <summary>
        /// Fluffy segmented cat tail bone piece (extends -Z from 0 to -0.14m). segIndex 0..4 maps into CatFur tail + white tip!
        /// </summary>
        public static Mesh GetBipedalTailSegMesh(int segIndex)
        {
            EnsureFolder();
            const int rings = 8;
            const int segs = 14;
            float len = 0.145f;
            float rStart = Mathf.Lerp(0.046f, 0.032f, segIndex / 4f);
            float rEnd = segIndex == 4 ? 0.022f : Mathf.Lerp(0.042f, 0.028f, (segIndex + 1) / 4f);
            float bzStart = Mathf.Lerp(-0.19f, -0.34f, segIndex / 5f);
            float bzEnd = Mathf.Lerp(-0.19f, -0.38f, (segIndex + 1) / 5f);

            List<Vector3> verts = new List<Vector3>();
            List<Vector3> bindPos = new List<Vector3>();
            List<int> tris = new List<int>();

            for (int r = 0; r <= rings; r++)
            {
                float t = (float)r / rings;
                float z = -t * len;
                float rad = Mathf.Lerp(rStart, rEnd, t);
                if (r == 0) rad *= 0.85f;
                if (segIndex == 4 && r == rings) rad = 0.005f;
                float bz = Mathf.Lerp(bzStart, bzEnd, t);

                for (int s = 0; s <= segs; s++)
                {
                    float a = (float)s / segs * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a);
                    float sa = Mathf.Sin(a);
                    verts.Add(new Vector3(ca * rad, sa * rad, z));
                    bindPos.Add(new Vector3(ca * 0.015f, 0.16f + sa * 0.015f, bz));
                }
            }

            int stride = segs + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int i0 = r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            return FinalizeFurMesh($"BipedalCatTail_{segIndex}", verts, bindPos, tris, $"{MeshFolder}/BipedalCatTail_{segIndex}.asset");
        }

        private static Mesh BuildTaperedLimbMesh(
            string meshName,
            string assetPath,
            float length,
            float topRadius,
            float midRadius,
            float botRadius,
            float pawTipRadius,
            bool isPawAtBottom,
            float bindYTop,
            float bindYBot)
        {
            const int rings = 16;
            const int segs = 20;

            List<Vector3> verts = new List<Vector3>();
            List<Vector3> bindPos = new List<Vector3>();
            List<int> tris = new List<int>();

            for (int r = 0; r <= rings; r++)
            {
                float t = (float)r / rings;
                float y;
                float rad;
                float zOff = 0f;

                if (t < 0.16f)
                {
                    // Rounded shoulder/hip/elbow joint sphere cap above origin
                    float u = t / 0.16f;
                    float dome = Mathf.Sin(u * Mathf.PI * 0.5f);
                    y = Mathf.Lerp(topRadius * 0.85f, 0f, u);
                    rad = Mathf.Lerp(0.006f, topRadius, dome);
                }
                else if (t < 0.80f)
                {
                    float u = (t - 0.16f) / 0.64f;
                    y = Mathf.Lerp(0f, -length * 0.82f, u);
                    float r1 = Mathf.Lerp(topRadius, midRadius, Mathf.Clamp01(u * 2f));
                    float r2 = Mathf.Lerp(midRadius, botRadius, Mathf.Clamp01((u - 0.5f) * 2f));
                    rad = u < 0.5f ? r1 : r2;
                }
                else
                {
                    float u = (t - 0.80f) / 0.20f;
                    if (isPawAtBottom)
                    {
                        // Adorable plump rounded cat paw mitten at bottom!
                        float puff = Mathf.Sin(u * Mathf.PI);
                        y = Mathf.Lerp(-length * 0.82f, -length, u);
                        float endCap = Mathf.Cos(Mathf.Max(0f, (u - 0.55f) / 0.45f) * Mathf.PI * 0.5f);
                        rad = Mathf.Lerp(botRadius, pawTipRadius, Mathf.Clamp01(u * 1.8f)) * endCap + puff * 0.010f;
                        rad = Mathf.Max(0.005f, rad);
                        zOff = puff * 0.014f;
                    }
                    else
                    {
                        float dome = Mathf.Cos(u * Mathf.PI * 0.5f);
                        y = Mathf.Lerp(-length * 0.82f, -length - botRadius * 0.35f, u);
                        rad = Mathf.Max(0.005f, botRadius * dome);
                    }
                }

                float by = Mathf.Lerp(bindYTop, bindYBot, t);

                for (int s = 0; s <= segs; s++)
                {
                    float a = (float)s / segs * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a);
                    float sa = Mathf.Sin(a);
                    verts.Add(new Vector3(ca * rad, y, sa * rad + zOff));
                    bindPos.Add(new Vector3(0.045f + ca * 0.015f, by, 0.04f + sa * 0.015f));
                }
            }

            int stride = segs + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int i0 = r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            return FinalizeFurMesh(meshName, verts, bindPos, tris, assetPath);
        }

        /// <summary>
        /// Soft rounded ellipse used as a rear-head suture cap. Its UV1 (bindPos) stays inside the
        /// CatFur back-head / forehead band, deliberately away from the eyes and pink ear insides.
        /// </summary>
        public static Mesh GetBipedalBackHeadCapMesh()
        {
            EnsureFolder();
            const int segs = 16;
            const int rings = 20;
            const float rx = 0.162f;
            const float ry = 0.168f;
            const float rz = 0.145f;

            List<Vector3> verts = new List<Vector3>();
            List<Vector3> bindPos = new List<Vector3>();
            List<int> tris = new List<int>();

            for (int r = 0; r <= rings; r++)
            {
                float v = (float)r / rings;
                float phi = v * Mathf.PI;
                float sinPhi = Mathf.Sin(phi);
                float cosPhi = Mathf.Cos(phi);

                for (int s = 0; s <= segs; s++)
                {
                    float u = (float)s / segs;
                    float theta = u * Mathf.PI * 2f;

                    float nx = Mathf.Cos(theta) * sinPhi;
                    float ny = cosPhi;
                    float nz = Mathf.Sin(theta) * sinPhi;

                    verts.Add(new Vector3(nx * rx, ny * ry, nz * rz));

                    // Keep the sampled fur region safely below the eyes (z > 0.176) and
                    // clear of the pink inner ears (y > 0.255 with |x| > 0.02 and z > 0.12).
                    float bx = Mathf.Clamp(nx * 0.048f, -0.048f, 0.048f);
                    float by = 0.235f + ny * 0.016f;
                    float bz = 0.138f + nz * 0.022f;
                    bindPos.Add(new Vector3(bx, by, bz));
                }
            }

            int stride = segs + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int i0 = r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    // Outward winding for this phi/theta parameterisation (normals face out).
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            return FinalizeFurMesh("BipedalCatBackHeadCap", verts, bindPos, tris,
                $"{MeshFolder}/BipedalCatBackHeadCap.asset");
        }

        private static Mesh FinalizeFurMesh(string name, List<Vector3> verts, List<Vector3> bindPos, List<int> tris, string path)
        {
            Mesh mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.SetUVs(1, bindPos);
            mesh.SetUVs(2, new List<Vector3>(mesh.normals));
            mesh.RecalculateBounds();
            return SaveOrUpdateMesh(mesh, path);
        }
    }
}
