using System;
using System.Collections.Generic;

namespace StillAwake
{
    /// <summary>Состояние комнаты и героини за одну ночь — источник истины для сталкера и UI.</summary>
    public sealed class RoomState
    {
        public bool LightOn = true;
        public enum CurtainPosition { Open, Half, Closed }
        public CurtainPosition Curtains;
        public bool CurtainsClosed => Curtains == CurtainPosition.Closed;
        public bool CurtainsHalf => Curtains == CurtainPosition.Half;
        public bool DoorLocked;
        public bool TableMoved;
        public bool FlashlightOn;
        /// <summary>Разбито стекло (окно или зеркало) — из него взят осколок.</summary>
        public bool GlassBroken;
        public HideSpot Hidden = HideSpot.None;

        /// <summary>Шум 0–100. Растёт от действий, затухает со временем.</summary>
        public float Noise;

        /// <summary>Области, которые уже обысканы.</summary>
        public readonly HashSet<string> Looted = new HashSet<string>();

        /// <summary>Свет, шторы, дверь — всё, что меняет картинку.</summary>
        public event Action Changed;

        public void NotifyChanged() => Changed?.Invoke();
    }
}
