using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Tagging;
using Microsoft.VisualStudio.Utilities;
using System.ComponentModel.Composition;

namespace SQLSpliceExtension
{
    [Export(typeof(IViewTaggerProvider))]
    [ContentType("CSharp")]
    [TagType(typeof(HighlightWordTag))]
    internal sealed class HighlightWordTaggerProvider : IViewTaggerProvider
    {
        public ITagger<T> CreateTagger<T>(ITextView textView, ITextBuffer buffer) where T : ITag
        {
            if (textView.TextBuffer != buffer || !typeof(T).IsAssignableFrom(typeof(HighlightWordTag)))
                return null;

            return textView.Properties.GetOrCreateSingletonProperty(() => new HighlightWordTagger(textView, buffer)) as ITagger<T>;
        }
    }
}
