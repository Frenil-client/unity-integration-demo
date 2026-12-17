using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Frenil.PlatformServices;
using Frenil.PlatformServices.CloudSave;
using LobbyDemo.Save;
using LobbyDemo.UI;
using Unity.Profiling;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LobbyDemo.Bootstrap
{
    /// <summary>
    /// 개발 빌드 전용 실행 인자. Windows 빌드를 껐다 켜는 확인과 저장 비용 측정을 같은 절차로 반복하려고 둔다.
    /// 릴리스 빌드와 에디터에서는 아무것도 하지 않고, 저장이 허용된 실행에서만 돈다(부트스트랩이 확인).
    ///   -lobbydemo-smoke         소환 1회, 강화 4회(실제 저장 경로) 뒤 상태를 로그에 쓰고 종료
    ///   -lobbydemo-report        불러온 상태를 로그에 쓰고 종료
    ///   -lobbydemo-measure       임시 폴더를 쓰는 저장 서비스로 다시 만든 뒤 빈 상태와 최대 상태(영웅 6, 기록 100)
    ///                            저장을 20회씩 재고 종료. 실제 저장 폴더와 화면의 ViewModel은 건드리지 않는다
    ///   -lobbydemo-shot <경로>   smoke, report와 함께 쓰면 종료 전 화면을 PNG로 남긴다
    /// </summary>
    internal static class LobbyDevCommands
    {
        private const string MeasureSlot = "lobby";
        private const int Samples = 20;

        public static void Run(LobbyDemoBootstrap bootstrap)
        {
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-lobbydemo-smoke") >= 0) Smoke(bootstrap);
            else if (Array.IndexOf(args, "-lobbydemo-report") >= 0) Report(bootstrap);
            else if (Array.IndexOf(args, "-lobbydemo-measure") >= 0) Measure();
#endif
        }

        internal static string Summary(LobbyDemoBootstrap bootstrap)
        {
            var vm = bootstrap.ViewModel;
            var save = vm.CaptureSave();
            var sb = new StringBuilder();
            sb.Append($"outcome={bootstrap.Decision?.Outcome} heroes={vm.Cards.Count} power=");
            for (int i = 0; i < vm.Cards.Count; i++) sb.Append(i == 0 ? "" : ",").Append(vm.Cards[i].CombatPower.Value);
            sb.Append($" reports={vm.Reports.Count} unread={vm.UnreadRewards.Value} quests={vm.CompletedDailyQuests.Value}");
            sb.Append($" blessing={save.Roster.BlessingStacks} progress={save.Roster.QuestProgress} rng={save.Roster.RandomState}");
            return sb.ToString();
        }

        private static async void Report(LobbyDemoBootstrap bootstrap)
        {
            Debug.Log($"[LobbyDemo] REPORT {Summary(bootstrap)}");

            var args = Environment.GetCommandLineArgs();
            int shot = Array.IndexOf(args, "-lobbydemo-shot");
            if (shot >= 0 && shot + 1 < args.Length)
            {
                await Awaitable.NextFrameAsync();
                await Awaitable.EndOfFrameAsync();
                ScreenCapture.CaptureScreenshot(args[shot + 1]);
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();
            }

            Application.Quit();
        }

        private static void Smoke(LobbyDemoBootstrap bootstrap)
        {
            var vm = bootstrap.ViewModel;
            vm.SummonNextHero();
            for (int i = 0; i < 4; i++) vm.EnhanceRandomHero();
            Report(bootstrap);
        }

        private static async void Measure()
        {
            string realRoot = new FileSlotStore().Root;
            string realBefore = Snapshot(realRoot);
            string tempRoot = Path.Combine(Path.GetTempPath(), "lobbydemo-measure-" + Guid.NewGuid().ToString("N"));
            bool valid = true;

            try
            {
                // 측정은 임시 폴더의 별도 서비스에서 한다(실제 저장과 같은 코드 경로, 다른 위치).
                PlatformCloudSave.Configure(new SaveFormat(LobbyDemoBootstrap.FormatVersion), new FileSlotStore(tempRoot));
                PlatformServices.Build();
                var init = await PlatformServices.InitializeAsync();
                if (!init.IsSuccess)
                {
                    Debug.LogError($"[LobbyDemo] MEASURE 초기화 실패 {init}");
                    valid = false;
                    return;
                }

                valid = await MeasureAll();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                valid = false;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    valid = false;
                }

                bool untouched = realBefore == Snapshot(realRoot);
                Debug.Log($"[LobbyDemo] MEASURE {(valid && untouched ? "VALID" : "INVALID")} 실제 저장 폴더 변경 없음={untouched}");
                Application.Quit();
            }
        }

        /// <summary>폴더 안 모든 파일의 이름과 내용. 측정 전후 비교용.</summary>
        private static string Snapshot(string root)
        {
            if (!Directory.Exists(root)) return "(없음)";
            var sb = new StringBuilder();
            foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                sb.Append(file).Append('\n').Append(File.ReadAllText(file)).Append('\n');
            return sb.ToString();
        }

        private static async Awaitable<bool> MeasureAll()
        {
            using var allocRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");

            long idle = 0;
            for (int i = 0; i < Samples; i++)
            {
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();
                idle = Math.Max(idle, allocRecorder.LastValue);
            }
            Debug.Log($"[LobbyDemo] MEASURE idle-frame allocMax={idle}B (저장 없는 프레임의 할당. 아래 값에서 빼서 읽는다)");

            bool valid;
            using (var empty = new LobbyViewModel())
                valid = await MeasureOnce("empty", empty, allocRecorder);

            using (var max = new LobbyViewModel())
            {
                while (max.CanSummon.Value) max.SummonNextHero();
                for (int guard = 0; max.Reports.Count < LobbyViewModel.MaxReports && guard < 10000; guard++)
                    max.EnhanceRandomHero();

                if (max.Reports.Count < LobbyViewModel.MaxReports)
                {
                    Debug.LogError($"[LobbyDemo] MEASURE max: 기록 {max.Reports.Count}개에서 멈춰 측정하지 않음");
                    return false;
                }

                valid &= await MeasureOnce("max", max, allocRecorder);
            }

            return valid;
        }

        /// <summary>20회 모두 성공해야 true. 하나라도 실패하면 값은 참고로만 남기고 무효로 표시한다.</summary>
        private static async Awaitable<bool> MeasureOnce(string label, LobbyViewModel vm, ProfilerRecorder allocRecorder)
        {
            double total = 0, max = 0;
            long allocMax = 0, allocTotal = 0;
            int ok = 0, length = 0;
            for (int i = 0; i < Samples; i++)
            {
                // 저장 하나만 있는 프레임을 만든 뒤, 다음 프레임에 그 프레임의 할당을 읽는다.
                await Awaitable.NextFrameAsync();
                long start = Stopwatch.GetTimestamp();
                string json = LobbySaveCodec.Encode(vm.CaptureSave());
                var result = await PlatformCloudSave.Service.SaveAsync(MeasureSlot, json);
                double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                await Awaitable.NextFrameAsync();
                long alloc = allocRecorder.LastValue;

                if (!result.IsSuccess)
                {
                    Debug.LogWarning($"[LobbyDemo] MEASURE {label} 저장 실패 {result}");
                    continue;
                }

                ok++;
                total += ms;
                max = Math.Max(max, ms);
                allocTotal += alloc;
                allocMax = Math.Max(allocMax, alloc);
                length = json.Length;
            }

            if (ok == 0)
            {
                Debug.LogError($"[LobbyDemo] MEASURE {label}: 성공한 저장 없음");
                return false;
            }

            Debug.Log($"[LobbyDemo] MEASURE {label} ok={ok}/{Samples} payload={length}chars avg={total / ok:F3}ms max={max:F3}ms frameAllocAvg={allocTotal / ok}B frameAllocMax={allocMax}B");
            return ok == Samples;
        }
    }
}
