using System;
using System.Threading;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 协调全盘扫描确认搬运的后台执行与 UI 状态切换（防重入、可注入后台调度器与 UI 封送器）。
    /// </summary>
    internal sealed class DriveSweepConfirmationRunner
    {
        private readonly Func<Action, bool> _submitBackground;
        private readonly Action<Action> _marshalToUi;
        private int _isRunning;

        public DriveSweepConfirmationRunner()
            : this(DefaultSubmitBackground, null)
        {
        }

        internal DriveSweepConfirmationRunner(
            Func<Action, bool> submitBackground,
            Action<Action> marshalToUi)
        {
            _submitBackground = submitBackground ?? DefaultSubmitBackground;
            _marshalToUi = marshalToUi ?? (action => action?.Invoke());
        }

        public bool IsRunning => Volatile.Read(ref _isRunning) != 0;

        public bool StartAsync(
            Func<DriveSweepConfirmResult> executePreview,
            Action<bool> setUiBusyState,
            Action<DriveSweepConfirmResult, Exception> onCompletedOnUi,
            Action<Action> marshalToUiOverride = null)
        {
            if (executePreview == null)
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _isRunning, 1, 0) != 0)
            {
                return false;
            }

            Action<Action> effectiveMarshal = marshalToUiOverride ?? _marshalToUi;

            try
            {
                setUiBusyState?.Invoke(true);
            }
            catch
            {
                // UI 状态更新异常不阻断后台执行
            }

            bool submitted = false;
            try
            {
                submitted = _submitBackground(() =>
                {
                    DriveSweepConfirmResult result = null;
                    Exception error = null;
                    try
                    {
                        result = executePreview();
                    }
                    catch (Exception ex)
                    {
                        error = ex;
                    }
                    finally
                    {
                        Interlocked.Exchange(ref _isRunning, 0);
                    }

                    try
                    {
                        effectiveMarshal(() =>
                        {
                            try
                            {
                                setUiBusyState?.Invoke(false);
                            }
                            finally
                            {
                                onCompletedOnUi?.Invoke(result, error);
                            }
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

            if (!submitted)
            {
                Interlocked.Exchange(ref _isRunning, 0);
                try
                {
                    setUiBusyState?.Invoke(false);
                }
                catch
                {
                }

                return false;
            }

            return true;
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
