using System;
using System.Threading;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 后台线程 AI 解答询问协调器：generation 令牌防过期覆盖 + BeginInvoke 回 UI 线程。
    /// </summary>
    internal sealed class AiAnswerLoadRunner
    {
        private readonly Func<Action, bool> _submitBackground;
        private readonly Action<Action> _marshalToUi;
        private long _generation;

        public AiAnswerLoadRunner()
            : this(DefaultSubmitBackground, null)
        {
        }

        internal AiAnswerLoadRunner(
            Func<Action, bool> submitBackground,
            Action<Action> marshalToUi)
        {
            _submitBackground = submitBackground ?? DefaultSubmitBackground;
            _marshalToUi = marshalToUi ?? (action => action?.Invoke());
        }

        public long CurrentGeneration
        {
            get { return Interlocked.Read(ref _generation); }
        }

        public long CancelPending()
        {
            return Interlocked.Increment(ref _generation);
        }

        public bool StartAsk(
            AiAnswerRequest request,
            IAiAnswerProvider provider,
            Action<AiAnswerProviderResult> onCompletedOnUi,
            Action<Action> marshalToUiOverride = null)
        {
            if (request == null || provider == null)
            {
                return false;
            }

            Action<Action> effectiveMarshal = marshalToUiOverride ?? _marshalToUi;
            long generation = Interlocked.Increment(ref _generation);

            bool submitted = false;
            try
            {
                submitted = _submitBackground(() =>
                {
                    AiAnswerProviderResult result;
                    try
                    {
                        result = provider.Ask(request) ?? AiAnswerProviderResult.Failed();
                    }
                    catch
                    {
                        result = AiAnswerProviderResult.Failed();
                    }

                    if (Interlocked.Read(ref _generation) != generation)
                    {
                        return;
                    }

                    try
                    {
                        effectiveMarshal(() =>
                        {
                            if (Interlocked.Read(ref _generation) != generation)
                            {
                                return;
                            }

                            onCompletedOnUi?.Invoke(result);
                        });
                    }
                    catch
                    {
                        // 窗口关闭阶段忽略跨线程投递异常
                    }
                });
            }
            catch
            {
                submitted = false;
            }

            return submitted;
        }

        private static bool DefaultSubmitBackground(Action work)
        {
            if (work == null)
            {
                return false;
            }

            return ThreadPool.QueueUserWorkItem(_ => work());
        }
    }
}
