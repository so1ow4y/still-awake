using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace StillAwake
{
    /// <summary>
    /// Финал ночи: пережила до рассвета или поймали. У концовки может быть сцена — одна или несколько картинок
    /// (Art/Resources/Endings): каждая на весь экран с медленным наездом камеры, следующая сменяет предыдущую
    /// наплывом, потом картинка темнеет и проявляются заголовок, текст и кнопки. Любая клавиша или клик
    /// во время сцены — сразу к тексту. Картинки нет — сразу текст на цветном фоне, как раньше.
    /// </summary>
    public sealed class EndScreen : MonoBehaviour
    {
        static readonly Color WinColor = new Color(0.08f, 0.1f, 0.16f, 0.94f);
        static readonly Color LoseColor = new Color(0.25f, 0.02f, 0.02f, 0.94f);

        /// <summary>Сколько держится каждая картинка сцены и сколько длится наплыв следующей.</summary>
        const float FrameSeconds = 3.2f;
        const float CrossFade = 0.9f;
        const float TextFade = 0.8f;
        /// <summary>Насколько темнеет картинка под текстом.</summary>
        const float DimUnderText = 0.62f;

        public bool IsShown => gameObject.activeSelf;

        public event Action RestartClicked;
        public event Action MenuClicked;
        public event Action NextClicked;

        Image background, dim;
        Image[] art;
        CanvasGroup content;
        Text title, body;
        Button next;

        Sprite[] frames = new Sprite[0];
        float elapsed;
        bool textShown;

        public static EndScreen Create(RectTransform canvas, bool hasMenu)
        {
            Image background = Ui.Image("End screen", canvas, WinColor, null, raycast: true);
            Ui.Stretch(background.rectTransform);

            var screen = background.gameObject.AddComponent<EndScreen>();
            screen.background = background;

            // Две картинки — для наплыва одной сцены в другую. Обе закрывают экран целиком (лишнее обрезается).
            screen.art = new Image[2];
            for (int i = 0; i < 2; i++)
            {
                RectTransform holder = Ui.Stretch(Ui.Node("Scene " + i, background.transform));
                screen.art[i] = Ui.Image("Art", holder, Color.white);
                screen.art[i].gameObject.AddComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                holder.gameObject.SetActive(false);
            }
            screen.dim = Ui.Image("Dim", background.transform, new Color(0f, 0f, 0f, 0f));
            Ui.Stretch(screen.dim.rectTransform);

            RectTransform content = Ui.Stretch(Ui.Node("Content", background.transform));
            screen.content = content.gameObject.AddComponent<CanvasGroup>();

            screen.title = Ui.Text("Title", content, "", 64, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            Ui.Place(screen.title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 290f), new Vector2(1400f, 100f));
            Outline(screen.title);

            // Концовки — несколько абзацев: место под текст между заголовком и кнопками.
            screen.body = Ui.Text("Body", content, "", 25, new Color(1f, 1f, 1f, 0.88f));
            Ui.Place(screen.body.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(1300f, 420f));
            Outline(screen.body);

            float restartX = hasMenu ? -180f : 0f;
            Button restart = Ui.Button("Restart", content, "Ещё раз [R]", () => screen.RestartClicked?.Invoke(), 28);
            Ui.Place((RectTransform)restart.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(restartX, -290f), new Vector2(320f, 72f));

            if (hasMenu)
            {
                Button menu = Ui.Button("Menu", content, "В меню [Esc]", () => screen.MenuClicked?.Invoke(), 28);
                Ui.Place((RectTransform)menu.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(180f, -290f), new Vector2(320f, 72f));
            }

            // «Следующая ночь» — над остальными кнопками, только когда она открыта.
            screen.next = Ui.Button("Next night", content, "Следующая ночь [N]", () => screen.NextClicked?.Invoke(), 28, Ui.PrimaryButton);
            Ui.Place((RectTransform)screen.next.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -200f), new Vector2(400f, 72f));
            screen.next.gameObject.SetActive(false);

            screen.gameObject.SetActive(false);
            return screen;
        }

        static void Outline(Text text)
        {
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
        }

        public bool NextVisible => next.gameObject.activeSelf;

        /// <summary>Пока идёт сцена, кнопки не нажимаются: R, Esc и N концовки лучше не ловить до текста.</summary>
        public bool TextShown => textShown;

        /// <summary>scene — картинки сцены по порядку (пути в Resources); нет файлов — сразу текст.</summary>
        public void Show(string titleText, string bodyText, bool survived, bool canGoNext = false, params string[] scene)
        {
            next.gameObject.SetActive(canGoNext);
            background.color = survived ? WinColor : LoseColor;
            title.text = titleText;
            body.text = bodyText;

            var loaded = new System.Collections.Generic.List<Sprite>();
            if (scene != null)
                foreach (string path in scene)
                {
                    Sprite sprite = ArtLibrary.Load(path);
                    if (sprite != null) loaded.Add(sprite);
                }
            frames = loaded.ToArray();
            if (frames.Length > 0) background.color = Color.black;
            for (int i = 0; i < art.Length; i++) art[i].transform.parent.gameObject.SetActive(false);

            elapsed = 0f;
            textShown = frames.Length == 0;
            SetContent(textShown ? 1f : 0f);
            dim.color = new Color(0f, 0f, 0f, 0f);
            gameObject.SetActive(true);
            Update();
        }

        void Update()
        {
            if (frames.Length == 0) return;
            elapsed += Time.unscaledDeltaTime;
            float sceneEnd = FrameSeconds * frames.Length;

            // Сцену можно пропустить — сразу к тексту.
            if (!textShown && elapsed > 0.3f && (GameInput.ClickPressed || (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame)))
                elapsed = Mathf.Max(elapsed, sceneEnd);

            int current = Mathf.Min(frames.Length - 1, (int)(elapsed / FrameSeconds));
            float local = elapsed - current * FrameSeconds;
            ShowFrame(0, current, 1f, elapsed);
            // Наплыв следующей картинки в конце текущей.
            bool fading = current + 1 < frames.Length && local > FrameSeconds - CrossFade;
            if (fading) ShowFrame(1, current + 1, (local - (FrameSeconds - CrossFade)) / CrossFade, elapsed);
            else art[1].transform.parent.gameObject.SetActive(false);

            float text = Mathf.Clamp01((elapsed - sceneEnd) / TextFade);
            dim.color = new Color(0f, 0f, 0f, DimUnderText * Mathf.SmoothStep(0f, 1f, text));
            SetContent(text);
            textShown = text >= 1f;
        }

        /// <summary>Картинка index сцены в слое layer: прозрачность и медленный наезд камеры.</summary>
        void ShowFrame(int layer, int index, float alpha, float time)
        {
            Image image = art[layer];
            if (image.sprite != frames[index])
            {
                image.sprite = frames[index];
                image.GetComponent<AspectRatioFitter>().aspectRatio = frames[index].rect.width / frames[index].rect.height;
            }
            RectTransform holder = (RectTransform)image.transform.parent;
            holder.gameObject.SetActive(true);
            float zoom = 1.02f + 0.05f * Mathf.Clamp01((time - index * FrameSeconds) / (FrameSeconds * 2.5f));
            holder.localScale = new Vector3(zoom, zoom, 1f);
            image.color = new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(alpha)));
        }

        void SetContent(float alpha)
        {
            content.alpha = alpha;
            content.interactable = content.blocksRaycasts = alpha >= 0.95f;
        }
    }
}
