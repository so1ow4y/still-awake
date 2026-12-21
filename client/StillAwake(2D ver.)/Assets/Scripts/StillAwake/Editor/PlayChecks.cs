using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace StillAwake.EditorTools
{
    // Optional integration check for a local installation with llama-server and a GGUF model.
    [InitializeOnLoad]
    public static class PlayChecks
    {
        const string Flag = "StillAwake.PlayChecks";
        static double deadline;
        static int step;

        static PlayChecks()
        {
            if (SessionState.GetBool(Flag, false)) EditorApplication.playModeStateChanged += OnState;
        }

        public static void Run()
        {
            if (!Application.isBatchMode)
                throw new InvalidOperationException("Run in batch mode.");
            SessionState.SetInt(Flag + ".mode", PlayerPrefs.GetInt("sa.replyMode", -1));
            SessionState.SetBool(Flag, true);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.LockReloadAssemblies();
            EditorApplication.delayCall += () => EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            deadline = EditorApplication.timeSinceStartup + 180;
            BackendClient.Offline = true;
            BackendClient.Mode = BackendClient.ReplyMode.Fixed;
            EditorApplication.update += Tick;
            GameFlow.StartNight();
        }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup > deadline) { Finish(false, "Timeout " + step); return; }
            if (step == 0)
            {
                var intro = UnityEngine.Object.FindAnyObjectByType<NightIntro>();
                if (intro == null) return;
                intro.Skip();
                step++;
            }
            else if (step == 1)
            {
                var night = UnityEngine.Object.FindAnyObjectByType<NightController>();
                if (night == null || night.Elapsed < .25f) return;
                Debug.Log("INTRO TO GAME PASSED");
                var view = UnityEngine.Object.FindAnyObjectByType<RoomView>();
                var state = (RoomState)typeof(RoomView).GetField("room",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(view);
                var picker = UnityEngine.Object.FindAnyObjectByType<HotspotPicker>();
                bool Pick(float x, float y, string expected)
                {
                    var hit = picker.Pick(FrameSpace.ToWorld(x, y));
                    if (hit != null && hit.Def.Id == expected)
                    {
                        hit.SetHovered(true);
                        hit.SetHovered(false);
                        return true;
                    }
                    Finish(false, $"Expected {expected} at ({x}, {y}), got {hit?.Def.Id}");
                    return false;
                }
                // Move and resize the actual layer without rebuilding any masks.
                bool Follows(float x, float y, string id)
                {
                    Vector2 point = FrameSpace.ToWorld(x, y);
                    var hit = picker.Pick(point);
                    if (hit == null || hit.Def.Id != id) return Pick(x, y, id);
                    var art = hit.transform.parent;
                    if (art.GetComponent<SpriteRenderer>() == null)
                    {
                        Finish(false, "Unbound layer " + id);
                        return false;
                    }
                    var position = art.localPosition;
                    var scale = art.localScale;
                    var local = art.InverseTransformPoint(new Vector3(point.x, point.y, art.position.z));
                    hit.SetHovered(true);
                    art.localPosition += Vector3.right * 7;
                    art.localScale *= .8f;
                    bool aligned = hit.Contains(art.TransformPoint(local)) && !hit.Contains(point)
                        && hit.GetComponentInChildren<SpriteRenderer>().bounds.Contains(art.TransformPoint(local));
                    art.localPosition = position;
                    art.localScale = scale;
                    hit.SetHovered(false);
                    if (!aligned) Finish(false, "Detached highlight " + id);
                    return aligned;
                }
                if (!Follows(720, 950, RoomContent.Door) || !Follows(940, 730, RoomContent.Picture)
                    || !Follows(1100, 970, RoomContent.Chair) || !Follows(1430, 935, RoomContent.WindowTable)
                    || !Follows(2210, 855, RoomContent.Mirror) || !Follows(2120, 1160, RoomContent.Nightstand)
                    || !Follows(2132, 1083, RoomContent.Book)) return;
                Debug.Log("MOVING ROOM LAYERS PASSED");
                foreach (var position in new[] { RoomState.CurtainPosition.Half, RoomState.CurtainPosition.Closed, RoomState.CurtainPosition.Open })
                {
                    state.Curtains = position;
                    state.NotifyChanged();
                    if (!Pick(1240, 770, RoomContent.CurtainLeft) ||
                        !Pick(1430, 770, state.CurtainsClosed ? RoomContent.CurtainLeft : RoomContent.WindowGlass) ||
                        !Pick(2210, 855, RoomContent.Mirror) || !Pick(940, 730, RoomContent.Picture) || !Pick(2132, 1083, RoomContent.Book) ||
                        !Pick(1430, 935, RoomContent.WindowTable) || !Pick(1100, 970, RoomContent.Chair)) return;
                    view.Show(ViewId.Window);
                    state.LightOn = true;
                    state.NotifyChanged();
                    var frame = view.transform.Find("Frame").GetComponent<SpriteRenderer>();
                    if (frame.sprite.name != (state.CurtainsHalf ? "window_half" : state.CurtainsClosed ? "window_closed" : "window"))
                    {
                        Finish(false, "Window " + position);
                        return;
                    }
                    if (!Pick(position == RoomState.CurtainPosition.Open ? 880 : 1150, 920, RoomContent.CurtainLeft) ||
                        !Pick(1500, 940, state.CurtainsClosed ? RoomContent.CurtainLeft : RoomContent.WindowGlass) ||
                        !Pick(2570, 1000, RoomContent.Fridge)) return;
                    view.Show(ViewId.Lounge);
                }
                view.Show(ViewId.Door);
                if (!Pick(1920, 950, RoomContent.LightSwitch) || !Pick(2520, 950, RoomContent.Picture)
                    || !Pick(2550, 1440, RoomContent.Hanger) || !Pick(730, 1220, RoomContent.Computer)) return;
                view.Show(ViewId.Wardrobe);
                if (!Pick(300, 1050, RoomContent.Fridge) || !Pick(1325, 1260, RoomContent.Book) ||
                    !Pick(1510, 1220, RoomContent.Vase) || !Pick(1210, 1450, RoomContent.Nightstand)) return;
                view.Show(ViewId.Lounge);
                Debug.Log("CURTAIN VIEWS AND OBJECT PICKS PASSED");
                step++;
                BackendClient.Instance.Chat("Привет", "", new NightState(), 1, reply =>
                {
                    if (reply != null) { Finish(false, "Fixed mode"); return; }
                    Debug.Log("FIXED FALLBACK PASSED");
                    BackendClient.Mode = BackendClient.ReplyMode.Remote;
                    if (BackendClient.Instance.Online) { Finish(false, "Offline remote"); return; }
                    Debug.Log("REMOTE OFFLINE FALLBACK PASSED");
                    if (!LocalLlm.Available) { Finish(true, "No local model installed, skipping local chat"); return; }
                    BackendClient.Mode = BackendClient.ReplyMode.Local;
                    BackendClient.Instance.Chat("Кто ты?", "", new NightState
                    {
                        clock = "00:30", phase = "strange", stalker = "street", light_on = true, hidden = "none"
                    }, 120, text => Finish(!string.IsNullOrWhiteSpace(text), "Local chat"));
                });
            }
        }

        static void Finish(bool ok, string detail)
        {
            EditorApplication.update -= Tick;
            LocalLlm.Unload();
            SessionState.SetBool(Flag, false);
            int previous = SessionState.GetInt(Flag + ".mode", -1);
            if (previous < 0) PlayerPrefs.DeleteKey("sa.replyMode");
            else PlayerPrefs.SetInt("sa.replyMode", previous);
            PlayerPrefs.Save();
            Debug.Log("PLAY CHECK " + ok + " " + detail);
            EditorApplication.UnlockReloadAssemblies();
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
