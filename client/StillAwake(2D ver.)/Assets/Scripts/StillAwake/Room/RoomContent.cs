using System.Collections.Generic;

namespace StillAwake
{
    /// <summary>Кадры комнаты (локации из п.1 художника). Поворот головы ходит по кругу.</summary>
    public enum ViewId
    {
        Window,
        Door,
        UnderBed,
        Wardrobe,
        Lounge,
    }

    public enum HideSpot
    {
        None,
        Wardrobe,
        UnderBed,
        BehindCurtains,
    }

    public enum HotspotShape
    {
        Rect,
        Circle,
    }

    /// <summary>Где сейчас сталкер.</summary>
    public enum StalkerNode
    {
        Away,
        Street,
        Window,
        Door,
        Room,
    }

    public sealed class ViewDef
    {
        public ViewId Id;
        public string Title;
        public string Sprite;
        /// <summary>Кадр при выключенном свете (п.3 художника). Если его нет, кадр просто затемняется.</summary>
        public string DarkSprite;
        public ViewId Left;
        public ViewId Right;
        public HotspotDef[] Hotspots;
    }

    public sealed class HotspotDef
    {
        public string Id;
        public string Title;
        public HotspotShape Shape;
        /// <summary>Пиксели кадра 3000×2000 от левого верхнего угла. Для круга — описанный квадрат.</summary>
        public PxRect Area;
        /// <summary>Чем выше, тем важнее, когда области накладываются (кружка на столе, глазок на двери).</summary>
        public int Priority;
        public string Description;
        /// <summary>Зона поворота: клик переключает на этот кадр.</summary>
        public ViewId? GoTo;

        public static HotspotDef Box(string id, string title, float x, float y, float w, float h, int priority, string description) =>
            new HotspotDef { Id = id, Title = title, Shape = HotspotShape.Rect, Area = new PxRect(x, y, w, h), Priority = priority, Description = description };

        public static HotspotDef Round(string id, string title, float cx, float cy, float radius, int priority, string description) =>
            new HotspotDef { Id = id, Title = title, Shape = HotspotShape.Circle, Area = new PxRect(cx - radius, cy - radius, radius * 2f, radius * 2f), Priority = priority, Description = description };

        public static HotspotDef Turn(string id, string title, float x, float y, float w, float h, ViewId target) =>
            new HotspotDef { Id = id, Title = title, Shape = HotspotShape.Rect, Area = new PxRect(x, y, w, h), Priority = 0, GoTo = target };
    }

    public readonly struct StalkerSpot
    {
        public readonly PxRect Area;
        public readonly float Alpha;

        public StalkerSpot(PxRect area, float alpha)
        {
            Area = area;
            Alpha = alpha;
        }
    }

    /// <summary>
    /// Разметка комнаты: кадры, области взаимодействия и точки сталкера. Координаты — по рисункам в
    /// Assets/Art/Resources/Rooms (окно и дверь — арт художника, кровать и шкаф — пока схемы-заглушки).
    /// Художник поменял кадр — поправь цифры здесь; F1 в игре подсвечивает все области.
    /// </summary>
    public static class RoomContent
    {
        public const string WindowGlass = "window";
        public const string CurtainLeft = "curtain_left";
        public const string CurtainRight = "curtain_right";
        public const string WindowTable = "window_table";
        public const string Mug = "mug";
        public const string Chair = "chair";

        public const string Desk = "desk";
        public const string Computer = "laptop";
        public const string LightSwitch = "light_switch";
        public const string Door = "door";
        public const string Peephole = "peephole";
        public const string Hanger = "hanger";
        public const string Picture = "picture";

        public const string Bed = "bed";
        public const string Pillow = "pillow";
        public const string UnderBedGap = "under_bed";
        public const string Box = "box";

        public const string Fridge = "fridge";
        public const string Mirror = "mirror";
        public const string Nightstand = "nightstand";
        public const string Book = "book";
        public const string Vase = "vase";
        public const string Wardrobe = "wardrobe";
        public const string WardrobeShelf = "wardrobe_shelf";

        public static readonly ViewDef[] Views =
        {
            new ViewDef
            {
                Id = ViewId.Lounge, Title = "На диване",
                Left = ViewId.Door, Right = ViewId.Wardrobe,
                Hotspots = new HotspotDef[0],
            },
            new ViewDef
            {
                Id = ViewId.Window, Title = "У окна", Sprite = "Rooms/window", DarkSprite = "Rooms/window_dark",
                Left = ViewId.Door, Right = ViewId.Wardrobe,
                Hotspots = new[]
                {
                    HotspotDef.Box(WindowGlass, "Окно", 960, 450, 780, 640, 1, "Большое окно на улицу. Внизу — тротуар и фонарь."),
                    HotspotDef.Box(CurtainLeft, "Штора", 700, 370, 460, 960, 2, "Плотные бирюзовые шторы."),
                    HotspotDef.Box(CurtainRight, "Штора", 1630, 360, 520, 1000, 2, "Плотные бирюзовые шторы."),
                    HotspotDef.Box(WindowTable, "Столик у окна", 1120, 1150, 500, 430, 1, "Круглый столик. Передвинуть можно, но будет шумно."),
                    HotspotDef.Box(Picture, "Картина", 0, 350, 340, 595, 2, "Картина с кричащим лицом."),
                    HotspotDef.Box(LightSwitch, "Торшер", 0, 625, 176, 1310, 2, "Торшер с красным абажуром."),
                    HotspotDef.Box(Chair, "Кресло", 110, 905, 730, 835, 1, "Мягкое зелёное кресло."),
                    HotspotDef.Box(Fridge, "Холодильник", 2460, 410, 330, 1350, 1, "Холодильник. Тихо гудит."),
                    HotspotDef.Turn("turn_left", "← К двери", 0, 300, 200, 1400, ViewId.Door),
                    HotspotDef.Turn("turn_right", "К шкафу →", 2800, 300, 200, 1400, ViewId.Wardrobe),
                },
            },
            new ViewDef
            {
                Id = ViewId.Door, Title = "У двери", Sprite = "Rooms/door",
                Left = ViewId.UnderBed, Right = ViewId.Window,
                Hotspots = new[]
                {
                    HotspotDef.Box(Desk, "Компьютерный стол", 360, 1320, 590, 495, 1, "Провода, зарядки, учебники."),
                    HotspotDef.Box(Computer, "Компьютер", 640, 1160, 200, 245, 2, "Компьютер. Можно почитать новости."),
                    HotspotDef.Box(Door, "Дверь", 1095, 580, 655, 1055, 1, "Дверь в коридор. Замок запирается ключом изнутри."),
                    HotspotDef.Round(Peephole, "Глазок", 1430, 840, 75, 3, "Дверной глазок."),
                    HotspotDef.Box(LightSwitch, "Торшер", 1820, 840, 275, 960, 2, "Торшер с красным абажуром — им включается свет."),
                    HotspotDef.Box(Picture, "Картина", 2340, 735, 390, 460, 1, "Картина с кричащим лицом. Раньше она не казалась страшной."),
                    HotspotDef.Box(Hanger, "Кресло", 2340, 1200, 460, 600, 1, "Мягкое кресло. На нём брошена куртка."),
                    HotspotDef.Turn("turn_left", "← К кровати", 0, 300, 200, 1400, ViewId.UnderBed),
                    HotspotDef.Turn("turn_right", "К окну →", 2800, 300, 200, 1400, ViewId.Window),
                },
            },
            new ViewDef
            {
                Id = ViewId.UnderBed, Title = "Кровать", Sprite = "Rooms/under_bed",
                Left = ViewId.Wardrobe, Right = ViewId.Door,
                Hotspots = new[]
                {
                    HotspotDef.Box(Bed, "Кровать", 600, 700, 1800, 750, 1, "Смятое одеяло. Подушка ещё тёплая."),
                    HotspotDef.Round(Pillow, "Подушка", 900, 830, 110, 2, "Ты лежала здесь пять минут назад."),
                    HotspotDef.Box(UnderBedGap, "Под кроватью", 700, 1450, 1600, 250, 2, "Под кроватью хватит места, чтобы спрятаться."),
                    HotspotDef.Box(Box, "Коробка", 2000, 1480, 260, 180, 3, "Коробка из-под обуви."),
                    HotspotDef.Turn("turn_left", "← К шкафу", 0, 300, 200, 1400, ViewId.Wardrobe),
                    HotspotDef.Turn("turn_right", "К двери →", 2800, 300, 200, 1400, ViewId.Door),
                },
            },
            new ViewDef
            {
                Id = ViewId.Wardrobe, Title = "Шкаф", Sprite = "Rooms/wardrobe",
                Left = ViewId.Window, Right = ViewId.UnderBed,
                Hotspots = new[]
                {
                    HotspotDef.Box(Fridge, "Холодильник", 65, 565, 575, 1180, 1, "Маленький холодильник. Тихо гудит."),
                    HotspotDef.Box(Mirror, "Зеркало", 805, 610, 760, 445, 1, "Большое зеркало над тумбой."),
                    HotspotDef.Box(Nightstand, "Тумба", 730, 1100, 930, 620, 1, "Невысокая тумба под зеркалом."),
                    HotspotDef.Box(Book, "Книга", 1253, 1196, 141, 144, 3, "Между страницами что-то лежит."),
                    HotspotDef.Box(Vase, "Ваза", 1399, 1083, 234, 246, 3, "На столешнице рассыпались лепестки."),
                    HotspotDef.Box(Wardrobe, "Шкаф", 1820, 455, 1040, 1250, 1, "Большой шкаф. Внутри можно спрятаться."),
                    HotspotDef.Box(WardrobeShelf, "Верхняя полка", 1890, 480, 900, 215, 2, "Свитера и коробки."),
                    HotspotDef.Turn("turn_left", "← К окну", 0, 300, 200, 1400, ViewId.Window),
                    HotspotDef.Turn("turn_right", "К кровати →", 2800, 300, 200, 1400, ViewId.UnderBed),
                },
            },
        };

        /// <summary>
        /// Где рисуется сталкер-квадрат: (где он, какой кадр) → две точки, между которыми он ходит.
        /// Из укрытий (шкаф, под кроватью) видна только середина кадра — точки подобраны под щель.
        /// </summary>
        static readonly Dictionary<(StalkerNode, ViewId), StalkerSpot[]> Spots = new Dictionary<(StalkerNode, ViewId), StalkerSpot[]>
        {
            { (StalkerNode.Street, ViewId.Window), new[] { Spot(1130, 700, 80, 80), Spot(1500, 690, 90, 90) } },
            { (StalkerNode.Window, ViewId.Window), new[] { Spot(1050, 520, 320, 320), Spot(1380, 540, 300, 300) } },
            // За закрытой дверью — полупрозрачный силуэт.
            { (StalkerNode.Door, ViewId.Door), new[] { Spot(1265, 760, 330, 330, 0.35f) } },
            { (StalkerNode.Room, ViewId.Window), new[] { Spot(500, 800, 450, 450), Spot(1900, 850, 450, 450) } },
            { (StalkerNode.Room, ViewId.Door), new[] { Spot(700, 800, 450, 450), Spot(1500, 850, 450, 450) } },
            { (StalkerNode.Room, ViewId.Wardrobe), new[] { Spot(1100, 800, 380, 380), Spot(1550, 850, 380, 380) } },
            { (StalkerNode.Room, ViewId.UnderBed), new[] { Spot(600, 850, 350, 350), Spot(1950, 880, 350, 350) } },
        };

        public static ViewDef Get(ViewId id)
        {
            foreach (ViewDef view in Views)
                if (view.Id == id) return view;
            return Views[0];
        }

        /// <summary>Точки сталкера в кадре или null, если из этого кадра его не видно.</summary>
        public static StalkerSpot[] StalkerSpots(StalkerNode node, ViewId view) =>
            Spots.TryGetValue((node, view), out StalkerSpot[] spots) ? spots : null;

        static StalkerSpot Spot(float x, float y, float w, float h, float alpha = 1f) => new StalkerSpot(new PxRect(x, y, w, h), alpha);
    }
}
