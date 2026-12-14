using System.Collections.Generic;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer.Tests
{
    // v2.1.1 修复8：AI「整份」范围必须拼全文（带页码标记），不再只拼首行大纲。
    // 用例骨架由 AWS Quick Smart 产出，Muse 按项目基建审改（静态调用/命名空间/注册）。
    internal static class AiWholeTextFix8Tests
    {
        public static void RunAll()
        {
            TestWholeScopeIncludesFullTextAndRespectsMaxLength();
            TestWholeScopeFallsBackToFirstLineWhenTextEmpty();
        }

        private static void TestWholeScopeIncludesFullTextAndRespectsMaxLength()
        {
            var pages = new List<CoursePage>
            {
                new CoursePage
                {
                    PageNumber = 1,
                    FirstLine = "第一页概述",
                    Text = "第一页概述\n这是第一页的正文内容，介绍研究背景与目的。"
                },
                new CoursePage
                {
                    PageNumber = 2,
                    FirstLine = "数据分析方法",
                    Text = "数据分析方法\n本章介绍统计检验流程。\n在因子分析前，KMO检验值达到0.85，表明数据适合做因子分析。\n随后进行主成分提取。"
                },
                new CoursePage
                {
                    PageNumber = 3,
                    FirstLine = "结论",
                    Text = "结论\n综上所述，模型拟合效果良好，各项指标均达到预期标准。"
                }
            };

            // ScopeType 是计算属性：EntryMode 非 Page 时即 "whole"，无需也不能赋值。
            var request = new AiAnswerRequest
            {
                Pages = pages,
                PageNumber = 0
            };

            string result = AiTutorPayloadBuilder.BuildPageText(request);

            TestAssert.True(result.Contains("KMO检验值"), "修复8：整份应包含埋在第2页正文中段的独特词 KMO检验值");
            TestAssert.True(result.Contains("第2页"), "修复8：整份应包含第2页的页码标记");
            TestAssert.True(result.Length <= 9000, "修复8：整份总长度应不超过 MaxPageTextLength(9000)");
        }

        private static void TestWholeScopeFallsBackToFirstLineWhenTextEmpty()
        {
            var pages = new List<CoursePage>
            {
                new CoursePage
                {
                    PageNumber = 1,
                    FirstLine = "首行回退标题",
                    Text = "   "
                },
                new CoursePage
                {
                    PageNumber = 2,
                    FirstLine = "第二页首行",
                    Text = "第二页首行\n这是第二页完整正文，用于验证全文未被截断为首行。"
                }
            };

            // ScopeType 是计算属性：EntryMode 非 Page 时即 "whole"，无需也不能赋值。
            var request = new AiAnswerRequest
            {
                Pages = pages,
                PageNumber = 0
            };

            string result = AiTutorPayloadBuilder.BuildPageText(request);

            TestAssert.True(result.Contains("首行回退标题"), "修复8：第1页 Text 为空白时应以 FirstLine 回退出现");
            TestAssert.True(result.Contains("这是第二页完整正文，用于验证全文未被截断为首行。"), "修复8：第2页应保留完整正文而非仅首行");
            TestAssert.True(result.Contains("第1页"), "修复8：第1页页码标记应存在");
            TestAssert.True(result.Contains("第2页"), "修复8：第2页页码标记应存在");
        }
    }
}
