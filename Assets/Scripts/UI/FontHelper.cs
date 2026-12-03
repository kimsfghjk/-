using UnityEngine;
using UnityEngine.UI;

namespace Nyangrak
{
    /// <summary>
    /// TextMeshPro 대신 uGUI Text를 사용할 때 한글이 깨지지 않도록
    /// OS에 설치된 한글 폰트를 동적 폰트로 생성해 캐싱해 주는 헬퍼.
    /// </summary>
    public static class FontHelper
    {
        private static Font _cachedFont;

        private static readonly string[] KoreanFontCandidates =
        {
            "Malgun Gothic",
            "맑은 고딕",
            "NanumGothic",
            "Gulim",
            "Segoe UI",
            "Arial"
        };

        /// <summary>
        /// 한글을 표시할 수 있는 동적 폰트를 반환한다. (최초 1회만 생성 후 캐싱)
        /// </summary>
        public static Font GetKoreanFont()
        {
            if (_cachedFont != null) return _cachedFont;

            try
            {
                _cachedFont = Font.CreateDynamicFontFromOSFont(KoreanFontCandidates, 32);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[FontHelper] OS 한글 폰트 생성 실패: " + e.Message);
                _cachedFont = null;
            }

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

            if (_cachedFont == null)
            {
                // 최후의 폴백: OS 기본 폰트라도 확보한다.
                _cachedFont = Font.CreateDynamicFontFromOSFont("Arial", 32);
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
