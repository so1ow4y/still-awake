using UnityEngine;

namespace StillAwake
{
    /// <summary>Проверка попадания и подсветка используют один и тот же контур предмета.</summary>
    public sealed class Hotspot : MonoBehaviour
    {
        static readonly Color HoverColor = new Color(0.94f, 0.84f, 0.57f, 0.19f);
        static readonly Color TargetColor = new Color(0.55f, 0.85f, 1f, 0.35f);
        static readonly Color DebugColor = new Color(0.2f, 1f, 0.4f, 0.22f);
        static readonly Color DebugTurnColor = new Color(0.2f, 0.5f, 1f, 0.22f);

        public HotspotDef Def { get; private set; }
        Rect initialRect;
        Vector2 localSize;
        bool followsArt;
        public Rect WorldRect
        {
            get
            {
                if (!followsArt) return initialRect;
                Vector2 size = Vector2.Scale(localSize, transform.lossyScale);
                size = new Vector2(Mathf.Abs(size.x), Mathf.Abs(size.y));
                return new Rect((Vector2)transform.position - size * .5f, size);
            }
        }
        public Vector2 Center => WorldRect.center;

        /// <summary>Площадь для выбора «более точного» объекта: меньший из наложенных важнее.</summary>
        public float Area => Def.Shape == HotspotShape.Circle ? Mathf.PI * Radius * Radius : WorldRect.width * WorldRect.height;

        /// <summary>Порядок отрисовки рисунка: из наложенных объектов побеждает нарисованный спереди.</summary>
        public int DrawOrder { get; private set; }

        float Radius => WorldRect.width / 2f;

        SpriteRenderer overlay;
        SpriteMask mask;
        HitMap hitMap;

        public static Hotspot FromMap(HotspotDef def, HitMap map, Transform parent, int order = 0)
        {
            var copy = HotspotDef.Box(def.Id, def.Title, map.Area.X, map.Area.Y, map.Area.W, map.Area.H,
                def.Priority, def.Description);
            var hotspot = Create(copy, parent);
            hotspot.hitMap = map;
            hotspot.DrawOrder = order;
            if (order > 0) hotspot.overlay.sortingOrder = order + 1;
            return hotspot;
        }
        // The map is in the full canvas of the imported sprite. Parenting keeps
        // the highlight and inverse hit test aligned even during Play Mode edits.
        public static Hotspot FromLayer(HotspotDef def, HitMap map, SpriteRenderer art)
        {
            var hotspot = FromMap(def, map, art.transform, art.sortingOrder);
            var sprite = art.sprite;
            Vector2 canvas = sprite.rect.size;
            Vector2 units = canvas / FrameSpace.WorldSize / sprite.pixelsPerUnit;
            Vector2 center = hotspot.initialRect.center + FrameSpace.WorldSize * .5f;
            hotspot.transform.localPosition = center * units - sprite.pivot / sprite.pixelsPerUnit;
            hotspot.localSize = hotspot.initialRect.size * units;
            hotspot.followsArt = true;
            hotspot.overlay.sortingLayerID = art.sortingLayerID;
            hotspot.overlay.sortingOrder = art.sortingOrder + 1;
            hotspot.Def.Area = ToFrame(hotspot.WorldRect);
            return hotspot;
        }

        bool hovered, targeted, debugVisible;

        public static Hotspot Create(HotspotDef def, Transform parent)
        {
            Hotspot hotspot = CreateBase(def, parent, FrameSpace.ToWorld(def.Area));
            var box = new GameObject("Overlay");
            box.transform.SetParent(hotspot.transform, false);
            box.transform.localScale = new Vector3(hotspot.WorldRect.width, hotspot.WorldRect.height, 1f);
            hotspot.overlay = box.AddComponent<SpriteRenderer>();
            hotspot.overlay.sprite = def.Shape == HotspotShape.Circle ? ArtLibrary.Circle : ArtLibrary.White;
            hotspot.overlay.sortingOrder = 20;
            hotspot.Refresh();
            return hotspot;
        }

        /// <summary>Прямоугольник в мировых координатах без рисунка (запасной вариант для объекта без спрайта).</summary>
        public static Hotspot CreateBox(HotspotDef def, Rect world, Transform parent)
        {
            def.Area = ToFrame(world);
            return Create(def, parent);
        }

        /// <summary>Объект нарисованной комнаты: прямоугольник вокруг рисунка — для попадания, сам рисунок — для подсветки.</summary>
        public static Hotspot CreateFromArt(HotspotDef def, Rect r, SpriteRenderer renderer, Transform parent)
        {
            def.Area = ToFrame(r);
            Hotspot hotspot = CreateBase(def, parent, r);
            hotspot.DrawOrder = renderer.sortingOrder;

            var box = new GameObject("Overlay");
            box.transform.SetParent(hotspot.transform, false);
            box.transform.localScale = new Vector3(r.width, r.height, 1f);
            hotspot.overlay = box.AddComponent<SpriteRenderer>();
            hotspot.overlay.sprite = ArtLibrary.White;
            hotspot.overlay.sortingOrder = 20;

            if (renderer.sprite != null)
            {
                // Заливка видна только внутри маски по форме спрайта объекта. Порядок подсветки — сразу
                // над своим предметом (AuthoredRoom удвоил порядки предметов, поэтому между соседними
                // остаётся нечётный): всё, что нарисовано поверх (стол перед дверью, компьютер на столе),
                // закрывает подсветку. Маска включена только пока подсвечен её объект, поэтому маски
                // соседних объектов с тем же порядком не смешиваются; в отладке F1 маски выключены.
                int order = renderer.sortingOrder + 1;
                int layer = renderer.sortingLayerID;
                var silhouette = new GameObject("Silhouette");
                silhouette.transform.SetParent(hotspot.transform, false);
                silhouette.transform.SetPositionAndRotation(renderer.transform.position, renderer.transform.rotation);
                silhouette.transform.localScale = renderer.transform.lossyScale;
                hotspot.mask = silhouette.AddComponent<SpriteMask>();
                hotspot.mask.sprite = renderer.sprite;
                hotspot.mask.alphaCutoff = 0.15f;
                hotspot.mask.isCustomRangeActive = true;
                hotspot.mask.backSortingLayerID = layer;
                hotspot.mask.frontSortingLayerID = layer;
                hotspot.mask.backSortingOrder = order - 1;
                hotspot.mask.frontSortingOrder = order;
                hotspot.overlay.sortingLayerID = layer;
                hotspot.overlay.sortingOrder = order;
                hotspot.overlay.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
            }
            hotspot.Refresh();
            return hotspot;
        }

        static Hotspot CreateBase(HotspotDef def, Transform parent, Rect worldRect)
        {
            var go = new GameObject("Hotspot " + def.Id);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = worldRect.center;
            var hotspot = go.AddComponent<Hotspot>();
            hotspot.Def = def;
            hotspot.initialRect = worldRect;
            return hotspot;
        }

        static PxRect ToFrame(Rect world) => new PxRect(
            (world.xMin + FrameSpace.WorldSize.x / 2f) * FrameSpace.PixelsPerUnit,
            (FrameSpace.WorldSize.y / 2f - world.yMax) * FrameSpace.PixelsPerUnit,
            world.width * FrameSpace.PixelsPerUnit, world.height * FrameSpace.PixelsPerUnit);

        public bool Contains(Vector2 point)
        {
            if (followsArt)
            {
                Vector2 local = transform.InverseTransformPoint(point);
                return hitMap.Contains(local / localSize + Vector2.one * .5f);
            }
            if (Def.Shape == HotspotShape.Circle) return (point - Center).sqrMagnitude <= Radius * Radius;
            return WorldRect.Contains(point) && (hitMap == null || hitMap.Contains((point - WorldRect.min) / WorldRect.size));
        }

        public void SetHovered(bool value)
        {
            if (hovered == value) return;
            hovered = value;
            Refresh();
        }

        /// <summary>Цель для предмета, который тащат из инвентаря.</summary>
        public void SetTargeted(bool value)
        {
            if (targeted == value) return;
            targeted = value;
            Refresh();
        }

        public void SetDebugVisible(bool value)
        {
            debugVisible = value;
            Refresh();
        }

        void Refresh()
        {
            overlay.enabled = debugVisible || (!Def.GoTo.HasValue && (hovered || targeted));
            if (hitMap != null && overlay.enabled)
            {
                overlay.sprite = hitMap.Highlight();
                Vector2 size = (followsArt ? localSize : WorldRect.size) / (Vector2)overlay.sprite.bounds.size;
                overlay.transform.localScale = new Vector3(size.x, size.y, 1f);
            }
            // Наведение — светится сам предмет; одна отладка F1 — весь прямоугольник клика.
            bool masked = mask != null && overlay.enabled && (hovered || targeted);
            if (mask != null) mask.enabled = masked;
            overlay.maskInteraction = masked ? SpriteMaskInteraction.VisibleInsideMask : SpriteMaskInteraction.None;
            if (targeted) overlay.color = TargetColor;
            else if (hovered) overlay.color = HoverColor;
            else if (debugVisible) overlay.color = Def.GoTo.HasValue ? DebugTurnColor : DebugColor;
        }
    }
}
