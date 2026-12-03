using Microsoft.VisualStudio.Shell.Styles;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SteveCadwallader.CodeMaid.UI;
using SteveCadwallader.CodeMaid.UI.Converters;
using SteveCadwallader.CodeMaid.UI.Dialogs.Options;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace SteveCadwallader.CodeMaid.UnitTests.UI
{
    /// <summary>
    /// Tests the CodeMaid copies of the Visual Studio 2026 (Fluent) control styles, whose theme
    /// colors only resolve inside Visual Studio and so cannot be seen in the designer.
    /// </summary>
    [TestClass]
    public class FluentStylesTests
    {
        [STATestMethod]
        public void FluentStyles_LoadAndEveryTemplateBuilds()
        {
            var styles = VsTheme.FluentStyles;

            foreach (var type in new[] { typeof(Button), typeof(CheckBox), typeof(ComboBox), typeof(ComboBoxItem), typeof(GroupBox), typeof(ListBox),
                                         typeof(ListBoxItem), typeof(RadioButton), typeof(ScrollBar), typeof(ScrollViewer), typeof(TabControl), typeof(TabItem),
                                         typeof(TextBox), typeof(ToolTip), typeof(TreeViewItem) })
            {
                Assert.IsInstanceOfType(styles[type], typeof(Style), $"No Visual Studio 2026 style for {type.Name}.");
            }

            Assert.IsInstanceOfType(styles[VsTheme.AccentButtonStyleKey], typeof(Style));
            Assert.IsInstanceOfType(styles[VsTheme.DialogButtonStyleKey], typeof(Style));

            foreach (var style in styles.Values.OfType<Style>())
            {
                // Templates set directly, and those set by triggers (e.g. per scroll bar orientation).
                var templates = style.Setters.OfType<Setter>()
                    .Concat(style.Triggers.SelectMany(x => x is Trigger t ? t.Setters.OfType<Setter>() : []))
                    .Select(x => x.Value).OfType<FrameworkTemplate>();

                foreach (var template in templates)
                {
                    Assert.IsNotNull(template.LoadContent(), $"A template of the {style.TargetType?.Name} style did not build.");
                }
            }
        }

        [STATestMethod]
        public void BorderedListBox_HasABorder()
        {
            var listBox = new ListBox();
            var window = new Window { Content = listBox };
            VsTheme.SetUseVsTheme(window, true);
            listBox.SetResourceReference(FrameworkElement.StyleProperty, VsTheme.BorderedListBoxStyleKey);

            Assert.IsNotNull(listBox.Style, "The bordered list style is missing.");
            Assert.AreEqual(new Thickness(1), listBox.BorderThickness, "Like the VS 2026 Options list editors, the list has a 1px border.");

            window.Close();
        }

        [STATestMethod]
        public void DropDown_ListDoesNotScrollHorizontally()
        {
            var comboBox = new ComboBox { ItemsSource = Enumerable.Range(1, 100).Select(x => "Item " + x).ToList(), Width = 200 };
            var window = new Window { Content = comboBox, Width = 400, Height = 300, ShowActivated = false, WindowStyle = WindowStyle.None, Left = -10000 };
            VsTheme.SetUseVsTheme(window, true);
            try
            {
                window.Show();
                comboBox.IsDropDownOpen = true;
                window.UpdateLayout();

                var popup = (System.Windows.Controls.Primitives.Popup)comboBox.Template.FindName("PART_Popup", comboBox);
                popup.Child.UpdateLayout();
                var scrollViewer = FindVisualChildren<ScrollViewer>(popup.Child).First();

                Assert.AreEqual(ScrollBarVisibility.Disabled, scrollViewer.HorizontalScrollBarVisibility, "The drop-down list must not scroll horizontally.");
                Assert.AreEqual(ScrollBarVisibility.Auto, scrollViewer.VerticalScrollBarVisibility, "The vertical scroll bar only shows when the list is longer than the drop-down.");
                Assert.AreEqual(Visibility.Visible, scrollViewer.ComputedVerticalScrollBarVisibility, "100 items are taller than MaxDropDownHeight.");
                Assert.AreEqual(Visibility.Collapsed, scrollViewer.ComputedHorizontalScrollBarVisibility);
            }
            finally
            {
                comboBox.IsDropDownOpen = false;
                window.Close();
            }
        }

        [STATestMethod]
        public void VsTheme_UsesFluentStyles()
        {
            var window = new Window();
            VsTheme.SetUseVsTheme(window, true);

            var checkBox = (Style)window.TryFindResource(typeof(CheckBox));
            Assert.AreSame(VsTheme.FluentStyles[typeof(CheckBox)], checkBox.BasedOn, "Check boxes should use the Visual Studio 2026 style.");
            Assert.AreSame(VsTheme.FluentStyles[VsTheme.AccentButtonStyleKey], window.TryFindResource(VsTheme.AccentButtonStyleKey));
            Assert.AreEqual(new Thickness(5, 0, 5, 0), window.TryFindResource(VsTheme.OptionsChoiceMarginKey));
            Assert.AreEqual(ShellColors.TextFillSecondaryBrushKey, VsTheme.SecondaryTextBrushKey);
        }

        [STATestMethod]
        public void OptionsView_LoadsWithFluentStyles()
        {
            var view = new OptionsView();
            view.Measure(new Size(1000, 700));
            view.Arrange(new Rect(0, 0, 1000, 700));
            view.UpdateLayout();
            LoadAllResources(view);

            var save = FindVisualChildren<Button>(view).Single(x => Equals(x.Content, SteveCadwallader.CodeMaid.Properties.Resources.Save));
            Assert.AreSame(VsTheme.FluentStyles[VsTheme.AccentButtonStyleKey], save.Style, "Save is the primary (accent) action.");
            Assert.AreEqual(24.0, FindVisualChildren<TextBox>(view).First().MinHeight, "Text boxes should be Visual Studio 2026 size.");
        }

        [STATestMethod]
        public void FontDropDown_ShowsFontNamesInTheVisualStudioFont()
        {
            var settings = new SteveCadwallader.CodeMaid.Properties.Settings { General_Font = "Consolas" };
            var page = new SteveCadwallader.CodeMaid.UI.Dialogs.Options.General.GeneralViewModel(null, settings);
            page.LoadSettings();

            // OptionsView shows its data context's SelectedPage; the rest of its bindings are not needed here.
            var view = new OptionsView { DataContext = new FakeOptions { SelectedPage = page } };
            view.Measure(new Size(1000, 700));
            view.Arrange(new Rect(0, 0, 1000, 700));
            view.UpdateLayout();

            var comboBox = FindVisualChildren<ComboBox>(view).Single();
            Assert.IsNull(comboBox.ItemTemplate, "Font names must not be drawn in their own font (VS drop-downs use the VS font).");
            Assert.AreEqual("Source", comboBox.DisplayMemberPath);

            var selected = FindVisualChildren<TextBlock>(comboBox).Single(x => x.Text == "Consolas");
            Assert.AreEqual(comboBox.FontFamily, selected.FontFamily, "The selected font name must use the drop-down's (Visual Studio) font.");

            var sample = FindVisualChildren<TextBlock>(view).Single(x => x.Text == SteveCadwallader.CodeMaid.Properties.Resources.FontSample);
            Assert.AreEqual("Consolas", sample.FontFamily.Source, "The sample previews the selected font.");
        }

        [STATestMethod]
        public void TreeViewItemIndentConverter_IndentsByDepth()
        {
            var child = new TreeViewItem { Header = "Insert" };
            var parent = new TreeViewItem { Header = "Cleaning", IsExpanded = true };
            parent.Items.Add(child);
            var tree = new TreeView();
            tree.Items.Add(parent);

            var window = new Window { Content = tree };
            try
            {
                window.Show();
                window.UpdateLayout();

                Assert.AreEqual(0, TreeViewItemIndentConverter.GetDepth(parent));
                Assert.AreEqual(1, TreeViewItemIndentConverter.GetDepth(child));
                Assert.AreEqual(new Thickness(16, 0, 0, 0), TreeViewItemIndentConverter.Default.Convert(child, typeof(Thickness), null, null));
            }
            finally
            {
                window.Close();
            }
        }

        /// <summary>
        /// Exposes the selected page OptionsView binds to, without a Visual Studio package.
        /// </summary>
        public sealed class FakeOptions
        {
            public object SelectedPage { get; set; }
        }

        private static void LoadAllResources(DependencyObject root)
        {
            if (root is FrameworkElement element)
            {
                LoadAllResources(element.Resources);
            }

            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                LoadAllResources(child);
            }
        }

        private static void LoadAllResources(ResourceDictionary dictionary)
        {
            foreach (var merged in dictionary.MergedDictionaries)
            {
                LoadAllResources(merged);
            }

            foreach (object key in dictionary.Keys.Cast<object>().ToList())
            {
                _ = dictionary[key];
            }
        }

        private static System.Collections.Generic.IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T match) yield return match;

                foreach (var descendant in FindVisualChildren<T>(child))
                {
                    yield return descendant;
                }
            }
        }
    }
}