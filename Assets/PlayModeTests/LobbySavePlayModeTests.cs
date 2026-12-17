using System;
using System.Collections;
using System.IO;
using Frenil.PlatformServices.CloudSave;
using LobbyDemo.Bootstrap;
using LobbyDemo.Glue;
using LobbyDemo.Save;
using NUnit.Framework;
using RedDotSystem;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LobbyDemo.PlayModeTests
{
    /// <summary>
    /// 실제 씬(설정 에셋, 서비스 초기화, 주입, 레드닷)을 임시 저장 폴더로 돌린다.
    /// 씬을 다시 로드하는 것은 프로세스 재시작이 아니다. 재시작 확인은 Windows 빌드에서 따로 한다.
    /// </summary>
    public class LobbySavePlayModeTests
    {
        private const string Scene = "LobbyDemo";
        private const string DeviceKey = "frenil.platform-services.cloudsave.device";
        private string _root;
        private bool _hadDeviceId;
        private string _savedDeviceId;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "lobbydemo-play-" + Guid.NewGuid().ToString("N"));
            LobbyDemoBootstrap.TestStore = new FileSlotStore(_root);
            LobbyDemoBootstrap.TestBeforeLoad = null;
            // 서비스는 처음 초기화할 때 저장 위치를 정한다. 테스트마다 새 임시 폴더를 쓰도록 서비스를 다시 만든다.
            Frenil.PlatformServices.PlatformServices.Build();
            _hadDeviceId = PlayerPrefs.HasKey(DeviceKey);
            _savedDeviceId = PlayerPrefs.GetString(DeviceKey, null);
        }

        [TearDown]
        public void TearDown()
        {
            LobbyDemoBootstrap.TestStore = null;
            LobbyDemoBootstrap.TestBeforeLoad = null;
            if (_hadDeviceId) PlayerPrefs.SetString(DeviceKey, _savedDeviceId);
            else PlayerPrefs.DeleteKey(DeviceKey);
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        private string MainPath => new FileSlotStore(_root).PathOf("_guest", LobbyDemoBootstrap.Slot);

        private static LobbyDemoBootstrap Bootstrap => Object.FindFirstObjectByType<LobbyDemoBootstrap>();

        private static IEnumerator LoadAndWait()
        {
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            float limit = Time.realtimeSinceStartup + 10f;
            while (Bootstrap == null || Bootstrap.Decision == null)
            {
                Assert.Less(Time.realtimeSinceStartup, limit, "불러오기가 끝나지 않았다");
                yield return null;
            }
        }

        /// <summary>EventSystem 포인터 클릭과 같은 경로(Button.OnPointerClick). CanvasGroup이 막으면 아무 일도 없다.</summary>
        private static void Click(string buttonName)
        {
            var target = GameObject.Find(buttonName);
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
        }

        private static int Summary => RedDotTree.GetNode(LobbyRedDotBridge.SummaryNode).Count;

        [UnityTest]
        public IEnumerator Reload_RestoresSameState_AndRedDots()
        {
            yield return LoadAndWait();
            Assert.AreEqual(LoadOutcome.NewGame, Bootstrap.Decision.Value.Outcome);

            Click("SummonButton");
            for (int i = 0; i < 4; i++) Click("EnhanceButton");
            yield return null;

            var vm = Bootstrap.ViewModel;
            int cards = vm.Cards.Count;
            int unread = vm.UnreadRewards.Value;
            int quests = vm.CompletedDailyQuests.Value;
            int redDots = Summary;
            string saved = LobbySaveCodec.Encode(vm.CaptureSave());
            Assert.IsTrue(File.Exists(MainPath), "버튼 동작 뒤 저장 파일이 있어야 한다");

            yield return LoadAndWait();

            Assert.AreEqual(LoadOutcome.Restored, Bootstrap.Decision.Value.Outcome);
            var restored = Bootstrap.ViewModel;
            Assert.AreEqual(cards, restored.Cards.Count);
            Assert.AreEqual(unread, restored.UnreadRewards.Value);
            Assert.AreEqual(quests, restored.CompletedDailyQuests.Value);
            Assert.AreEqual(redDots, Summary, "레드닷 합계");
            Assert.AreEqual(saved, LobbySaveCodec.Encode(restored.CaptureSave()));
            Assert.IsTrue(Bootstrap.LobbyInput.interactable);
            Assert.IsFalse(Bootstrap.Status.IsVisible);
        }

        [UnityTest]
        public IEnumerator BeforeLoadCompletes_InputIsBlocked_AndViewNotBound()
        {
            var gate = new AwaitableCompletionSource();
            LobbyDemoBootstrap.TestBeforeLoad = () => gate.Awaitable;

            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            yield return null;

            Assert.IsNull(Bootstrap.ViewModel);
            Assert.IsFalse(Bootstrap.LobbyInput.interactable);
            Assert.IsTrue(Bootstrap.Status.IsVisible);
            // ViewModel이 없어도 클릭이 막히는지 따로 보려고 시험용 리스너를 붙인다(CanvasGroup.interactable의 효과).
            int clicks = 0;
            var summon = GameObject.Find("SummonButton").GetComponent<Button>();
            summon.onClick.AddListener(() => clicks++);
            Click("SummonButton");
            Assert.AreEqual(0, clicks, "불러오기 전 클릭은 버튼에 닿지 않는다");
            Assert.IsFalse(File.Exists(MainPath));

            gate.SetResult();
            float limit = Time.realtimeSinceStartup + 10f;
            while (Bootstrap.Decision == null)
            {
                Assert.Less(Time.realtimeSinceStartup, limit);
                yield return null;
            }

            Assert.IsNotNull(Bootstrap.ViewModel);
            Assert.IsTrue(Bootstrap.LobbyInput.interactable);
            Click("SummonButton");
            Assert.AreEqual(1, clicks, "불러온 뒤에는 같은 클릭이 닿는다");
        }

        [UnityTest]
        public IEnumerator SceneLeftWhileLoading_LaterCompletion_AttachesNothing()
        {
            var gate = new AwaitableCompletionSource();
            LobbyDemoBootstrap.TestBeforeLoad = () => gate.Awaitable;

            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            yield return null;
            var lobby = SceneManager.GetActiveScene();

            // 불러오기 대기 중 다른 씬으로 넘어간다(씬 전체가 내려간다).
            var other = SceneManager.CreateScene("Other");
            SceneManager.SetActiveScene(other);
            yield return SceneManager.UnloadSceneAsync(lobby);
            Assert.IsNull(Bootstrap);

            gate.SetResult();
            yield return null;
            yield return null;

            Assert.IsNull(Object.FindFirstObjectByType<LobbyDemo.UI.LobbyView>());
            Assert.IsFalse(File.Exists(MainPath), "저장도 하지 않는다");
        }

        [UnityTest]
        public IEnumerator FutureFormat_IsRejected_AndPlayNeverOverwritesIt()
        {
            // 이 게임보다 새 형식(2)의 저장. 새 게임으로 진행하되 이 실행에서는 어떤 저장도 하지 않아야 한다.
            string future = new SaveEnvelope(LobbyDemoBootstrap.FormatVersion + 1, 9,
                new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc), "other-device", null, "{\"kind\":\"lobby\"}").Serialize();
            Directory.CreateDirectory(Path.GetDirectoryName(MainPath));
            File.WriteAllText(MainPath, future);

            yield return LoadAndWait();

            Assert.AreEqual(LoadOutcome.Unavailable, Bootstrap.Decision.Value.Outcome);
            Assert.IsTrue(Bootstrap.Status.IsVisible, "저장되지 않는다는 띠가 남는다");
            Assert.IsTrue(Bootstrap.LobbyInput.interactable, "조작은 허용");

            Click("SummonButton");
            for (int i = 0; i < 4; i++) Click("EnhanceButton");
            yield return null;

            Assert.AreEqual(3, Bootstrap.ViewModel.Cards.Count, "클릭은 게임에 반영된다");
            Assert.AreEqual(future, File.ReadAllText(MainPath), "미래 형식 저장은 그대로");
            Assert.IsFalse(File.Exists(Path.ChangeExtension(MainPath, ".bak")), "백업도 만들지 않는다");
        }

        [UnityTest]
        public IEnumerator Corrupt_BlocksUntilStartFresh_ThenSaves()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MainPath));
            File.WriteAllText(MainPath, "broken");
            File.WriteAllText(Path.ChangeExtension(MainPath, ".bak"), "broken");

            yield return LoadAndWait();

            Assert.AreEqual(LoadOutcome.CorruptEnvelope, Bootstrap.Decision.Value.Outcome);
            Assert.IsNull(Bootstrap.ViewModel, "확인 전에는 게임을 만들지 않는다");
            Assert.IsFalse(Bootstrap.LobbyInput.interactable);
            Assert.IsTrue(Bootstrap.Status.ActionInteractable);

            Click("SummonButton");
            Assert.IsNull(Bootstrap.ViewModel, "확인 전 로비 클릭은 막힌다");

            Bootstrap.Status.Press();
            var first = Bootstrap.ViewModel;
            Bootstrap.Status.Press(); // 중복 클릭
            yield return null;

            Assert.IsNotNull(first);
            Assert.AreSame(first, Bootstrap.ViewModel, "두 번 눌러도 새 게임은 하나");
            Assert.IsTrue(Bootstrap.LobbyInput.interactable);
            Assert.IsFalse(Bootstrap.Status.IsVisible, "첫 저장 성공 뒤 띠를 닫는다");

            yield return LoadAndWait();
            Assert.AreEqual(LoadOutcome.Restored, Bootstrap.Decision.Value.Outcome);
        }
    }
}
