// 自研轻量断言工具，负责记录并打印每项测试的 PASS/FAIL 明细
using System;

namespace SlideKeeper.Core.Tests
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

        public static void Null(object actual, string caseName)
        {
            if (actual == null)
            {
                Pass(caseName);
            }
            else
            {
                Fail(caseName, string.Format("期望 null，实际 [{0}]", actual));
            }
        }

        public static void NotNull(object actual, string caseName)
        {
            if (actual != null)
            {
                Pass(caseName);
            }
            else
            {
                Fail(caseName, "期望非 null，实际 null");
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
