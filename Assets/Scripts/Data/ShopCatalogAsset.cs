using System;
using UnityEngine;

namespace Nyangrak
{
    public enum ShopItemId
    {
        PollockWeapon = 0,
        AllyCat = 1,
        TunaCan = 2
    }

    [Serializable]
    public class ShopItemDefinition
    {
        public ShopItemId id;
        public string objectName = "Item_Card";
        public string iconName = "icon_caps";
        public Color accentColor = new Color(1f, 0.56f, 0.16f, 1f);
        public string categoryTagTemplate = "ITEM";
        public string displayName = "상품";
        public int price = 10;
        public string defaultPerkTemplate = "";
        public string defaultHintTemplate = "";
    }

    /// <summary>
    /// 양말이 암시장 상품 목록·가격·추천 임계값·상인 대사의 단일 ScriptableObject 데이터 에셋.
    /// Assets/Resources/Data/ShopCatalog.asset 으로 로드된다.
    /// </summary>
    [CreateAssetMenu(fileName = "ShopCatalog", menuName = "Nyangrak/Data/Shop Catalog")]
    public class ShopCatalogAsset : ScriptableObject
    {
        [Header("상점 메타")]
        public string shopTitle = "양말이의 뒷골목 암시장";
        public string merchantName = "암거래상 양말이";
        public string merchantPortraitKey = NyangrakResourcePaths.PortraitShopYangmal;
        public int outpostMarketZoneThreshold = 4;

        [Header("추천 / 체력 임계값")]
        [Range(0.1f, 1f)] public float tunaRecommendHpRatio = 0.80f;
        [Range(0.1f, 1f)] public float highHpColorRatio = 0.60f;
        [Range(0.05f, 0.9f)] public float midHpColorRatio = 0.30f;

        [Header("상인 기본 인사")]
        [TextArea(1, 3)]
        public string greetingDialogue = "병뚜껑 가져왔냥? 뒷골목 최상급 장비를 싸게 넘겨주지냥!";

        [Header("판매 품목 목록")]
        public ShopItemDefinition[] items = Array.Empty<ShopItemDefinition>();

        private static ShopCatalogAsset _cached;
        private static bool _loadAttempted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            _cached = null;
            _loadAttempted = false;
        }

        public static ShopCatalogAsset Load()
        {
            if (!_loadAttempted)
            {
                _loadAttempted = true;
                _cached = Resources.Load<ShopCatalogAsset>(NyangrakResourcePaths.ShopCatalogAssetPath);
                if (_cached == null)
                {
                    Debug.LogWarning($"[ShopCatalogAsset] Missing asset at Resources/{NyangrakResourcePaths.ShopCatalogAssetPath}; using runtime defaults.");
                }
            }
            return _cached;
        }

        public ShopItemDefinition GetItem(ShopItemId id)
        {
            if (items == null) return null;
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] != null && items[i].id == id) return items[i];
            }
            return null;
        }

        public int GetPrice(ShopItemId id, int fallback)
        {
            ShopItemDefinition item = GetItem(id);
            return item != null ? item.price : fallback;
        }
    }
}
