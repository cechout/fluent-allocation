using System;


namespace FluentAllocation.Controls.InfoPopup
{
    // one source link of an info popup: its text and where it leads
    // (Url is a Uri, which binds to HyperlinkButton.NavigateUri without a converter)
    public class SourceLink
    {
        public string Label { get; set; } = string.Empty;
        public Uri? Url { get; set; }
    }
}
