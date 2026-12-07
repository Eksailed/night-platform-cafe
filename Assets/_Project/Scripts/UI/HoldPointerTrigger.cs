using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace NightPlatform.UI
{
    public class HoldPointerTrigger : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public bool interactable = true;
        private bool _isPressed;

        public event Action OnHoldBegan;
        public event Action OnHoldEnded;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!interactable) return;
            _isPressed = true;
            OnHoldBegan?.Invoke();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_isPressed) return;
            _isPressed = false;
            OnHoldEnded?.Invoke();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            // Keep holding until pointer up for forgiving mobile touch feel.
        }

        private void OnDisable()
        {
            if (_isPressed)
            {
                _isPressed = false;
                OnHoldEnded?.Invoke();
            }
        }
    }
}
