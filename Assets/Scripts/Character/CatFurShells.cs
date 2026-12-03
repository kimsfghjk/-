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
        [SerializeField] private float maxDistance = 75f;

        private static readonly int ShellCountId = Shader.PropertyToID("_ShellCount");
        private static readonly int FurLengthId = Shader.PropertyToID("_FurLength");

        private SkinnedMeshRenderer _skinnedHead;
        private readonly List<(MeshRenderer rend, MeshFilter filter)> _bodyParts = new List<(MeshRenderer, MeshFilter)>();
        private Material _sourceMat;
        private Material _shellMat;
        private Mesh _baked;
        private MaterialPropertyBlock _block;
        private Matrix4x4[] _matrices;

        private void Start()
        {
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

            _baked = new Mesh { name = "NyangrakFurShellBake" };
            _baked.MarkDynamic();
            _block = new MaterialPropertyBlock();
            _matrices = new Matrix4x4[Mathf.Max(1, shellCount)];
        }

        private void EnsureShellMaterial(Material currentMat)
        {
            if (currentMat == null || _sourceMat == currentMat) return;
            _sourceMat = currentMat;
            if (_shellMat != null) Destroy(_shellMat);
            _shellMat = new Material(_sourceMat)
            {
                name = _sourceMat.name + "_Shells",
                renderQueue = (int)RenderQueue.GeometryLast + 1,
                enableInstancing = true
            };
            _shellMat.EnableKeyword("_FURSHELL");
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam != null && (cam.transform.position - transform.position).sqrMagnitude > maxDistance * maxDistance)
                return;

            // 1. Render shell fur on the skinned Kitty head
            if (_skinnedHead != null && _skinnedHead.enabled && _skinnedHead.gameObject.activeInHierarchy && _skinnedHead.isVisible)
            {
                EnsureShellMaterial(_skinnedHead.sharedMaterial);
                if (_shellMat != null)
                {
                    _skinnedHead.BakeMesh(_baked, false);
                    float scaledLen = furLength * Mathf.Max(0.1f, _skinnedHead.transform.lossyScale.x);

                    var rp = new RenderParams(_shellMat)
                    {
                        shadowCastingMode = ShadowCastingMode.Off,
                        receiveShadows = true,
                        layer = _skinnedHead.gameObject.layer,
                        worldBounds = _skinnedHead.bounds
                    };

                    Transform bt = _skinnedHead.transform;
                    Matrix4x4 mat = Matrix4x4.TRS(bt.position, bt.rotation, Vector3.one);
                    for (int i = 0; i < _matrices.Length; i++)
                        _matrices[i] = mat;

                    _skinnedHead.GetPropertyBlock(_block);
                    _block.SetFloat(ShellCountId, _matrices.Length);
                    _block.SetFloat(FurLengthId, scaledLen);
                    rp.matProps = _block;

                    Graphics.RenderMeshInstanced(rp, _baked, 0, _matrices);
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

                EnsureShellMaterial(mr.sharedMaterial);
                if (_shellMat == null) continue;

                // Body parts are authored in 1.0m scale (~3.55x bigger than Kitty bind space), so match visual fur length!
                float bodyFurLen = furLength * 3.55f;

                var rp = new RenderParams(_shellMat)
                {
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = true,
                    layer = mr.gameObject.layer,
                    worldBounds = mr.bounds
                };

                Matrix4x4 mat = mr.transform.localToWorldMatrix;
                for (int i = 0; i < _matrices.Length; i++)
                    _matrices[i] = mat;

                mr.GetPropertyBlock(_block);
                _block.SetFloat(ShellCountId, _matrices.Length);
                _block.SetFloat(FurLengthId, bodyFurLen);
                rp.matProps = _block;

                Graphics.RenderMeshInstanced(rp, mesh, 0, _matrices);
            }
        }

        private void OnDestroy()
        {
            if (_shellMat != null) Destroy(_shellMat);
            if (_baked != null) Destroy(_baked);
        }
    }
}
