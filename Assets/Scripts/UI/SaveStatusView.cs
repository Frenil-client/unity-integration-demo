using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LobbyDemo.UI
{
    /// <summary>
    /// 저장 상태 띠. 불러오기 중, 손상 확인, 저장 실패, 저장 불가 실행을 알린다.
    /// 버튼은 한 번 누르면 꺼진다(중복 클릭으로 새 게임이 두 번 만들어지지 않게).
    /// </summary>
    public sealed class SaveStatusView : MonoBehaviour
    {
        [SerializeField] private GameObject _panel;
        [SerializeField] private TextMeshProUGUI _message;
        [SerializeField] private Button _action;
        [SerializeField] private TextMeshProUGUI _actionLabel;

        private Action _onAction;

        public bool IsVisible => _panel != null && _panel.activeSelf;

        public string Message => _message != null ? _message.text : null;

        public bool ActionInteractable => _action != null && _action.gameObject.activeSelf && _action.interactable;

        private void Awake()
        {
            if (_action != null) _action.onClick.AddListener(OnActionClicked);
        }

        private void OnDestroy()
        {
            if (_action != null) _action.onClick.RemoveListener(OnActionClicked);
        }

        /// <summary>글만 보인다.</summary>
        public void ShowMessage(string message)
        {
            _onAction = null;
            SetContent(message, null);
        }

        /// <summary>글과 버튼. 버튼은 한 번 누르면 꺼지고 onAction을 부른다.</summary>
        public void ShowAction(string message, string actionLabel, Action onAction)
        {
            _onAction = onAction;
            SetContent(message, actionLabel);
        }

        public void Hide()
        {
            _onAction = null;
            if (_panel != null) _panel.SetActive(false);
        }

        /// <summary>테스트와 개발 명령에서 버튼 클릭을 흉내 낸다. 실제 클릭과 같은 경로다.</summary>
        public void Press() => _action.onClick.Invoke();

        private void SetContent(string message, string actionLabel)
        {
            _panel.SetActive(true);
            _message.text = message;

            bool hasAction = actionLabel != null;
            _action.gameObject.SetActive(hasAction);
            _action.interactable = hasAction;
            if (hasAction) _actionLabel.text = actionLabel;
        }

        private void OnActionClicked()
        {
            if (!_action.interactable) return;

            _action.interactable = false;
            var callback = _onAction;
            _onAction = null;
            callback?.Invoke();
        }
    }
}
