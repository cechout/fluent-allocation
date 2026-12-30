using System;


namespace FluentAllocation.Controls.InfoPopup
{
    // one InfoPopupControl.SourceLinks entry; a Uri binds to HyperlinkButton.NavigateUri without a converter
    public class SourceLink
    {
        public string Label { get; set; } = string.Empty;
        public Uri? Url { get; set; }
    }
}
