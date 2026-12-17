using System;
using System.Diagnostics;
using Frenil.PlatformServices;
using Frenil.PlatformServices.CloudSave;
using UnityEngine;

namespace LobbyDemo.Save
{
    /// <summary>
    /// 저장 요청을 하나씩 처리한다. 저장이 도는 동안 온 요청은 "한 번 더" 표시 하나로 합치고,
    /// 끝난 뒤 그 시점의 상태를 다시 찍어 저장한다. 상태는 메인 스레드(Awaitable 이어짐)에서 찍는다.
    ///
    /// local-file은 저장이 같은 프레임에 끝나 합치기가 거의 일어나지 않는다. 클라우드 제공자로 바꾸면
    /// 업로드 대기 동안 요청이 쌓이므로 그때 의미가 있다.
    /// </summary>
    public sealed class LobbySaveScheduler : IDisposable
    {
        private readonly Func<LobbySaveState> _capture;
        private readonly Func<string, Awaitable<Result<SaveWriteResult>>> _save;

        private bool _running;
        private bool _pending;
        private bool _disposed;

        public LobbySaveScheduler(Func<LobbySaveState> capture, Func<string, Awaitable<Result<SaveWriteResult>>> save)
        {
            _capture = capture ?? throw new ArgumentNullException(nameof(capture));
            _save = save ?? throw new ArgumentNullException(nameof(save));
        }

        /// <summary>false면 요청을 버린다(손상 확인 전, 저장 불가 실행).</summary>
        public bool Enabled { get; set; }

        /// <summary>저장 한 번이 끝날 때마다(성공, 실패, 예외를 실패로 바꾼 것 모두).</summary>
        public event Action<Result<SaveWriteResult>> Completed;

        public bool IsRunning => _running;

        /// <summary>마지막 저장의 캡처, 직렬화, SaveAsync 전체 시간(ms). 개발 빌드와 에디터에서만 잰다(그 밖에서는 0).</summary>
        public double LastElapsedMs { get; private set; }

        public void Request()
        {
            if (_disposed || !Enabled) return;

            if (_running)
            {
                _pending = true;
                return;
            }

            Run();
        }

        private async void Run()
        {
            _running = true;
            try
            {
                do
                {
                    _pending = false;
                    if (_disposed) break;

                    var result = await SaveOnce();
                    if (_disposed) break;

                    try
                    {
                        Completed?.Invoke(result);
                    }
                    catch (Exception e)
                    {
                        UnityEngine.Debug.LogException(e);
                    }
                }
                while (_pending && Enabled);
            }
            finally
            {
                _running = false;
            }
        }

        private async Awaitable<Result<SaveWriteResult>> SaveOnce()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            long start = Stopwatch.GetTimestamp();
#endif
            Result<SaveWriteResult> result;
            try
            {
                string json = LobbySaveCodec.Encode(_capture());
                result = await _save(json);
            }
            catch (Exception e)
            {
                result = Result<SaveWriteResult>.Fail(ErrorKind.Sdk, $"저장 중 예외: {e.GetType().Name}: {e.Message}");
            }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
            LastElapsedMs = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
#endif
            return result;
        }

        public void Dispose()
        {
            _disposed = true;
            _pending = false;
            Completed = null;
        }
    }
}
