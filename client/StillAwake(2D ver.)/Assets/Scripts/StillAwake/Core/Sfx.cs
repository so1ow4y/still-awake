using System.Collections.Generic;
using UnityEngine;

namespace StillAwake
{
    /// <summary>
    /// Процедурные звуки-заглушки, пока нет настоящих: шаги, поворот, щелчки, мигание лампы, телефон,
    /// стук в дверь и тихий гул комнаты. Настоящий звук — заменить клип в нужном методе.
    /// </summary>
    public static class Sfx
    {
        const int SampleRate = 44100;

        static AudioSource source, ambient, ringback, heart, breath, stalkerSteps, whiteNoise;
        /// <summary>Огибающая звука сердца: 100 значений на секунду клипа, 0–1.</summary>
        static float[] heartEnvelope;
        const int EnvelopeRate = 100;
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static readonly HashSet<string> missingWarned = new HashSet<string>();

        public static void Init(AudioSource audioSource)
        {
            source = audioSource;
            ambient = audioSource.gameObject.AddComponent<AudioSource>();
            ambient.loop = true;
            ambient.volume = 0.35f;
            ringback = audioSource.gameObject.AddComponent<AudioSource>();
            ringback.loop = true;
            ringback.volume = 0.5f;
            heart = audioSource.gameObject.AddComponent<AudioSource>();
            heart.loop = true;
            heart.volume = 0f;
            breath = audioSource.gameObject.AddComponent<AudioSource>();
            breath.loop = true;
            breath.volume = 0f;
            stalkerSteps = audioSource.gameObject.AddComponent<AudioSource>();
            stalkerSteps.loop = true;
            stalkerSteps.volume = 0.9f;
            whiteNoise = audioSource.gameObject.AddComponent<AudioSource>();
            whiteNoise.loop = true;
            whiteNoise.volume = 0.2f;
        }

        /// <summary>
        /// Сердце героини: tension 0–1 — громкость и частота (≈55 → 130 ударов в минуту). holdingBreath —
        /// он в комнате, а она в укрытии: слышно сдавленное дыхание.
        /// </summary>
        public static void SetHeartbeat(float tension, bool holdingBreath)
        {
            if (heart == null) return;
            if (heart.clip == null)
            {
                heart.clip = Get("heartbeat", Heartbeat);
                heartEnvelope = Envelope(heart.clip);
                breath.clip = Get("breath", Breathing);
            }
            float volume = Mathf.Clamp01((tension - 0.08f) * 1.4f) * 0.9f;
            heart.volume = volume;
            heart.pitch = Mathf.Lerp(0.92f, 2.2f, tension);
            if (volume > 0f && !heart.isPlaying) heart.Play();
            else if (volume <= 0f && heart.isPlaying) heart.Stop();

            float breathVolume = holdingBreath ? 0.5f : 0f;
            breath.volume = Mathf.MoveTowards(breath.volume, breathVolume, Time.deltaTime * 0.5f);
            if (breath.volume > 0f && !breath.isPlaying) breath.Play();
            else if (breath.volume <= 0f && breath.isPlaying) breath.Stop();
        }

        /// <summary>
        /// Сила удара сердца прямо сейчас (0–1) — по самому звуку, поэтому экран вздрагивает ровно с ним.
        /// -1 — сердце сейчас не слышно.
        /// </summary>
        public static float HeartPulse
        {
            get
            {
                if (heart == null || !heart.isPlaying || heart.volume <= 0f || heartEnvelope == null || heartEnvelope.Length == 0) return -1f;
                int i = (int)(heart.time * EnvelopeRate);
                return heartEnvelope[Mathf.Clamp(i, 0, heartEnvelope.Length - 1)];
            }
        }

        /// <summary>Громкость клипа по кусочкам 10 мс: резкий подъём на ударе и плавный спад.</summary>
        static float[] Envelope(AudioClip clip)
        {
            if (clip == null || clip.samples == 0) return null;
            var data = new float[clip.samples * clip.channels];
            if (!clip.GetData(data, 0)) return null;
            int block = Mathf.Max(1, clip.frequency / EnvelopeRate) * clip.channels;
            var envelope = new float[(data.Length + block - 1) / block];
            float peak = 0f;
            for (int b = 0; b < envelope.Length; b++)
            {
                float max = 0f;
                for (int i = b * block; i < Mathf.Min(data.Length, (b + 1) * block); i++) max = Mathf.Max(max, Mathf.Abs(data[i]));
                envelope[b] = max;
                peak = Mathf.Max(peak, max);
            }
            float hold = 0f;
            for (int b = 0; b < envelope.Length; b++)
            {
                hold = Mathf.Max(envelope[b], hold * 0.82f);
                envelope[b] = peak > 0f ? hold / peak : 0f;
            }
            return envelope;
        }

        public static void Notification() => Play(Get("notification", () => Tones(new[] { 880f, 1320f }, 0.09f, 0.35f)));

        /// <summary>Телефон жужжит на вибрации: два коротких импульса.</summary>
        public static void Vibrate() => Play(Get("vibrate", Vibration), 0.8f);

        // --- Настоящие звуки: файлы в Assets/Audio/Resources (имя без расширения). Нет файла — играет заглушка. ---

        /// <summary>Шторы: шорох ткани. Вызывается и когда задёргивают, и когда раздвигают.</summary>
        public static void CurtainRustle() => PlayFile("curtain_rustle", 0.8f, Turn);

        /// <summary>Замок двери: поворот ключа.</summary>
        public static void DoorLock() => PlayFile("door_lock", 0.9f, Switch);

        /// <summary>Фонарик: щелчок кнопки.</summary>
        public static void Flashlight() => PlayFile("flashlight", 0.8f, Switch);

        /// <summary>Разбитое зеркало или стекло.</summary>
        public static void MirrorBreak() => PlayFile("mirror_break", 1f, Knock);

        /// <summary>Кровать: залезть под неё или вылезти.</summary>
        public static void BedHide() => PlayFile("bed", 0.8f, Turn);

        /// <summary>Шкаф: открыть дверцу и спрятаться или выйти.</summary>
        public static void WardrobeHide() => PlayFile("wardrobe_open_shelter-", 0.9f, Turn);

        /// <summary>Выключатель света в комнате.</summary>
        public static void LightSwitch() => PlayFile("light", 0.9f, Switch);

        /// <summary>Книга: перелистнули страницы.</summary>
        public static void Book() => PlayFile("book", 0.9f, Pickup);

        /// <summary>Шаги Неизвестного по комнате: запись зациклена и идёт, пока он в комнате.</summary>
        public static void StartStalkerSteps()
        {
            if (stalkerSteps == null) return;
            AudioClip clip = LoadFile("stalker_walking_in_room");
            if (clip == null) { Footsteps(); return; }
            if (stalkerSteps.isPlaying && stalkerSteps.clip == clip) return;
            stalkerSteps.clip = clip;
            stalkerSteps.Play();
        }

        public static void StopStalkerSteps()
        {
            if (stalkerSteps != null && stalkerSteps.isPlaying) stalkerSteps.Stop();
        }

        /// <summary>Ящик стола: открыли и закрыли.</summary>
        public static void Drawer() => PlayFile("desk-drawer-wooden-opened-closed", 0.9f, Pickup);

        /// <summary>Звук укрытия: под кроватью, в шкафу, за шторой.</summary>
        public static void Hiding(HideSpot spot)
        {
            if (spot == HideSpot.UnderBed) BedHide();
            else if (spot == HideSpot.Wardrobe) WardrobeHide();
            else if (spot == HideSpot.BehindCurtains) CurtainRustle();
        }

        /// <summary>Стол скрежещет по полу.</summary>
        public static void TableScreech() => PlayFile("screech_of_the_table", 1f, Knock);

        /// <summary>
        /// Удар на каждое мигание каракули: низкий диссонирующий гул с падающей нотой и скрежещущим ударом.
        /// Свой звук — scare_flash.wav (или .ogg) в Assets/Audio/Resources.
        /// </summary>
        public static void ScareFlash(int variant, float intensity)
        {
            float volume = Mathf.Lerp(0.5f, 1f, Mathf.Clamp01(intensity));
            int v = Mathf.Abs(variant) % 3;
            PlayFile("scare_flash", volume, () => Play(Get("scare" + v, () => ScareHit(v)), volume), quiet: true);
        }

        /// <summary>
        /// Зловещий фон всей сцены (≈3,4 с): нарастающий кластер низких нот с дрожью и шёпот шума.
        /// Свой звук — scare_drone.wav (или .ogg) в Assets/Audio/Resources.
        /// </summary>
        public static void ScareDrone() => PlayFile("scare_drone", 0.8f, () => Play(Get("scare_drone", ScareDroneClip), 0.8f), quiet: true);

        static void PlayFile(string name, float volume, System.Action fallback, bool quiet = false)
        {
            AudioClip clip = LoadFile(name, quiet);
            if (clip != null) Play(clip, volume);
            else fallback?.Invoke();
        }

        static AudioClip LoadFile(string name, bool quiet = false)
        {
            string key = "file:" + name;
            if (clips.TryGetValue(key, out AudioClip cached) && cached != null) return cached;
            AudioClip clip = Resources.Load<AudioClip>(name);
            if (clip == null)
            {
                if (!quiet && missingWarned.Add(name)) Debug.LogWarning("Sfx: нет файла Assets/Audio/Resources/" + name);
            }
            else clips[key] = clip;
            return clip;
        }

        public static void Knock() => Play(Get("knock", () => Thumps(3, 0.28f, 70f, 0.8f)));

        /// <summary>Несколько шагов — героиня подходит к объекту.</summary>
        public static void Footsteps() => Play(Get("steps", () => Thumps(3, 0.26f, 55f, 0.35f, noise: 0.6f)), 0.9f);

        /// <summary>Шорох одежды при повороте.</summary>
        public static void Turn() => Play(Get("turn", () => Noise(0.28f, 0.18f, lowpass: 0.08f)));

        public static void Click() => Play(Get("click", () => Tones(new[] { 2100f }, 0.012f, 0.25f)), 0.6f);

        public static void Switch() => Play(Get("switch", () => Thumps(1, 0.05f, 900f, 0.4f, noise: 0.8f)));

        public static void Pickup() => Play(Get("pickup", () => Noise(0.18f, 0.25f, lowpass: 0.25f)));

        /// <summary>Треск и гудение лампы, когда свет мигает.</summary>
        public static void Buzz() => Play(Get("buzz", Buzzing), 0.7f);

        /// <summary>Тональный сигнал кнопки номеронабирателя.</summary>
        public static void Dtmf(string digit)
        {
            string keys = "123456789*0#";
            int index = keys.IndexOf(digit);
            if (index < 0) return;
            float[] rows = { 697f, 770f, 852f, 941f };
            float[] cols = { 1209f, 1336f, 1477f };
            Play(Get("dtmf" + digit, () => Dual(rows[index / 3], cols[index % 3], 0.12f, 0.25f)));
        }

        /// <summary>Длинные гудки, пока никто не берёт трубку.</summary>
        public static void StartRingback()
        {
            if (ringback == null) return;
            ringback.clip = Get("ringback", () => Ringback());
            ringback.Play();
        }

        public static void StopRingback()
        {
            if (ringback != null) ringback.Stop();
        }

        /// <summary>Тихий гул комнаты и холодильника — тишина ночи не бывает абсолютной.</summary>
        public static void StartAmbient()
        {
            if (ambient == null) return;
            // Файл room_ambient (гул холодильника, 24 с, без шва) — иначе процедурная заглушка.
            ambient.clip = LoadFile("room_ambient", quiet: true) ?? Get("ambient", RoomTone);
            ambient.Play();
        }

        /// <summary>
        /// Белый шум вступления главы: шипение под заголовком и монологом, пока идёт NightIntro.
        /// Свой звук — white_noise.wav (или .ogg) в Assets/Audio/Resources, иначе процедурная петля.
        /// </summary>
        public static void StartWhiteNoise()
        {
            if (whiteNoise == null) return;
            whiteNoise.clip = LoadFile("white_noise", quiet: true) ?? Get("white_noise", WhiteNoise);
            whiteNoise.Play();
        }

        public static void StopWhiteNoise()
        {
            if (whiteNoise != null && whiteNoise.isPlaying) whiteNoise.Stop();
        }

        static void Play(AudioClip clip, float volume = 1f)
        {
            if (source != null) source.PlayOneShot(clip, volume);
        }

        static AudioClip Get(string name, System.Func<float[]> build)
        {
            if (clips.TryGetValue(name, out AudioClip clip) && clip != null) return clip;
            float[] data = build();
            clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            clips[name] = clip;
            return clip;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            source = ambient = ringback = heart = breath = stalkerSteps = whiteNoise = null;
            heartEnvelope = null;
            clips.Clear();
            missingWarned.Clear();
        }

        static float[] Tones(float[] frequencies, float noteSeconds, float volume)
        {
            int perNote = (int)(SampleRate * noteSeconds);
            var data = new float[perNote * frequencies.Length];
            for (int n = 0; n < frequencies.Length; n++)
            for (int i = 0; i < perNote; i++)
            {
                float t = i / (float)SampleRate;
                float envelope = Mathf.Sin(Mathf.PI * i / perNote);
                data[n * perNote + i] = Mathf.Sin(2f * Mathf.PI * frequencies[n] * t) * envelope * volume;
            }
            return data;
        }

        static float[] Dual(float a, float b, float seconds, float volume)
        {
            int length = (int)(SampleRate * seconds);
            var data = new float[length];
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float envelope = Mathf.Min(1f, Mathf.Min(i, length - i) / 300f);
                data[i] = (Mathf.Sin(2f * Mathf.PI * a * t) + Mathf.Sin(2f * Mathf.PI * b * t)) * 0.5f * envelope * volume;
            }
            return data;
        }

        static float[] Thumps(int count, float gapSeconds, float frequency, float volume, float noise = 0.3f)
        {
            int gap = (int)(SampleRate * gapSeconds);
            int length = (int)(SampleRate * 0.12f);
            var data = new float[gap * (count - 1) + length];
            var random = new System.Random(7);
            for (int k = 0; k < count; k++)
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float envelope = Mathf.Exp(-t * 35f);
                float n = (float)(random.NextDouble() * 2.0 - 1.0) * noise;
                data[k * gap + i] += (Mathf.Sin(2f * Mathf.PI * frequency * t) + n) * envelope * volume;
            }
            return data;
        }

        static float[] Noise(float seconds, float volume, float lowpass)
        {
            int length = (int)(SampleRate * seconds);
            var data = new float[length];
            var random = new System.Random(11);
            float smooth = 0f;
            for (int i = 0; i < length; i++)
            {
                float white = (float)(random.NextDouble() * 2.0 - 1.0);
                smooth += (white - smooth) * lowpass;
                float envelope = Mathf.Sin(Mathf.PI * i / length);
                data[i] = smooth * envelope * volume * 4f;
            }
            return data;
        }

        /// <summary>Тяжёлый удар: расстроенные низкие пилы (малая секунда и тритон), падающий тон, шум удара и тёмный фильтр.</summary>
        static float[] ScareHit(int variant)
        {
            int length = (int)(SampleRate * 0.9f);
            var data = new float[length];
            var random = new System.Random(31 + variant * 13);
            float f0 = 46f + variant * 4f;
            float lowpass = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float envelope = Mathf.Exp(-t * 3.2f) * Mathf.Min(1f, i / 40f);
                float glide = 1f - 0.25f * t;
                float a = Saw(f0 * glide * t), b = Saw(f0 * 1.0595f * glide * t), c = Saw(f0 * 1.4142f * glide * t);
                float body = (a + b) * 0.35f + c * 0.2f + Mathf.Sin(2f * Mathf.PI * 30f * t) * 0.5f;
                float impact = (float)(random.NextDouble() * 2.0 - 1.0) * 0.4f * Mathf.Exp(-t * 25f);
                float x = body * envelope * 1.4f + impact;
                x = x / (1f + Mathf.Abs(x)) * 1.3f;
                lowpass += (x - lowpass) * 0.25f;
                data[i] = Mathf.Clamp(lowpass, -1f, 1f);
            }
            return data;
        }

        static float Saw(float phase) => 2f * (phase - Mathf.Floor(phase + 0.5f));

        /// <summary>Зловещий фон: кластер 55 / 58 / 78 / 116 Гц с дрожью, медленный подъём, шёпот и спад.</summary>
        static float[] ScareDroneClip()
        {
            int length = (int)(SampleRate * 3.4f);
            var data = new float[length];
            var random = new System.Random(77);
            float slow = 0f, slower = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float envelope = Mathf.SmoothStep(0f, 1f, t / 1.8f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 2.4f) / 1f));
                float tremolo = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 5.5f * t);
                float vibrato = 0.8f * Mathf.Sin(2f * Mathf.PI * 0.3f * t);
                float tone = Mathf.Sin(2f * Mathf.PI * 55f * t + vibrato) * 0.3f
                           + Mathf.Sin(2f * Mathf.PI * 58.27f * t + vibrato) * 0.25f
                           + Mathf.Sin(2f * Mathf.PI * 77.78f * t + vibrato) * 0.18f
                           + Mathf.Sin(2f * Mathf.PI * 116.5f * t + vibrato) * 0.12f;
                float white = (float)(random.NextDouble() * 2.0 - 1.0);
                slow += (white - slow) * 0.15f;
                slower += (white - slower) * 0.02f;
                float whisper = (slow - slower) * 0.6f;
                data[i] = Mathf.Clamp((tone * tremolo + whisper * 0.5f) * envelope * 0.7f, -1f, 1f);
            }
            return data;
        }

        static float[] Buzzing()
        {
            int length = (int)(SampleRate * 0.45f);
            var data = new float[length];
            var random = new System.Random(3);
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float saw = 2f * (t * 100f - Mathf.Floor(0.5f + t * 100f));
                float crackle = random.NextDouble() < 0.004 ? (float)(random.NextDouble() * 2.0 - 1.0) : 0f;
                float envelope = Mathf.Sin(Mathf.PI * i / length);
                data[i] = (saw * 0.12f + crackle * 0.6f) * envelope;
            }
            return data;
        }

        static float[] Ringback()
        {
            // 425 Гц: секунда гудка, три секунды тишины.
            int length = SampleRate * 4;
            var data = new float[length];
            int tone = SampleRate;
            for (int i = 0; i < tone; i++)
            {
                float envelope = Mathf.Min(1f, Mathf.Min(i, tone - i) / 400f);
                data[i] = Mathf.Sin(2f * Mathf.PI * 425f * i / SampleRate) * 0.25f * envelope;
            }
            return data;
        }

        static float[] Vibration()
        {
            // 0.3 с жужжания, 0.15 с паузы, ещё 0.3 с: низкий гул с дребезгом о поверхность.
            int pulse = (int)(SampleRate * 0.3f), gap = (int)(SampleRate * 0.15f);
            var data = new float[pulse * 2 + gap];
            for (int k = 0; k < 2; k++)
            for (int i = 0; i < pulse; i++)
            {
                float t = i / (float)SampleRate;
                float envelope = Mathf.Min(1f, Mathf.Min(i, pulse - i) / 300f);
                float rattle = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 170f * t)) * 0.25f + Mathf.Sin(2f * Mathf.PI * 170f * t) * 0.75f;
                data[k * (pulse + gap) + i] = rattle * envelope * 0.35f;
            }
            return data;
        }

        /// <summary>Петля ≈1.1 с: «тук-тук» и пауза — частоту задаёт pitch.</summary>
        static float[] Heartbeat()
        {
            int length = (int)(SampleRate * 1.1f);
            var data = new float[length];
            foreach ((float at, float strength) in new[] { (0f, 1f), (0.24f, 0.7f) })
            {
                int start = (int)(at * SampleRate);
                int beat = (int)(SampleRate * 0.16f);
                for (int i = 0; i < beat && start + i < length; i++)
                {
                    float t = i / (float)SampleRate;
                    float envelope = Mathf.Exp(-t * 28f) * Mathf.Min(1f, i / 60f);
                    float freq = Mathf.Lerp(62f, 40f, t / 0.16f);
                    data[start + i] += Mathf.Sin(2f * Mathf.PI * freq * t) * envelope * strength * 0.9f;
                }
            }
            return data;
        }

        /// <summary>Сдавленное дыхание: медленный шумовой вдох-выдох, петля 3.4 с.</summary>
        static float[] Breathing()
        {
            int length = (int)(SampleRate * 3.4f);
            var data = new float[length];
            var random = new System.Random(19);
            float smooth = 0f;
            for (int i = 0; i < length; i++)
            {
                float phase = i / (float)length;
                // вдох 0–0.35, пауза, выдох 0.5–0.9
                float envelope = phase < 0.35f ? Mathf.Sin(Mathf.PI * phase / 0.35f)
                    : phase > 0.5f && phase < 0.9f ? Mathf.Sin(Mathf.PI * (phase - 0.5f) / 0.4f) * 0.7f : 0f;
                smooth += ((float)(random.NextDouble() * 2.0 - 1.0) - smooth) * 0.12f;
                data[i] = smooth * envelope * 0.6f;
            }
            return data;
        }

        /// <summary>Петля 4 с: белый шум; концы сходятся, чтобы петля не щёлкала.</summary>
        static float[] WhiteNoise()
        {
            int length = SampleRate * 4;
            var data = new float[length];
            var random = new System.Random(23);
            for (int i = 0; i < length; i++)
            {
                float fade = Mathf.Min(1f, Mathf.Min(i, length - i) / (float)(SampleRate / 10));
                data[i] = (float)(random.NextDouble() * 2.0 - 1.0) * 0.5f * fade;
            }
            return data;
        }

        static float[] RoomTone()
        {
            // Петля 4 с: тёмный шум и гул сети 50 Гц; концы сходятся, чтобы петля не щёлкала.
            int length = SampleRate * 4;
            var data = new float[length];
            var random = new System.Random(5);
            float brown = 0f;
            for (int i = 0; i < length; i++)
            {
                brown = Mathf.Clamp(brown + (float)(random.NextDouble() * 2.0 - 1.0) * 0.02f, -1f, 1f) * 0.998f;
                float hum = Mathf.Sin(2f * Mathf.PI * 50f * i / SampleRate) * 0.02f + Mathf.Sin(2f * Mathf.PI * 100f * i / SampleRate) * 0.01f;
                float fade = Mathf.Min(1f, Mathf.Min(i, length - i) / (float)(SampleRate / 10));
                data[i] = (brown * 0.25f + hum) * fade;
            }
            return data;
        }
    }
}
