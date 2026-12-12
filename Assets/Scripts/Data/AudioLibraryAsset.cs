using System;
using System.Collections.Generic;
using UnityEngine;

namespace Nyangrak
{
    [Serializable]
    public class AudioCueEntry
    {
        public string cueId;
        public AudioClip[] clips = Array.Empty<AudioClip>();
    }

    /// <summary>
    /// 프로젝트의 모든 SFX AudioClip을 직접 참조로 보관하는 ScriptableObject 라이브러리.
    /// Resources.Load("SFX/...") 문자열 나열 하드코딩을 대체하고, 빌드 시 에셋 누락을 방지한다.
    /// </summary>
    [CreateAssetMenu(fileName = "AudioLibrary", menuName = "Nyangrak/Data/Audio Library")]
    public class AudioLibraryAsset : ScriptableObject
    {
        public AudioCueEntry[] cues = Array.Empty<AudioCueEntry>();

        private Dictionary<string, AudioClip[]> _lookup;

        public bool TryGetClips(string cueId, out AudioClip[] clips)
        {
            if (string.IsNullOrEmpty(cueId))
            {
                clips = null;
                return false;
            }

            if (_lookup == null)
            {
                _lookup = new Dictionary<string, AudioClip[]>(StringComparer.Ordinal);
                if (cues != null)
                {
                    for (int i = 0; i < cues.Length; i++)
                    {
                        AudioCueEntry entry = cues[i];
                        if (entry == null || string.IsNullOrEmpty(entry.cueId)) continue;
                        _lookup[entry.cueId] = entry.clips;
                    }
                }
            }

            if (_lookup.TryGetValue(cueId, out clips) && clips != null && clips.Length > 0)
            {
                return true;
            }

            clips = null;
            return false;
        }

        public void InvalidateLookup()
        {
            _lookup = null;
        }
    }
}
