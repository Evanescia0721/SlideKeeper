using System.Collections.Generic;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    public sealed class MainFormViewState
    {
        public string SelectedSubject { get; set; } = SlideQueryHelper.AllSubjectsLabel;

        public bool TodayNewSelected { get; set; }

        public TimeRangeFilter SelectedRange { get; set; } = TimeRangeFilter.Last3Days;

        public bool AnswerOnly { get; set; }

        public string SearchKeyword { get; set; } = string.Empty;

        public bool MultiSelectMode { get; set; }

        public List<string> SelectedPaths { get; set; } = new List<string>();

        public int ScrollOffsetY { get; set; }

        public string ActiveSlidePath { get; set; } = string.Empty;

        #if !SLIDEKEEPER_NOAI
        public AiPanelViewSnapshot AiPanelSnapshot { get; set; }
        #endif

        public MainFormViewState Clone()
        {
            return new MainFormViewState
            {
                SelectedSubject = SelectedSubject,
                TodayNewSelected = TodayNewSelected,
                SelectedRange = SelectedRange,
                AnswerOnly = AnswerOnly,
                SearchKeyword = SearchKeyword ?? string.Empty,
                MultiSelectMode = MultiSelectMode,
                SelectedPaths = SelectedPaths != null ? new List<string>(SelectedPaths) : new List<string>(),
                ScrollOffsetY = ScrollOffsetY,
                ActiveSlidePath = ActiveSlidePath ?? string.Empty,
                #if !SLIDEKEEPER_NOAI
                AiPanelSnapshot = AiPanelSnapshot != null ? AiPanelSnapshot.Clone() : null
                #endif
            };
        }
    }
}
