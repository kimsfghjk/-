using System;
using System.Collections.Generic;
using UnityEngine;

namespace Nyangrak
{
    [Serializable]
    public class VfxTextureEntry
    {
        public string key;
        public Texture2D texture;
    }

    /// <summary>
    /// Kenney VFX 텍스처 및 URP 핵심 셰이더를 직접 에셋 참조로 보관하는 ScriptableObject 카탈로그.
    /// Shader.Find 빌드 스트리핑 위험과 Resources.Load("VFX/Kenney/...") 문자열 의존을 제거한다.
    /// </summary>
    [CreateAssetMenu(fileName = "VfxTextureCatalog", menuName = "Nyangrak/Data/VFX Texture Catalog")]
    public class VfxTextureCatalogAsset : ScriptableObject
    {
        [Header("URP 핵심 셰이더 직접 참조 (빌드 스트리핑 방지)")]
        public Shader urpLitShader;
        public Shader urpUnlitShader;
        public Shader urpParticlesUnlitShader;
        public Shader catFurShader;

        [Header("VFX 텍스처 테이블")]
        public VfxTextureEntry[] textures = Array.Empty<VfxTextureEntry>();

        private Dictionary<string, Texture2D> _lookup;

        public bool TryGetTexture(string key, out Texture2D tex)
        {
            if (string.IsNullOrEmpty(key))
            {
                tex = null;
                return false;
            }

            if (_lookup == null)
            {
                _lookup = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
                if (textures != null)
                {
                    for (int i = 0; i < textures.Length; i++)
                    {
                        VfxTextureEntry entry = textures[i];
                        if (entry == null || string.IsNullOrEmpty(entry.key) || entry.texture == null) continue;
                        _lookup[entry.key] = entry.texture;
                    }
                }
            }

            return _lookup.TryGetValue(key, out tex) && tex != null;
        }

        public void InvalidateLookup()
        {
            _lookup = null;
        }
    }
}
