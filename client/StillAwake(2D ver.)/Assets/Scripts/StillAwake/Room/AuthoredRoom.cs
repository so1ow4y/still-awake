using System.Collections.Generic;
using UnityEngine;

namespace StillAwake
{
    // Adapts the editable room objects to the night simulation. No legacy controllers run here.
    /// <summary>
    /// Нарисованная комната из сцены. Кликабельны объекты, у которых в сцене есть коллайдер; сам коллайдер
    /// только помечает объект. Для предметов с картой попадания используем контуры из Krita.
    /// У остальных подсветка ограничена слоем объекта и прямоугольником Areas.
    /// </summary>
    public sealed class AuthoredRoom
    {
        /// <summary>Запас вокруг рисунка, в пикселях рисунка: чтобы по предмету было легко попасть.</summary>
        const float Pad = 16f;

        /// <summary>
        /// Прямоугольники объектов в пикселях общего вида комнаты (3508×2480, отсчёт от левого верхнего угла,
        /// как в Krita): левый, верхний, правый, нижний край. Художник перерисовал объект — поправь цифры
        /// (F1 в игре показывает прямоугольники). Объекта нет в таблице — берутся границы его коллайдера.
        /// </summary>
        static readonly Dictionary<string, Vector4> Areas = new Dictionary<string, Vector4>
        {
            ["Окно"] = new Vector4(1358, 768, 2012, 1263),
            ["Дверь"] = new Vector4(591, 656, 957, 1807),
            ["Кровать"] = new Vector4(974, 1648, 2492, 2479),
            ["Шкаф"] = new Vector4(2716, 944, 3483, 2447),
            ["Стол у окна"] = new Vector4(1550, 1152, 1772, 1359),
            ["Компьютерный стол"] = new Vector4(191, 1632, 925, 2255),
            ["Компьютер"] = new Vector4(383, 1552, 750, 1887),     // монитор, клавиатура и мышь
            ["Тумба"] = new Vector4(2285, 1216, 2795, 1711),
            ["Книга"] = new Vector4(2525, 1312, 2604, 1375),
            ["Ваза"] = new Vector4(2605, 1264, 2699, 1423),        // левый край — до книги, она лежит под вазой
            ["Торшер"] = new Vector4(942, 912, 1133, 1535),        // с подставкой
            ["Люстра"] = new Vector4(1690, 330, 1900, 640),        // только лампа: она нарисована на слое потолка
            ["Зеркало"] = new Vector4(2509, 912, 2747, 1231),
            ["Холодильник"] = new Vector4(2141, 816, 2476, 1439),
            ["Кресло"] = new Vector4(1086, 1040, 1421, 1423),
            ["Картина"] = new Vector4(894, 832, 1110, 1105),
            ["Ковер"] = new Vector4(1182, 1200, 2204, 1519),
        };

        sealed class RoomObject
        {
            public Collider2D Collider;
            public SpriteRenderer Art;
            public Rect Rect;
        }

        readonly Transform root;
        readonly Dictionary<string, RoomObject> objects = new Dictionary<string, RoomObject>();
        readonly Dictionary<SpriteRenderer, Color> colors = new Dictionary<SpriteRenderer, Color>();
        readonly Dictionary<SpriteRenderer, int> orders = new Dictionary<SpriteRenderer, int>();
        Sprite originalWindow;
        SpriteRenderer window;

        public Rect WindowRect { get; private set; }

        public AuthoredRoom(Transform roomRoot)
        {
            root = roomRoot;
            foreach (var renderer in root.GetComponentsInChildren<SpriteRenderer>())
            {
                colors[renderer] = renderer.color;
                // Порядки предметов в сцене идут подряд (0, 1, 2…). Удваиваем их, чтобы между соседними
                // порядками оставалось место для подсветки: она встаёт сразу над своим предметом
                // и под всем, что нарисовано поверх него. В сцене ничего не меняется, только в игре.
                orders[renderer] = renderer.sortingOrder;
                renderer.sortingOrder *= 2;
            }
            Physics2D.SyncTransforms();
            foreach (var collider in root.GetComponentsInChildren<Collider2D>())
            {
                var art = collider.GetComponent<SpriteRenderer>();
                Rect rect = art != null && art.sprite != null && Areas.TryGetValue(collider.name, out Vector4 px)
                    ? ToWorld(art, px)
                    : new Rect(collider.bounds.min, collider.bounds.size);
                objects[collider.name] = new RoomObject { Collider = collider, Art = art, Rect = rect };
            }
            WindowRect = BoundsOf("Окно");
            if (objects.TryGetValue("Окно", out var item) && item.Art != null)
            {
                window = item.Art;
                originalWindow = window.sprite;
            }
        }

        /// <summary>
        /// Прямоугольник в пикселях рисунка — в мир через спрайт объекта: слои во весь холст, поэтому пиксели
        /// общие для всех, а сдвиг объекта в сцене (дверь, торшер, картина) учитывается его transform.
        /// </summary>
        static Rect ToWorld(SpriteRenderer art, Vector4 px)
        {
            Sprite sprite = art.sprite;
            float ppu = sprite.pixelsPerUnit, height = sprite.rect.height;
            Vector2 pivot = sprite.pivot;
            Vector2 a = art.transform.TransformPoint(new Vector2(px.x - Pad - pivot.x, height - (px.w + Pad) - pivot.y) / ppu);
            Vector2 b = art.transform.TransformPoint(new Vector2(px.z + Pad - pivot.x, height - (px.y - Pad) - pivot.y) / ppu);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        public void BuildHotspots(List<Hotspot> output, Transform parent, string frame)
        {
            foreach (var pair in objects)
            {
                string id = IdFor(pair.Key);
                HotspotDef template = null;
                foreach (var view in RoomContent.Views)
                    foreach (var def in view.Hotspots)
                        if (def.Id == id) template = def;
                var defn = HotspotDef.Box(id, pair.Key, 0, 0, 1, 1,
                    pair.Key == "Кровать" ? 0 : 2,
                    template != null ? template.Description : "Знакомый предмет в твоей комнате.");
                int order = pair.Value.Art != null ? pair.Value.Art.sortingOrder : 0;
                if (id == RoomContent.WindowGlass)
                {
                    foreach (var curtain in RoomContent.Get(ViewId.Window).Hotspots)
                    {
                        if (curtain.Id != RoomContent.CurtainLeft && curtain.Id != RoomContent.CurtainRight) continue;
                        var cloth = HitMap.Find(frame, curtain.Id);
                        if (cloth != null) output.Add(Hotspot.FromMap(curtain, cloth, parent, order));
                    }
                    if (frame == "overview_closed") continue;
                }
                var layer = pair.Key == "Люстра" ? null : HitMap.Find("art", id);
                if (layer != null && pair.Value.Art != null && pair.Value.Art.sprite != null)
                {
                    output.Add(Hotspot.FromLayer(defn, layer, pair.Value.Art));
                    continue;
                }
                var map = HitMap.Find(frame, id);
                if (map != null)
                {
                    output.Add(Hotspot.FromMap(defn, map, parent, order));
                    continue;
                }
                RoomObject item = pair.Value;
                output.Add(item.Art != null && item.Art.sprite != null
                    ? Hotspot.CreateFromArt(defn, item.Rect, item.Art, parent)
                    : Hotspot.CreateBox(defn, item.Rect, parent));
            }
        }

        static string IdFor(string name)
        {
            switch (name)
            {
                case "Окно": return RoomContent.WindowGlass;
                case "Дверь": return RoomContent.Door;
                case "Кровать": return RoomContent.Bed;
                case "Шкаф": return RoomContent.Wardrobe;
                case "Стол у окна": return RoomContent.WindowTable;
                case "Компьютерный стол": return RoomContent.Desk;
                case "Компьютер": return RoomContent.Computer;
                case "Тумба": return RoomContent.Nightstand;
                case "Книга": return RoomContent.Book;
                case "Ваза": return RoomContent.Vase;
                case "Торшер": case "Люстра": return RoomContent.LightSwitch;
                case "Зеркало": return RoomContent.Mirror;
                case "Холодильник": return RoomContent.Fridge;
                case "Картина": return RoomContent.Picture;
                case "Кресло": return RoomContent.Chair;
                default: return "room_" + name;
            }
        }

        Rect BoundsOf(string name)
        {
            return objects.TryGetValue(name, out var item) ? item.Rect : new Rect(-1, -1, 2, 2);
        }

        /// <summary>Свет комнаты; brightness &lt; 1 — мигание лампы.</summary>
        public void SetLight(bool lightOn, bool flashlight, float brightness = 1f)
        {
            Color tint = lightOn ? Color.white * brightness : new Color(0.62f, 0.72f, 1f) * (flashlight ? 0.65f : 0.3f);
            tint.a = 1f;
            foreach (var pair in colors)
                if (pair.Key != null) pair.Key.color = pair.Value * tint;
        }

        // При выгрузке сцены комната может исчезнуть раньше RoomView — тогда трогать её уже нельзя.
        public void SetVisible(bool visible)
        {
            if (root != null) root.gameObject.SetActive(visible);
        }

        // Окно импортируется отдельно от мебели, с тем же центром холста.
        public void SetCurtains(RoomState state)
        {
            if (window == null || originalWindow == null) return;
            Sprite art = state.CurtainsHalf ? ArtLibrary.WindowLayer("Rooms/overview_half", originalWindow)
                : state.CurtainsClosed ? ArtLibrary.WindowLayer("Rooms/overview_closed", originalWindow) : originalWindow;
            window.sprite = art ?? originalWindow;
        }

        public void RestoreColors()
        {
            foreach (var pair in colors)
                if (pair.Key != null) pair.Key.color = pair.Value;
            if (window != null) window.sprite = originalWindow;
            foreach (var pair in orders)
                if (pair.Key != null) pair.Key.sortingOrder = pair.Value;
        }

        readonly Dictionary<StalkerNode, StalkerSpot[]> spots = new Dictionary<StalkerNode, StalkerSpot[]>();

        public StalkerSpot[] StalkerSpots(StalkerNode node)
        {
            if (spots.TryGetValue(node, out var cached)) return cached;
            Rect r;
            float alpha = 1f;
            switch (node)
            {
                case StalkerNode.Street: r = WindowRect; alpha = 0.6f; break;
                case StalkerNode.Window: r = WindowRect; break;
                case StalkerNode.Door: r = BoundsOf("Дверь"); alpha = 0.35f; break;
                case StalkerNode.Room: r = new Rect(-6, -5, 12, 7); break;
                default: return null;
            }
            float size = Mathf.Min(r.width, r.height) * (node == StalkerNode.Street ? 0.15f : 0.35f);
            return spots[node] = new[] { Spot(r.center + Vector2.left * r.width * 0.15f, size, alpha),
                Spot(r.center + Vector2.right * r.width * 0.15f, size, alpha) };
        }

        static StalkerSpot Spot(Vector2 center, float size, float alpha) => new StalkerSpot(
            new PxRect((center.x - size / 2 + 15) * 100, (10 - center.y - size / 2) * 100, size * 100, size * 100), alpha);
    }
}
