using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace StillAwake
{
    /// <summary>Наведение мыши на пункт меню — выбрать его, как стрелками.</summary>
    public sealed class MenuItemHover : MonoBehaviour, IPointerEnterHandler
    {
        public Action Entered;

        public void OnPointerEnter(PointerEventData eventData) => Entered?.Invoke();
    }
}
