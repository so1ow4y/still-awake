using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace StillAwake
{
    /// <summary>
    /// Кадр комнаты: переключает спрайты локаций (п.1 художника), строит области взаимодействия
    /// текущего кадра и отвечает за свет — тёмный кадр (п.3 художника) или затемнение, если его нет.
    /// </summary>
    public sealed class RoomView : MonoBehaviour
    {
        static readonly Color MissingArtColor = new Color(0.8f, 0.8f, 0.8f);
        static readonly Color MoonlightColor = new Color(0.62f, 0.72f, 1f);

        public ViewId Current { get; private set; }
        public ViewDef CurrentDef => RoomContent.Get(Current);
        public IReadOnlyList<Hotspot> Hotspots => hotspots;
        public bool DebugHotspots { get; private set; }

        public event Action<ViewId> ViewChanged;

        readonly List<Hotspot> hotspots = new List<Hotspot>();
        SpriteRenderer frame;
        Transform hotspotRoot;
        Light2D globalLight;
        RoomState room;
        AuthoredRoom authored;
        float flicker = 1f;
        RoomState.CurtainPosition shownCurtains;

        string FrameKey
        {
            get
            {
                if (Current == ViewId.Door) return "door";
                if (Current == ViewId.Wardrobe) return "wardrobe";
                if (!IsAuthored && Current != ViewId.Window) return null;
                return (IsAuthored ? "overview" : "window") +
                    (room.CurtainsHalf ? "_half" : room.CurtainsClosed ? "_closed" : "");
            }
        }
        public bool IsAuthored => authored != null && Current == ViewId.Lounge;
        public StalkerSpot[] GetStalkerSpots(StalkerNode node) => IsAuthored ? authored.StalkerSpots(node) : RoomContent.StalkerSpots(node, Current);

        public void Init(RoomState state, Light2D light, Transform authoredRoot = null)
        {
            room = state;
            globalLight = light;
            if (authoredRoot != null) authored = new AuthoredRoom(authoredRoot);

            frame = CreateRenderer("Frame", 0);

            hotspotRoot = new GameObject("Hotspots").transform;
            hotspotRoot.SetParent(transform, false);

            room.Changed += RefreshFrame;
        }

        public void Show(ViewId id)
        {
            Current = id == ViewId.Lounge && authored == null ? ViewId.Window : id;
            authored?.SetVisible(IsAuthored);
            shownCurtains = room.Curtains;
            RefreshFrame();
            RebuildHotspots();
            ViewChanged?.Invoke(Current);
        }

        /// <summary>Мигание лампы: яркость включённого света (1 — обычная). Свет в комнате при этом не выключается.</summary>
        public void SetFlicker(float brightness)
        {
            flicker = brightness;
            RefreshFrame();
        }

        public void SetDebugHotspots(bool visible)
        {
            DebugHotspots = visible;
            foreach (Hotspot hotspot in hotspots) hotspot.SetDebugVisible(visible);
        }

        public void RefreshFrame()
        {
            if (shownCurtains != room.Curtains)
            {
                shownCurtains = room.Curtains;
                if (IsAuthored || Current == ViewId.Window) RebuildHotspots();
            }
            frame.enabled = !IsAuthored;
            if (IsAuthored)
            {
                frame.enabled = false;
                authored.SetCurtains(room);
                authored.SetLight(room.LightOn, room.FlashlightOn, flicker);
                SetLight(1f, Color.white);
                return;
            }
            ViewDef def = CurrentDef;

            Sprite sprite = null;
            bool darkArt = false;
            if (Current == ViewId.Window && (room.CurtainsHalf || room.CurtainsClosed))
                sprite = ArtLibrary.Load(room.CurtainsHalf ? "Rooms/window_half" : "Rooms/window_closed");
            else if (!room.LightOn && !string.IsNullOrEmpty(def.DarkSprite))
            {
                sprite = ArtLibrary.Load(def.DarkSprite);
                darkArt = sprite != null;
            }
            if (sprite == null) sprite = ArtLibrary.Load(def.Sprite);

            frame.color = sprite != null ? Color.white : MissingArtColor;
            if (sprite == null) sprite = ArtLibrary.White;

            // Любой арт растягивается ровно на кадр 30×20 юнитов, даже если художник выдал другое разрешение.
            frame.sprite = sprite;
            Vector2 size = sprite.bounds.size;
            frame.transform.localScale = new Vector3(FrameSpace.WorldSize.x / size.x, FrameSpace.WorldSize.y / size.y, 1f);

            if (room.LightOn) SetLight(flicker, Color.white);
            else if (darkArt) SetLight(room.FlashlightOn ? 1.2f : 1f, Color.white);
            else SetLight(room.FlashlightOn ? 0.65f : 0.3f, MoonlightColor);
        }

        void SetLight(float intensity, Color color)
        {
            if (globalLight == null) return;
            globalLight.intensity = intensity;
            globalLight.color = color;
        }

        void RebuildHotspots()
        {
            foreach (Hotspot hotspot in hotspots)
            {
                hotspot.gameObject.SetActive(false);
                Destroy(hotspot.gameObject);
            }
            hotspots.Clear();

            if (IsAuthored)
            {
                authored.BuildHotspots(hotspots, hotspotRoot, FrameKey);
                foreach (var hotspot in hotspots) hotspot.SetDebugVisible(DebugHotspots);
                return;
            }

            foreach (HotspotDef def in CurrentDef.Hotspots)
            {
                var map = FrameKey == null ? null : HitMap.Find(FrameKey, def.Id);
                if (Current == ViewId.Window && room.CurtainsClosed &&
                    (def.Id == RoomContent.WindowGlass || def.Id == RoomContent.CurtainRight)) continue;
                Hotspot hotspot = map != null ? Hotspot.FromMap(def, map, hotspotRoot) : Hotspot.Create(def, hotspotRoot);
                hotspot.SetDebugVisible(DebugHotspots);
                hotspots.Add(hotspot);
            }
        }

        void OnDestroy()
        {
            if (room != null) room.Changed -= RefreshFrame;
            authored?.RestoreColors();
            authored?.SetVisible(true);
        }

        SpriteRenderer CreateRenderer(string objectName, int sortingOrder)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(transform, false);
            var spriteRenderer = go.AddComponent<SpriteRenderer>();
            spriteRenderer.sortingOrder = sortingOrder;
            return spriteRenderer;
        }
    }
}
