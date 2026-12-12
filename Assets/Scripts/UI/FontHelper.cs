using UnityEngine;
using UnityEngine.UI;

namespace Nyangrak
{
    /// <summary>
    /// TextMeshPro 대신 uGUI Text를 사용할 때 한글이 깨지지 않도록
    /// 번들 한글 폰트 또는 OS에 설치된 한글 폰트를 확보해 캐싱해 주는 헬퍼.
    /// </summary>
    public static class FontHelper
    {
        private static Font _cachedFont;

        /// <summary>Bundled Korean TrueType font shipped in Resources/Fonts.</summary>
        private static readonly string BundledKoreanFontPath = NyangrakResourcePaths.KoreanFontPath;

        private static readonly string[] KoreanFontCandidates =
        {
            "Malgun Gothic",
            "맑은 고딕",
            "NanumGothic",
            "Gulim",
            "Apple SD Gothic Neo",
            "Noto Sans CJK KR"
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCache() => _cachedFont = null;

        /// <summary>
        /// 한글을 표시할 수 있는 폰트를 반환한다. (최초 1회만 생성 후 캐싱)
        /// </summary>
        public static Font GetKoreanFont()
        {
            if (_cachedFont != null) return _cachedFont;

            // 1순위: 프로젝트에 번들된 한글 폰트.
            try
            {
                _cachedFont = Resources.Load<Font>(BundledKoreanFontPath);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[FontHelper] 번들 한글 폰트 로드 실패: " + e.Message);
                _cachedFont = null;
            }

            // 2순위: OS에 설치된 한글 전용 폰트로 동적 폰트 생성.
            if (_cachedFont == null)
            {
                try
                {
                    _cachedFont = Font.CreateDynamicFontFromOSFont(KoreanFontCandidates, 32);
                    if (_cachedFont != null) _cachedFont.hideFlags = HideFlags.HideAndDontSave;
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[FontHelper] OS 한글 폰트 생성 실패: " + e.Message);
                    _cachedFont = null;
                }
            }

            // 3순위: 유니티 내장 레거시 폰트.
            if (_cachedFont == null)
            {
                try
                {
                    _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[FontHelper] 내장 폰트 로드 실패: " + e.Message);
                    _cachedFont = null;
                }
            }

            // 최후의 폴백: OS 기본 폰트라도 확보한다.
            if (_cachedFont == null)
            {
                try
                {
                    _cachedFont = Font.CreateDynamicFontFromOSFont("Arial", 32);
                    if (_cachedFont != null) _cachedFont.hideFlags = HideFlags.HideAndDontSave;
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[FontHelper] 최후 폴백 폰트 생성 실패: " + e.Message);
                    _cachedFont = null;
                }
            }

            return _cachedFont;
        }

        /// <summary>
        /// 지정한 Text에 한글 폰트를 적용한다.
        /// </summary>
        public static void Apply(Text text)
        {
            if (text == null) return;
            Font font = GetKoreanFont();
            if (font != null && text.font != font)
            {
                text.font = font;
            }
        }
    }
}
