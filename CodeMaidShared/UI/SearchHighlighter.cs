using Microsoft.VisualStudio.PlatformUI;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace SteveCadwallader.CodeMaid.UI
{
    /// <summary>
    /// Highlights the occurrences of a search text in the text blocks below an element, the way
    /// Visual Studio's Tools &gt; Options marks what matched a search.
    /// </summary>
    /// <remarks>
    /// The highlights are drawn by adorners over the text, so the text blocks themselves (and any
    /// bindings on them) are left untouched.
    /// </remarks>
    internal static class SearchHighlighter
    {
        /// <summary>
        /// Highlights the search text in every visible text block below the root, replacing any
        /// previous highlights there.
        /// </summary>
        /// <param name="root">The element whose text is searched.</param>
        /// <param name="searchText">The search text, or null/whitespace to remove the highlights.</param>
        /// <returns>The first text block that was highlighted, otherwise null.</returns>
        public static TextBlock Apply(DependencyObject root, string searchText)
        {
            if (root == null) return null;

            string search = string.IsNullOrWhiteSpace(searchText) ? null : searchText.Trim();
            TextBlock first = null;

            foreach (var textBlock in FindTextBlocks(root))
            {
                var layer = AdornerLayer.GetAdornerLayer(textBlock);
                if (layer == null) continue;

                RemoveHighlights(layer, textBlock);

                if (search == null || !textBlock.IsVisible) continue;

                var ranges = FindMatches(GetText(textBlock), search);
                if (ranges.Count == 0) continue;

                layer.Add(new SearchHighlightAdorner(textBlock, ranges));
                first ??= textBlock;
            }

            return first;
        }

        private static void RemoveHighlights(AdornerLayer layer, UIElement element)
        {
            var adorners = layer.GetAdorners(element);
            if (adorners == null) return;

            foreach (var adorner in adorners)
            {
                if (adorner is SearchHighlightAdorner highlight)
                {
                    highlight.Detach();
                    layer.Remove(highlight);
                }
            }
        }

        private static IEnumerable<TextBlock> FindTextBlocks(DependencyObject root)
        {
            var pending = new Stack<DependencyObject>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                var current = pending.Pop();
                if (current is TextBlock textBlock)
                {
                    yield return textBlock;
                }

                if (current is Visual || current is System.Windows.Media.Media3D.Visual3D)
                {
                    int count = VisualTreeHelper.GetChildrenCount(current);
                    for (int i = count - 1; i >= 0; i--)
                    {
                        pending.Push(VisualTreeHelper.GetChild(current, i));
                    }
                }
            }
        }

        /// <summary>
        /// Gets the displayed text of a text block, whether it was set as text or as inlines (as
        /// access text does for labels with an access key).
        /// </summary>
        private static string GetText(TextBlock textBlock)
        {
            return new TextRange(textBlock.ContentStart, textBlock.ContentEnd).Text;
        }

        private static IList<(int Start, int Length)> FindMatches(string text, string search)
        {
            var ranges = new List<(int, int)>();
            if (string.IsNullOrEmpty(text)) return ranges;

            int index = 0;
            while ((index = text.IndexOf(search, index, StringComparison.CurrentCultureIgnoreCase)) >= 0)
            {
                ranges.Add((index, search.Length));
                index += search.Length;
            }

            return ranges;
        }

        /// <summary>
        /// Draws highlight rectangles behind the matched characters of a text block.
        /// </summary>
        private sealed class SearchHighlightAdorner : Adorner
        {
            private readonly TextBlock _textBlock;
            private readonly IList<(int Start, int Length)> _ranges;

            public SearchHighlightAdorner(TextBlock textBlock, IList<(int Start, int Length)> ranges)
                : base(textBlock)
            {
                _textBlock = textBlock;
                _ranges = ranges;

                IsHitTestVisible = false;
                Visibility = textBlock.IsVisible ? Visibility.Visible : Visibility.Collapsed;

                // Redraw when the text re-wraps, and follow the text block in and out of view.
                _textBlock.SizeChanged += OnTextBlockSizeChanged;
                _textBlock.IsVisibleChanged += OnTextBlockIsVisibleChanged;
            }

            public void Detach()
            {
                _textBlock.SizeChanged -= OnTextBlockSizeChanged;
                _textBlock.IsVisibleChanged -= OnTextBlockIsVisibleChanged;
            }

            private void OnTextBlockSizeChanged(object sender, SizeChangedEventArgs e) => InvalidateVisual();

            private void OnTextBlockIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
            {
                Visibility = _textBlock.IsVisible ? Visibility.Visible : Visibility.Collapsed;
            }

            protected override void OnRender(DrawingContext drawingContext)
            {
                // The color Visual Studio uses for the matched part of an item in a searched tree
                // (e.g. Solution Explorer), translucent so the text stays readable over it.
                var brush = _textBlock.TryFindResource(TreeViewColors.HighlightedSpanBrushKey) as Brush ?? Brushes.Gold;

                drawingContext.PushOpacity(0.45);

                foreach (var (start, length) in _ranges)
                {
                    foreach (var rect in GetLineRects(start, length))
                    {
                        drawingContext.DrawRoundedRectangle(brush, null, rect, 2, 2);
                    }
                }

                drawingContext.Pop();
            }

            /// <summary>
            /// Gets one rectangle per line covered by the characters in the range, as the match may
            /// wrap across lines.
            /// </summary>
            private IEnumerable<Rect> GetLineRects(int start, int length)
            {
                Rect? line = null;

                for (int i = start; i < start + length; i++)
                {
                    var from = GetPointerAtCharacter(i);
                    var to = GetPointerAtCharacter(i + 1);
                    if (from == null || to == null) break;

                    var left = from.GetCharacterRect(LogicalDirection.Forward);
                    var right = to.GetCharacterRect(LogicalDirection.Backward);
                    if (left.IsEmpty || right.IsEmpty) continue;

                    var character = new Rect(new Point(left.Left, left.Top), new Point(Math.Max(left.Left, right.Left), left.Bottom));

                    if (line.HasValue && Math.Abs(line.Value.Top - character.Top) < 0.5)
                    {
                        line = Rect.Union(line.Value, character);
                    }
                    else
                    {
                        if (line.HasValue) yield return line.Value;
                        line = character;
                    }
                }

                if (line.HasValue) yield return line.Value;
            }

            /// <summary>
            /// Gets the text pointer in front of the character at the specified index of the text
            /// block's displayed text, skipping over the inline elements.
            /// </summary>
            private TextPointer GetPointerAtCharacter(int index)
            {
                var pointer = _textBlock.ContentStart;
                int remaining = index;

                while (pointer != null)
                {
                    if (pointer.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
                    {
                        int runLength = pointer.GetTextRunLength(LogicalDirection.Forward);
                        if (remaining <= runLength)
                        {
                            return pointer.GetPositionAtOffset(remaining, LogicalDirection.Forward);
                        }

                        remaining -= runLength;
                        pointer = pointer.GetPositionAtOffset(runLength, LogicalDirection.Forward);
                    }
                    else
                    {
                        if (remaining == 0 && pointer.CompareTo(_textBlock.ContentEnd) >= 0)
                        {
                            return pointer;
                        }

                        pointer = pointer.GetNextContextPosition(LogicalDirection.Forward);
                    }
                }

                return remaining == 0 ? _textBlock.ContentEnd : null;
            }
        }
    }
}
