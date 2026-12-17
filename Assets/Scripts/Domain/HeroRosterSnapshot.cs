namespace LobbyDemo.Domain
{
    /// <summary>
    /// <see cref="HeroRoster"/>의 저장용 값. 순수 데이터라 Unity 직렬화와 상관없이 검증하고 시험한다.
    /// 영웅은 소환 표 순서로 저장되므로 이름과 종류는 담지 않는다(저장 형식 v1의 계약).
    /// </summary>
    public sealed class HeroRosterSnapshot
    {
        /// <summary>축복 중첩의 검증 상한. 능력치 상한 때문에 실제 플레이로 닿는 값(약 700)보다 크게 둔다.</summary>
        public const int MaxBlessingStacks = 1000;

        public HeroRosterSnapshot(int[] baseStats, int questProgress, int blessingStacks, uint randomState)
        {
            BaseStats = baseStats;
            QuestProgress = questProgress;
            BlessingStacks = blessingStacks;
            RandomState = randomState;
        }

        /// <summary>영웅마다 <see cref="Hero.RatedStats"/> 순서의 기본값 4개를 이어 붙인 배열.</summary>
        public int[] BaseStats { get; }

        public int QuestProgress { get; }

        public int BlessingStacks { get; }

        public uint RandomState { get; }

        /// <summary>이 게임이 만들 수 있는 값이면 null, 아니면 첫 번째 위반 이유.</summary>
        public static string Validate(HeroRosterSnapshot s)
        {
            if (s == null) return "roster: 없음";
            if (s.BaseStats == null) return "roster: 능력치 배열 없음";

            int per = Hero.RatedStats.Count;
            if (s.BaseStats.Length % per != 0) return $"roster: 능력치 개수 {s.BaseStats.Length}가 {per}의 배수가 아님";

            int heroCount = s.BaseStats.Length / per;
            if (heroCount < 2 || heroCount > HeroRoster.SummonableCount)
                return $"roster: 영웅 수 {heroCount} (2~{HeroRoster.SummonableCount})";

            for (int h = 0; h < heroCount; h++)
            {
                var initial = HeroRoster.SummonableAt(h).BaseStats;
                for (int i = 0; i < per; i++)
                {
                    int value = s.BaseStats[h * per + i];
                    if (value < initial[i] || value > Hero.MaxStat)
                        return $"roster: 영웅 {h} 능력치 {i} = {value} ({initial[i]}~{Hero.MaxStat})";
                }
            }

            if (s.QuestProgress < 0 || s.QuestProgress >= HeroRoster.EnhancementsPerQuest)
                return $"roster: 임무 진행 {s.QuestProgress}";
            if (s.BlessingStacks < 0 || s.BlessingStacks > MaxBlessingStacks)
                return $"roster: 축복 {s.BlessingStacks}";
            if (s.RandomState == 0)
                return "roster: 난수 상태 0 (필드 누락)";

            return null;
        }
    }
}
