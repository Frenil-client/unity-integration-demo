using System;
using Frenil.PlatformServices;
using Frenil.PlatformServices.CloudSave;
using LobbyDemo.Domain;
using LobbyDemo.Glue;
using LobbyDemo.Save;
using LobbyDemo.UI;
using UnityEngine;

namespace LobbyDemo.Bootstrap
{
    /// <summary>
    /// 씬의 진입점. 저장을 먼저 불러오고, 그 결과로 ViewModel을 만들어 로비 화면에 주입한다.
    ///
    /// 순서: 로비 입력 막기, 저장 서비스 초기화, 불러오기, 결과 판정(SaveLoadPolicy), ViewModel 생성과 주입,
    /// 레드닷 브리지, 저장 예약 연결, 입력 열기. 손상이면 유저가 "새로 시작"을 누를 때까지 ViewModel을 만들지 않는다.
    /// await마다 이 오브젝트가 파괴됐는지 확인한다(불러오는 중 씬이 내려가면 아무것도 붙이지 않는다).
    /// </summary>
    public sealed class LobbyDemoBootstrap : MonoBehaviour
    {
        /// <summary>저장 슬롯 이름.</summary>
        public const string Slot = "lobby";

        /// <summary>
        /// 저장 형식 버전. payload 필드, 소환 표의 순서와 초기값, 난수 알고리즘이 바뀌면 올리고 변환을 등록한다.
        /// </summary>
        public const int FormatVersion = 1;

        [Tooltip("ViewModel을 주입할 로비 화면")]
        [SerializeField] private LobbyView _lobbyView;

        [Tooltip("불러오기 중, 손상 확인, 저장 실패를 알리는 띠")]
        [SerializeField] private SaveStatusView _status;

        [Tooltip("로비 버튼 영역. 불러오기 전과 손상 확인 전에는 막는다")]
        [SerializeField] private CanvasGroup _lobbyInput;

        // 시험 전용(InternalsVisibleTo). 실제 저장 폴더 대신 임시 폴더, 불러오기 전에 기다릴 지점.
        internal static ISlotStore TestStore;
        internal static Func<Awaitable> TestBeforeLoad;

        private LobbyViewModel _viewModel;
        private LobbyRedDotBridge _redDotBridge;
        private LobbySaveScheduler _scheduler;
        private bool _showingSaveFailure;

        /// <summary>판정 결과. 불러오기가 끝나기 전에는 null.</summary>
        internal LoadDecision? Decision { get; private set; }

        internal LobbyViewModel ViewModel => _viewModel;

        internal LobbySaveScheduler Scheduler => _scheduler;

        internal SaveStatusView Status => _status;

        internal CanvasGroup LobbyInput => _lobbyInput;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            TestStore = null;
            TestBeforeLoad = null;
        }

        private async void Start()
        {
            if (_lobbyView == null || _status == null || _lobbyInput == null)
            {
                Debug.LogError("[LobbyDemo] 부트스트랩의 참조가 비어 있습니다.", this);
                return;
            }

            SetInput(false);
            _status.ShowMessage("저장을 불러오는 중입니다.");

            LoadDecision decision;
            try
            {
                PlatformCloudSave.Configure(new SaveFormat(FormatVersion), TestStore);
                var init = await PlatformServices.InitializeAsync();
                if (this == null) return;

                if (!init.IsSuccess)
                {
                    decision = SaveLoadPolicy.InitFailed(init);
                }
                else
                {
                    if (TestBeforeLoad != null)
                    {
                        await TestBeforeLoad();
                        if (this == null) return;
                    }

                    var loaded = await PlatformCloudSave.Service.LoadAsync(Slot);
                    if (this == null) return;
                    decision = SaveLoadPolicy.Decide(loaded);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (this == null) return;
                decision = new LoadDecision(LoadOutcome.Unavailable, null, $"{e.GetType().Name}: {e.Message}");
            }

            Apply(decision);
        }

        private void Apply(LoadDecision decision)
        {
            Decision = decision;
            if (decision.Detail != null) Debug.Log($"[LobbyDemo] 불러오기 {decision.Outcome}: {decision.Detail}");

            switch (decision.Outcome)
            {
                case LoadOutcome.CorruptEnvelope:
                case LoadOutcome.InvalidPayload:
                    // 확인 전에는 ViewModel을 만들지 않는다. 로비 입력은 막힌 채로 둔다.
                    _status.ShowAction("저장 데이터가 손상돼 불러올 수 없습니다. 새로 시작하면 기존 저장을 덮어씁니다.",
                        "새로 시작", StartFresh);
                    return;

                case LoadOutcome.Unavailable:
                    StartGame(null, null, canSave: false);
                    _status.ShowMessage("저장을 불러올 수 없어 새로 시작합니다. 이번 실행은 저장되지 않습니다.");
                    return;

                case LoadOutcome.RestoredFromBackup:
                    StartGame(decision.Roster, decision.State.Progress, canSave: true);
                    _status.ShowAction("마지막 저장이 손상돼 바로 전 저장을 불러왔습니다.", "확인", _status.Hide);
                    return;

                default:
                    StartGame(decision.Roster, decision.State?.Progress, canSave: true);
                    _status.Hide();
                    return;
            }
        }

        private void StartFresh()
        {
            if (this == null || _viewModel != null) return;

            StartGame(null, null, canSave: true);
            _status.ShowMessage("새로 시작했습니다. 저장하는 중입니다.");
            _showingSaveFailure = true; // 첫 저장이 성공하면 띠를 닫는다.
            _scheduler.Request();
        }

        /// <summary>roster가 null이면 새 게임. 복원은 판정(SaveLoadPolicy)에서 이미 끝났다.</summary>
        private void StartGame(HeroRoster roster, LobbyProgress progress, bool canSave)
        {
            if (_viewModel != null) return;

            _viewModel = roster != null ? new LobbyViewModel(roster, progress) : new LobbyViewModel();
            _lobbyView.Initialize(_viewModel, takeOwnership: true);
            _redDotBridge = new LobbyRedDotBridge(_viewModel);

            _scheduler = new LobbySaveScheduler(_viewModel.CaptureSave, json => PlatformCloudSave.Service.SaveAsync(Slot, json))
            {
                Enabled = canSave,
            };
            _scheduler.Completed += OnSaved;
            _viewModel.StateChanged += _scheduler.Request;

            SetInput(true);
            if (canSave) LobbyDevCommands.Run(this);
        }

        private void OnSaved(Result<SaveWriteResult> result)
        {
            if (this == null) return;

            if (Debug.isDebugBuild)
                Debug.Log($"[LobbyDemo] 저장 {result} {_scheduler.LastElapsedMs:F2}ms");

            if (!result.IsSuccess)
            {
                Debug.LogWarning($"[LobbyDemo] 저장 실패: {result}");
                _showingSaveFailure = true;
                _status.ShowAction("저장하지 못했습니다. 다음 변경 때도 다시 시도합니다.", "다시 시도", _scheduler.Request);
                return;
            }

            if (_showingSaveFailure)
            {
                _showingSaveFailure = false;
                _status.Hide();
            }
        }

        private void SetInput(bool enabled)
        {
            _lobbyInput.interactable = enabled;
            _lobbyInput.blocksRaycasts = enabled;
        }

        private void OnDestroy()
        {
            if (_viewModel != null && _scheduler != null) _viewModel.StateChanged -= _scheduler.Request;

            _scheduler?.Dispose();
            _scheduler = null;
            _redDotBridge?.Dispose();
            _redDotBridge = null;
            _viewModel = null; // View가 소유하고 Dispose한다.
        }
    }
}
