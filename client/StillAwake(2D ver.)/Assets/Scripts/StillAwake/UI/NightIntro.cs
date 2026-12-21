using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace StillAwake
{
    /// <summary>
    /// Вступление перед ночью: тёмный экран с ночной комнатой на фоне, заголовок главы по центру,
    /// затем монолог по фразам внизу, как в визуальной новелле. Текст печатается по буквам: клик
    /// дочитывает фразу сразу, следующий клик показывает следующую. Кнопка «Пропустить» или Esc
    /// пропускают всё вступление.
    /// Фон: затемнённый кадр окна с медленным наездом, силуэт сталкера в окне (с каждой фразой
    /// заметнее и ближе), виньетка, «плёночное зерно» и редкие моргания света.
    /// </summary>
    public sealed class NightIntro : MonoBehaviour
    {
        const float CharsPerSecond = 55f;
        const float TitleFadeSeconds = 0.35f;
        const float LineFadeSeconds = 0.25f;
        const float FadeOutSeconds = 0.6f;
        /// <summary>Клики игнорируются сразу после показа: клик по «Играть» в меню не должен проскакивать.</summary>
        const float InputDelay = 0.25f;
        const float ZoomStart = 1.03f;
        const float ZoomEnd = 1.14f;
        const float ZoomPerSecond = 0.0025f;

        static readonly Color BandColor = new Color(0f, 0f, 0f, 0.72f);
        static readonly Color LineColor = new Color(1f, 0.96f, 0.9f);
        static readonly Color RoomTint = new Color(0.8f, 0.85f, 0.95f);

        public event Action Finished;

        CanvasGroup group, titleGroup, bandGroup;
        Text titleText, lineText, arrow;
        RectTransform skipRect, artHolder;
        Image art, stalker, dim, grain;
        Sprite[] noise;
        StalkerSpot[] stalkerSpots;
        float zoom = ZoomStart;
        float nextFlicker, flickerLeft, grainTimer;
        int noiseFrame;
        string title = "";
        string[] lines = new string[0];
        /// <summary>-1 — заголовок главы, 0..lines.Length-1 — фразы монолога.</summary>
        int index = -1;
        float typed, elementFade, elapsed;
        float fadeOut = -1f;
        bool finished;

        public static NightIntro Create(RectTransform canvas)
        {
            Image background = Ui.Image("Night intro", canvas, Color.black, null, raycast: true);
            Ui.Stretch(background.rectTransform);
            var intro = background.gameObject.AddComponent<NightIntro>();
            intro.group = background.gameObject.AddComponent<CanvasGroup>();
            intro.BuildBackground(background.transform);

            intro.titleText = Ui.Text("Title", background.transform, "", 60, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            Ui.Place(intro.titleText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(1600f, 220f));
            Outline(intro.titleText);
            intro.titleGroup = intro.titleText.gameObject.AddComponent<CanvasGroup>();

            Image band = Ui.Image("Band", background.transform, BandColor);
            Ui.Place(band.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(1560f, 200f));
            intro.bandGroup = band.gameObject.AddComponent<CanvasGroup>();
            intro.bandGroup.alpha = 0f;

            intro.lineText = Ui.Text("Text", band.transform, "", 28, LineColor, TextAnchor.MiddleLeft, FontStyle.Italic);
            Ui.Stretch(intro.lineText.rectTransform, 32f, 20f, 32f, 20f);
            Outline(intro.lineText);

            // Мигающая стрелка «продолжить», когда фраза дочитана.
            intro.arrow = Ui.Text("Arrow", band.transform, "▼", 22, LineColor);
            Ui.Place(intro.arrow.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-18f, 10f), new Vector2(36f, 28f));
            intro.arrow.gameObject.SetActive(false);

            Button skip = Ui.Button("Skip", background.transform, "Пропустить [Esc]", intro.Skip, 20);
            intro.skipRect = (RectTransform)skip.transform;
            Ui.Place(intro.skipRect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -20f), new Vector2(250f, 48f));

            intro.gameObject.SetActive(false);
            return intro;
        }

        /// <summary>Комната, силуэт в окне и плёночные эффекты под текстом. Нет арта — остаётся просто темнота.</summary>
        void BuildBackground(Transform parent)
        {
            artHolder = Ui.Stretch(Ui.Node("Room", parent));
            art = Ui.Image("Art", artHolder, RoomTint);
            var fitter = art.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            Sprite room = ArtLibrary.Load(ArtPaths.WindowDark);
            if (room != null)
            {
                art.sprite = room;
                fitter.aspectRatio = room.rect.width / room.rect.height;
                stalkerSpots = RoomContent.StalkerSpots(StalkerNode.Window, ViewId.Window);
                Sprite silhouette = ArtLibrary.Load(ArtPaths.Stalker);
                if (silhouette != null && stalkerSpots != null && stalkerSpots.Length > 0)
                {
                    stalker = Ui.Image("Stalker", art.transform, new Color(1f, 1f, 1f, 0f));
                    stalker.sprite = silhouette;
                }
            }

            dim = Ui.Image("Dim", parent, new Color(0f, 0f, 0f, 0.4f));
            Ui.Stretch(dim.rectTransform);
            Image vignette = Ui.Image("Vignette", parent, Color.white);
            vignette.sprite = vignetteArt = CreateVignette();
            Ui.Stretch(vignette.rectTransform);
            noise = new[] { CreateNoise(1), CreateNoise(2), CreateNoise(3) };
            grain = Ui.Image("Grain", parent, new Color(1f, 1f, 1f, 0.06f));
            grain.sprite = noise[0];
            grain.type = Image.Type.Tiled;
            Ui.Stretch(grain.rectTransform);
            nextFlicker = Random.Range(5f, 9f);
        }

        Sprite vignetteArt;

        void OnDestroy()
        {
            Release(vignetteArt);
            if (noise != null) foreach (var sprite in noise) Release(sprite);
        }

        static void Release(Sprite sprite)
        {
            if (sprite == null) return;
            Destroy(sprite.texture);
            Destroy(sprite);
        }

        static void Outline(Text text)
        {
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
        }

        public void Play(string chapterTitle, string[] chapterLines)
        {
            title = chapterTitle ?? "";
            lines = chapterLines ?? new string[0];
            index = -1;
            typed = 0f;
            elementFade = 0f;
            elapsed = 0f;
            fadeOut = -1f;
            finished = false;
            zoom = ZoomStart;
            nextFlicker = Random.Range(5f, 9f);
            flickerLeft = 0f;
            titleText.text = "";
            lineText.text = "";
            titleText.gameObject.SetActive(true);
            titleGroup.alpha = 0f;
            bandGroup.alpha = 0f;
            group.alpha = 1f;
            gameObject.SetActive(true);
            Sfx.StartWhiteNoise();
        }

        // Вступление закончилось (экран погас) или сессию пересобрали — шум за ним не тянется.
        void OnDisable() => Sfx.StopWhiteNoise();

        /// <summary>Пропустить всё вступление: экран гаснет и ночь начинается.</summary>
        public void Skip()
        {
            if (fadeOut < 0f) fadeOut = FadeOutSeconds;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            elapsed += dt;
            UpdateBackground(dt);

            if (fadeOut >= 0f)
            {
                fadeOut -= dt;
                group.alpha = Mathf.Clamp01(fadeOut / FadeOutSeconds);
                if (fadeOut <= 0f && !finished)
                {
                    finished = true;
                    gameObject.SetActive(false);
                    Finished?.Invoke();
                    Destroy(gameObject);
                }
                return;
            }

            if (elapsed > InputDelay && GameInput.KeyPressed(Key.Escape))
            {
                Skip();
                return;
            }

            elementFade = Mathf.Min(1f, elementFade + dt / (index < 0 ? TitleFadeSeconds : LineFadeSeconds));
            if (index < 0) titleGroup.alpha = elementFade;
            else bandGroup.alpha = elementFade;

            string current = index < 0 ? title : lines[index];
            Text target = index < 0 ? titleText : lineText;
            bool advance = elapsed > InputDelay &&
                (ClickOutsideSkip() || GameInput.KeyPressed(Key.Space) || GameInput.KeyPressed(Key.Enter) || GameInput.KeyPressed(Key.NumpadEnter));

            if (typed < current.Length)
            {
                typed = Mathf.Min(current.Length, typed + CharsPerSecond * dt);
                if (advance) typed = current.Length;
                target.text = current.Substring(0, (int)typed);
                arrow.gameObject.SetActive(false);
                return;
            }

            target.text = current;
            arrow.gameObject.SetActive(index >= 0);
            if (index >= 0)
                arrow.color = new Color(LineColor.r, LineColor.g, LineColor.b, 0.35f + 0.35f * Mathf.Sin(Time.unscaledTime * 5f));
            if (advance) Next();
        }

        /// <summary>Наезд на окно, моргания света, зерно и силуэт: чем дальше монолог, тем он заметнее.</summary>
        void UpdateBackground(float dt)
        {
            zoom = Mathf.Min(ZoomEnd, zoom + dt * ZoomPerSecond);
            artHolder.localScale = new Vector3(zoom, zoom, 1f);
            // Центр окна (1350, 770) в кадре 3000×2000 остаётся на месте при наезде.
            Vector2 size = art.rectTransform.rect.size;
            artHolder.anchoredPosition = new Vector2(0.05f * size.x * (zoom - 1f), -0.115f * size.y * (zoom - 1f));

            nextFlicker -= dt;
            if (nextFlicker <= 0f)
            {
                flickerLeft = 0.3f;
                nextFlicker = Random.Range(7f, 16f);
            }
            float brightness = 1f;
            if (flickerLeft > 0f)
            {
                flickerLeft -= dt;
                brightness = Mathf.FloorToInt(flickerLeft * 30f) % 2 == 0 ? 0.25f : 0.9f;
            }
            art.color = new Color(RoomTint.r * brightness, RoomTint.g * brightness, RoomTint.b * brightness, 1f);
            dim.color = new Color(0f, 0f, 0f, 0.4f + 0.05f * Mathf.Sin(Time.unscaledTime * 0.6f));

            grainTimer -= dt;
            if (grainTimer <= 0f)
            {
                grainTimer = 0.09f;
                noiseFrame = (noiseFrame + 1) % noise.Length;
                grain.sprite = noise[noiseFrame];
            }

            if (stalker == null) return;
            float t = index < 0 || lines.Length < 2 ? 0f : Mathf.Clamp01((float)index / (lines.Length - 1));
            StalkerSpot from = stalkerSpots[0];
            StalkerSpot to = stalkerSpots[stalkerSpots.Length - 1];
            float cx = Mathf.Lerp(from.Area.X + from.Area.W / 2f, to.Area.X + to.Area.W / 2f, t);
            float cy = Mathf.Lerp(from.Area.Y + from.Area.H / 2f, to.Area.Y + to.Area.H / 2f, t);
            float w = Mathf.Lerp(from.Area.W, to.Area.W, t) * (1f + 0.3f * t);
            float h = Mathf.Lerp(from.Area.H, to.Area.H, t) * (1f + 0.3f * t);
            Ui.AnchorsPx(stalker.rectTransform, new PxRect(cx - w / 2f, cy - h / 2f, w, h), FrameSpace.WidthPx, FrameSpace.HeightPx);
            float alpha = index < 0 ? 0f : 0.12f + 0.65f * t + 0.06f * Mathf.Sin(Time.unscaledTime * 0.9f);
            stalker.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
        }

        /// <summary>Клик где угодно, кроме кнопки «Пропустить» — её нажатие обрабатывает сама кнопка.</summary>
        bool ClickOutsideSkip() =>
            GameInput.ClickPressed &&
            !RectTransformUtility.RectangleContainsScreenPoint(skipRect, GameInput.PointerPosition);

        void Next()
        {
            if (index >= lines.Length - 1)
            {
                Skip();
                return;
            }
            if (index < 0) titleText.gameObject.SetActive(false);
            index++;
            typed = 0f;
            elementFade = 0f;
            lineText.text = "";
            arrow.gameObject.SetActive(false);
        }

        /// <summary>Тёмные края кадра: прозрачный центр, чёрные углы.</summary>
        static Sprite CreateVignette()
        {
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "IntroVignette", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                byte a = (byte)(Mathf.Pow(Mathf.Clamp01((d - 0.45f) / 0.55f), 1.6f) * 255f);
                pixels[y * size + x] = new Color32(0, 0, 0, a);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        /// <summary>Кадр «плёночного зерна»: серый шум, тайлится по экрану и меняется каждые доли секунды.</summary>
        static Sprite CreateNoise(int seed)
        {
            const int size = 128;
            var random = new System.Random(seed);
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "IntroGrain", wrapMode = TextureWrapMode.Repeat };
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                byte v = (byte)random.Next(256);
                pixels[i] = new Color32(v, v, v, 255);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}
