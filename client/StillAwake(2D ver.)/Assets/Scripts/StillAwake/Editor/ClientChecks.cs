using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace StillAwake.EditorTools
{
    // Unity -batchmode -nographics -quit -executeMethod StillAwake.EditorTools.ClientChecks.Run
    public static class ClientChecks
    {
        static void Require(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException(name);
        }

        static void Click(Component parent, string name)
        {
            parent.GetComponentsInChildren<Button>().Single(b => b.name == name).onClick.Invoke();
        }

        [MenuItem("Still Awake/Проверить офлайн-меню")]
        public static void CheckOfflineMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/GameMenu.unity");
            bool offline = BackendClient.Offline;
            try
            {
                BackendClient.Offline = true;
                var root = scene.GetRootGameObjects().Single(g => g.GetComponent<MenuBootstrap>() != null);
                var menu = MainMenu.Create(Ui.CreateCanvas(root.transform));
                Require(menu.GetComponentsInChildren<Button>().Any(b => b.name == "Играть"), "Play button");
                Require(menu.GetComponentInChildren<SettingsPanel>(true) != null, "Settings");
                Require(menu.GetComponentsInChildren<Text>().Single(t => t.name == "AI").text.Length > 0, "AI status");
                Debug.Log("OFFLINE MENU PASSED");
            }
            finally
            {
                BackendClient.Offline = offline;
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        public static void Run()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Game.unity");
            var previous = PlayerPrefs.GetInt("sa.replyMode", -1);
            try
            {
                var game = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<GameBootstrap>()).Single();
                var data = new SerializedObject(game);
                var room = (Transform)data.FindProperty("authoredRoom").objectReferenceValue;
                var window = room.GetComponentsInChildren<SpriteRenderer>().Single(r => r.name == "Окно");
                var original = window.sprite;
                var state = new RoomState();
                var authored = new AuthoredRoom(room);
                foreach (var step in new[] { RoomState.CurtainPosition.Half, RoomState.CurtainPosition.Closed, RoomState.CurtainPosition.Open })
                {
                    state.Curtains = step;
                    authored.SetCurtains(state);
                    Require(window.bounds.Contains(new Vector3(authored.WindowRect.center.x, authored.WindowRect.center.y,
                        window.bounds.center.z)), "Window alignment");
                    Require(window.sprite != null && window.sprite.name == (state.CurtainsHalf ? "overview_half" :
                        state.CurtainsClosed ? "overview_closed" : original.name), step.ToString());
                }
                authored.RestoreColors();
                foreach (var frame in new[] { "overview", "window" })
                {
                    foreach (var suffix in new[] { "", "_half", "_closed" })
                    {
                        var key = frame + suffix;
                        foreach (var id in new[] { RoomContent.CurtainLeft, RoomContent.LightSwitch,
                            RoomContent.Chair, RoomContent.Fridge, RoomContent.Picture })
                        {
                            var map = HitMap.Find(frame == "overview" && id != RoomContent.CurtainLeft ? "art" : key, id);
                            Require(map != null && map.Highlight() != null, key + "/" + id);
                            Require(!map.Contains(Vector2.zero), "Empty corner " + key + "/" + id);
                        }
                        Require((HitMap.Find(key, RoomContent.WindowGlass) == null) == (suffix == "_closed"), "Glass");
                    }
                }
                Debug.Log("ROOM MASKS PASSED");
                foreach (string path in new[] { "Rooms/window", "Rooms/window_closed", "Rooms/window_half",
                    "Rooms/wardrobe", ArtPaths.WindowDark, ArtPaths.HideWardrobe, ArtPaths.Peephole, "Views/desktop" })
                    Require(ArtLibrary.Load(path) != null, path);
                Require(new NightSettings().NightSeconds == 720, "Timer");
                for (int i = 1; i <= 4; i++) Require(Chapters.Get(i).Lines.Length > 0, "Chapter");

                var canvas = Ui.CreateCanvas(game.transform);
                var desktop = DesktopView.Create(canvas);
                desktop.Open();
                for (int q = 0; q < CityNews.Queries.Length; q++)
                {
                    Click(desktop, "Query " + q);
                    for (int i = 0; i < CityNews.Results[q].Length; i++)
                    {
                        Click(desktop, "Story " + i);
                        Text article = desktop.GetComponentsInChildren<Text>().Single(t => t.name == "Article");
                        var item = CityNews.Results[q][i];
                        Require(article.text.Contains(item.Text), "Article");
                        Click(desktop, "Related");
                        Require(article.text.Contains(CityNews.Results[q][item.Related].Text), "Related");
                        Click(desktop, "Back");
                        Require(article.text.Contains(item.Text), "History");
                        Click(desktop, "Back");
                    }
                    Click(desktop, "Home");
                }
                Debug.Log("BROWSER 16 STORIES PASSED");
                Click(desktop, "Close desktop");
                Require(!desktop.IsOpen, "Desktop close");
                var panel = SettingsPanel.Create(canvas);
                panel.Open();
                Click(panel, "ИИ и сервер");
                foreach (var mode in new[] { BackendClient.ReplyMode.Local, BackendClient.ReplyMode.Remote, BackendClient.ReplyMode.Fixed })
                {
                    Click(panel, mode.ToString());
                    Require(BackendClient.Mode == mode, "Mode");
                    if (mode == BackendClient.ReplyMode.Remote) CheckOfflineMenu();
                    var options = panel.GetComponentsInChildren<RectTransform>().Single(t => t.name == "Options");
                    Require(options.Cast<Transform>().Single(t => t.gameObject.activeSelf).name == mode.ToString(), "Options");
                }
                Debug.Log("STILL AWAKE CHECKS PASSED");
            }
            finally
            {
                if (previous < 0) PlayerPrefs.DeleteKey("sa.replyMode");
                else PlayerPrefs.SetInt("sa.replyMode", previous);
                PlayerPrefs.Save();
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
