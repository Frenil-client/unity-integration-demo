using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Frenil.PlatformServices;
using Frenil.PlatformServices.CloudSave;
using LobbyDemo.Domain;
using LobbyDemo.Save;
using LobbyDemo.UI;
using NUnit.Framework;
using StatSystem;
using UnityEngine;

namespace LobbyDemo.Tests
{
    /// <summary>1관문 저장과 복구(설계 05). 서비스가 필요 없는 것은 순수 C#으로, 파일 동작은 실제 local-file 서비스로 본다.</summary>
    public class LobbySaveTests
    {
        // ---------------------------------------------------------------- 난수

        [Test]
        public void XorShift_FixedSeed_ProducesKnownVector()
        {
            var rng = new XorShift32(HeroRoster.InitialRandomState);

            Assert.AreEqual(472757172u, rng.NextUInt());
            Assert.AreEqual(3778524601u, rng.NextUInt());
            Assert.AreEqual(3885191513u, rng.NextUInt());
            Assert.AreEqual(3885191513u, rng.State);
        }

        [Test]
        public void XorShift_ZeroSeed_IsReplaced()
        {
            Assert.AreNotEqual(0u, new XorShift32(0).State);
        }

        // ---------------------------------------------------------------- Roster

        private static HeroRoster Played(int enhances, int blessings)
        {
            var roster = new HeroRoster();
            roster.Summon();
            for (int i = 0; i < enhances; i++) roster.EnhanceRandomHero();
            roster.AddBlessing(blessings);
            return roster;
        }

        private static HeroRoster Restore(HeroRosterSnapshot snapshot)
        {
            Assert.IsTrue(HeroRoster.TryRestore(snapshot, out var roster, out var error), error);
            return roster;
        }

        [Test]
        public void Roster_RoundTrip_KeepsBaseFinalAndProgress()
        {
            var original = Played(enhances: 20, blessings: 2);
            var restored = Restore(original.Capture());

            Assert.AreEqual(original.Heroes.Count, restored.Heroes.Count);
            Assert.AreEqual(original.BlessingStacks, restored.BlessingStacks);
            Assert.AreEqual(original.EnhancementsUntilQuest, restored.EnhancementsUntilQuest);
            for (int h = 0; h < original.Heroes.Count; h++)
            {
                Assert.AreEqual(original.Heroes[h].Name, restored.Heroes[h].Name);
                foreach (var id in Hero.RatedStats)
                {
                    Assert.AreEqual(original.Heroes[h].Stats.GetBaseValue(id).Round(), restored.Heroes[h].Stats.GetBaseValue(id).Round(), $"{h} {id} 기본값");
                    Assert.AreEqual(original.Heroes[h].ValueOf(id), restored.Heroes[h].ValueOf(id), $"{h} {id} 최종값(축복 한 번만)");
                }
            }
        }

        [Test]
        public void Roster_RoundTrip_NextEnhancementsMatchUninterruptedRun()
        {
            var original = Played(enhances: 7, blessings: 0);
            var restored = Restore(original.Capture());

            for (int i = 0; i < 10; i++)
            {
                var a = original.EnhanceRandomHero();
                var b = restored.EnhanceRandomHero();
                Assert.AreEqual(a.Hero.Name, b.Hero.Name, $"{i}번째 대상");
                Assert.AreEqual(a.StatId, b.StatId, $"{i}번째 능력치");
                Assert.AreEqual(a.Amount, b.Amount, $"{i}번째 증가량");
                Assert.AreEqual(a.QuestCompleted, b.QuestCompleted, $"{i}번째 임무");
            }
        }

        [Test]
        public void Roster_AtCapWithBlessing_FailedEnhanceStillAdvancesRandom_AndStaysValid()
        {
            // 모든 기본값이 상한 근처, 축복 5중첩. 강화가 실패해도 난수는 움직이고, 저장 값은 계속 검증을 통과해야 한다.
            int count = 2 * Hero.RatedStats.Count;
            var stats = new int[count];
            for (int i = 0; i < count; i++) stats[i] = Hero.MaxStat - 1;
            var roster = Restore(new HeroRosterSnapshot(stats, 0, 5, 12345u));

            uint before = roster.Capture().RandomState;
            for (int i = 0; i < 200; i++) roster.EnhanceRandomHero();
            var after = roster.Capture();

            Assert.AreNotEqual(before, after.RandomState);
            Assert.IsNull(HeroRosterSnapshot.Validate(after));
            foreach (int value in after.BaseStats) Assert.LessOrEqual(value, Hero.MaxStat);
        }

        private static int[] ValidStats(int heroes)
        {
            var stats = new int[heroes * Hero.RatedStats.Count];
            for (int h = 0; h < heroes; h++)
            {
                var initial = HeroRoster.SummonableAt(h).BaseStats;
                Array.Copy(initial, 0, stats, h * initial.Length, initial.Length);
            }
            return stats;
        }

        private static IEnumerable<TestCaseData> InvalidSnapshots()
        {
            yield return new TestCaseData(new HeroRosterSnapshot(null, 0, 0, 1)).SetName("Snapshot_NullStats");
            yield return new TestCaseData(new HeroRosterSnapshot(new int[7], 0, 0, 1)).SetName("Snapshot_LengthNotMultipleOf4");
            yield return new TestCaseData(new HeroRosterSnapshot(ValidStats(1), 0, 0, 1)).SetName("Snapshot_OneHero");
            yield return new TestCaseData(new HeroRosterSnapshot(new int[7 * 4], 0, 0, 1)).SetName("Snapshot_SevenHeroes");
            var low = ValidStats(2); low[0] -= 1;
            yield return new TestCaseData(new HeroRosterSnapshot(low, 0, 0, 1)).SetName("Snapshot_BelowInitial");
            var high = ValidStats(2); high[3] = Hero.MaxStat + 1;
            yield return new TestCaseData(new HeroRosterSnapshot(high, 0, 0, 1)).SetName("Snapshot_AboveCap");
            yield return new TestCaseData(new HeroRosterSnapshot(ValidStats(2), HeroRoster.EnhancementsPerQuest, 0, 1)).SetName("Snapshot_QuestProgressTooHigh");
            yield return new TestCaseData(new HeroRosterSnapshot(ValidStats(2), -1, 0, 1)).SetName("Snapshot_QuestProgressNegative");
            yield return new TestCaseData(new HeroRosterSnapshot(ValidStats(2), 0, -1, 1)).SetName("Snapshot_BlessingNegative");
            yield return new TestCaseData(new HeroRosterSnapshot(ValidStats(2), 0, HeroRosterSnapshot.MaxBlessingStacks + 1, 1)).SetName("Snapshot_BlessingTooHigh");
            yield return new TestCaseData(new HeroRosterSnapshot(ValidStats(2), 0, 0, 0)).SetName("Snapshot_RandomStateZero");
        }

        [TestCaseSource(nameof(InvalidSnapshots))]
        public void Roster_InvalidSnapshot_IsRejected(HeroRosterSnapshot snapshot)
        {
            Assert.IsFalse(HeroRoster.TryRestore(snapshot, out var roster, out var error));
            Assert.IsNull(roster);
            Assert.IsNotNull(error);
        }

        [Test]
        public void Roster_SummonTable_IsTheV1Contract()
        {
            // 저장 형식 v1은 소환 표의 순서와 초기값을 영웅의 정체로 쓴다. 표를 바꾸면 이 테스트가 깨지고, 형식 버전을 올려야 한다.
            var expected = new (string, int[])[]
            {
                ("카일런", new[] { 620, 180, 540, 210 }),
                ("세리아", new[] { 190, 700, 320, 260 }),
                ("이든", new[] { 580, 240, 360, 190 }),
                ("루미나", new[] { 210, 610, 400, 480 }),
                ("가레스", new[] { 700, 150, 610, 230 }),
                ("하렌", new[] { 640, 300, 340, 200 }),
            };

            Assert.AreEqual(expected.Length, HeroRoster.SummonableCount);
            for (int i = 0; i < expected.Length; i++)
            {
                var actual = HeroRoster.SummonableAt(i);
                Assert.AreEqual(expected[i].Item1, actual.Name);
                CollectionAssert.AreEqual(expected[i].Item2, actual.BaseStats);
            }
        }

        // ---------------------------------------------------------------- ViewModel

        private static LobbyViewModel RoundTrip(LobbyViewModel vm)
        {
            string json = LobbySaveCodec.Encode(vm.CaptureSave());
            Assert.IsTrue(LobbySaveCodec.TryDecode(json, out var state, out var error), error);
            return new LobbyViewModel(Restore(state.Roster), state.Progress);
        }

        [Test]
        public void ViewModel_RoundTrip_KeepsReportsUnreadQuestsAndCards()
        {
            using var vm = new LobbyViewModel();
            vm.SummonNextHero();
            for (int i = 0; i < 9; i++) vm.EnhanceRandomHero();
            vm.ClaimDailyQuests();
            for (int i = 0; i < 3; i++) vm.EnhanceRandomHero();

            using var restored = RoundTrip(vm);

            Assert.AreEqual(vm.Cards.Count, restored.Cards.Count);
            for (int i = 0; i < vm.Cards.Count; i++)
                Assert.AreEqual(vm.Cards[i].CombatPower.Value, restored.Cards[i].CombatPower.Value, $"카드 {i} 전투력");
            CollectionAssert.AreEqual(vm.CaptureSave().Progress.Reports, restored.CaptureSave().Progress.Reports);
            Assert.AreEqual(vm.UnreadRewards.Value, restored.UnreadRewards.Value);
            Assert.AreEqual(vm.CompletedDailyQuests.Value, restored.CompletedDailyQuests.Value);
            Assert.AreEqual(vm.RemainingSummons.Value, restored.RemainingSummons.Value);
        }

        [Test]
        public void ViewModel_OpenedPopup_SavesReadState()
        {
            using var vm = new LobbyViewModel();
            for (int i = 0; i < 4; i++) vm.EnhanceRandomHero();
            vm.OpenRewardPopup();

            using var restored = RoundTrip(vm);

            Assert.AreEqual(0, restored.UnreadRewards.Value);
            Assert.AreEqual(vm.Reports.Count, restored.Reports.Count);
            Assert.IsFalse(restored.IsRewardPopupOpen.Value, "팝업 열림은 저장하지 않는다");
        }

        private static LobbyViewModel WithReports(int count, int unread)
        {
            var reports = new string[count];
            for (int i = 0; i < count; i++) reports[i] = $"기록 {i}";
            return new LobbyViewModel(new HeroRoster(), new LobbyProgress(reports, unread, 0));
        }

        private static void EnhanceUntilReport(LobbyViewModel vm)
        {
            string last = vm.Reports.Count > 0 ? vm.Reports[vm.Reports.Count - 1] : null;
            for (int i = 0; i < 50; i++)
            {
                vm.EnhanceRandomHero();
                if (vm.Reports.Count > 0 && vm.Reports[vm.Reports.Count - 1] != last) return;
            }
            Assert.Fail("강화가 기록을 남기지 않았다");
        }

        [Test]
        public void Reports_AddWithReadItemsLeft_CountsOnlyNewAsUnread()
        {
            using var vm = WithReports(5, unread: 0);

            EnhanceUntilReport(vm);

            Assert.AreEqual(6, vm.Reports.Count);
            Assert.AreEqual(1, vm.UnreadRewards.Value);
        }

        [Test]
        public void Reports_AtLimit_DropsOldestReadFirst()
        {
            using var vm = WithReports(LobbyViewModel.MaxReports, unread: 1);

            EnhanceUntilReport(vm);

            Assert.AreEqual(LobbyViewModel.MaxReports, vm.Reports.Count);
            Assert.AreEqual("기록 1", vm.Reports[0], "가장 오래된 기록이 버려진다");
            Assert.AreEqual(2, vm.UnreadRewards.Value);
            using var restored = RoundTrip(vm);
            Assert.AreEqual(2, restored.UnreadRewards.Value);
        }

        [Test]
        public void Reports_AtLimitAllUnread_StaysWithinList()
        {
            using var vm = WithReports(LobbyViewModel.MaxReports, unread: LobbyViewModel.MaxReports);

            EnhanceUntilReport(vm);

            Assert.AreEqual(LobbyViewModel.MaxReports, vm.Reports.Count);
            Assert.AreEqual(LobbyViewModel.MaxReports, vm.UnreadRewards.Value);
        }

        [Test]
        public void StateChanged_FiresForEveryEnhanceAttempt_IncludingCapped()
        {
            int count = 2 * Hero.RatedStats.Count;
            var stats = new int[count];
            for (int i = 0; i < count; i++) stats[i] = Hero.MaxStat;
            using var vm = new LobbyViewModel(Restore(new HeroRosterSnapshot(stats, 0, 0, 7u)), LobbyProgress.Empty);
            int fired = 0;
            vm.StateChanged += () => fired++;

            vm.EnhanceRandomHero();

            Assert.AreEqual(0, vm.Reports.Count, "상한이라 기록은 없다");
            Assert.AreEqual(1, fired, "난수가 바뀌었으니 저장 대상이다");
        }

        // ---------------------------------------------------------------- 코덱

        private static string ValidJson()
        {
            using var vm = new LobbyViewModel();
            vm.EnhanceRandomHero();
            return LobbySaveCodec.Encode(vm.CaptureSave());
        }

        [TestCase("questProgress")]
        [TestCase("blessingStacks")]
        [TestCase("randomState")]
        [TestCase("unread")]
        [TestCase("completedQuests")]
        [TestCase("baseStats")]
        [TestCase("reports")]
        [TestCase("kind")]
        public void Codec_MissingField_IsRejected(string field)
        {
            string json = ValidJson();
            const string value = "(\\[[^\\]]*\\]|\"[^\"]*\"|-?\\d+)";
            string removed = Regex.Replace(json, $",\"{field}\":{value}|\"{field}\":{value},", string.Empty);
            Assert.AreNotEqual(json, removed, "필드를 지우지 못했다");

            Assert.IsFalse(LobbySaveCodec.TryDecode(removed, out var state, out var error));
            Assert.IsNull(state);
            StringAssert.Contains(field, error);
        }

        [TestCase("")]
        [TestCase("not json")]
        [TestCase("{\"kind\":\"other\"}")]
        public void Codec_Garbage_IsRejected(string json)
        {
            Assert.IsFalse(LobbySaveCodec.TryDecode(json, out _, out var error));
            Assert.IsNotNull(error);
        }

        [Test]
        public void Codec_OutOfRangeValue_IsRejected()
        {
            string json = Regex.Replace(ValidJson(), "\"questProgress\":\\d+", "\"questProgress\":5");
            Assert.IsFalse(LobbySaveCodec.TryDecode(json, out _, out var error));
            StringAssert.Contains("임무 진행", error);
        }

        // ---------------------------------------------------------------- 정책 표

        private static Result<SaveData> Loaded(string payload, bool fromBackup = false)
        {
            var envelope = new SaveEnvelope(1, 3, new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc), "dev", "_guest", payload);
            return Result<SaveData>.Ok(new SaveData("lobby", envelope, payload, SaveSource.Local, 0, false, fromBackup));
        }

        private static Result<SaveData> Failed(string code, ErrorKind kind = ErrorKind.Sdk) =>
            Result<SaveData>.Fail(kind, "test", "local-file", code);

        [Test]
        public void Policy_Table()
        {
            string valid = ValidJson();

            AssertDecision(SaveLoadPolicy.Decide(Result<SaveData>.Ok(null)), LoadOutcome.NewGame, canSave: true, confirm: false);
            AssertDecision(SaveLoadPolicy.Decide(Loaded(valid)), LoadOutcome.Restored, canSave: true, confirm: false);
            AssertDecision(SaveLoadPolicy.Decide(Loaded(valid, fromBackup: true)), LoadOutcome.RestoredFromBackup, canSave: true, confirm: false);
            AssertDecision(SaveLoadPolicy.Decide(Loaded("{\"kind\":\"lobby\"}")), LoadOutcome.InvalidPayload, canSave: true, confirm: true);
            AssertDecision(SaveLoadPolicy.Decide(Failed("SAVE_CORRUPT")), LoadOutcome.CorruptEnvelope, canSave: true, confirm: true);
            AssertDecision(SaveLoadPolicy.Decide(Failed("SAVE_FUTURE_FORMAT", ErrorKind.NotSupported)), LoadOutcome.Unavailable, canSave: false, confirm: false);
            AssertDecision(SaveLoadPolicy.Decide(Failed("SAVE_MIGRATION")), LoadOutcome.Unavailable, canSave: false, confirm: false);
            AssertDecision(SaveLoadPolicy.Decide(Failed("SAVE_IO")), LoadOutcome.Unavailable, canSave: false, confirm: false);
            AssertDecision(SaveLoadPolicy.InitFailed(Result.Fail(ErrorKind.Sdk, "init")), LoadOutcome.Unavailable, canSave: false, confirm: false);

            Assert.IsNotNull(SaveLoadPolicy.Decide(Loaded(valid)).Roster, "판정 안에서 복원까지 끝낸다");
            Assert.IsNotNull(SaveLoadPolicy.Decide(Loaded(valid, fromBackup: true)).Roster);
            Assert.IsNull(SaveLoadPolicy.Decide(Result<SaveData>.Ok(null)).Roster);
        }

        private static void AssertDecision(LoadDecision decision, LoadOutcome outcome, bool canSave, bool confirm)
        {
            Assert.AreEqual(outcome, decision.Outcome);
            Assert.AreEqual(canSave, decision.CanSave, $"{outcome} 저장 허용");
            Assert.AreEqual(confirm, decision.NeedsConfirmation, $"{outcome} 확인 필요");
        }

        // ---------------------------------------------------------------- 저장 예약

        private sealed class FakeSaves
        {
            public readonly List<string> Saved = new List<string>();
            public AwaitableCompletionSource<Result<SaveWriteResult>> Pending;
            public bool Hold;

            public Awaitable<Result<SaveWriteResult>> Save(string json)
            {
                Saved.Add(json);
                Pending = new AwaitableCompletionSource<Result<SaveWriteResult>>();
                if (!Hold) Pending.SetResult(Result<SaveWriteResult>.Ok(new SaveWriteResult("lobby", Saved.Count, false)));
                return Pending.Awaitable;
            }

            public void Complete() => Pending.SetResult(Result<SaveWriteResult>.Ok(new SaveWriteResult("lobby", Saved.Count, false)));
        }

        private static LobbySaveState StateWithQuests(int quests) =>
            new LobbySaveState(new HeroRoster().Capture(), new LobbyProgress(Array.Empty<string>(), 0, quests));

        [Test]
        public void Scheduler_RequestsDuringSave_MergeIntoOneWithLatestState()
        {
            var saves = new FakeSaves { Hold = true };
            int quests = 1;
            var completed = new List<Result<SaveWriteResult>>();
            using var scheduler = new LobbySaveScheduler(() => StateWithQuests(quests), saves.Save) { Enabled = true };
            scheduler.Completed += completed.Add;

            scheduler.Request();
            quests = 2; scheduler.Request();
            quests = 3; scheduler.Request();
            quests = 4; scheduler.Request();
            Assert.AreEqual(1, saves.Saved.Count, "첫 저장이 끝나기 전에는 하나뿐");

            saves.Hold = false;
            saves.Complete();

            Assert.AreEqual(2, saves.Saved.Count, "기다리던 요청 셋이 하나로 합쳐진다");
            StringAssert.Contains("\"completedQuests\":4", saves.Saved[1], "마지막 상태를 저장한다");
            Assert.AreEqual(2, completed.Count);
            Assert.IsFalse(scheduler.IsRunning);
        }

        [Test]
        public void Scheduler_Disabled_DoesNotSave()
        {
            var saves = new FakeSaves();
            using var scheduler = new LobbySaveScheduler(() => StateWithQuests(0), saves.Save) { Enabled = false };

            scheduler.Request();

            Assert.AreEqual(0, saves.Saved.Count);
        }

        [Test]
        public void Scheduler_CaptureThrows_ReportsFailure_AndNextRequestWorks()
        {
            var saves = new FakeSaves();
            bool fail = true;
            var completed = new List<Result<SaveWriteResult>>();
            using var scheduler = new LobbySaveScheduler(
                () => fail ? throw new InvalidOperationException("boom") : StateWithQuests(1), saves.Save) { Enabled = true };
            scheduler.Completed += completed.Add;

            scheduler.Request();
            Assert.AreEqual(1, completed.Count);
            Assert.IsFalse(completed[0].IsSuccess);
            Assert.IsFalse(scheduler.IsRunning, "예외 뒤에도 실행 표시가 풀린다");

            fail = false;
            scheduler.Request();
            Assert.AreEqual(1, saves.Saved.Count);
            Assert.IsTrue(completed[1].IsSuccess);
        }

        [Test]
        public void Scheduler_DisposedWhileSaving_DoesNotCaptureAgainOrReport()
        {
            var saves = new FakeSaves { Hold = true };
            int captures = 0;
            var completed = new List<Result<SaveWriteResult>>();
            var scheduler = new LobbySaveScheduler(() => { captures++; return StateWithQuests(0); }, saves.Save) { Enabled = true };
            scheduler.Completed += completed.Add;

            scheduler.Request();
            scheduler.Request();
            scheduler.Dispose();
            saves.Hold = false;
            saves.Complete();

            Assert.AreEqual(1, captures);
            Assert.AreEqual(0, completed.Count);
        }

        // ---------------------------------------------------------------- 실제 파일(local-file)

        private const string DeviceKey = "frenil.platform-services.cloudsave.device";
        private const string Slot = "lobby";
        private string _root;
        private string _savedDeviceId;
        private bool _hadDeviceId;
        private PlatformServicesProfile _profile;

        [SetUp]
        public void SetUp()
        {
            _root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "lobbydemo-tests-" + Guid.NewGuid().ToString("N"));
            _hadDeviceId = PlayerPrefs.HasKey(DeviceKey);
            _savedDeviceId = PlayerPrefs.GetString(DeviceKey, null);
        }

        [TearDown]
        public void TearDown()
        {
            PlatformCloudSave.Configure(null);
            if (_profile != null) UnityEngine.Object.DestroyImmediate(_profile);
            _profile = null;
            if (_hadDeviceId) PlayerPrefs.SetString(DeviceKey, _savedDeviceId);
            else PlayerPrefs.DeleteKey(DeviceKey);
            if (System.IO.Directory.Exists(_root)) System.IO.Directory.Delete(_root, true);
        }

        private static T Run<T>(Awaitable<T> task)
        {
            var awaiter = task.GetAwaiter();
            Assert.IsTrue(awaiter.IsCompleted, "local-file 흐름은 즉시 끝나야 한다");
            return awaiter.GetResult();
        }

        /// <summary>서비스를 새로 만든다. 다시 부르면 앱 재시작과 같다(같은 임시 폴더).</summary>
        private ICloudSaveService Launch()
        {
            // EditMode에서는 RuntimeInitializeOnLoadMethod 등록이 돌지 않는다. 플레이 때와 같은 모듈과 제공자를 직접 등록한다.
            CategoryRegistry.Register(new CloudSaveModule());
            ProviderRegistry.Register(CloudSaveCategory.Id, "local-file", context => new Frenil.PlatformServices.CloudSave.LocalFile.LocalFileCloudSaveProvider(context));

            if (_profile == null)
            {
                _profile = ScriptableObject.CreateInstance<PlatformServicesProfile>();
                _profile.SetProviders(CloudSaveCategory.Id, new[] { new ProviderEntry("local-file") });
            }

            PlatformCloudSave.Configure(new SaveFormat(1), new FileSlotStore(_root));
            Assert.IsTrue(Run(PlatformServices.InitializeAsync(_profile)).IsSuccess);
            return PlatformCloudSave.Service;
        }

        private static void Save(ICloudSaveService service, LobbyViewModel vm) =>
            Assert.IsTrue(Run(service.SaveAsync(Slot, LobbySaveCodec.Encode(vm.CaptureSave()))).IsSuccess);

        private static LoadDecision Load(ICloudSaveService service) => SaveLoadPolicy.Decide(Run(service.LoadAsync(Slot)));

        private string MainPath => new FileSlotStore(_root).PathOf(PlatformServices.Player.PlayerId ?? "_guest", Slot);

        private string BackupPath => System.IO.Path.ChangeExtension(MainPath, ".bak");

        private void CorruptMain(string text = "broken-main") => System.IO.File.WriteAllText(MainPath, text);

        private void CorruptBackup(string text = "broken-bak") => System.IO.File.WriteAllText(BackupPath, text);

        [Test]
        public void Files_SaveRestartLoad_SameState()
        {
            var service = Launch();
            Assert.AreEqual(LoadOutcome.NewGame, Load(service).Outcome);

            using var vm = new LobbyViewModel();
            vm.SummonNextHero();
            for (int i = 0; i < 5; i++) vm.EnhanceRandomHero();
            Save(service, vm);

            var decision = Load(Launch());
            Assert.AreEqual(LoadOutcome.Restored, decision.Outcome);
            Assert.AreEqual(LobbySaveCodec.Encode(vm.CaptureSave()), LobbySaveCodec.Encode(decision.State));
        }

        [Test]
        public void Files_MainCorrupted_RestoresPreviousSave()
        {
            var service = Launch();
            using var vm = new LobbyViewModel();
            vm.EnhanceRandomHero();
            Save(service, vm);
            string first = LobbySaveCodec.Encode(vm.CaptureSave());
            vm.SummonNextHero();
            Save(service, vm);

            CorruptMain();
            var decision = Load(Launch());

            Assert.AreEqual(LoadOutcome.RestoredFromBackup, decision.Outcome);
            Assert.AreEqual(first, LobbySaveCodec.Encode(decision.State));
        }

        [Test]
        public void Files_BothCorrupted_StartFreshRepairsMain_AndKeepsBrokenBackup()
        {
            var service = Launch();
            using var vm = new LobbyViewModel();
            Save(service, vm);
            Save(service, vm);
            CorruptMain();
            CorruptBackup();

            service = Launch();
            Assert.AreEqual(LoadOutcome.CorruptEnvelope, Load(service).Outcome);

            using var fresh = new LobbyViewModel();
            Save(service, fresh);
            Assert.AreEqual(LoadOutcome.Restored, Load(Launch()).Outcome);

            // 깨진 본 파일에 쓰는 저장은 백업을 건드리지 않고 본 파일만 고친다(패키지 Repair). 백업은 깨진 그대로다.
            Assert.AreEqual("broken-bak", System.IO.File.ReadAllText(BackupPath));
            CorruptMain();
            Assert.AreEqual(LoadOutcome.CorruptEnvelope, Load(Launch()).Outcome);
        }

        [Test]
        public void Files_InvalidPayload_StartFreshPushesItToBackup_PreviousGoodSaveIsLost()
        {
            var service = Launch();
            using var vm = new LobbyViewModel();
            Save(service, vm); // 정상 A
            Assert.IsTrue(Run(service.SaveAsync(Slot, "{\"kind\":\"lobby\"}")).IsSuccess); // 봉투는 정상, 내용 불량 B

            service = Launch();
            Assert.AreEqual(LoadOutcome.InvalidPayload, Load(service).Outcome);

            using var fresh = new LobbyViewModel();
            Save(service, fresh); // C. B가 백업으로 밀리고 A는 사라진다
            Assert.AreEqual(LoadOutcome.Restored, Load(Launch()).Outcome);
            Assert.AreEqual("{\"kind\":\"lobby\"}", SaveEnvelope.Deserialize(System.IO.File.ReadAllText(BackupPath)).Payload, "백업은 B");

            CorruptMain();
            Assert.AreEqual(LoadOutcome.InvalidPayload, Load(Launch()).Outcome, "백업은 B(불량)이고 A로는 돌아갈 수 없다");
        }

        [Test]
        public void Files_V1Fixture_FromWindowsBuild_StillLoads()
        {
            // 2026-12-18 Windows 개발 빌드(-lobbydemo-smoke)가 실제로 쓴 저장. 형식이나 소환 표를 바꾸면 이 파일이 깨지지 않게 변환을 등록해야 한다.
            string fixture = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../docs/fixtures/lobby_v1.sav"));
            Assert.IsTrue(System.IO.File.Exists(fixture), fixture);
            Launch();
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(MainPath));
            System.IO.File.Copy(fixture, MainPath);

            var decision = Load(Launch());

            Assert.AreEqual(LoadOutcome.Restored, decision.Outcome);
            Assert.AreEqual(3, decision.Roster.Heroes.Count);
            Assert.AreEqual(4, decision.State.Progress.Reports.Length);
            Assert.AreEqual(4, decision.State.Progress.Unread);
            Assert.AreEqual(1, decision.State.Progress.CompletedQuests);
            Assert.AreEqual(709766551u, decision.State.Roster.RandomState);
        }
    }
}
