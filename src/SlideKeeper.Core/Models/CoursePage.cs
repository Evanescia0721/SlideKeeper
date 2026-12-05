using System.Collections.Generic;

namespace SlideKeeper.Core.Models
{
    /// <summary>
    /// 课件单页提取结果模型（纯数据，无逻辑）。
    /// </summary>
    public class CoursePage
    {
        public int PageNumber { get; set; }

        public string Text { get; set; }

        public string FirstLine { get; set; }

        public List<string> ImageEntryNames { get; set; }

        public string LargestImageEntryName { get; set; }

        public CoursePage()
        {
            Text = string.Empty;
            FirstLine = string.Empty;
            ImageEntryNames = new List<string>();
            LargestImageEntryName = null;
        }
    }
}
