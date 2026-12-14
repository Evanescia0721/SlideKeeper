using System;
using System.Collections.Generic;
using System.Threading;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 后台线程分页提取协调器：防重入/防过期回调（generation 令牌）+ BeginInvoke 回 UI 线程。
    /// </summary>
    internal sealed class AiPageLoadRunner
    {
        private readonly Func<Action, bool> _submitBackground;
        private readonly Action<Action> _marshalToUi;
        private long _generation;

        public AiPageLoadRunner()
            : this(DefaultSubmitBackground, null)
        {
        }

        internal AiPageLoadRunner(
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

        public void CancelPending()
        {
            Interlocked.Increment(ref _generation);
        }

        public bool StartLoad(
            string filePath,
            Func<string, List<CoursePage>> extractPagesFunc,
            Action<string, List<CoursePage>> onCompletedOnUi,
            Action<Action> marshalToUiOverride = null)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            Func<string, List<CoursePage>> extractor = extractPagesFunc ?? CoursewarePageExtractor.ExtractPages;
            Action<Action> effectiveMarshal = marshalToUiOverride ?? _marshalToUi;
            long generation = Interlocked.Increment(ref _generation);

            bool submitted = false;
            try
            {
                submitted = _submitBackground(() =>
                {
                    List<CoursePage> pages;
                    try
                    {
                        pages = extractor(filePath) ?? new List<CoursePage>();
                    }
                    catch
                    {
                        pages = new List<CoursePage>();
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

                            onCompletedOnUi?.Invoke(filePath, pages);
                        });
                    }
                    catch
                    {
                        // 窗口销毁阶段忽略跨线程投递异常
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
