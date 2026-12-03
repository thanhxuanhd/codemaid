using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace SteveCadwallader.CodeMaid.UI.Converters
{
    /// <summary>
    /// Converts a <see cref="TreeViewItem" /> into a left margin based on its depth in the tree.
    /// </summary>
    /// <remarks>
    /// Like the Visual Studio 2026 tree views, the indentation is applied inside each row, so the
    /// hover and selection background of a nested item still spans the full width of the tree.
    /// </remarks>
    public class TreeViewItemIndentConverter : IValueConverter
    {
        /// <summary>
        /// The default <see cref="TreeViewItemIndentConverter" />, indenting 16px per level.
        /// </summary>
        public static TreeViewItemIndentConverter Default = new();

        /// <summary>
        /// Gets or sets the indentation per level, in device independent pixels.
        /// </summary>
        public double Indent { get; set; } = 16;

        /// <summary>
        /// Converts a tree view item into a left margin.
        /// </summary>
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return new Thickness(GetDepth(value as TreeViewItem) * Indent, 0, 0, 0);
        }

        /// <summary>
        /// Not supported.
        /// </summary>
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }

        /// <summary>
        /// Gets the number of parent tree view items of the specified item (0 for a root item).
        /// </summary>
        /// <param name="item">The tree view item.</param>
        /// <returns>The depth of the item.</returns>
        public static int GetDepth(TreeViewItem item)
        {
            int depth = 0;
            for (var parent = item != null ? ItemsControl.ItemsControlFromItemContainer(item) : null;
                 parent is TreeViewItem parentItem;
                 parent = ItemsControl.ItemsControlFromItemContainer(parentItem))
            {
                depth++;
            }

            return depth;
        }
    }
}