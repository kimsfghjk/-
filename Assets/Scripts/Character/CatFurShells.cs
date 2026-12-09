using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Nyangrak
{
    /// <summary>
    /// Instanced shell-fur renderer for both the skinned Kitty_001 head and the anthropomorphic
    /// bipedal body parts using StrayGodHand/CatFur (_FURSHELL).
    /// Runs after Animator and CatProceduralAnimator so fluffy fur covers head, torso, arms, legs, and tail seamlessly.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class CatFurShells : MonoBehaviour
    {
        private const string FurShaderName = "StrayGodHand/CatFur";

        [SerializeField] private int shellCount = 10;
        [SerializeField] private float furLength = 0.0052f;
        [SerializeField] private float maxDistance = 40f;

        private static readonly int ShellCountId = Shader.PropertyToID("_ShellCount");
        private static readonly int FurLengthId = Shader.PropertyToID("_FurLength");

        /// <summary>Beyond this distance shell overdraw is halved (still close enough to read as fluff).</summary>
        private const float HalfShellDistance = 18f;

        private SkinnedMeshRenderer _skinnedHead;
        private readonly List<(MeshRenderer rend, MeshFilter filter)> _bodyParts = new List<(MeshRenderer, MeshFilter)>();
        // One shell material per source material: a cat can have several (head + body parts) and they
        // differ; swapping a single cached material between draws thrashed material creation every frame.
        private readonly Dictionary<Material, Material> _shellMats = new Dictionary<Material, Material>();
        private Mesh _baked;
        private MaterialPropertyBlock _block;
        private Matrix4x4[] _matrices;

        private void Start()
        {
            // Existing scenes serialized the old 75m reach; cap the shell draw distance to alley scale
            // so distant cats cost nothing.
            maxDistance = Mathf.Min(maxDistance, 40f);

            _bodyParts.Clear();
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name == FurShaderName)
                {
                    _skinnedHead = r;
                    break;
                }
            }

            foreach (var mr in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr.sharedMaterial != null && mr.sharedMaterial.shader != null && mr.sharedMaterial.shader.name == FurShaderName)
                {
                    MeshFilter mf = mr.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                        _bodyParts.Add((mr, mf));
                }
            }

            if (_skinnedHead == null && _bodyParts.Count == 0)
            {
                enabled = false;
                return;
            }

            // Only bake a mesh when there actually is a skinned head to bake.
            if (_skinnedHead != null)
            {
                _baked = new Mesh { name = "NyangrakFurShellBake" };
                _baked.MarkDynamic();
            }
            _block = new MaterialPropertyBlock();
            _matrices = new Matrix4x4[Mathf.Max(1, shellCount)];
        }

        /// <summary>
        /// Returns the shell material for <paramref name="currentMat"/>, creating and caching it on first use.
        /// Returns null when the source is missing so the caller skips that part instead of drawing stale fur.
        /// </summary>
        private Material EnsureShellMaterial(Material currentMat)
        {
            if (currentMat == null) return null;
            if (_shellMats.TryGetValue(currentMat, out Material cached) && cached != null)
                return cached;

            Material shell = new Material(currentMat)
            {
                name = currentMat.name + "_Shells",
                // The shells are opaque alpha-tested geometry; queueing them as Transparent (2501) made
                // them sort against and draw after every real transparent object. AlphaTest (2450) is correct.
                renderQueue = (int)RenderQueue.AlphaTest,
                enableInstancing = true
            };
            shell.EnableKeyword("_FURSHELL");
            _shellMats[currentMat] = shell;
            return shell;
        }

        private void LateUpdate()
        {
            if (_matrices == null) return;

            Camera cam = Camera.main;
            float distSqr = cam != null ? (cam.transform.position - transform.position).sqrMagnitude : 0f;
            if (cam != null && distSqr > maxDistance * maxDistance)
                return;

            // Distant cats keep the silhouette but halve the shell count to cut fragment overdraw.
            int activeShells = distSqr > HalfShellDistance * HalfShellDistance
                ? Mathf.Max(1, _matrices.Length / 2)
                : _matrices.Length;

            // 1. Render shell fur on the skinned Kitty head
            if (_skinnedHead != null && _baked != null
                && _skinnedHead.enabled && _skinnedHead.gameObject.activeInHierarchy && _skinnedHead.isVisible)
            {
                Material shellMat = EnsureShellMaterial(_skinnedHead.sharedMaterial);
                if (shellMat != null)
                {
                    _skinnedHead.BakeMesh(_baked, false);
                    float scaledLen = furLength * Mathf.Max(0.1f, _skinnedHead.transform.lossyScale.x);

                    var rp = new RenderParams(shellMat)
                    {
                        shadowCastingMode = ShadowCastingMode.Off,
                        receiveShadows = true,
                        layer = _skinnedHead.gameObject.layer,
                        worldBounds = _skinnedHead.bounds
                    };

                    Transform bt = _skinnedHead.transform;
                    Matrix4x4 mat = Matrix4x4.TRS(bt.position, bt.rotation, Vector3.one);
                    for (int i = 0; i < activeShells; i++)
                        _matrices[i] = mat;

                    _skinnedHead.GetPropertyBlock(_block);
                    _block.SetFloat(ShellCountId, activeShells);
                    _block.SetFloat(FurLengthId, scaledLen);
                    rp.matProps = _block;

                    Graphics.RenderMeshInstanced(rp, _baked, 0, _matrices, activeShells);
                }
            }

            // 2. Render matching shell fur on every sculpted bipedal body part (torso, arms, legs, tail)!
            for (int p = 0; p < _bodyParts.Count; p++)
            {
                var (mr, mf) = _bodyParts[p];
                if (mr == null || mf == null || !mr.enabled || !mr.gameObject.activeInHierarchy || !mr.isVisible)
                    continue;

                Mesh mesh = mf.sharedMesh;
                if (mesh == null) continue;

                Material shellMat = EnsureShellMaterial(mr.sharedMaterial);
                if (shellMat == null) continue;

                // Body parts are authored in 1.0m scale (~3.55x bigger than Kitty bind space), so match visual fur length!
                float bodyFurLen = furLength * 3.55f;

                var rp = new RenderParams(shellMat)
                {
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = true,
                    layer = mr.gameObject.layer,
                    worldBounds = mr.bounds
                };

                Matrix4x4 mat = mr.transform.localToWorldMatrix;
                for (int i = 0; i < activeShells; i++)
                    _matrices[i] = mat;

                mr.GetPropertyBlock(_block);
                _block.SetFloat(ShellCountId, activeShells);
                _block.SetFloat(FurLengthId, bodyFurLen);
                rp.matProps = _block;

                Graphics.RenderMeshInstanced(rp, mesh, 0, _matrices, activeShells);
            }
        }

        private void OnDestroy()
        {
            foreach (var kvp in _shellMats)
            {
                if (kvp.Value != null)
                {
                    if (Application.isPlaying) Destroy(kvp.Value);
                    else DestroyImmediate(kvp.Value);
                }
            }
            _shellMats.Clear();

            if (_baked != null)
            {
                if (Application.isPlaying) Destroy(_baked);
                else DestroyImmediate(_baked);
            }
        }
    }
}
