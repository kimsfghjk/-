using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Nyangrak
{
    /// <summary>
    /// Vertex-shearing uGUI mesh effect for Hi-Fi Rush / Zenless Zone Zero / Street Fighter 6
    /// style angled bars, cards, stickers, and buttons. Works seamlessly with Image.Type.Filled!
    /// </summary>
    [DisallowMultipleComponent]
    public class UISkew : BaseMeshEffect
    {
        [Tooltip("Horizontal shear factor (tangent of skew angle). -0.18 ≈ -10°, 0.18 ≈ +10°.")]
        public float skewX = -0.16f;
        public float skewY = 0f;

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            if (graphic != null) graphic.SetVerticesDirty();
        }
#endif

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0) return;

            Rect rect = graphic != null ? graphic.rectTransform.rect : Rect.zero;
            Vector2 center = rect.center;

            UIVertex v = default;
            int count = vh.currentVertCount;
            for (int i = 0; i < count; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                float dx = v.position.x - center.x;
                float dy = v.position.y - center.y;
                v.position.x += dy * skewX;
                v.position.y += dx * skewY;
                vh.SetUIVertex(v, i);
            }
        }
    }

    /// <summary>
    /// Tactile elastic hover/press feedback for Neo-Seoul comic buttons and shop cards.
    /// </summary>
    [DisallowMultipleComponent]
    public class UIButtonJuice : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        public float hoverScale = 1.055f;
        public float pressScale = 0.955f;
        public float hoverTiltZ = 1.2f;
        public float smoothSpeed = 18f;
        public Graphic highlightBorder;
        public Color normalBorderColor = new Color(0.05f, 0.055f, 0.08f, 1f);
        public Color hoverBorderColor = new Color(1f, 0.85f, 0.22f, 1f);

        private Vector3 _baseScale = Vector3.one;
        private Quaternion _baseRot = Quaternion.identity;
        private bool _cached;
        private bool _hovered;
        private bool _pressed;
        private Button _button;

        private void Awake()
        {
            CacheBase();
        }

        private void OnEnable()
        {
            CacheBase();
            _hovered = false;
            _pressed = false;
            transform.localScale = _baseScale;
            transform.localRotation = _baseRot;
            ApplyBorderColor(false);
        }

        private void OnDisable()
        {
            _hovered = false;
            _pressed = false;
            ApplyBorderColor(false);
            if (_cached)
            {
                transform.localScale = _baseScale;
                transform.localRotation = _baseRot;
            }
        }

        private void CacheBase()
        {
            if (_cached) return;
            _baseScale = transform.localScale;
            _baseRot = transform.localRotation;
            _button = GetComponent<Button>();
            _cached = true;
        }

        private bool IsInteractable()
        {
            return _button == null || _button.interactable;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!IsInteractable()) return;
            _hovered = true;
            ApplyBorderColor(true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            _pressed = false;
            ApplyBorderColor(false);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!IsInteractable()) return;
            _pressed = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _pressed = false;
        }

        private void ApplyBorderColor(bool highlight)
        {
            if (highlightBorder == null) return;
            highlightBorder.color = highlight ? hoverBorderColor : normalBorderColor;
        }

        private void Update()
        {
            bool active = IsInteractable();
            if (!active)
            {
                _hovered = false;
                _pressed = false;
                ApplyBorderColor(false);
            }

            float targetMul = !active ? 1f : (_pressed ? pressScale : (_hovered ? hoverScale : 1f));
            float targetTilt = (active && _hovered && !_pressed) ? hoverTiltZ : 0f;

            float k = 1f - Mathf.Exp(-smoothSpeed * Time.unscaledDeltaTime);
            Vector3 targetScale = _baseScale * targetMul;
            if (Mathf.Abs(transform.localScale.x - targetScale.x) < 0.0005f &&
                Mathf.Abs(transform.localScale.y - targetScale.y) < 0.0005f &&
                Mathf.Abs(transform.localScale.z - targetScale.z) < 0.0005f)
            {
                if (transform.localScale != targetScale) transform.localScale = targetScale;
            }
            else
            {
                transform.localScale = Vector3.Lerp(transform.localScale, targetScale, k);
            }

            Quaternion targetRot = _baseRot * Quaternion.Euler(0f, 0f, targetTilt);
            if (Quaternion.Angle(transform.localRotation, targetRot) < 0.0005f)
            {
                if (transform.localRotation != targetRot) transform.localRotation = targetRot;
            }
            else
            {
                transform.localRotation = Quaternion.Slerp(transform.localRotation, targetRot, k);
            }
        }
    }

    /// <summary>
    /// Shared Neo-Seoul Street-Comic UI style system (Hi-Fi Rush / ZZZ / Street Fighter 6 / Persona 5 inspired).
    /// Provides cohesive palette, cached CC0 icons, comic portraits, procedural halftone/hazard textures,
    /// and clean builder helpers for skewed ink-bordered panels, bars, badges, and buttons.
    /// </summary>
    public static class NyangrakUIKit
    {
        // ── Neo-Seoul Street-Comic Palette ──
        public static readonly Color InkBlack      = new Color(0.05f, 0.055f, 0.08f, 1f);
        public static readonly Color InkShadow     = new Color(0.03f, 0.03f, 0.05f, 0.92f);
        public static readonly Color AsphaltDark   = new Color(0.09f, 0.10f, 0.145f, 0.95f);
        public static readonly Color AsphaltCard   = new Color(0.125f, 0.135f, 0.195f, 0.96f);
        public static readonly Color AsphaltLight  = new Color(0.19f, 0.205f, 0.28f, 0.96f);
        public static readonly Color PaperCream    = new Color(1.00f, 0.97f, 0.91f, 1f);
        public static readonly Color MutedInk      = new Color(0.74f, 0.78f, 0.86f, 1f);

        public static readonly Color StreetOrange  = new Color(1.00f, 0.43f, 0.10f, 1f);
        public static readonly Color HazardYellow  = new Color(1.00f, 0.83f, 0.17f, 1f);
        public static readonly Color NeonCyan      = new Color(0.16f, 0.89f, 1.00f, 1f);
        public static readonly Color AlleyCrimson  = new Color(0.98f, 0.19f, 0.30f, 1f);
        public static readonly Color JadeMint      = new Color(0.16f, 0.94f, 0.70f, 1f);
        public static readonly Color RoyalViolet   = new Color(0.68f, 0.32f, 1.00f, 1f);

        private static Sprite _whiteSprite;
        private static Sprite _hazardYellowSprite;
        private static Sprite _hazardCrimsonSprite;
        private static Sprite _halftoneSprite;
        private static Sprite _diagonalSheenSprite;

        private static readonly Dictionary<string, Sprite> _spriteCache = new Dictionary<string, Sprite>();
        private static readonly List<Texture2D> _proceduralTextures = new List<Texture2D>();
        private static readonly HashSet<string> _warnedMissingResources = new HashSet<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            // 플레이 모드 진입 시 남아 있을 수 있는 정적 참조를 먼저 끊는다.
            _spriteCache.Clear();
            _proceduralTextures.Clear();
            _warnedMissingResources.Clear();
            _whiteSprite = null;
            _hazardYellowSprite = null;
            _hazardCrimsonSprite = null;
            _halftoneSprite = null;
            _diagonalSheenSprite = null;

            Application.quitting -= ResetStaticStateInternal;
            Application.quitting += ResetStaticStateInternal;
        }

        private static void ResetStaticStateInternal()
        {
            Application.quitting -= ResetStaticStateInternal;

            for (int i = 0; i < _proceduralTextures.Count; i++)
            {
                Texture2D tex = _proceduralTextures[i];
                if (tex != null) Object.Destroy(tex);
            }
            _proceduralTextures.Clear();

            DestroySprite(ref _whiteSprite);
            DestroySprite(ref _hazardYellowSprite);
            DestroySprite(ref _hazardCrimsonSprite);
            DestroySprite(ref _halftoneSprite);
            DestroySprite(ref _diagonalSheenSprite);

            _spriteCache.Clear();
        }

        private static void DestroySprite(ref Sprite sprite)
        {
            if (sprite == null)
            {
                sprite = null;
                return;
            }
            Object.Destroy(sprite);
            sprite = null;
        }

        private static Texture2D TrackTexture(Texture2D tex)
        {
            if (tex != null) _proceduralTextures.Add(tex);
            return tex;
        }

        // ──────────────────────────────────────────────
        // Resource Sprites (Icons & Portraits)
        // ──────────────────────────────────────────────

        /// <summary>Loads a cached sprite from Assets/Resources/UI/Icons/{name}.</summary>
        public static Sprite LoadIcon(string iconName)
        {
            if (string.IsNullOrEmpty(iconName)) return null;
            return LoadCachedSprite(NyangrakResourcePaths.UiIconsPrefix + iconName, iconName);
        }

        /// <summary>Loads a cached character portrait from Assets/Resources/UI/Portraits/{name}.</summary>
        public static Sprite LoadPortrait(string portraitName)
        {
            if (string.IsNullOrEmpty(portraitName)) return null;
            return LoadCachedSprite(NyangrakResourcePaths.UiPortraitsPrefix + portraitName, portraitName);
        }

        private static Sprite LoadCachedSprite(string resourcePath, string warnKey)
        {
            if (_spriteCache.TryGetValue(resourcePath, out Sprite cached) && cached != null) return cached;

            Sprite loaded = Resources.Load<Sprite>(resourcePath);
            if (loaded == null)
            {
                Texture2D tex = Resources.Load<Texture2D>(resourcePath);
                if (tex != null)
                {
                    loaded = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    if (loaded != null) loaded.hideFlags = HideFlags.HideAndDontSave;
                }
            }

            if (loaded == null) WarnMissingResourceOnce(resourcePath, warnKey);

            // Only cache sprites that actually resolved, so a missing icon can be retried later.
            if (loaded != null) _spriteCache[resourcePath] = loaded;
            return loaded;
        }

        /// <summary>
        /// 누락된 아이콘/초상화 리소스에 대해 키당 1회만 경고를 남긴다. (스팸 방지, Domain Reload Off 대응)
        /// </summary>
        private static void WarnMissingResourceOnce(string resourcePath, string warnKey)
        {
            if (string.IsNullOrEmpty(warnKey) || !_warnedMissingResources.Add(warnKey)) return;
            Debug.LogWarning($"[NyangrakUIKit] 리소스 로드 실패: Resources/{resourcePath} (키: {warnKey})");
        }

        // ──────────────────────────────────────────────
        // Procedural Graphic Pattern Sprites
        // ──────────────────────────────────────────────

        public static Sprite GetWhiteSprite()
        {
            if (_whiteSprite != null) return _whiteSprite;
            Texture2D tex = TrackTexture(new Texture2D(4, 4, TextureFormat.RGBA32, false)
            {
                name = "UIKit_White",
                hideFlags = HideFlags.HideAndDontSave
            });
            Color32[] px = new Color32[16];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(px);
            tex.Apply();
            _whiteSprite = Sprite.Create(tex, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            if (_whiteSprite != null) _whiteSprite.hideFlags = HideFlags.HideAndDontSave;
            return _whiteSprite;
        }

        /// <summary>Crisp diagonal caution-tape pattern (yellow/black or crimson/black) for street-brawler headers.</summary>
        public static Sprite GetHazardStripeSprite(bool crimson = false)
        {
            if (crimson && _hazardCrimsonSprite != null) return _hazardCrimsonSprite;
            if (!crimson && _hazardYellowSprite != null) return _hazardYellowSprite;

            const int w = 256;
            const int h = 32;
            Texture2D tex = TrackTexture(new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = crimson ? "UIKit_HazardCrimson" : "UIKit_HazardYellow",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            });

            Color32 stripeA = crimson ? (Color32)AlleyCrimson : (Color32)HazardYellow;
            Color32 stripeB = (Color32)InkBlack;
            Color32[] px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int band = ((x + y) / 16) % 2;
                    px[y * w + x] = band == 0 ? stripeA : stripeB;
                }
            }
            tex.SetPixels32(px);
            tex.Apply();

            Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            if (sp != null) sp.hideFlags = HideFlags.HideAndDontSave;
            if (crimson) _hazardCrimsonSprite = sp;
            else _hazardYellowSprite = sp;
            return sp;
        }

        /// <summary>Subtle comic-book halftone dot texture fading left-to-right for graphic novel depth.</summary>
        public static Sprite GetHalftoneSprite()
        {
            if (_halftoneSprite != null) return _halftoneSprite;

            const int size = 256;
            Texture2D tex = TrackTexture(new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "UIKit_Halftone",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            });

            Color32[] px = new Color32[size * size];
            const float cell = 8f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    float falloff = Mathf.Clamp01(1f - u * 0.88f) * Mathf.Clamp01(1.05f - v * 0.50f);

                    float cx = (x % cell) / cell - 0.5f;
                    float cy = (y % cell) / cell - 0.5f;
                    float dist = Mathf.Sqrt(cx * cx + cy * cy);
                    float radius = 0.30f * falloff;
                    float aa = Mathf.Clamp01((radius - dist) * 10f);
                    byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(aa * 0.14f * falloff * 255f), 0, 255);
                    px[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();

            _halftoneSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            if (_halftoneSprite != null) _halftoneSprite.hideFlags = HideFlags.HideAndDontSave;
            return _halftoneSprite;
        }

        /// <summary>Soft diagonal top-gloss sheen texture for action HP/stamina/boss gauges.</summary>
        public static Sprite GetBarSheenSprite()
        {
            if (_diagonalSheenSprite != null) return _diagonalSheenSprite;

            const int w = 64;
            const int h = 32;
            Texture2D tex = TrackTexture(new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "UIKit_BarSheen",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            });
            Color32[] px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float ny = y / (float)(h - 1);
                float a = ny > 0.52f ? Mathf.Lerp(0.06f, 0.28f, (ny - 0.52f) / 0.48f) : 0f;
                byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255);
                for (int x = 0; x < w; x++)
                {
                    px[y * w + x] = new Color32(255, 255, 255, alpha);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();

            _diagonalSheenSprite = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f);
            if (_diagonalSheenSprite != null) _diagonalSheenSprite.hideFlags = HideFlags.HideAndDontSave;
            return _diagonalSheenSprite;
        }

        // ──────────────────────────────────────────────
        // Reusable Street-Comic Layout Builders
        // ──────────────────────────────────────────────

        public static RectTransform CreateRect(Transform parent, string name)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.localScale = Vector3.one;
            return rt;
        }

        public static void StretchFull(RectTransform rt, float padLeft = 0f, float padBottom = 0f, float padRight = 0f, float padTop = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(padLeft, padBottom);
            rt.offsetMax = new Vector2(-padRight, -padTop);
        }

        public static UISkew ApplySkew(Graphic g, float skewX = -0.16f)
        {
            if (g == null) return null;
            UISkew sk = g.GetComponent<UISkew>();
            if (sk == null) sk = g.gameObject.AddComponent<UISkew>();
            sk.skewX = skewX;
            sk.skewY = 0f;
            g.SetVerticesDirty();
            return sk;
        }

        /// <summary>
        /// Shared show/hide wrapper for UI panels that may or may not contain the owning
        /// MonoBehaviour. Switches to CanvasGroup alpha when deactivating would kill the script.
        /// </summary>
        public sealed class UIPanelTarget
        {
            private readonly GameObject _go;
            private readonly CanvasGroup _group;
            private bool _visible;

            public UIPanelTarget(GameObject go, Transform self)
            {
                _go = go;
                if (go == null)
                {
                    _group = null;
                    return;
                }

                bool containsSelf = self != null && (go.transform == self || self.IsChildOf(go.transform));
                if (!containsSelf)
                {
                    _visible = go.activeInHierarchy;
                    _group = null;
                    return;
                }

                _group = go.GetComponent<CanvasGroup>();
                if (_group == null) _group = go.AddComponent<CanvasGroup>();

                // 씬에 저장된 초기 상태를 그대로 존중한다. (여기서 강제로 켜지 않는다)
                _visible = go.activeSelf && _group.alpha > 0.5f;
                _group.alpha = _visible ? 1f : 0f;
                _group.interactable = _visible;
                _group.blocksRaycasts = _visible;
            }

            public bool IsVisible
            {
                get
                {
                    if (_go == null) return false;
                    // CanvasGroup을 쓰지 않는 경우 외부 SetActive 변경도 그대로 반영한다.
                    return _group != null ? _visible : _go.activeInHierarchy;
                }
            }

            public void Set(bool visible)
            {
                _visible = visible;
                ApplyVisible(visible);
            }

            private void ApplyVisible(bool visible)
            {
                if (_go == null) return;

                if (_group != null)
                {
                    // CanvasGroup 모드에서는 오브젝트를 항상 켜 두어야 소유 스크립트가 살아 있다.
                    if (!_go.activeSelf) _go.SetActive(true);
                    _group.alpha = visible ? 1f : 0f;
                    _group.interactable = visible;
                    _group.blocksRaycasts = visible;
                }
                else if (_go.activeSelf != visible)
                {
                    _go.SetActive(visible);
                }
            }
        }

        public static Image AddSolidImage(RectTransform rt, Color color, Sprite sprite = null, bool raycast = false)
        {
            Image img = rt.GetComponent<Image>();
            if (img == null) img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite != null ? sprite : GetWhiteSprite();
            img.type = Image.Type.Simple;
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        /// <summary>
        /// Creates a bold Neo-Seoul comic panel with a hard offset black drop-shadow,
        /// crisp outer ink frame, dark slate fill, optional skew, and optional halftone overlay.
        /// Returns the inner content RectTransform ready for child widgets.
        /// </summary>
        public static RectTransform CreateComicBox(
            Transform parent,
            string name,
            Vector2 size,
            Color fillColor,
            Color borderColor,
            float skewX,
            float borderThickness,
            Vector2? shadowOffset,
            bool addHalftone,
            out Image fillImage,
            out Image borderImage)
        {
            RectTransform root = CreateRect(parent, name);
            root.sizeDelta = size;

            // 1. Hard offset comic ink drop-shadow
            Vector2 shOff = shadowOffset ?? new Vector2(5f, -5f);
            if (shOff.sqrMagnitude > 0.01f)
            {
                RectTransform sh = CreateRect(root, "Shadow");
                StretchFull(sh);
                sh.anchoredPosition = shOff;
                Image shImg = AddSolidImage(sh, InkShadow);
                if (Mathf.Abs(skewX) > 0.001f) ApplySkew(shImg, skewX);
            }

            // 2. Thick ink border plate
            RectTransform borderRt = CreateRect(root, "Border");
            StretchFull(borderRt);
            borderImage = AddSolidImage(borderRt, borderColor);
            if (Mathf.Abs(skewX) > 0.001f) ApplySkew(borderImage, skewX);

            // 3. Inner surface fill
            RectTransform fillRt = CreateRect(root, "Fill");
            StretchFull(fillRt, borderThickness, borderThickness, borderThickness, borderThickness);
            fillImage = AddSolidImage(fillRt, fillColor);
            if (Mathf.Abs(skewX) > 0.001f) ApplySkew(fillImage, skewX);

            // 4. Optional comic halftone print dots
            if (addHalftone)
            {
                RectTransform ht = CreateRect(fillRt, "Halftone");
                StretchFull(ht);
                Image htImg = AddSolidImage(ht, new Color(1f, 1f, 1f, 0.55f), GetHalftoneSprite());
                if (Mathf.Abs(skewX) > 0.001f) ApplySkew(htImg, skewX);
            }

            return root;
        }

        /// <summary>Creates crisp Korean uGUI Text with optional comic ink outline + hard drop shadow.</summary>
        public static Text CreateComicText(
            Transform parent,
            string name,
            string content,
            int fontSize,
            FontStyle style,
            Color color,
            TextAnchor alignment = TextAnchor.MiddleLeft,
            bool addOutline = true,
            bool addShadow = true)
        {
            RectTransform rt = CreateRect(parent, name);
            Text t = rt.gameObject.AddComponent<Text>();
            t.font = FontHelper.GetKoreanFont();
            t.text = content;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = color;
            t.alignment = alignment;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;

            if (addOutline)
            {
                Outline o = rt.gameObject.AddComponent<Outline>();
                o.effectColor = InkBlack;
                o.effectDistance = new Vector2(1.8f, -1.8f);
            }
            if (addShadow)
            {
                Shadow s = rt.gameObject.AddComponent<Shadow>();
                s.effectColor = new Color(0f, 0f, 0f, 0.78f);
                s.effectDistance = new Vector2(2.5f, -2.5f);
            }
            return t;
        }

        /// <summary>Creates a skewed comic gauge bar with track, delayed damage catch-up trail, main fill, and top sheen.</summary>
        public static RectTransform CreateSkewedGauge(
            Transform parent,
            string name,
            Vector2 size,
            Color fillColor,
            Color trailColor,
            float skewX,
            out Image mainFill,
            out Image trailFill)
        {
            RectTransform root = CreateComicBox(
                parent, name, size,
                new Color(0.06f, 0.065f, 0.095f, 0.96f),
                InkBlack,
                skewX, 3f, new Vector2(4f, -4f), false,
                out _, out _);

            RectTransform inner = CreateRect(root, "GaugeInner");
            StretchFull(inner, 4f, 4f, 4f, 4f);

            // Delayed white/gold damage catch-up bar
            RectTransform trailRt = CreateRect(inner, "TrailFill");
            StretchFull(trailRt);
            trailFill = AddSolidImage(trailRt, trailColor);
            trailFill.type = Image.Type.Filled;
            trailFill.fillMethod = Image.FillMethod.Horizontal;
            trailFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            trailFill.fillAmount = 1f;
            if (Mathf.Abs(skewX) > 0.001f) ApplySkew(trailFill, skewX);

            // Active live bar
            RectTransform fillRt = CreateRect(inner, "MainFill");
            StretchFull(fillRt);
            mainFill = AddSolidImage(fillRt, fillColor);
            mainFill.type = Image.Type.Filled;
            mainFill.fillMethod = Image.FillMethod.Horizontal;
            mainFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            mainFill.fillAmount = 1f;
            if (Mathf.Abs(skewX) > 0.001f) ApplySkew(mainFill, skewX);

            // Top glossy comic highlight strip
            RectTransform sheenRt = CreateRect(inner, "Sheen");
            StretchFull(sheenRt);
            Image sheenImg = AddSolidImage(sheenRt, Color.white, GetBarSheenSprite());
            if (Mathf.Abs(skewX) > 0.001f) ApplySkew(sheenImg, skewX);

            return root;
        }

        /// <summary>Creates a square comic portrait badge with hard ink border, accent trim, and shadow.</summary>
        public static RectTransform CreatePortraitFrame(
            Transform parent,
            string name,
            float size,
            string portraitResourceName,
            Color accentColor,
            out Image portraitImage)
        {
            RectTransform root = CreateComicBox(
                parent, name, new Vector2(size, size),
                AsphaltDark, InkBlack,
                skewX: 0f, borderThickness: 4f, shadowOffset: new Vector2(5f, -5f), addHalftone: false,
                out _, out _);

            // Vibrant accent rim inside the black ink border
            RectTransform rim = CreateRect(root, "AccentRim");
            StretchFull(rim, 4f, 4f, 4f, 4f);
            AddSolidImage(rim, accentColor);

            // Portrait artwork inset
            RectTransform imgRt = CreateRect(root, "Artwork");
            StretchFull(imgRt, 7f, 7f, 7f, 7f);
            Sprite sp = LoadPortrait(portraitResourceName);
            portraitImage = AddSolidImage(imgRt, Color.white, sp != null ? sp : GetWhiteSprite());
            portraitImage.preserveAspect = true;

            return root;
        }

        /// <summary>Creates a chunky skewed street-comic CTA button with hover/press juice.</summary>
        public static Button CreateComicButton(
            Transform parent,
            string name,
            Vector2 size,
            Color bgColor,
            Color textColor,
            string label,
            int fontSize,
            float skewX,
            out Text labelText)
        {
            RectTransform root = CreateComicBox(
                parent, name, size,
                bgColor, InkBlack,
                skewX, 4f, new Vector2(6f, -6f), addHalftone: true,
                out Image fillImg, out Image borderImg);

            // Make the button hit target cover the whole box cleanly
            Image hitArea = root.gameObject.AddComponent<Image>();
            hitArea.sprite = GetWhiteSprite();
            hitArea.color = new Color(1f, 1f, 1f, 0.001f);
            hitArea.raycastTarget = true;

            // Subtle top highlight stripe for tactile button feel
            RectTransform topBar = CreateRect(root, "TopHighlight");
            topBar.anchorMin = new Vector2(0f, 1f);
            topBar.anchorMax = new Vector2(1f, 1f);
            topBar.pivot = new Vector2(0.5f, 1f);
            topBar.anchoredPosition = new Vector2(0f, -4f);
            topBar.sizeDelta = new Vector2(-8f, 6f);
            Image topImg = AddSolidImage(topBar, new Color(1f, 1f, 1f, 0.28f));
            if (Mathf.Abs(skewX) > 0.001f) ApplySkew(topImg, skewX);

            Button btn = root.gameObject.AddComponent<Button>();
            btn.targetGraphic = fillImg;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.12f, 1.12f, 1.06f, 1f);
            cb.pressedColor = new Color(0.84f, 0.84f, 0.84f, 1f);
            cb.disabledColor = new Color(0.42f, 0.42f, 0.46f, 0.78f);
            cb.fadeDuration = 0.08f;
            btn.colors = cb;

            UIButtonJuice juice = root.gameObject.AddComponent<UIButtonJuice>();
            juice.highlightBorder = borderImg;
            juice.normalBorderColor = InkBlack;
            juice.hoverBorderColor = HazardYellow;

            labelText = CreateComicText(root, "Label", label, fontSize, FontStyle.Bold, textColor, TextAnchor.MiddleCenter);
            StretchFull(labelText.rectTransform, 14f, 4f, 14f, 4f);

            return btn;
        }
    }
}
