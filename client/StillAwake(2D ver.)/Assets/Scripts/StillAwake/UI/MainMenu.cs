using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace StillAwake
{
    /// <summary>
    /// Главное меню (сцена GameMenu). Слева — заголовок и пункты: «Играть», «Выбрать ночь», «Настройки», «Выход».
    /// ↑/↓ или мышь выбирают пункт, Enter или клик — подтвердить, у пунктов есть свои клавиши (N, S, Q).
    /// За меню — почти тёмная комната (UI/menu_background): камера медленно плывёт, лампа иногда вздрагивает.
    /// Открывается после входа в аккаунт (AuthScreen). Внизу — чей аккаунт и пишет ли сталкеру нейросеть.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        const float Left = 130f;
        const float ItemWidth = 560f;
        const float ItemHeight = 76f;
        const float ItemGap = 12f;
        const string AccentHex = "#9fc4a0";
        /// <summary>Яркость комнаты за меню: почти темно, только силуэты мебели и лампа.</summary>
        const float RoomLight = 0.2f;

        static readonly Color Background = new Color(0.015f, 0.02f, 0.02f);
        static readonly Color Ink = new Color(0.92f, 0.93f, 0.89f);
        static readonly Color Soft = new Color(0.8f, 0.82f, 0.78f, 0.8f);
        static readonly Color Faint = new Color(0.72f, 0.8f, 0.74f, 0.52f);
        static readonly Color ItemFill = new Color(0.04f, 0.05f, 0.05f, 0.7f);
        static readonly Color ItemFillSelected = new Color(0.12f, 0.16f, 0.14f, 0.9f);
        static readonly Color ItemBorder = new Color(1f, 1f, 1f, 0.13f);
        static readonly Color ItemBorderSelected = new Color(0.74f, 0.86f, 0.76f, 0.9f);

        static readonly Color NightColor = new Color(0.12f, 0.12f, 0.16f, 0.95f);
        static readonly Color LockedColor = new Color(0.08f, 0.08f, 0.1f, 0.9f);

        sealed class Item
        {
            public Image Box;
            public Image[] Border;
            public Text Marker, Label, Sub;
            public Action Run;
            public Key Hotkey;
        }

        readonly List<Item> items = new List<Item>();
        int selected;
        Item play, nights;

        RectTransform roomHolder;
        Image room;
        float flicker = 1f, flickerUntil, nextFlicker = 6f;

        SettingsPanel settings;
        Text aiLine, footer, accountLine, chapter;
        RectTransform nightsPanel, nightsList;
        bool starting;

        public static MainMenu Create(RectTransform canvas)
        {
            Image background = Ui.Image("Main menu", canvas, Background, null, raycast: true);
            Ui.Stretch(background.rectTransform);
            var menu = background.gameObject.AddComponent<MainMenu>();
            RectTransform root = background.rectTransform;

            menu.BuildRoom(root);
            menu.BuildColumn(root);
            menu.BuildCorner(root);
            menu.BuildNights(root);
            menu.RefreshNight();

            menu.settings = SettingsPanel.Create(root);
            menu.settings.Closed += menu.RefreshStatus;
            menu.RefreshStatus();
            menu.Select(0);
            return menu;
        }

        // ------------------------------------------------------------------ комната за меню

        void BuildRoom(RectTransform root)
        {
            Sprite art = ArtLibrary.Load(ArtPaths.MenuBackground);
            if (art != null)
            {
                // Держатель двигается, а сама картинка внутри закрывает экран с запасом — края не видны.
                roomHolder = Ui.Stretch(Ui.Node("Room camera", root));
                room = Ui.Image("Room", roomHolder, Lit(1f), art);
                var fitter = room.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = art.rect.width / art.rect.height;
            }
            // Слева темнее — там колонка меню; по краям кадр уходит в темноту.
            Ui.Stretch(Ui.Image("Left shade", root, Color.black, Ramp(256, 1, (x, y) => Mathf.Lerp(0.94f, 0f, Mathf.SmoothStep(0f, 1f, x / 0.75f)))).rectTransform);
            Ui.Stretch(Ui.Image("Vignette", root, Color.black, Ramp(128, 72, (x, y) =>
            {
                float nx = x * 2f - 1f, ny = y * 2f - 1f;
                return 0.85f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1.45f, Mathf.Sqrt(nx * nx * 0.8f + ny * ny)));
            })).rectTransform);
        }

        static Color Lit(float k) => new Color(RoomLight * k, RoomLight * k, RoomLight * k * 1.05f, 1f);

        /// <summary>Чёрная картинка с прозрачностью alpha(x, y), x и y — от 0 до 1.</summary>
        static Sprite Ramp(int w, int h, Func<float, float, float> alpha)
        {
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha((x + 0.5f) / w, (y + 0.5f) / h)) * 255f));
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>Камера медленно плывёт и чуть дышит; лампа изредка вздрагивает.</summary>
        void Drift()
        {
            if (roomHolder == null) return;
            float t = Time.unscaledTime;
            float scale = 1.08f + 0.02f * Mathf.Sin(t * 0.07f);
            roomHolder.localScale = new Vector3(scale, scale, 1f);
            roomHolder.anchoredPosition = new Vector2(Mathf.Sin(t * 0.045f) * 36f, Mathf.Sin(t * 0.031f + 1f) * 20f);

            if (t >= nextFlicker)
            {
                flickerUntil = t + UnityEngine.Random.Range(0.15f, 0.45f);
                nextFlicker = t + UnityEngine.Random.Range(6f, 14f);
            }
            float target = t < flickerUntil ? (Mathf.PerlinNoise(t * 40f, 0.3f) < 0.5f ? 0.35f : 0.8f) : 1f + 0.04f * Mathf.Sin(t * 1.3f);
            flicker = Mathf.MoveTowards(flicker, target, Time.unscaledDeltaTime * 12f);
            room.color = Lit(flicker);
        }

        // ------------------------------------------------------------------ колонка меню

        void BuildColumn(RectTransform root)
        {
            Text tagline = Ui.Text("Tagline", root, "———    " + Spaced("НЕ ВСЁ ЗАКАНЧИВАЕТСЯ РАССВЕТОМ"), 17, Faint, TextAnchor.MiddleLeft);
            Ui.Place(tagline.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Left, -118f), new Vector2(1000f, 30f));

            Text title = Ui.Text("Title", root, "Still\nAwake<color=" + AccentHex + ">?</color>", 132, Ink, TextAnchor.UpperLeft, FontStyle.Bold);
            title.lineSpacing = 0.85f;
            Ui.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Left - 6f, -150f), new Vector2(1000f, 250f));

            Text about = Ui.Text("About", root,
                "Ночь. Ты одна в своей комнате.\nНеизвестный пишет, что стоит под окном.\nДоживи до утра — и не открывай ему дверь.",
                26, Soft, TextAnchor.UpperLeft);
            about.lineSpacing = 1.12f;
            Ui.Place(about.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Left, -410f), new Vector2(800f, 120f));

            float y = -548f;
            play = AddItem(root, "Играть", "Enter", Key.None, StartNight, ref y);
            nights = AddItem(root, "Выбрать ночь", "N", Key.N, OpenNights, ref y);
            AddItem(root, "Настройки", "S", Key.S, () => settings.Open(), ref y);
            AddItem(root, "Выход", "Q", Key.Q, GameFlow.Quit, ref y);

            accountLine = Ui.Text("Account", root, "", 19, Faint, TextAnchor.UpperLeft);
            Ui.Place(accountLine.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Left, y - 10f), new Vector2(900f, 28f));
            aiLine = Ui.Text("AI", root, "", 19, Faint, TextAnchor.UpperLeft);
            Ui.Place(aiLine.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Left, y - 40f), new Vector2(900f, 56f));

            Text keys = Ui.Text("Keys", root, "↑ ↓ — выбор   ·   Enter — подтвердить   ·   Esc — назад", 17, Faint, TextAnchor.LowerLeft);
            Ui.Place(keys.rectTransform, Vector2.zero, Vector2.zero, new Vector2(Left, 34f), new Vector2(900f, 26f));
        }

        Item AddItem(RectTransform root, string label, string keyHint, Key hotkey, Action run, ref float y)
        {
            var item = new Item { Run = run, Hotkey = hotkey };
            item.Box = Ui.Image(label, root, ItemFill, null, raycast: true);
            Ui.Place(item.Box.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Left, y), new Vector2(ItemWidth, ItemHeight));
            item.Border = Frame(item.Box.rectTransform, ItemBorder);

            var button = item.Box.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => item.Run());
            int index = items.Count;
            item.Box.gameObject.AddComponent<MenuItemHover>().Entered = () => Select(index);

            item.Marker = Ui.Text("Marker", item.Box.transform, "•", 24, Faint, TextAnchor.MiddleLeft);
            Ui.Stretch(item.Marker.rectTransform, 30f, 0f, 0f, 0f);
            item.Label = Ui.Text("Label", item.Box.transform, label, 29, Ink, TextAnchor.MiddleLeft);
            Ui.Stretch(item.Label.rectTransform, 70f, 0f, 120f, 0f);
            item.Sub = Ui.Text("Sub", item.Box.transform, "", 17, Faint, TextAnchor.LowerLeft);
            Ui.Stretch(item.Sub.rectTransform, 70f, 10f, 120f, 0f);
            item.Sub.gameObject.SetActive(false);
            Text key = Ui.Text("Key", item.Box.transform, keyHint, 19, Faint, TextAnchor.MiddleRight);
            Ui.Stretch(key.rectTransform, 0f, 0f, 28f, 0f);

            items.Add(item);
            y -= ItemHeight + ItemGap;
            return item;
        }

        /// <summary>Тонкая рамка из четырёх полосок: заливка пункта полупрозрачная, обводка-эффект просвечивала бы.</summary>
        static Image[] Frame(RectTransform box, Color color)
        {
            const float t = 1.5f;
            var sides = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                sides[i] = Ui.Image("Border " + i, box, color);
                RectTransform r = sides[i].rectTransform;
                r.anchorMin = new Vector2(i == 1 ? 1f : 0f, i == 2 ? 1f : 0f);
                r.anchorMax = new Vector2(i == 3 ? 0f : 1f, i == 0 ? 0f : 1f);
                r.sizeDelta = new Vector2(i == 1 || i == 3 ? t : 0f, i == 0 || i == 2 ? t : 0f);
                r.pivot = new Vector2(i == 1 ? 1f : 0f, i == 2 ? 1f : 0f);
                r.anchoredPosition = Vector2.zero;
            }
            return sides;
        }

        /// <summary>Подпись под пунктом (ночь у «Играть», сколько открыто у «Выбрать ночь»).</summary>
        static void SetSub(Item item, string text)
        {
            bool has = !string.IsNullOrEmpty(text);
            item.Sub.text = text ?? "";
            item.Sub.gameObject.SetActive(has);
            Ui.Stretch(item.Label.rectTransform, 70f, has ? 22f : 0f, 120f, 0f);
        }

        void Select(int index)
        {
            selected = (index % items.Count + items.Count) % items.Count;
            for (int i = 0; i < items.Count; i++)
            {
                bool on = i == selected;
                Item item = items[i];
                item.Box.color = on ? ItemFillSelected : ItemFill;
                foreach (Image side in item.Border) side.color = on ? ItemBorderSelected : ItemBorder;
                item.Marker.text = on ? "›" : "•";
                item.Marker.fontSize = on ? 34 : 22;
                item.Marker.color = on ? Ink : Faint;
            }
        }

        static string Spaced(string text)
        {
            var words = text.Split(' ');
            for (int i = 0; i < words.Length; i++) words[i] = string.Join(" ", words[i].ToCharArray());
            return string.Join("    ", words);
        }

        void BuildCorner(RectTransform root)
        {
            chapter = Ui.Text("Chapter", root, "", 17, Faint, TextAnchor.LowerLeft);
            Ui.Place(chapter.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-60f, 104f), new Vector2(560f, 26f));
            Text quote = Ui.Text("Quote", root, "«Я точно закрывала дверь?»", 24, Soft, TextAnchor.UpperLeft, FontStyle.Italic);
            Ui.Place(quote.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-60f, 60f), new Vector2(560f, 40f));
            footer = Ui.Text("Footer", root, "", 15, new Color(1f, 1f, 1f, 0.28f), TextAnchor.LowerRight);
            Ui.Place(footer.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-60f, 22f), new Vector2(900f, 24f));
        }

        // ------------------------------------------------------------------ выбор ночи

        void BuildNights(RectTransform root)
        {
            Image shade = Ui.Image("Nights", root, new Color(0f, 0f, 0f, 0.75f), null, raycast: true);
            nightsPanel = Ui.Stretch(shade.rectTransform);
            Image window = Ui.Image("Window", nightsPanel, new Color(0.06f, 0.06f, 0.08f, 1f), null, raycast: true);
            Ui.Place(window.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 760f));
            RectTransform column = Ui.Stretch(Ui.Column("Content", window.transform, 12f, 32));
            Ui.Size(Ui.Text("Title", column, "Выбрать ночь", 44, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold), 56f);
            Ui.Size(Ui.Text("Hint", column, "Следующая ночь открывается, если пережить предыдущую.", 20, Ui.Muted, TextAnchor.MiddleLeft), 30f);
            nightsList = Ui.Column("List", column, 10f);
            var listSize = nightsList.gameObject.AddComponent<LayoutElement>();
            listSize.flexibleHeight = 1f;
            RectTransform footerRow = Ui.Size(Ui.Row("Footer", column, 12f), 60f);
            Ui.Size(Ui.Button("Back", footerRow, "Назад [Esc]", CloseNights, 24), 60f, 260f);
            nightsPanel.gameObject.SetActive(false);
        }

        void OpenNights()
        {
            Ui.Clear(nightsList);
            NightDef selectedNight = Nights.Selected;
            foreach (NightDef night in Nights.All)
            {
                NightDef captured = night;
                bool unlocked = Nights.IsUnlocked(night.Number);
                bool current = night.Number == selectedNight.Number;
                string label = "<b>Ночь " + night.Number + ". " + night.Title + "</b>" + (current ? "   <color=#ff8a80>• выбрана</color>" : "") +
                               "\n<size=18><color=#ffffffaa>" + (unlocked ? night.Intro : "Закрыто — переживи ночь " + (night.Number - 1)) + "</color></size>";
                Button row = Ui.Size(Ui.Button("Night " + night.Number, nightsList, label, () => PickNight(captured), 24,
                    current ? Ui.PrimaryButton : unlocked ? NightColor : LockedColor), 104f);
                row.interactable = unlocked;
                Text text = row.GetComponentInChildren<Text>();
                text.alignment = TextAnchor.MiddleLeft;
                text.rectTransform.offsetMin = new Vector2(24f, text.rectTransform.offsetMin.y);
            }
            nightsPanel.gameObject.SetActive(true);
            nightsPanel.SetAsLastSibling();
        }

        void PickNight(NightDef night)
        {
            Nights.Select(night.Number);
            RefreshNight();
            CloseNights();
        }

        void CloseNights() => nightsPanel.gameObject.SetActive(false);

        /// <summary>Подписи пунктов и угла — по выбранной ночи.</summary>
        void RefreshNight()
        {
            NightDef night = Nights.Selected;
            SetSub(play, "Ночь " + night.Number.ToString("00") + "  ·  " + night.Title);
            int open = 0, total = 0;
            foreach (NightDef n in Nights.All)
            {
                total++;
                if (Nights.IsUnlocked(n.Number)) open++;
            }
            SetSub(nights, "открыто " + open + " из " + total);
            chapter.text = "●    " + Spaced("НОЧЬ " + night.Number.ToString("00")) + "    /    " + Spaced(night.Title.ToUpperInvariant());
        }

        void Update()
        {
            Drift();
            if (GameInput.KeyPressed(Key.Escape))
            {
                if (nightsPanel.gameObject.activeSelf) CloseNights();
                else settings.Back();
                return;
            }
            if (settings.IsOpen || nightsPanel.gameObject.activeSelf) return;
            if (GameInput.KeyPressed(Key.UpArrow)) Select(selected - 1);
            if (GameInput.KeyPressed(Key.DownArrow)) Select(selected + 1);
            if (GameInput.KeyPressed(Key.Enter) || GameInput.KeyPressed(Key.NumpadEnter))
            {
                items[selected].Run();
                return;
            }
            foreach (Item item in items)
            {
                if (item.Hotkey == Key.None || !GameInput.KeyPressed(item.Hotkey)) continue;
                Select(items.IndexOf(item));
                item.Run();
                return;
            }
        }

        void StartNight()
        {
            if (starting) return;
            starting = true;
            GameFlow.StartNight();
        }

        /// <summary>Строка про ИИ: включён ли он и отвечает ли модель на сервере.</summary>
        void RefreshStatus()
        {
            footer.text = "v" + Application.version + " · сервер " + BackendClient.ServerUrl;
            PlayerInfo player = BackendClient.Offline ? null : BackendClient.Player;
            accountLine.text = player != null && !string.IsNullOrEmpty(player.username)
                ? "Аккаунт: <b>" + player.username + "</b> · сменить — «Настройки → Аккаунт»"
                : "Без сервера: ночи не сохраняются. Войти — «Настройки → Аккаунт».";
            if (!BackendClient.AiEnabled)
            {
                aiLine.text = "ИИ выключен: сообщения — заготовленные реплики. Включить — «Настройки → ИИ и сервер».";
                return;
            }
            if (BackendClient.Mode == BackendClient.ReplyMode.Local)
            {
                aiLine.text = LocalLlm.Available ? "Локальная модель · загрузится при начале ночи."
                    : "Файлы локальной модели не найдены. Используются готовые реплики.";
                return;
            }
            if (BackendClient.Offline)
            {
                aiLine.text = "Игра без сервера · вместо удалённой модели используются готовые реплики.";
                return;
            }
            aiLine.text = "Удалённая модель · проверяю соединение…";
            BackendClient.Instance.CheckModel((ok, message) =>
            {
                if (this == null || BackendClient.Mode != BackendClient.ReplyMode.Remote) return;
                aiLine.text = ok ? "ИИ включён · " + message
                    : "ИИ включён, но сервер или модель недоступны (" + message + ") — пока будут заготовленные реплики.";
            });
        }
    }
}
