using Frenil.PlatformServices;
using Frenil.PlatformServices.CloudSave;
using LobbyDemo.Domain;

namespace LobbyDemo.Save
{
    public enum LoadOutcome
    {
        /// <summary>저장 없음. 새 게임, 저장 허용.</summary>
        NewGame,

        /// <summary>정상 복원, 저장 허용.</summary>
        Restored,

        /// <summary>본 파일이 깨져 바로 전 저장으로 복원. 안내하고 저장 허용.</summary>
        RestoredFromBackup,

        /// <summary>본 파일과 백업이 모두 깨짐(SAVE_CORRUPT). 확인 전 입력과 저장 금지.</summary>
        CorruptEnvelope,

        /// <summary>파일은 정상인데 내용이 이 게임 규칙에 맞지 않음. 확인 전 입력과 저장 금지. 백업 복원은 지원하지 않는다.</summary>
        InvalidPayload,

        /// <summary>미래 형식, 변환 실패, 입출력 오류, 초기화 실패. 새 게임으로 진행하되 이번 실행은 저장하지 않는다.</summary>
        Unavailable,
    }

    public readonly struct LoadDecision
    {
        public LoadDecision(LoadOutcome outcome, LobbySaveState state, string detail, HeroRoster roster = null)
        {
            Outcome = outcome;
            State = state;
            Detail = detail;
            Roster = roster;
        }

        public LoadOutcome Outcome { get; }

        /// <summary>Restored, RestoredFromBackup일 때만 있다.</summary>
        public LobbySaveState State { get; }

        /// <summary>
        /// 복원을 마친 도메인. Restored, RestoredFromBackup일 때만 있다. 판정 안에서 복원까지 끝내므로
        /// "판정은 통과했는데 복원은 실패"하는 경로가 없다(그 경우는 InvalidPayload).
        /// 판정마다 새로 만들고 ViewModel 하나에만 넘긴다. 같은 판정 값을 두 번 쓰지 않는다.
        /// </summary>
        public HeroRoster Roster { get; }

        /// <summary>로그용 원인(오류 코드나 검증 실패 이유).</summary>
        public string Detail { get; }

        /// <summary>바로 게임을 시작할 수 있는가(아니면 유저 확인을 기다린다).</summary>
        public bool NeedsConfirmation => Outcome == LoadOutcome.CorruptEnvelope || Outcome == LoadOutcome.InvalidPayload;

        /// <summary>이번 실행에서 저장을 허용하는가(확인이 필요한 경우는 확인 뒤 허용).</summary>
        public bool CanSave => Outcome != LoadOutcome.Unavailable;
    }

    /// <summary>불러오기 결과를 데모의 처리로 바꾸는 표(1관문 설계 3-3). 순수 함수라 표 그대로 시험한다.</summary>
    public static class SaveLoadPolicy
    {
        public const string CorruptCode = "SAVE_CORRUPT";

        public static LoadDecision Decide(Result<SaveData> loaded)
        {
            if (!loaded.IsSuccess)
            {
                var error = loaded.Error;
                return error.SdkCode == CorruptCode
                    ? new LoadDecision(LoadOutcome.CorruptEnvelope, null, error.ToString())
                    : new LoadDecision(LoadOutcome.Unavailable, null, error.ToString());
            }

            var data = loaded.Value;
            if (data == null) return new LoadDecision(LoadOutcome.NewGame, null, null);

            if (!LobbySaveCodec.TryDecode(data.Payload, out var state, out var reason))
                return new LoadDecision(LoadOutcome.InvalidPayload, null, reason);
            if (!HeroRoster.TryRestore(state.Roster, out var roster, out reason))
                return new LoadDecision(LoadOutcome.InvalidPayload, null, reason);

            var outcome = data.RestoredFromBackup ? LoadOutcome.RestoredFromBackup : LoadOutcome.Restored;
            return new LoadDecision(outcome, state, data.ToString(), roster);
        }

        /// <summary>서비스 초기화 실패도 같은 표로 넣는다.</summary>
        public static LoadDecision InitFailed(Result init) =>
            new LoadDecision(LoadOutcome.Unavailable, null, init.ToString());
    }
}
