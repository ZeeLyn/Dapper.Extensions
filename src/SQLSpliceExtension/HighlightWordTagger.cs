using Microsoft.CodeAnalysis.Text;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Tagging;
using Microsoft.VisualStudio.Threading;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SQLSpliceExtension
{
    internal sealed class HighlightWordTagger : ITagger<HighlightWordTag>
    {
        private readonly ITextView view;
        private readonly ITextBuffer buffer;
        private CancellationTokenSource pendingUpdate;
        private SnapshotPoint? requestedPoint;
        private volatile TagSpan<HighlightWordTag> highlight;

        public event EventHandler<SnapshotSpanEventArgs> TagsChanged;

        public HighlightWordTagger(ITextView view, ITextBuffer buffer)
        {
            this.view = view;
            this.buffer = buffer;
            view.Caret.PositionChanged += CaretPositionChanged;
            view.LayoutChanged += LayoutChanged;
            view.Closed += ViewClosed;
            Update();
        }

        private void CaretPositionChanged(object sender, CaretPositionChangedEventArgs e) => Update();

        private void LayoutChanged(object sender, TextViewLayoutChangedEventArgs e)
        {
            if (e.OldSnapshot != e.NewSnapshot)
                Update();
        }

        private void ViewClosed(object sender, EventArgs e)
        {
            view.Caret.PositionChanged -= CaretPositionChanged;
            view.LayoutChanged -= LayoutChanged;
            view.Closed -= ViewClosed;
            pendingUpdate?.Cancel();
        }

        private void Update()
        {
            var caret = view.Caret.Position;
            var point = caret.Point.GetPoint(buffer, caret.Affinity);
            if (point == requestedPoint)
                return;

            requestedPoint = point;
            pendingUpdate?.Cancel();

            var snapshot = buffer.CurrentSnapshot;
            if (point?.Snapshot != snapshot || highlight?.Span.Snapshot != snapshot)
                SetHighlight(snapshot, null);
            if (point?.Snapshot != snapshot)
                return;

            var document = snapshot.GetOpenDocumentInCurrentContextWithChanges();
            if (document == null || !document.SupportsSemanticModel)
            {
                SetHighlight(snapshot, null);
                return;
            }

            var request = pendingUpdate = new CancellationTokenSource();
            var cancellationToken = request.Token;
            ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                try
                {
                    await TaskScheduler.Default;
                    var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    var calls = SpliceHighlight.FindCalls(root, point.Value.Position).ToArray();
                    SnapshotSpan? next = null;
                    if (calls.Length != 0)
                    {
                        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
                        var span = SpliceHighlight.FindSpan(calls, model, point.Value.Position, cancellationToken);
                        if (span.HasValue)
                            next = new SnapshotSpan(snapshot, span.Value.Start, span.Value.Length);
                    }

                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                    if (!cancellationToken.IsCancellationRequested && snapshot == buffer.CurrentSnapshot)
                        SetHighlight(snapshot, next);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                }
                finally
                {
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    if (pendingUpdate == request)
                        pendingUpdate = null;
                    request.Dispose();
                }
            }).Task.FileAndForget("SQLSpliceExtension/HighlightSplice");
        }

        private void SetHighlight(ITextSnapshot snapshot, SnapshotSpan? next)
        {
            var previous = highlight;
            if (previous?.Span == next)
                return;

            highlight = next.HasValue ? new TagSpan<HighlightWordTag>(next.Value, new HighlightWordTag()) : null;
            if (previous != null)
            {
                var affected = previous.Span.TranslateTo(snapshot, SpanTrackingMode.EdgeExclusive);
                TagsChanged?.Invoke(this, new SnapshotSpanEventArgs(affected));
            }
            if (next.HasValue)
                TagsChanged?.Invoke(this, new SnapshotSpanEventArgs(next.Value));
        }

        public IEnumerable<ITagSpan<HighlightWordTag>> GetTags(NormalizedSnapshotSpanCollection spans)
        {
            var current = highlight;
            if (current != null && spans.Count != 0 && current.Span.Snapshot == spans[0].Snapshot
                && spans.OverlapsWith(new NormalizedSnapshotSpanCollection(current.Span)))
            {
                yield return current;
            }
        }
    }
}
