using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace StillAwake
{
    /// <summary>
    /// Настройки: управление (переназначение клавиш и кнопок мыши), ИИ (нейросеть или заготовленные реплики,
    /// адрес сервера, проверка модели), локальная модель (файлы, загрузка, пробное сообщение) и аккаунт
    /// (смена пароля, выход, ссылка на свои ночи в панели).
    /// Открывается из главного меню и из паузы. Esc обрабатывает владелец через Back().
    /// </summary>
    public sealed class SettingsPanel : MonoBehaviour
    {
        enum Tab
        {
            Controls,
            Ai,
            Account,
        }

        static readonly Color WindowColor = new Color(0.06f, 0.06f, 0.08f, 1f);
        static readonly Color TabColor = new Color(0.12f, 0.12f, 0.15f, 0.95f);
        static readonly Color KeyColor = new Color(0.18f, 0.19f, 0.23f, 0.95f);
        static readonly Color CaptureColor = new Color(0.45f, 0.12f, 0.12f, 0.95f);

        public bool IsOpen => gameObject.activeSelf;
        public bool IsCapturing => capturing.HasValue;

        public event Action Closed;

        readonly Dictionary<Tab, RectTransform> pages = new Dictionary<Tab, RectTransform>();
        readonly Dictionary<Tab, Button> tabButtons = new Dictionary<Tab, Button>();
        /// <summary>Строка действия, куда перестраиваются кнопки его клавиш.</summary>
        readonly Dictionary<GameAction, RectTransform> keyRows = new Dictionary<GameAction, RectTransform>();
        (GameAction Action, int Slot)? capturing;
        int captureFrame;

        Text serverStatus, accountTitle, accountStatus, accountFile;
        InputField newPassword, repeatPassword;
        bool accountBusy;
        InputField serverInput, testInput;
        RectTransform remoteOptions, localOptions, fixedOptions;
        readonly Dictionary<BackendClient.ReplyMode, Button> modes = new Dictionary<BackendClient.ReplyMode, Button>();
        /// <summary>Строки статуса, по которым идёт проверка: вкладки сервера и локальной модели не мешают друг другу.</summary>
        readonly HashSet<Text> checking = new HashSet<Text>();
        Text localFiles, localStatus;
        InputField localInput;
        float nextLocalRefresh;

        public static SettingsPanel Create(Transform parent)
        {
            Image shade = Ui.Image("Settings", parent, new Color(0f, 0f, 0f, 0.7f), null, raycast: true);
            Ui.Stretch(shade.rectTransform);
            var panel = shade.gameObject.AddComponent<SettingsPanel>();

            Image window = Ui.Image("Window", shade.transform, WindowColor, null, raycast: true);
            Ui.Place(window.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1040f, 960f));
            RectTransform column = Ui.Stretch(Ui.Column("Content", window.transform, 14f, 32));

            Ui.Size(Ui.Text("Title", column, "Настройки", 44, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold), 56f);

            RectTransform tabs = Ui.Size(Ui.Row("Tabs", column, 10f), 58f);
            panel.AddTab(tabs, Tab.Controls, "Управление");
            panel.AddTab(tabs, Tab.Ai, "ИИ и сервер");
            panel.AddTab(tabs, Tab.Account, "Аккаунт");

            RectTransform body = Ui.Node("Body", column);
            var bodySize = body.gameObject.AddComponent<LayoutElement>();
            bodySize.flexibleHeight = 1f;
            bodySize.minHeight = 600f;

            panel.pages[Tab.Controls] = panel.BuildControls(body);
            panel.pages[Tab.Ai] = panel.BuildAi(body);
            panel.pages[Tab.Account] = panel.BuildAccount(body);

            RectTransform footer = Ui.Size(Ui.Row("Footer", column, 12f), 60f);
            Ui.Size(Ui.Button("Back", footer, "Назад [Esc]", panel.Close, 24), 60f, 260f);

            KeyBindings.Changed += panel.RefreshKeys;
            panel.gameObject.SetActive(false);
            return panel;
        }

        void OnDestroy() => KeyBindings.Changed -= RefreshKeys;

        public void Open() => Open(Tab.Controls);


        void Open(Tab tab)
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            Show(tab);
        }

        public void Close()
        {
            capturing = null;
            if (!IsOpen) return;
            gameObject.SetActive(false);
            Closed?.Invoke();
        }

        /// <summary>Esc: отменить ожидание клавиши или закрыть настройки. true — Esc обработан.</summary>
        public bool Back()
        {
            if (!IsOpen) return false;
            if (capturing.HasValue)
            {
                capturing = null;
                RefreshKeys();
                return true;
            }
            Close();
            return true;
        }

        void Update()
        {
            // Модель грузится до пары минут — статус на вкладке обновляется сам.
            if (localOptions.gameObject.activeInHierarchy && Time.unscaledTime >= nextLocalRefresh) RefreshLocal();
            if (!capturing.HasValue || Time.frameCount == captureFrame) return;
            Key key = KeyBindings.PressedThisFrame();
            if (key == Key.None || key == Key.Escape) return;   // Esc — отмена, её обрабатывает Back()

            (GameAction action, int slot) = capturing.Value;
            capturing = null;
            if (key == Key.Delete) KeyBindings.Set(action, slot, Key.None);
            else if (KeyBindings.CanBind(key)) KeyBindings.Set(action, slot, key);
            RefreshKeys();
        }

        void AddTab(RectTransform row, Tab tab, string title)
        {
            Button button = Ui.Size(Ui.Button(title, row, title, () => Show(tab), 22, TabColor), 58f, 232f);
            tabButtons[tab] = button;
        }

        void Show(Tab tab)
        {
            capturing = null;
            foreach (var pair in pages) pair.Value.gameObject.SetActive(pair.Key == tab);
            foreach (var pair in tabButtons)
            {
                ColorBlock colors = pair.Value.colors;
                colors.normalColor = pair.Key == tab ? Ui.PrimaryButton : TabColor;
                colors.selectedColor = colors.normalColor;
                pair.Value.colors = colors;
            }
            if (tab == Tab.Controls) RefreshKeys();
            if (tab == Tab.Ai) OpenAi();
            if (tab == Tab.Account) OpenAccount_();
        }

        // ------------------------------------------------------------------ управление

        RectTransform BuildControls(RectTransform body)
        {
            RectTransform page = Ui.Stretch(Ui.Column("Controls", body, 4f));
            Ui.Size(Ui.Text("Hint", page, "Клавиш у действия сколько угодно: «+» — добавить, клик по клавише — заменить, Delete — убрать, Esc — отмена.",
                20, Ui.Muted, TextAnchor.MiddleLeft), 34f);

            foreach (KeyBindings.Definition def in KeyBindings.All)
            {
                RectTransform row = Ui.Size(Ui.Row(def.Action.ToString(), page, 8f), 40f);
                Ui.Size(Ui.Text("Title", row, def.Title, 21, Color.white, TextAnchor.MiddleLeft), 40f);
                RectTransform keys = Ui.Row("Keys", row, 6f);
                keys.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleRight;
                var keysSize = keys.gameObject.AddComponent<LayoutElement>();
                keysSize.preferredWidth = keysSize.minWidth = 560f;
                keysSize.flexibleWidth = 0f;
                keyRows[def.Action] = keys;
            }

            RectTransform resetRow = Ui.Size(Ui.Row("Reset row", page, 10f), 54f);
            Ui.Size(Ui.Button("Reset", resetRow, "Вернуть клавиши по умолчанию", KeyBindings.ResetToDefaults, 22), 54f, 420f);
            return page;
        }

        void StartCapture(GameAction action, int slot)
        {
            capturing = (action, slot);
            captureFrame = Time.frameCount;
            RefreshKeys();
        }

        /// <summary>Перестроить кнопки клавиш: по одной на назначенную клавишу и «+» в конце.</summary>
        void RefreshKeys()
        {
            foreach (var pair in keyRows)
            {
                GameAction action = pair.Key;
                Ui.Clear(pair.Value);
                IReadOnlyList<Key> keys = KeyBindings.GetKeys(action);
                for (int slot = 0; slot <= keys.Count; slot++)
                {
                    int index = slot;
                    bool adding = slot == keys.Count;
                    bool waiting = capturing.HasValue && capturing.Value.Action == action && capturing.Value.Slot == slot;
                    string label = waiting ? "нажми…" : adding ? "+" : KeyBindings.KeyName(keys[slot]);
                    Button button = Ui.Size(Ui.Button("Key " + slot, pair.Value, label, () => StartCapture(action, index), 20, waiting ? CaptureColor : KeyColor),
                        40f, adding && !waiting ? 48f : 118f);
                    ColorBlock colors = button.colors;
                    colors.selectedColor = colors.normalColor;
                    button.colors = colors;
                }
            }
        }

        // ------------------------------------------------------------------ ИИ и сервер

        RectTransform BuildAi(RectTransform body)
        {
            RectTransform root = Ui.Stretch(Ui.Node("AI", body));
            var row = Ui.Stretch(Ui.Row("Modes", root, 12f));
            row.anchorMin = new Vector2(0f, 1f);
            row.offsetMin = new Vector2(0f, -56f);
            void AddMode(BackendClient.ReplyMode mode, string title)
            {
                modes[mode] = Ui.Size(Ui.Button(mode.ToString(), row, title, () =>
                {
                    BackendClient.Mode = mode;
                    RefreshMode();
                }, 22), 56f, 310f);
            }
            AddMode(BackendClient.ReplyMode.Local, "Локальная LLM");
            AddMode(BackendClient.ReplyMode.Remote, "Удалённая LLM");
            AddMode(BackendClient.ReplyMode.Fixed, "Готовые ответы");

            var bodyOptions = Ui.Stretch(Ui.Node("Options", root), top: 72f);
            localOptions = BuildLocal(bodyOptions);
            fixedOptions = Ui.Stretch(Ui.Text("Fixed", bodyOptions,
                "Незнакомец отвечает готовыми репликами. Запросов к моделям нет. Этот режим подходит для слабых компьютеров.",
                24, Ui.Paper, TextAnchor.UpperLeft).rectTransform);
            RectTransform page = remoteOptions = Ui.Stretch(Ui.Column("Remote", bodyOptions, 14f));
            Ui.Size(Ui.Text("Server title", page, "Адрес сервера", 24, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold), 34f);
            serverInput = Ui.Size(Ui.Input("Address", page, BackendClient.DefaultServer, 26), 58f);
            serverInput.characterLimit = 200;

            RectTransform buttons = Ui.Size(Ui.Row("Server buttons", page, 12f), 56f);
            Ui.Size(Ui.Button("Check", buttons, "Проверить сервер", CheckServer, 22), 56f, 300f);
            Ui.Size(Ui.Button("Save", buttons, "Сохранить адрес", SaveServer, 22, Ui.PrimaryButton), 56f, 300f);

            RectTransform model = Ui.Size(Ui.Row("Model buttons", page, 12f), 56f);
            Ui.Size(Ui.Button("Model", model, "Проверить модель", CheckModel, 22), 56f, 300f);

            RectTransform test = Ui.Size(Ui.Row("Test row", page, 12f), 56f);
            testInput = Ui.Size(Ui.Input("Test message", test, "пробное сообщение (пусто — он напишет первым)", 22), 56f, 660f);
            testInput.characterLimit = 500;
            Ui.Size(Ui.Button("Test", test, "Отправить", TestModel, 22), 56f, 220f);

            serverStatus = Ui.Size(Ui.Text("Status", page, "", 22, Ui.Muted, TextAnchor.UpperLeft), 110f);
            return root;
        }

        void RefreshMode()
        {
            var mode = BackendClient.Mode;
            foreach (var pair in modes)
            {
                var colors = pair.Value.colors;
                colors.normalColor = colors.selectedColor = mode == pair.Key ? Ui.PrimaryButton : TabColor;
                pair.Value.colors = colors;
            }
            remoteOptions.gameObject.SetActive(mode == BackendClient.ReplyMode.Remote);
            localOptions.gameObject.SetActive(mode == BackendClient.ReplyMode.Local);
            fixedOptions.gameObject.SetActive(mode == BackendClient.ReplyMode.Fixed);
            if (localOptions.gameObject.activeSelf) RefreshLocal();
        }

        void OpenAi()
        {
            RefreshMode();
            serverInput.text = BackendClient.ServerUrl;
            SetServerStatus("", Ui.Muted);
        }

        void CheckServer() => Check("Проверяю сервер…", done => BackendClient.Instance.CheckHealth(serverInput.text, done));

        void CheckModel()
        {
            SaveServerQuietly();
            Check("Спрашиваю сервер про модель…", done => BackendClient.Instance.CheckModel(done));
        }

        void TestModel()
        {
            SaveServerQuietly();
            Check("Жду сообщение от модели — на сервере она может думать до минуты…", done => BackendClient.Instance.TestChat(testInput.text, done));
        }

        void Check(string waiting, Action<Action<bool, string>> run) => Check(serverStatus, waiting, run);

        void Check(Text status, string waiting, Action<Action<bool, string>> run)
        {
            if (!checking.Add(status)) return;
            SetStatus(status, waiting, Ui.Muted);
            run((ok, message) =>
            {
                if (this == null) return;
                checking.Remove(status);
                SetStatus(status, string.IsNullOrEmpty(message) ? (ok ? "Готово" : "Не получилось") : message, ok ? Ui.OkColor : Ui.ErrorColor);
            });
        }

        void SaveServer()
        {
            SaveServerQuietly();
            SetServerStatus("Адрес сохранён.", Ui.OkColor);
        }

        void SaveServerQuietly()
        {
            string before = BackendClient.ServerUrl;
            BackendClient.ServerUrl = serverInput.text;
            serverInput.text = BackendClient.ServerUrl;
            // Вход выдан другим сервером — там он не действует; игра войдёт заново сама.
            if (before != BackendClient.ServerUrl) BackendClient.Forget();
        }

        // ------------------------------------------------------------------ локальная модель

        RectTransform BuildLocal(RectTransform body)
        {
            RectTransform page = Ui.Stretch(Ui.Column("Local", body, 14f));
            Ui.Size(Ui.Text("Local note", page,
                "Модель на этом компьютере. Игра запускает llama-server " +
                "и пишет ему напрямую — без интернета и аккаунта. Здесь её можно загрузить заранее и проверить.",
                20, Ui.Muted, TextAnchor.UpperLeft), 76f);
            localFiles = Ui.Size(Ui.Text("Files", page, "", 19, Color.white, TextAnchor.UpperLeft), 132f);

            RectTransform buttons = Ui.Size(Ui.Row("Local buttons", page, 12f), 56f);
            Ui.Size(Ui.Button("Load", buttons, "Загрузить модель", LoadLocal, 22), 56f, 300f);
            Ui.Size(Ui.Button("Folder", buttons, "Открыть папку", () => Application.OpenURL(new Uri(LocalLlm.Folder).AbsoluteUri), 22), 56f, 300f);

            Ui.Size(Ui.Text("Test title", page, "Пробное сообщение", 24, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold), 34f);
            RectTransform test = Ui.Size(Ui.Row("Local test", page, 12f), 56f);
            localInput = Ui.Size(Ui.Input("Local message", test, "что написать ему (пусто — он напишет первым)", 22), 56f, 660f);
            localInput.characterLimit = 500;
            Ui.Size(Ui.Button("Send", test, "Отправить", TestLocal, 22, Ui.PrimaryButton), 56f, 220f);

            localStatus = Ui.Size(Ui.Text("Local status", page, "", 22, Ui.Muted, TextAnchor.UpperLeft), 120f);
            return page;
        }

        void RefreshLocal()
        {
            nextLocalRefresh = Time.unscaledTime + 0.5f;
            string server = LocalLlm.ServerPath;
            string model = LocalLlm.ModelPath;
            string state;
            switch (LocalLlm.State)
            {
                case LocalLlm.Phase.Missing: state = "<color=#e07a7a>нет файлов — игра пишет заготовленные реплики</color>"; break;
                case LocalLlm.Phase.Loading: state = "<color=#d8c27a>загружается… (до пары минут)</color>"; break;
                case LocalLlm.Phase.Ready: state = "<color=#7ad08a>готова</color> — llama-server на 127.0.0.1:" + LocalLlm.Port; break;
                case LocalLlm.Phase.Failed: state = "<color=#e07a7a>не запустилась</color> — подробности в логе игры, можно попробовать ещё раз"; break;
                default: state = "не запущена — загрузится при начале ночи или по кнопке"; break;
            }
            localFiles.text =
                "Сервер: " + (server != null ? Path.GetFileName(server) : "<color=#e07a7a>llama-server не найден</color>") + "\n" +
                "Модель: " + (model != null ? Path.GetFileName(model) + " (" + (new FileInfo(model).Length / 1073741824.0).ToString("0.0") + " ГБ)"
                    : "<color=#e07a7a>нет *.gguf</color>") + "\n" +
                "Состояние: " + state + "\n" +
                "<size=16>Папка: " + LocalLlm.Folder + "</size>";
        }

        void LoadLocal()
        {
            if (!LocalLlm.Available)
            {
                SetStatus(localStatus, "Сначала положи llama-server и модель *.gguf в папку выше.", Ui.ErrorColor);
                return;
            }
            LocalLlm.Instance.Load();
            RefreshLocal();
            SetStatus(localStatus, LocalLlm.Ready ? "Модель уже готова." : "Загружаю модель…", Ui.Muted);
        }

        void TestLocal() =>
            Check(localStatus, LocalLlm.Ready ? "Жду ответ локальной модели…" : "Загружаю модель и жду ответ — первый раз это до пары минут…",
                done => LocalLlm.Instance.Test(localInput.text, done));

        // ------------------------------------------------------------------ аккаунт

        RectTransform BuildAccount(RectTransform body)
        {
            RectTransform page = Ui.Stretch(Ui.Column("Account", body, 10f));
            accountTitle = Ui.Size(Ui.Text("Who", page, "", 24, Color.white, TextAnchor.MiddleLeft), 40f);
            Ui.Size(Ui.Text("Account note", page,
                "Логин и пароль хранятся в файле игры, и при каждом запуске она входит ими сама. С ними же можно войти " +
                "в игру на другом компьютере и смотреть свои ночи в панели сервера.",
                20, Ui.Muted, TextAnchor.UpperLeft), 56f);
            accountFile = Ui.Size(Ui.Text("File", page, "", 16, Ui.Muted, TextAnchor.UpperLeft), 26f);
            RectTransform links = Ui.Size(Ui.Row("Panel row", page, 12f), 52f);
            Ui.Size(Ui.Button("Open panel", links, "Мои ночи в панели", () => Application.OpenURL(BackendClient.ServerUrl + "/#/my"), 22), 52f, 320f);
            Ui.Size(Ui.Button("Sign out", links, "Выйти из аккаунта", SignOut, 22), 52f, 300f);

            Ui.Size(Ui.Text("Password title", page, "Сменить пароль", 24, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold), 36f);
            RectTransform passwords = Ui.Size(Ui.Row("Passwords", page, 12f), 52f);
            newPassword = Ui.Size(Ui.Input("New password", passwords, "новый пароль (от 8 символов)", 22, InputField.ContentType.Password), 52f, 330f);
            repeatPassword = Ui.Size(Ui.Input("Repeat password", passwords, "ещё раз", 22, InputField.ContentType.Password), 52f, 250f);
            Ui.Size(Ui.Button("Save password", passwords, "Сохранить", SavePassword, 22, Ui.PrimaryButton), 52f, 200f);

            accountStatus = Ui.Size(Ui.Text("Account status", page, "", 22, Ui.Muted, TextAnchor.UpperLeft), 64f);
            return page;
        }

        void OpenAccount_()
        {
            PlayerInfo player = BackendClient.Player;
            accountTitle.text = player != null && !string.IsNullOrEmpty(player.username)
                ? "Вы вошли как <b>" + player.username + "</b>"
                : "Вы играете без сервера — войти можно, выйдя из аккаунта";
            accountFile.text = "Файл аккаунта: " + AccountFile.FilePath;
            newPassword.text = repeatPassword.text = "";
            SetAccountStatus("", Ui.Muted);
        }

        void SavePassword()
        {
            if (accountBusy) return;
            if (newPassword.text.Length < 8)
            {
                SetAccountStatus("Пароль — не короче 8 символов.", Ui.ErrorColor);
                return;
            }
            if (newPassword.text != repeatPassword.text)
            {
                SetAccountStatus("Пароли не совпадают.", Ui.ErrorColor);
                return;
            }
            accountBusy = true;
            SetAccountStatus("Сохраняю пароль…", Ui.Muted);
            BackendClient.Instance.ChangePassword(newPassword.text, (ok, message) =>
            {
                if (this == null) return;
                accountBusy = false;
                if (ok) newPassword.text = repeatPassword.text = "";
                SetAccountStatus(string.IsNullOrEmpty(message) ? (ok ? "Готово" : "Не получилось") : message, ok ? Ui.OkColor : Ui.ErrorColor);
            });
        }

        /// <summary>Выйти: файл аккаунта удаляется, и главное меню снова начинается с экрана входа.</summary>
        void SignOut()
        {
            BackendClient.Instance.SignOut();
            if (GameFlow.HasMenu) GameFlow.OpenMenu();
            else SetAccountStatus("Вы вышли из аккаунта.", Ui.OkColor);
        }

        void SetAccountStatus(string text, Color color)
        {
            accountStatus.text = text;
            accountStatus.color = color;
        }

        void SetServerStatus(string text, Color color) => SetStatus(serverStatus, text, color);

        static void SetStatus(Text status, string text, Color color)
        {
            status.text = text;
            status.color = color;
        }
    }
}
