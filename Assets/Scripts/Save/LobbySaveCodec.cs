using System;
using LobbyDemo.Domain;
using LobbyDemo.UI;
using UnityEngine;

namespace LobbyDemo.Save
{
    /// <summary>
    /// 저장 payload(JSON). 형식 버전은 cloudsave 봉투(SaveFormat)가 관리하므로 여기에는 두지 않는다.
    /// 필드 이름이 곧 v1 계약이다. 바꾸면 SaveFormat 버전을 올리고 변환을 등록한다.
    /// </summary>
    [Serializable]
    internal sealed class LobbySaveData
    {
        public string kind;
        public int[] baseStats;
        public int questProgress;
        public int blessingStacks;
        public long randomState;
        public string[] reports;
        public int unread;
        public int completedQuests;
    }

    public static class LobbySaveCodec
    {
        public const string Kind = "lobby";

        /// <summary>읽을 때 쓰는 "누락" 표시. JsonUtility는 없는 필드를 건드리지 않으므로 이 값이 남으면 누락이다.</summary>
        private const int Missing = -1;

        public static string Encode(LobbySaveState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            return JsonUtility.ToJson(new LobbySaveData
            {
                kind = Kind,
                baseStats = state.Roster.BaseStats,
                questProgress = state.Roster.QuestProgress,
                blessingStacks = state.Roster.BlessingStacks,
                randomState = state.Roster.RandomState,
                reports = state.Progress.Reports,
                unread = state.Progress.Unread,
                completedQuests = state.Progress.CompletedQuests,
            });
        }

        /// <summary>JSON을 읽고 도메인 규칙까지 검사한다. 실패하면 state는 null이고 error에 이유가 있다.</summary>
        public static bool TryDecode(string json, out LobbySaveState state, out string error)
        {
            state = null;
            if (string.IsNullOrEmpty(json))
            {
                error = "payload: 비어 있음";
                return false;
            }

            var data = new LobbySaveData
            {
                questProgress = Missing,
                blessingStacks = Missing,
                randomState = Missing,
                unread = Missing,
                completedQuests = Missing,
            };

            try
            {
                JsonUtility.FromJsonOverwrite(json, data);
            }
            catch (Exception e)
            {
                error = $"payload: JSON 아님 ({e.GetType().Name})";
                return false;
            }

            error = MissingField(data);
            if (error != null) return false;

            var candidate = new LobbySaveState(
                new HeroRosterSnapshot(data.baseStats, data.questProgress, data.blessingStacks, (uint)data.randomState),
                new LobbyProgress(data.reports, data.unread, data.completedQuests));

            error = HeroRosterSnapshot.Validate(candidate.Roster) ?? LobbyProgress.Validate(candidate.Progress, LobbyViewModel.MaxReports);
            if (error != null) return false;

            state = candidate;
            return true;
        }

        private static string MissingField(LobbySaveData d)
        {
            if (d.kind != Kind) return $"payload: kind '{d.kind}'";
            if (d.baseStats == null) return "payload: baseStats 없음";
            if (d.reports == null) return "payload: reports 없음";
            if (d.questProgress == Missing) return "payload: questProgress 없음";
            if (d.blessingStacks == Missing) return "payload: blessingStacks 없음";
            if (d.unread == Missing) return "payload: unread 없음";
            if (d.completedQuests == Missing) return "payload: completedQuests 없음";
            if (d.randomState < 1 || d.randomState > uint.MaxValue) return $"payload: randomState {d.randomState}";
            return null;
        }
    }
}
