using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Utilities;
using System.ComponentModel.Composition;
using System.Windows;
using System.Windows.Media;

namespace SQLSpliceExtension
{
    [Export(typeof(EditorFormatDefinition))]
    [Name(HighlightWordTag.FormatName)]
    [UserVisible(true)]
    public class HighlightWordFormatDefinition : MarkerFormatDefinition
    {
        public HighlightWordFormatDefinition()
        {
            DisplayName = "SQL Splice Fragment";
            Border = new Pen(SystemColors.HighlightBrush, 1);
            ZOrder = 5;
        }
    }
}
