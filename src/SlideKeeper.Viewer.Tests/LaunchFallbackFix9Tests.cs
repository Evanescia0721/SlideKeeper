using System.Collections.Generic;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer.Tests
{
    // v2.1.1 修复9：放映回退系统默认打开必须可感知——判定纯函数 + 批量汇总注明非全屏份数。
    internal static class LaunchFallbackFix9Tests
    {
        public static void RunAll()
        {
            TestShouldWarnShellFallback();
            TestBatchSummaryNotesFallbackCount();
        }

        private static void TestShouldWarnShellFallback()
        {
            TestAssert.True(
                SlideLauncher.ShouldWarnShellFallback(new LaunchResult { Success = true, MethodUsed = LaunchMethod.ShellOpen }),
                "修复9：ShellOpen 成功应提示回退");
            TestAssert.False(
                SlideLauncher.ShouldWarnShellFallback(new LaunchResult { Success = true, MethodUsed = LaunchMethod.WpsSlideshow }),
                "修复9：WPS 放映成功不提示");
            TestAssert.False(
                SlideLauncher.ShouldWarnShellFallback(new LaunchResult { Success = true, MethodUsed = LaunchMethod.PowerPointSlideshow }),
                "修复9：PowerPoint 放映成功不提示");
            TestAssert.False(
                SlideLauncher.ShouldWarnShellFallback(new LaunchResult { Success = false, MethodUsed = LaunchMethod.ShellOpen }),
                "修复9：失败不走回退提示（走错误横幅）");
            TestAssert.False(
                SlideLauncher.ShouldWarnShellFallback(null),
                "修复9：null 结果不提示");
        }

        private static void TestBatchSummaryNotesFallbackCount()
        {
            var items = new List<SlideItem>
            {
                new SlideItem { FullPath = @"D:\课件\数学\a.pptx" },
                new SlideItem { FullPath = @"D:\课件\数学\b.pptx" },
                new SlideItem { FullPath = @"D:\课件\数学\c.pptx" }
            };

            BatchLaunchResult mixed = SlideLauncher.LaunchSlideshowBatchCore(
                items,
                path => path.EndsWith("b.pptx")
                    ? new LaunchResult { Success = true, MethodUsed = LaunchMethod.ShellOpen }
                    : new LaunchResult { Success = true, MethodUsed = LaunchMethod.WpsSlideshow });
            TestAssert.Equal(3, mixed.SucceededCount, "修复9：批量三份全成功");
            TestAssert.Equal(1, mixed.ShellFallbackCount, "修复9：批量回退计数为 1");
            TestAssert.True(mixed.StatusMessage.Contains("非全屏"), "修复9：批量汇总注明非全屏份数");

            BatchLaunchResult clean = SlideLauncher.LaunchSlideshowBatchCore(
                items,
                path => new LaunchResult { Success = true, MethodUsed = LaunchMethod.WpsSlideshow });
            TestAssert.Equal(0, clean.ShellFallbackCount, "修复9：全宿主放映回退计数为 0");
            TestAssert.False(clean.StatusMessage.Contains("非全屏"), "修复9：全宿主放映汇总不提非全屏");
        }
    }
}
