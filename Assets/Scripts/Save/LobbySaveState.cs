using System;
using LobbyDemo.Domain;

namespace LobbyDemo.Save
{
    /// <summary>ViewModel이 들고 있는 저장 대상(보상 기록, 미확인 수, 완료 임무 수). 팝업 열림 여부는 담지 않는다.</summary>
    public sealed class LobbyProgress
    {
        /// <summary>완료 임무 수의 검증 상한. 능력치 상한 때문에 실제로 닿는 값(약 700)보다 크게 둔다.</summary>
        public const int MaxCompletedQuests = 1000;

        /// <summary>기록 한 줄의 검증 상한(글자 수).</summary>
        public const int MaxReportLength = 200;

        public static readonly LobbyProgress Empty = new LobbyProgress(Array.Empty<string>(), 0, 0);

        public LobbyProgress(string[] reports, int unread, int completedQuests)
        {
            Reports = reports;
            Unread = unread;
            CompletedQuests = completedQuests;
        }

        public string[] Reports { get; }

        public int Unread { get; }

        public int CompletedQuests { get; }

        /// <summary>이 게임이 만들 수 있는 값이면 null, 아니면 첫 번째 위반 이유.</summary>
        public static string Validate(LobbyProgress p, int maxReports)
        {
            if (p == null) return "progress: 없음";
            if (p.Reports == null) return "progress: 기록 배열 없음";
            if (p.Reports.Length > maxReports) return $"progress: 기록 {p.Reports.Length}개 (최대 {maxReports})";

            foreach (var report in p.Reports)
            {
                if (string.IsNullOrEmpty(report) || report.Length > MaxReportLength)
                    return "progress: 빈 기록이나 너무 긴 기록";
            }

            if (p.Unread < 0 || p.Unread > p.Reports.Length) return $"progress: 미확인 {p.Unread} (0~{p.Reports.Length})";
            if (p.CompletedQuests < 0 || p.CompletedQuests > MaxCompletedQuests) return $"progress: 완료 임무 {p.CompletedQuests}";
            return null;
        }
    }

    /// <summary>한 번에 저장하는 상태 전체.</summary>
    public sealed class LobbySaveState
    {
        public LobbySaveState(HeroRosterSnapshot roster, LobbyProgress progress)
        {
            Roster = roster;
            Progress = progress;
        }

        public HeroRosterSnapshot Roster { get; }

        public LobbyProgress Progress { get; }
    }
}
