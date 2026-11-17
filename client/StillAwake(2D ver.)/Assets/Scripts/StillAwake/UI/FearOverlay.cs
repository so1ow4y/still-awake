using UnityEngine;
using UnityEngine.UI;

namespace StillAwake
{
    /// <summary>
    /// Экран «портится», когда сталкер рядом — за дверью или в комнате (на улице и у окна экран чистый):
    /// по краям темнеет с лёгким бордовым оттенком, и с краёв к центру проступают сосуды, как на глазном дне
    /// (ветвятся и сужаются, тёмный контур и светлая середина). Сосуды живые: вздрагивают и наливаются на каждом
    /// ударе сердца — ровно со звуком (Sfx.HeartPulse), а пока он рядом, с каждым ударом прорастают дальше
    /// к центру (три стадии: стволы у краёв, ветки, тонкие кончики и капилляры). Центр экрана остаётся чистым,
    /// чтобы играть не мешало. В конце посещения (PlayScare) — серия вспышек: экран темнеет,
    /// посередине большая чёрная каракуля, каждый раз другая, под зловещий звук.
    /// Всё рисуется кодом. Художник может заменить виньетку и сосуды картинкой 1920×1080 с прозрачностью:
    /// Assets/Art/Resources/Overlays/fear_vignette.png, fear_veins.png.
    /// Уровень страха 0–1 задаёт NightController (Hud.SetFear).
    /// </summary>
    public sealed class FearOverlay : MonoBehaviour
    {
        const string VignetteArt = "Overlays/fear_vignette";
        const string VeinsArt = "Overlays/fear_veins";
        const int ScribbleVariants = 6;

        const float RiseSpeed = 0.35f;   // как быстро страх нарастает (единиц в секунду)
        const float FallSpeed = 0.2f;    // и как медленно отпускает
        const int VeinStages = 3;
        /// <summary>Скорость прорастания на ударе (пока пульс ≈ 1): стадия — примерно за десяток ударов.</summary>
        const float GrowRate = 0.6f;
        const float Shrink = 0.12f;      // как быстро сосуды уходят, когда он далеко (стадий в секунду)

        Image shade, vignette, dim, scribble;
        Image[] veins;
        RectTransform scribbleRect;
        float growth;                    // 0 — только стволы у краёв, 2 — проросли все стадии
        Sprite[] scribbles;
        Texture2D[] textures;
        float target, level;
        // Сцена в конце посещения: мигания каракули с паузами, последнее — долгое и гаснет плавно.
        static readonly float[] ScareOn = { 0.35f, 0.25f, 0.45f, 0.3f, 1.1f };
        static readonly float[] ScareGap = { 0.14f, 0.1f, 0.16f, 0.08f, 0f };
        const float ScareFade = 0.5f;
        bool scareActive, flashOn;
        int scareStep, variant = -1;
        float scareTimer;

        public static FearOverlay Create(RectTransform parent)
        {
            RectTransform root = Ui.Stretch(Ui.Node("Fear overlay", parent));
            var overlay = root.gameObject.AddComponent<FearOverlay>();
            overlay.Build(root);
            return overlay;
        }

        /// <summary>
        /// Показать сцену «конец визита»: 5 миганий с большой чёрной каракулей по центру, каждое — другая,
        /// последнее долгое. Играет зловещий звук. Повторный вызов во время сцены игнорируется.
        /// </summary>
        public void PlayScare()
        {
            if (scareActive) return;
            scareActive = true;
            scareStep = 0;
            Sfx.ScareDrone();
            ShowScareStep();
        }

        /// <summary>Целевой уровень страха 0–1; на экране нарастает плавно.</summary>
        public void SetTarget(float value) => target = Mathf.Clamp01(value);

        void Build(RectTransform root)
        {
            var created = new System.Collections.Generic.List<Texture2D>();
            Sprite Pick(string art, System.Func<Texture2D> make)
            {
                Sprite sprite = ArtLibrary.Load(art);
                if (sprite != null) return sprite;
                Texture2D texture = make();
                created.Add(texture);
                return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
            }

            // Не красная заливка, а лёгкое затемнение всего кадра — комната «тускнеет».
            shade = Layer("Shade", root, new Color(0.02f, 0f, 0.03f, 0f), null);
            vignette = Layer("Vignette", root, Color.white, Pick(VignetteArt, MakeVignette));
            // Свой рисунок сосудов — одна картинка без стадий; иначе три стадии кодом.
            Sprite art = ArtLibrary.Load(VeinsArt);
            Texture2D[] stages = art != null ? null : MakeVeins(21);
            veins = new Image[art != null ? 1 : VeinStages];
            for (int i = 0; i < veins.Length; i++)
            {
                Sprite sprite = art;
                if (stages != null)
                {
                    created.Add(stages[i]);
                    sprite = Sprite.Create(stages[i], new Rect(0, 0, stages[i].width, stages[i].height), new Vector2(0.5f, 0.5f), 100f);
                }
                veins[i] = Layer("Veins " + i, root, Color.white, sprite);
            }

            dim = Layer("Flash dim", root, new Color(0f, 0f, 0f, 0f), null);

            scribbles = new Sprite[ScribbleVariants];
            for (int i = 0; i < ScribbleVariants; i++)
            {
                int seed = 100 + i * 7;
                scribbles[i] = Pick("", () => MakeScribble(seed));
            }
            scribble = Ui.Image("Scribble", root, Color.white, scribbles[0]);
            scribble.raycastTarget = false;
            scribbleRect = scribble.rectTransform;
            scribbleRect.anchorMin = scribbleRect.anchorMax = new Vector2(0.5f, 0.5f);
            scribbleRect.sizeDelta = new Vector2(1000f, 1000f);

            textures = created.ToArray();
            SetAll(0f, 0f, 0f, 0f, 0f);
        }

        static Image Layer(string name, RectTransform parent, Color color, Sprite sprite)
        {
            Image image = Ui.Image(name, parent, color, sprite);
            Ui.Stretch(image.rectTransform);
            image.raycastTarget = false;
            return image;
        }

        void OnDestroy()
        {
            if (textures == null) return;
            foreach (Texture2D texture in textures)
                if (texture != null) Destroy(texture);
        }

        void Update()
        {
            float speed = target > level ? RiseSpeed : FallSpeed;
            level = Mathf.MoveTowards(level, target, speed * Time.unscaledDeltaTime);
            UpdateScare(out float scribbleAlpha, out float dimAlpha);
            if (level <= 0.003f)
            {
                SetAll(0f, 0f, 0f, dimAlpha, scribbleAlpha);
                return;
            }

            float f = level;

            // Пульс — по звуку сердца (Sfx.HeartPulse); сердце не слышно — свой «тук-тук» 60 → 120 в минуту.
            float pulse = Sfx.HeartPulse;
            if (pulse < 0f)
            {
                float bpm = Mathf.Lerp(60f, 120f, f);
                float phase = Time.unscaledTime * bpm / 60f % 1f;
                pulse = Mathf.Max(Mathf.Exp(-phase * 10f), 0.6f * Mathf.Exp(-Mathf.Pow((phase - 0.25f) * 14f, 2f)));
            }

            // Мягко и без вспышек: за дверью (≈0.55) — лишь края и тонкие сосуды, в комнате (1) — сильнее.
            float shadeAlpha = f * f * 0.12f;
            float vignetteAlpha = Mathf.SmoothStep(0f, 1f, f * 1.4f) * (0.48f + 0.12f * pulse);
            float veinsT = Mathf.SmoothStep(0f, 1f, (f - 0.3f) / 0.7f);

            // Прорастание: каждый удар продвигает сосуды к центру. За дверью — до веток, в комнате — до кончиков.
            float cap = f < 0.8f ? 1f : VeinStages - 1;
            if (veinsT > 0.05f && growth < cap) growth = Mathf.Min(cap, growth + pulse * GrowRate * Time.unscaledDeltaTime);
            else if (growth > cap) growth = Mathf.Max(cap, growth - Shrink * Time.unscaledDeltaTime);
            if (veinsT <= 0.05f) growth = Mathf.Max(0f, growth - Shrink * Time.unscaledDeltaTime);

            // Проступают с краёв внутрь, на ударе чуть сжимаются к центру и наливаются цветом.
            float scale = Mathf.Lerp(1.22f, 1f, veinsT) * (1f + 0.014f * pulse * veinsT);
            Color flush = Color.Lerp(new Color(0.78f, 0.74f, 0.76f), Color.white, pulse);
            for (int i = 0; i < veins.Length; i++)
            {
                float stage = i == 0 ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(growth - (i - 1)));
                veins[i].rectTransform.localScale = new Vector3(scale, scale, 1f);
                flush.a = veins[i].color.a;
                veins[i].color = flush;
                Apply(veins[i], veinsT * stage * (0.55f + 0.3f * pulse));
            }

            SetAll(shadeAlpha, vignetteAlpha, -1f, dimAlpha, scribbleAlpha);
        }

        void UpdateScare(out float scribbleAlpha, out float dimAlpha)
        {
            scribbleAlpha = dimAlpha = 0f;
            if (!scareActive) return;

            scareTimer -= Time.unscaledDeltaTime;
            bool last = scareStep == ScareOn.Length - 1;
            if (scareTimer <= 0f)
            {
                if (flashOn)
                {
                    flashOn = false;
                    if (last)
                    {
                        scareActive = false;
                        return;
                    }
                    scareTimer = ScareGap[scareStep];
                }
                else
                {
                    scareStep++;
                    ShowScareStep();
                }
            }
            if (!flashOn) return;

            // Последняя каракуля держится и плавно гаснет, остальные — резкие мигания.
            float fade = last ? Mathf.Clamp01(scareTimer / ScareFade) : 1f;
            scribbleAlpha = 0.97f * fade;
            dimAlpha = 0.6f * fade;
        }

        void ShowScareStep()
        {
            flashOn = true;
            scareTimer = ScareOn[scareStep];

            // Каждое мигание — другая каракуля, по-другому повёрнутая и сдвинутая.
            int next;
            do next = Random.Range(0, ScribbleVariants);
            while (next == variant && ScribbleVariants > 1);
            variant = next;
            scribble.sprite = scribbles[variant];
            scribbleRect.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-20f, 20f));
            float size = Random.Range(0.85f, 1.3f);
            scribbleRect.localScale = new Vector3(size * (Random.value < 0.5f ? -1f : 1f), size, 1f);
            scribbleRect.anchoredPosition = new Vector2(Random.Range(-60f, 60f), Random.Range(-40f, 40f));

            Sfx.ScareFlash(variant, scareStep == ScareOn.Length - 1 ? 1f : 0.75f);
        }

        /// <summary>veinsAlpha &lt; 0 — сосуды уже выставлены по стадиям в Update.</summary>
        void SetAll(float shadeAlpha, float vignetteAlpha, float veinsAlpha, float dimAlpha, float scribbleAlpha)
        {
            Apply(shade, shadeAlpha);
            Apply(vignette, vignetteAlpha);
            if (veinsAlpha >= 0f)
                foreach (Image image in veins) Apply(image, veinsAlpha);
            Apply(dim, dimAlpha);
            Apply(scribble, scribbleAlpha);
        }

        static void Apply(Image image, float alpha)
        {
            image.enabled = alpha > 0.002f;
            Color color = image.color;
            color.a = Mathf.Clamp01(alpha);
            image.color = color;
        }

        // ---------- Процедурные картинки ----------

        /// <summary>Тёмные края с бордовым оттенком; центр чистый.</summary>
        static Texture2D MakeVignette()
        {
            const int W = 128, H = 72;
            var alpha = new float[W * H];
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float nx = (x + 0.5f) / W * 2f - 1f, ny = (y + 0.5f) / H * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx * 0.85f + ny * ny);
                alpha[y * W + x] = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.35f, r));
            }
            return ToTexture(alpha, W, H, new Color32(28, 2, 8, 255));
        }

        // Цвета сосуда: тёмный контур и светлее середина, как на снимке глазного дна.
        static readonly Color VesselEdge = new Color(0.34f, 0.01f, 0.05f);
        static readonly Color VesselCore = new Color(0.72f, 0.09f, 0.11f);

        /// <summary>Где кончается стадия: путь от края экрана вдоль сосуда, в пикселях.</summary>
        static readonly float[] StageReach = { 150f, 270f };

        /// <summary>
        /// Сосуды глазного дна: стволы входят с краёв (чаще из углов) и ветвятся к центру — каждое деление тоньше,
        /// на концах тонкие извилистые капилляры. Центр экрана остаётся чистым. Три картинки-стадии: каждый
        /// пиксель попадает в ту, на каком расстоянии от края вдоль сосуда он нарисован, — показ следующей
        /// стадии продолжает уже видимые сосуды.
        /// </summary>
        static Texture2D[] MakeVeins(int seed)
        {
            const int W = 1280, H = 720;
            var px = new float[W * H * 4];
            stageOf = new byte[W * H];
            for (int i = 0; i < stageOf.Length; i++) stageOf[i] = 255;
            var rng = new System.Random(seed);
            var center = new Vector2(W / 2f, H / 2f);
            for (int k = 0; k < 16; k++)
            {
                Vector2 p;
                if (k < 8)
                {
                    // Углы: по два ствола из каждого.
                    p = new Vector2(k % 2 == 0 ? R(rng, -20f, 90f) : R(rng, W - 90f, W + 20f), (k / 2) % 2 == 0 ? R(rng, -20f, 90f) : R(rng, H - 90f, H + 20f));
                }
                else
                {
                    switch (rng.Next(4))
                    {
                        case 0: p = new Vector2(R(rng, 0f, W), -10f); break;
                        case 1: p = new Vector2(R(rng, 0f, W), H + 10f); break;
                        case 2: p = new Vector2(-10f, R(rng, 0f, H)); break;
                        default: p = new Vector2(W + 10f, R(rng, 0f, H)); break;
                    }
                }
                Vector2 toCenter = center - p;
                float angle = Mathf.Atan2(toCenter.y, toCenter.x) + R(rng, -0.55f, 0.55f);
                Vessel(px, W, H, p, angle, R(rng, 240f, 380f), R(rng, 6f, 9f), 5, 0f, rng);
            }
            // Центр чистый: сосуды гаснут к середине.
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float nx = (x + 0.5f) / W * 2f - 1f, ny = (y + 0.5f) / H * 2f - 1f;
                px[(y * W + x) * 4 + 3] *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.95f, Mathf.Sqrt(nx * nx + ny * ny)));
            }
            var result = new Texture2D[VeinStages];
            for (int s = 0; s < VeinStages; s++) result[s] = ToTextureRgba(px, W, H, stageOf, s);
            stageOf = null;
            return result;
        }

        /// <summary>Стадия каждого пикселя, пока рисуются сосуды (самая ранняя из задевших его).</summary>
        static byte[] stageOf;
        static byte currentStage;

        static byte StageAt(float reach) => (byte)(reach < StageReach[0] ? 0 : reach < StageReach[1] ? 1 : 2);

        static void Vessel(float[] px, int w, int h, Vector2 pos, float angle, float length, float width, int depth, float reach, System.Random rng)
        {
            int steps = Mathf.Max(4, (int)(length / 1.5f));
            // Плавный изгиб без петель: изгиб затухает, а ветку тянет к её исходному направлению.
            float heading = angle, bend = 0f;
            float nextSplit = R(rng, 0.25f, 0.45f);
            for (int i = 0; i < steps; i++)
            {
                float t = i / (float)steps;
                bend = bend * 0.92f + R(rng, -0.006f, 0.006f);
                angle += bend + (heading - angle) * 0.015f + R(rng, -0.03f, 0.03f);
                pos += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 1.5f;
                reach += 1.5f;
                currentStage = StageAt(reach);
                float wi = width * (1f - 0.55f * t);
                StampColor(px, w, h, pos.x, pos.y, wi * 0.5f + 0.6f, VesselEdge, 0.9f);
                if (wi > 2.2f) StampColor(px, w, h, pos.x, pos.y, wi * 0.22f, VesselCore, 0.85f);

                if (depth > 0 && t >= nextSplit)
                {
                    // Деление: два потомка расходятся в стороны, оба тоньше родителя.
                    nextSplit = t + R(rng, 0.2f, 0.4f);
                    float spread = R(rng, 0.35f, 0.75f);
                    float rest = (steps - i) * 1.5f;
                    Vessel(px, w, h, pos, angle + spread, rest * R(rng, 0.55f, 0.85f), wi * R(rng, 0.6f, 0.8f), depth - 1, reach, rng);
                    currentStage = StageAt(reach);
                    angle -= spread * R(rng, 0.3f, 0.6f);
                    width *= 0.85f;
                }
            }
            // Капилляр на конце — тонкий и извилистый; появляется с последней стадией.
            if (depth <= 1)
            {
                currentStage = VeinStages - 1;
                Vector2 q = pos;
                float a = angle + R(rng, -0.8f, 0.8f);
                int n = (int)R(rng, 15f, 35f);
                for (int i = 0; i < n; i++)
                {
                    a += R(rng, -0.25f, 0.25f);
                    q += new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 1.4f;
                    StampColor(px, w, h, q.x, q.y, 0.8f, VesselEdge, 0.4f * (1f - i / (float)n));
                }
            }
        }

        /// <summary>Мягкий круг цветом поверх уже нарисованного (обычное наложение «поверх»).</summary>
        static void StampColor(float[] px, int w, int h, float x, float y, float radius, Color color, float strength)
        {
            int x0 = Mathf.Max(0, (int)(x - radius - 1f)), x1 = Mathf.Min(w - 1, (int)(x + radius + 1f));
            int y0 = Mathf.Max(0, (int)(y - radius - 1f)), y1 = Mathf.Min(h - 1, (int)(y + radius + 1f));
            for (int py = y0; py <= y1; py++)
            for (int pxl = x0; pxl <= x1; pxl++)
            {
                float d = Mathf.Sqrt((pxl + 0.5f - x) * (pxl + 0.5f - x) + (py + 0.5f - y) * (py + 0.5f - y));
                float v = Mathf.Clamp01(radius + 0.5f - d) * strength;
                if (v <= 0f) continue;
                int cell = py * w + pxl;
                if (stageOf != null && currentStage < stageOf[cell]) stageOf[cell] = currentStage;
                int i = cell * 4;
                float a = px[i + 3];
                float outA = v + a * (1f - v);
                for (int c = 0; c < 3; c++) px[i + c] = (color[c] * v + px[i + c] * a * (1f - v)) / outA;
                px[i + 3] = outA;
            }
        }

        /// <summary>
        /// Большая чёрная каракуля: клубок хаотичных линий вокруг тёмного пятна, рваные лучи и подтёки.
        /// Шесть вариантов с разным зерном — при каждом мигании показывается другой.
        /// </summary>
        static Texture2D MakeScribble(int seed)
        {
            const int S = 512;
            var alpha = new float[S * S];
            var rng = new System.Random(seed);
            var center = new Vector2(S / 2f, S / 2f);

            for (int k = 0; k < 3; k++)
                Stamp(alpha, S, S, center.x + R(rng, -40f, 40f), center.y + R(rng, -40f, 40f), R(rng, 18f, 40f), 0.95f);

            for (int k = 0; k < 3; k++)
                Tangle(alpha, S, S, center + new Vector2(R(rng, -30f, 30f), R(rng, -30f, 30f)), R(rng, 130f, 205f), rng, 2600, 4.2f, R(rng, 2.2f, 3.2f));

            for (int k = 0; k < 14; k++)
            {
                Vector2 p = center;
                float angle = R(rng, 0f, Mathf.PI * 2f);
                int steps = (int)R(rng, 40f, 90f);
                for (int i = 0; i < steps; i++)
                {
                    angle += R(rng, -0.3f, 0.3f);
                    p += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 3f;
                    Stamp(alpha, S, S, p.x, p.y, 1.5f, 0.95f);
                }
            }

            for (int k = 0; k < 4; k++)
            {
                float x = center.x + R(rng, -110f, 110f);
                float y = center.y - R(rng, 70f, 150f);
                int length = (int)R(rng, 40f, 110f);
                for (int i = 0; i < length; i++) Stamp(alpha, S, S, x + R(rng, -0.4f, 0.4f), y - i, 1.6f, 0.95f);
                Stamp(alpha, S, S, x, y - length, 4f, 0.95f);
            }

            // Мягкий край, чтобы картинка не обрезалась по квадрату.
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float r = Vector2.Distance(new Vector2(x, y), center) / (S / 2f);
                alpha[y * S + x] *= 1f - Mathf.SmoothStep(0.85f, 1f, r);
            }
            return ToTexture(alpha, S, S, new Color32(4, 3, 5, 255));
        }

        static void Tangle(float[] alpha, int w, int h, Vector2 center, float radius, System.Random rng, int steps, float stepLength, float stampRadius)
        {
            Vector2 p = center;
            float angle = R(rng, 0f, Mathf.PI * 2f);
            for (int i = 0; i < steps; i++)
            {
                Vector2 toCenter = center - p;
                if (toCenter.magnitude > radius) angle = Mathf.Atan2(toCenter.y, toCenter.x) + R(rng, -0.8f, 0.8f);
                else angle += R(rng, -0.7f, 0.7f);
                p += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * stepLength;
                Stamp(alpha, w, h, p.x, p.y, stampRadius, 0.95f);
            }
        }

        static void Stamp(float[] alpha, int w, int h, float x, float y, float radius, float strength)
        {
            int x0 = Mathf.Max(0, (int)(x - radius - 1f)), x1 = Mathf.Min(w - 1, (int)(x + radius + 1f));
            int y0 = Mathf.Max(0, (int)(y - radius - 1f)), y1 = Mathf.Min(h - 1, (int)(y + radius + 1f));
            for (int py = y0; py <= y1; py++)
            for (int px = x0; px <= x1; px++)
            {
                float d = Mathf.Sqrt((px + 0.5f - x) * (px + 0.5f - x) + (py + 0.5f - y) * (py + 0.5f - y));
                float v = Mathf.Clamp01(radius + 0.5f - d) * strength;
                int i = py * w + px;
                if (v > alpha[i]) alpha[i] = v;
            }
        }

        static float R(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

        /// <summary>Пиксели одной стадии сосудов (stage), остальные прозрачные.</summary>
        static Texture2D ToTextureRgba(float[] px, int w, int h, byte[] stages, int stage)
        {
            var pixels = new Color32[w * h];
            for (int i = 0; i < pixels.Length; i++)
            {
                float a = stages[i] == stage ? Mathf.Clamp01(px[i * 4 + 3]) : 0f;
                pixels[i] = new Color(px[i * 4], px[i * 4 + 1], px[i * 4 + 2], a);
            }
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        static Texture2D ToTexture(float[] alpha, int w, int h, Color32 color)
        {
            var pixels = new Color32[w * h];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(color.r, color.g, color.b, (byte)(Mathf.Clamp01(alpha[i]) * 255f));
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }
    }
}
