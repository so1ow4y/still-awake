using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace StillAwake
{
    [Serializable]
    public sealed class PlayerInfo
    {
        public string id;
        public string username;
        public string display_name;
        public string installation_id;
        public string created_at;
    }

    /// <summary>Чем кончился вход или регистрация.</summary>
    public enum AuthResult
    {
        Ok,
        /// <summary>Сервер ответил «нет»: неверный логин или пароль, логин занят, аккаунт заблокирован.</summary>
        Rejected,
        /// <summary>Сервер не отвечает — проверить нельзя.</summary>
        Offline,
        /// <summary>Другая ошибка сервера.</summary>
        Error,
    }

    /// <summary>
    /// Состояние ночи для сервера. Сервер берёт отсюда только известные значения и сам пишет по ним
    /// «ситуацию» для модели — текст из игры в системный промпт не попадает.
    /// </summary>
    [Serializable]
    public sealed class NightState
    {
        public string clock;
        public string phase;
        public string stalker;
        public bool light_on;
        public bool curtains_closed;
        public bool door_locked;
        public string hidden;
        public int visits;
        public bool phone_sound;
        public string[] items;
    }

    // Поля DTO названы как в JSON backend: сервер отвергает незнакомые поля. Ответы заполняет JsonUtility.
#pragma warning disable CS0649
    [Serializable]
    sealed class RegisterRequest
    {
        public string username;
        public string password;
        public string display_name;
        public string installation_id;
        public string game_version;
        public string platform;
    }

    [Serializable]
    sealed class RegisterResponse
    {
        public string token;
        public bool created;
        public PlayerInfo user;
    }

    [Serializable]
    sealed class LoginRequest
    {
        public string username;
        public string password;
        public string game_version;
        public string platform;
    }

    [Serializable]
    sealed class PasswordRequest
    {
        public string current_password;
        public string new_password;
    }

    [Serializable]
    sealed class SessionRequest
    {
        public string game_version;
        public string scenario;
    }

    [Serializable]
    sealed class SessionResponse
    {
        public string session_id;
    }

    [Serializable]
    sealed class ChatRequest
    {
        public string message;
        public string @event;
        public NightState state;
        public int client_seq;
    }

    [Serializable]
    sealed class ChatResponse
    {
        public string reply;
    }

    [Serializable]
    sealed class ModelResponse
    {
        public bool online;
        public string mode;
        public string model;
        public bool loaded;
        public bool found;
        public string note;
        public string error;
    }

    [Serializable]
    sealed class ErrorResponse
    {
        public string error;
        public string code;
    }
#pragma warning restore CS0649

    /// <summary>
    /// Связь игры с backend: игра сама входит по ключу установки (игроку ничего вводить не нужно), открывает
    /// сессию на ночь, шлёт её события и переписку с моделью. Вход — логином и паролем игрока (AccountFile). Без сервера или с выключенным ИИ сообщения пишет
    /// скрипт. Один объект на всю игру (DontDestroyOnLoad), чтобы запросы не обрывались при смене сцены.
    /// </summary>
    public sealed class BackendClient : MonoBehaviour
    {
        public const string DefaultServer = "http://127.0.0.1:8080";
        const string ServerKey = "sa.server";
        const string TokenKey = "sa.token";
        const string PlayerKey = "sa.player";
        const string InstallationKey = "sa.installation";
        const string AiKey = "sa.ai";
        const int DefaultTimeoutSeconds = 10;

        public enum ReplyMode { Fixed, Local, Remote }
        const string ModeKey = "sa.replyMode";
        public static bool AiEnabled => Mode != ReplyMode.Fixed;
        public static ReplyMode Mode
        {
            get => (ReplyMode)PlayerPrefs.GetInt(ModeKey, PlayerPrefs.GetInt(AiKey, 1) == 1
                ? (int)ReplyMode.Remote : (int)ReplyMode.Fixed);
            set
            {
                if (Mode == value) return;
                PlayerPrefs.SetInt(ModeKey, (int)value);
                PlayerPrefs.Save();
                if (value != ReplyMode.Local) LocalLlm.Unload();
                if (instance == null) return;
                instance.replyVersion++;
                if (!instance.nightActive) return;
                if (value == ReplyMode.Local) instance.StartLocal();
                if (value == ReplyMode.Remote && !instance.sessionOpen) instance.OpenServerSession(instance.scenario);
            }
        }

        /// <summary>
        /// Ключ этой установки игры: уходит при регистрации, чтобы сервер записал платформу и версию. Аккаунтом
        /// не является — войти можно только логином и паролем.
        /// </summary>
        public static string InstallationId
        {
            get
            {
                string id = PlayerPrefs.GetString(InstallationKey, "");
                if (id.StartsWith("inst_") && id.Length >= 21) return id;
                id = "inst_" + Guid.NewGuid().ToString("N");
                PlayerPrefs.SetString(InstallationKey, id);
                PlayerPrefs.Save();
                return id;
            }
        }

        static BackendClient instance;

        public static BackendClient Instance
        {
            get
            {
                if (instance != null) return instance;
                var go = new GameObject("Backend client");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<BackendClient>();
                return instance;
            }
        }

        public static string ServerUrl
        {
            get => PlayerPrefs.GetString(ServerKey, DefaultServer);
            set
            {
                PlayerPrefs.SetString(ServerKey, NormalizeUrl(value));
                PlayerPrefs.Save();
            }
        }

        public static bool IsRegistered => !string.IsNullOrEmpty(PlayerPrefs.GetString(TokenKey, ""));

        public static PlayerInfo Player =>
            IsRegistered ? JsonUtility.FromJson<PlayerInfo>(PlayerPrefs.GetString(PlayerKey, "{}")) : null;

        /// <summary>Забыть вход (сервер сказал, что токен больше не действует) — в следующий раз игра войдёт заново.</summary>
        public static void Forget()
        {
            PlayerPrefs.DeleteKey(TokenKey);
            PlayerPrefs.DeleteKey(PlayerKey);
            PlayerPrefs.Save();
        }

        /// <summary>«127.0.0.1:8080/» → «http://127.0.0.1:8080».</summary>
        public static string NormalizeUrl(string value)
        {
            value = (value ?? "").Trim().TrimEnd('/');
            if (value.Length == 0) return DefaultServer;
            return value.Contains("://") ? value : "http://" + value;
        }

        public string SessionId { get; private set; }

        // Сессия для журнала ночей не определяет, кто отвечает в чате.
        public bool Online => nightActive && (Mode == ReplyMode.Local ? localAvailable :
            Mode == ReplyMode.Remote && sessionOpen);

        readonly List<string> pending = new List<string>();
        bool sessionOpen, nightActive, localAvailable;
        string scenario;
        int replyVersion;
        int generation;
        int seq;

        public void CheckHealth(string server, Action<bool, string> done)
        {
            StartCoroutine(Send("GET", "/healthz", null, false, (ok, body, error) => done(ok, ok ? "Сервер на связи" : error),
                DefaultTimeoutSeconds, NormalizeUrl(server)));
        }

        /// <summary>
        /// Вход проверен в этом запуске (экран входа пройден или выбрана игра без сервера) — меню больше не спрашивает.
        /// </summary>
        public static bool SessionChecked { get; set; }
        public static bool Offline { get; set; }

        /// <summary>Войти, если ещё не вошли: логином и паролем из файла аккаунта. Файла нет — нужен экран входа.</summary>
        public void EnsureAccount(Action<bool, string> done) => StartCoroutine(EnsureAccountRoutine(done));

        IEnumerator EnsureAccountRoutine(Action<bool, string> done)
        {
            if (IsRegistered)
            {
                done(true, null);
                yield break;
            }
            SavedAccount saved = AccountFile.Load();
            if (saved == null)
            {
                done(false, "Нужно войти в аккаунт");
                yield break;
            }
            yield return SignInRoutine(saved.username, saved.password, (result, message) => done(result == AuthResult.Ok, message));
        }

        /// <summary>Вход логином и паролем; удачный — сохраняет их в файл аккаунта. done(итог, текст для игрока).</summary>
        public void SignIn(string username, string password, Action<AuthResult, string> done) => StartCoroutine(SignInRoutine(username, password, done));

        IEnumerator SignInRoutine(string username, string password, Action<AuthResult, string> done)
        {
            var request = new LoginRequest { username = (username ?? "").Trim(), password = password ?? "", game_version = Application.version, platform = Application.platform.ToString() };
            yield return AuthRoutine("/v1/game/login", JsonUtility.ToJson(request), request.password, done);
        }

        /// <summary>Новый аккаунт со своим логином и паролем; удачно — сразу вход и файл аккаунта.</summary>
        public void Register(string username, string password, string displayName, Action<AuthResult, string> done) =>
            StartCoroutine(RegisterRoutine(username, password, displayName, done));

        IEnumerator RegisterRoutine(string username, string password, string displayName, Action<AuthResult, string> done)
        {
            var request = new RegisterRequest
            {
                username = (username ?? "").Trim(), password = password ?? "", display_name = (displayName ?? "").Trim(),
                installation_id = InstallationId, game_version = Application.version, platform = Application.platform.ToString(),
            };
            yield return AuthRoutine("/v1/game/register", JsonUtility.ToJson(request), request.password, done);
        }

        IEnumerator AuthRoutine(string path, string json, string password, Action<AuthResult, string> done)
        {
            long status = 0;
            yield return Send("POST", path, json, false, (ok, body, error) =>
            {
                if (ok)
                {
                    var response = JsonUtility.FromJson<RegisterResponse>(body);
                    PlayerPrefs.SetString(TokenKey, response.token);
                    PlayerPrefs.SetString(PlayerKey, JsonUtility.ToJson(response.user));
                    if (!string.IsNullOrEmpty(response.user?.installation_id)) PlayerPrefs.SetString(InstallationKey, response.user.installation_id);
                    PlayerPrefs.Save();
                    AccountFile.Save(response.user?.username, password);
                    done(AuthResult.Ok, null);
                    return;
                }
                AuthResult result = status == 0 ? AuthResult.Offline
                    : status == 400 || status == 401 || status == 403 || status == 409 || status == 429 ? AuthResult.Rejected
                    : AuthResult.Error;
                done(result, error);
            }, onStatus: code => status = code);
        }

        /// <summary>Сменить пароль: текущий — из файла аккаунта, новый сразу записывается туда же.</summary>
        public void ChangePassword(string newPassword, Action<bool, string> done) => StartCoroutine(ChangePasswordRoutine(newPassword, done));

        IEnumerator ChangePasswordRoutine(string newPassword, Action<bool, string> done)
        {
            SavedAccount saved = AccountFile.Load();
            bool signedIn = false;
            string error = null;
            yield return EnsureAccountRoutine((ok, message) => { signedIn = ok; error = message; });
            if (!signedIn || saved == null)
            {
                done(false, error ?? "Нужно войти в аккаунт");
                yield break;
            }
            var request = new PasswordRequest { current_password = saved.password, new_password = newPassword };
            yield return Send("POST", "/v1/game/password", JsonUtility.ToJson(request), true, (ok, body, message) =>
            {
                if (ok) AccountFile.Save(saved.username, newPassword);
                done(ok, ok ? "Пароль изменён. На других компьютерах игра попросит войти заново." : message);
            });
        }

        /// <summary>Выйти из аккаунта: токен на сервере отзывается, файл аккаунта удаляется — при входе в меню спросят снова.</summary>
        public void SignOut()
        {
            if (IsRegistered) StartCoroutine(Send("POST", "/v1/game/logout", "{}", true, (ok, body, error) => { }));
            Forget();
            AccountFile.Delete();
            Offline = false;
            SessionChecked = false;
            EndSession();
        }

        /// <summary>Проверить, что сервер видит модель: для кнопки в настройках. done(ok, текст для игрока).</summary>
        public void CheckModel(Action<bool, string> done) => StartCoroutine(CheckModelRoutine(done));

        IEnumerator CheckModelRoutine(Action<bool, string> done)
        {
            bool signedIn = false;
            string error = null;
            yield return EnsureAccountRoutine((ok, message) => { signedIn = ok; error = message; });
            if (!signedIn)
            {
                done(false, error);
                yield break;
            }
            yield return Send("GET", "/v1/game/model", null, true, (ok, body, message) =>
            {
                if (!ok)
                {
                    done(false, message);
                    return;
                }
                var model = JsonUtility.FromJson<ModelResponse>(body);
                if (!model.online) done(false, string.IsNullOrEmpty(model.error) ? "Сервер модели недоступен" : model.error);
                else if (model.mode == "mock") done(true, model.note);
                else if (string.IsNullOrEmpty(model.model)) done(false, "В LM Studio нет ни одной модели");
                else done(true, "Модель " + model.model + (model.loaded ? " загружена и готова" : " доступна — загрузится при первом сообщении"));
            });
        }

        /// <summary>
        /// Пробное сообщение от модели (отдельная сессия): показывает, сколько она реально думает.
        /// text пустой — он пишет первым, иначе отвечает на text.
        /// </summary>
        public void TestChat(string text, Action<bool, string> done) => StartCoroutine(TestChatRoutine(text, done));

        IEnumerator TestChatRoutine(string text, Action<bool, string> done)
        {
            bool signedIn = false;
            string error = null;
            yield return EnsureAccountRoutine((ok, message) => { signedIn = ok; error = message; });
            if (!signedIn)
            {
                done(false, error);
                yield break;
            }
            string session = null;
            var request = new SessionRequest { game_version = Application.version, scenario = "settings-test" };
            yield return Send("POST", "/v1/game/sessions", JsonUtility.ToJson(request), true, (ok, body, message) =>
            {
                if (ok) session = JsonUtility.FromJson<SessionResponse>(body).session_id;
                else error = message;
            });
            if (session == null)
            {
                done(false, error);
                yield break;
            }
            float started = Time.realtimeSinceStartup;
            bool first = string.IsNullOrWhiteSpace(text);
            var chat = new ChatRequest { message = first ? "" : text.Trim(), @event = first ? "first_contact" : "", state = new NightState { clock = "00:30", phase = "strange", stalker = "street", light_on = true, hidden = "none" } };
            yield return Send("POST", "/v1/game/sessions/" + session + "/chat", JsonUtility.ToJson(chat), true, (ok, body, message) =>
            {
                float seconds = Time.realtimeSinceStartup - started;
                if (ok) done(true, "«" + JsonUtility.FromJson<ChatResponse>(body).reply + "» — за " + seconds.ToString("0") + " с");
                else done(false, message);
            }, 120);
        }

        /// <summary>Начать ночь на сервере: войти при необходимости и открыть сессию. События до ответа ждут в очереди.</summary>
        public void StartSession(string scenario = "night-1")
        {
            EndSession();
            this.scenario = scenario;
            nightActive = true;
            if (Mode == ReplyMode.Local) StartLocal();
            if (!IsRegistered && Mode != ReplyMode.Remote) return;
            OpenServerSession(scenario);
        }

        void OpenServerSession(string scenario)
        {
            if (Offline) return;
            sessionOpen = true;
            StartCoroutine(StartSessionRoutine(generation, scenario));
        }

        IEnumerator StartSessionRoutine(int current, string scenario)
        {
            bool signedIn = false;
            yield return EnsureAccountRoutine((ok, message) => signedIn = ok);
            if (current != generation) yield break;   // ночь уже закончилась или началась новая
            if (!signedIn)
            {
                CloseServerSession();
                yield break;
            }
            var request = new SessionRequest { game_version = Application.version, scenario = scenario };
            yield return Send("POST", "/v1/game/sessions", JsonUtility.ToJson(request), true, (ok, body, error) =>
            {
                if (current != generation) return;
                if (!ok)
                {
                    Debug.LogWarning("Still Awake: сессия на сервере не создана — " + error);
                    CloseServerSession();
                    return;
                }
                SessionId = JsonUtility.FromJson<SessionResponse>(body).session_id;
                foreach (string json in pending) Post(json);
                pending.Clear();
            });
        }

        void StartLocal()
        {
            localAvailable = LocalLlm.Available;
            if (localAvailable) LocalLlm.Instance.Load();
        }

        /// <summary>Ночь закончилась: дальнейшие события и ответы этой ночи не нужны.</summary>
        public void EndSession()
        {
            nightActive = localAvailable = false;
            replyVersion++;
            LocalLlm.ResetHistory();
            CloseServerSession();
        }

        void CloseServerSession()
        {
            generation++;
            sessionOpen = false;
            SessionId = null;
            pending.Clear();
            seq = 0;
        }

        /// <summary>Событие ночи: тип и данные (JSON-объект, см. Json).</summary>
        public void SendEvent(string type, string payloadJson = "{}")
        {
            if (!sessionOpen) return;
            string json = "{\"client_seq\":" + (++seq).ToString(CultureInfo.InvariantCulture) +
                          ",\"type\":" + Quote(type) + ",\"payload\":" + (string.IsNullOrEmpty(payloadJson) ? "{}" : payloadJson) + "}";
            if (SessionId == null) pending.Add(json);
            else Post(json);
        }

        void Post(string json)
        {
            StartCoroutine(Send("POST", "/v1/game/sessions/" + SessionId + "/events", json, true, (ok, _, error) =>
            {
                if (!ok) Debug.LogWarning("Still Awake: событие не отправлено — " + error);
            }));
        }

        /// <summary>
        /// Сообщение сталкера от модели: ответ на реплику игрока (message) или повод написать первым (eventId).
        /// done(null) — сервера нет, модель не успела за timeout или ночь уже закончилась: нужна скриптовая реплика.
        /// </summary>
        public void Chat(string message, string eventId, NightState state, float timeout, Action<string> done)
        {
            if (!Online)
            {
                done(null);
                return;
            }
            if (Mode == ReplyMode.Local)
            {
                StartCoroutine(LocalChatRoutine(message, eventId, state, timeout, done));
                return;
            }
            StartCoroutine(ChatRoutine(message, eventId, state, timeout, done));
        }

        IEnumerator LocalChatRoutine(string message, string eventId, NightState state, float timeout, Action<string> done)
        {
            int current = replyVersion;
            string reply = null;
            yield return LocalLlm.Instance.Ask(message, eventId, state, timeout, r => reply = r);
            done(current == replyVersion ? reply : null);
        }

        IEnumerator ChatRoutine(string message, string eventId, NightState state, float timeout, Action<string> done)
        {
            int current = replyVersion;
            float deadline = Time.realtimeSinceStartup + timeout;
            while (SessionId == null && sessionOpen && current == replyVersion && Time.realtimeSinceStartup < deadline)
                yield return null;
            if (SessionId == null || current != replyVersion)
            {
                done(null);
                yield break;
            }

            var request = new ChatRequest { message = message ?? "", @event = eventId ?? "", state = state, client_seq = ++seq };
            string reply = null;
            int seconds = Mathf.Max(1, Mathf.CeilToInt(deadline - Time.realtimeSinceStartup));
            yield return Send("POST", "/v1/game/sessions/" + SessionId + "/chat", JsonUtility.ToJson(request), true, (ok, body, error) =>
            {
                if (ok) reply = JsonUtility.FromJson<ChatResponse>(body).reply;
                else Debug.LogWarning("Still Awake: модель не ответила — " + error);
            }, seconds);
            done(current == replyVersion && !string.IsNullOrWhiteSpace(reply) ? reply : null);
        }

        IEnumerator Send(string method, string path, string json, bool auth, Action<bool, string, string> done,
            int timeoutSeconds = DefaultTimeoutSeconds, string server = null, Action<long> onStatus = null)
        {
            string baseUrl = server ?? ServerUrl;
            using var request = new UnityWebRequest(baseUrl + path, method);
            if (json != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = timeoutSeconds;
            if (auth) request.SetRequestHeader("Authorization", "Bearer " + PlayerPrefs.GetString(TokenKey, ""));

            yield return request.SendWebRequest();
            onStatus?.Invoke(request.responseCode);

            string body = request.downloadHandler != null ? request.downloadHandler.text : "";
            if (request.result == UnityWebRequest.Result.Success)
            {
                done(true, body, null);
                yield break;
            }

            string error = request.responseCode == 0 ? "Сервер недоступен: " + baseUrl : request.error;
            if (!string.IsNullOrEmpty(body) && body.TrimStart().StartsWith("{"))
            {
                var parsed = JsonUtility.FromJson<ErrorResponse>(body);
                if (!string.IsNullOrEmpty(parsed?.error)) error = parsed.error;
            }
            // Токен отозван или аккаунт заблокирован — забыть его: следующий запрос войдёт заново логином и паролем из файла.
            if (auth && request.responseCode == 401)
            {
                Forget();
                EndSession();
            }
            done(false, body, error);
        }

        /// <summary>JSON-объект из пар «ключ — значение» (строки, числа, bool): JsonUtility не умеет словари.</summary>
        public static string Json(params (string Key, object Value)[] fields)
        {
            var sb = new StringBuilder("{");
            for (int i = 0; i < fields.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(Quote(fields[i].Key)).Append(':').Append(ValueToJson(fields[i].Value));
            }
            return sb.Append('}').ToString();
        }

        static string ValueToJson(object value) => value switch
        {
            null => "null",
            bool b => b ? "true" : "false",
            int or long or float or double => Convert.ToString(value, CultureInfo.InvariantCulture),
            _ => Quote(value.ToString()),
        };

        static string Quote(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            Offline = false;
            SessionChecked = false;
        }
    }
}
