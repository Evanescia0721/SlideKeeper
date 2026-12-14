// 轻量控制台断言工具，负责统计并打印阶段3各项测试的 PASS/FAIL 明细
using System;

namespace SlideKeeper.Viewer.Tests
{
    internal static class TestAssert
    {
        public static int PassedCount { get; private set; }
        public static int FailedCount { get; private set; }

        public static void True(bool condition, string caseName)
        {
            if (condition)
            {
                Pass(caseName);
            }
            else
            {
                Fail(caseName, "期望 true，实际 false");
            }
        }

        public static void False(bool condition, string caseName)
        {
            if (!condition)
            {
                Pass(caseName);
            }
            else
            {
                Fail(caseName, "期望 false，实际 true");
            }
        }

        public static void Equal<T>(T expected, T actual, string caseName)
        {
            if (object.Equals(expected, actual))
            {
                Pass(caseName);
            }
            else
            {
                Fail(caseName, string.Format("期望 [{0}]，实际 [{1}]", expected, actual));
            }
        }

        public static void Fail(string caseName, string reason)
        {
            FailedCount++;
            Console.WriteLine("[FAIL] " + caseName + " -> " + reason);
        }

        private static void Pass(string caseName)
        {
            PassedCount++;
            Console.WriteLine("[PASS] " + caseName);
        }
    }
}
