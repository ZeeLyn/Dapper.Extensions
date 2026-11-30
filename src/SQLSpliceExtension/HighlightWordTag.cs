using Microsoft.VisualStudio.Text.Tagging;

namespace SQLSpliceExtension
{
    public class HighlightWordTag : TextMarkerTag
    {
        internal const string FormatName = "MarkerFormatDefinition/HighlightWordFormatDefinition";

        public HighlightWordTag() : base(FormatName)
        {
        }
    }
}
