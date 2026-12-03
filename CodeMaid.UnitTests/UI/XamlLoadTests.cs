using Microsoft.VisualStudio.TestTools.UnitTesting;
using SteveCadwallader.CodeMaid.Model.CodeItems;
using SteveCadwallader.CodeMaid.UI;
using SteveCadwallader.CodeMaid.UI.Dialogs.CleanupProgress;
using SteveCadwallader.CodeMaid.UI.Dialogs.Options;
using SteveCadwallader.CodeMaid.UI.Dialogs.Prompts;
using SteveCadwallader.CodeMaid.UI.ToolWindows.Spade;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;

namespace SteveCadwallader.CodeMaid.UnitTests.UI
{
    /// <summary>
    /// Smoke tests that load CodeMaid's XAML outside of Visual Studio.
    /// </summary>
    /// <remarks>
    /// Visual Studio theme resources are not available here, which is the point: every VS color
    /// is a DynamicResource and every VS style goes through <see cref="VsTheme" />, so the UI must
    /// still load (unthemed) when a resource is missing. A broken StaticResource, bad property
    /// path in a trigger or missing x:Static member fails these tests.
    /// </remarks>
    [TestClass]
    public class XamlLoadTests
    {
        [STATestMethod]
        public void OptionsView_Loads()
        {
            OptionsView view;
            try
            {
                view = new OptionsView();
            }
            catch (System.Windows.Markup.XamlParseException ex)
            {
                Assert.Fail($"XAML failed to load at {ex.BaseUri} line {ex.LineNumber}, position {ex.LinePosition}: {ex.InnerException?.InnerException?.Message ?? ex.Message}");
                return;
            }

            Layout(view);
            LoadAllResources(view);

            Assert.IsTrue(VsTheme.GetUseVsTheme(view), "The options tab should opt in to Visual Studio theming.");
            Assert.IsNotNull(FindVisualChildren<TreeView>(view).SingleOrDefault(), "The page tree was not rendered.");
            Assert.IsNotNull(FindVisualChildren<TextBox>(view).FirstOrDefault(), "The search box was not rendered.");
        }

        [STATestMethod]
        public void VsTheme_KeepsVisualStudioButtonSizes()
        {
            var window = new Window();
            VsTheme.SetUseVsTheme(window, true);

            var style = (Style)window.TryFindResource(typeof(Button));
            var overridden = style.Setters.OfType<Setter>()
                .Where(x => x.Property == FrameworkElement.MinWidthProperty || x.Property == FrameworkElement.MinHeightProperty || x.Property == Control.PaddingProperty)
                .Select(x => x.Property.Name)
                .ToList();

            Assert.AreEqual(0, overridden.Count, "Button sizes must come from the Visual Studio style (75 x 23), not CodeMaid: " + string.Join(", ", overridden));
        }

        [STATestMethod]
        public void VsTheme_SecondaryTextUsesVisualStudioColor()
        {
            var window = new Window();
            VsTheme.SetUseVsTheme(window, true);

            var style = window.TryFindResource(VsTheme.SecondaryTextStyleKey) as Style;
            Assert.IsNotNull(style, "The secondary text style is missing.");

            var foreground = style.Setters.OfType<Setter>().Single(x => x.Property == TextBlock.ForegroundProperty).Value as DynamicResourceExtension;
            Assert.IsNotNull(foreground, "Secondary text must use a dynamic Visual Studio color, so it follows theme changes.");

            Assert.AreEqual(Microsoft.VisualStudio.Shell.Styles.ShellColors.TextFillSecondaryBrushKey, foreground.ResourceKey);
        }

        [TestMethod]
        public void OptionPages_DoNotUseItalicHints()
        {
            string root = FindRepositoryRoot();
            var italic = System.IO.Directory.GetFiles(System.IO.Path.Combine(root, "CodeMaidShared", "UI", "Dialogs", "Options"), "*.xaml", System.IO.SearchOption.AllDirectories)
                .Where(x => System.IO.File.ReadAllText(x).Contains("FontStyle=\"Italic\""))
                .Select(System.IO.Path.GetFileName)
                .ToList();

            Assert.AreEqual(0, italic.Count, "Hints use CodeMaidOptionsHintTextStyle (VS secondary text), not italics: " + string.Join(", ", italic));
        }

        [STATestMethod]
        public void VsTheme_AppliesThemedFontAndColorsToControlRoots()
        {
            var control = new UserControl();
            VsTheme.SetUseVsTheme(control, true);

            Assert.IsTrue(control.UseLayoutRounding, "A themed user control (e.g. a document tab) should be set up like a themed dialog.");
        }

        [STATestMethod]
        public void YesNoPromptWindow_Loads()
        {
            AssertWindowLoads(() => new YesNoPromptWindow
            {
                DataContext = new YesNoPromptViewModel { Title = "Title", Message = "Message", CanRemember = true }
            });
        }

        [STATestMethod]
        public void CleanupProgressWindow_Loads()
        {
            AssertWindowLoads(() => new CleanupProgressWindow());
        }

        [STATestMethod]
        public void AboutWindow_Loads()
        {
            var window = CreateOutsideVisualStudio(() => new SteveCadwallader.CodeMaid.UI.Dialogs.About.AboutWindow());
            try
            {
                window.ApplyTemplate();
                Layout(window);
                LoadAllResources(window);
            }
            finally
            {
                window.Close();
            }
        }

        /// <summary>
        /// Every XAML page and image must reach the compiled resources. WPF builds them in two
        /// groups, and a bad incremental build can drop one group without any build error, which
        /// only shows up in Visual Studio as "Cannot locate resource".
        /// </summary>
        [TestMethod]
        public void AllXamlPagesAndImagesAreCompiledIntoResources()
        {
            var assembly = typeof(OptionsView).Assembly;
            var resourceSet = new System.Resources.ResourceManager(assembly.GetName().Name + ".g", assembly)
                .GetResourceSet(new System.Globalization.CultureInfo("en-US"), true, true);
            Assert.IsNotNull(resourceSet, "The WPF resources were not found.");

            var actual = new HashSet<string>(resourceSet.Cast<System.Collections.DictionaryEntry>().Select(x => (string)x.Key));

            string root = FindRepositoryRoot();
            var projitems = System.Xml.Linq.XDocument.Load(System.IO.Path.Combine(root, "CodeMaidShared", "CodeMaidShared.projitems"));
            var expected = projitems.Descendants()
                .Where(x => x.Name.LocalName == "Page")
                .Select(x => x.Attribute("Include").Value.Replace("$(MSBuildThisFileDirectory)", string.Empty))
                .Select(x => System.IO.Path.ChangeExtension(x, ".baml"))
                .Concat(System.IO.Directory.GetFiles(System.IO.Path.Combine(root, "CodeMaid", "Integration"), "*.png", System.IO.SearchOption.AllDirectories)
                    .Select(x => x.Substring(System.IO.Path.Combine(root, "CodeMaid").Length + 1)))
                .Select(x => x.Replace('\\', '/').ToLowerInvariant())
                .ToList();

            Assert.IsTrue(expected.Count > 30, "Expected to find the XAML pages and images.");
            var missing = expected.Where(x => !actual.Contains(x)).ToList();
            Assert.AreEqual(0, missing.Count, "Missing from the compiled resources (rebuild CodeMaid.VS2026): " + string.Join(", ", missing));
        }

        private static string FindRepositoryRoot()
        {
            var directory = new System.IO.DirectoryInfo(System.AppDomain.CurrentDomain.BaseDirectory);
            while (directory != null && !System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "CodeMaidShared", "CodeMaidShared.projitems")))
            {
                directory = directory.Parent;
            }

            Assert.IsNotNull(directory, "Could not find the repository root.");
            return directory.FullName;
        }

        [STATestMethod]
        public void BuildProgressView_Loads()
        {
            var view = new SteveCadwallader.CodeMaid.UI.ToolWindows.BuildProgress.BuildProgressView();

            Layout(view);
            LoadAllResources(view);

            Assert.IsNotNull(FindVisualChildren<Button>(view).SingleOrDefault(), "The cancel button was not rendered.");
        }

        [STATestMethod]
        public void VsTheme_AddsImplicitStylesForThemedControls()
        {
            var window = new Window();
            VsTheme.SetUseVsTheme(window, true);

            foreach (var type in new[] { typeof(Button), typeof(CheckBox), typeof(ComboBox), typeof(TextBox), typeof(TreeView), typeof(GroupBox) })
            {
                Assert.IsInstanceOfType(window.TryFindResource(type), typeof(Style), $"No implicit style for {type.Name}.");
            }

            Assert.IsInstanceOfType(window.TryFindResource("CodeMaidDialogFooterStyle"), typeof(Style));
            Assert.IsInstanceOfType(window.TryFindResource("CodeMaidOptionsPageTitleStyle"), typeof(Style));
            Assert.IsInstanceOfType(window.TryFindResource("CodeMaidSecondaryTextStyle"), typeof(Style));
        }

        [STATestMethod]
        public void SpadeView_RendersCodeItems()
        {
            var region = new CodeItemRegion { Name = "Fields" };
            var view = new SpadeView
            {
                DataContext = new FakeSpadeViewModel { OrganizedCodeItems = new List<BaseCodeItem> { region } }
            };

            Layout(view);
            LoadAllResources(view);

            var item = FindVisualChildren<TreeViewItem>(view).SingleOrDefault();
            Assert.IsNotNull(item, "The code item was not rendered.");
            Assert.IsNotNull(item.Template.FindName("PART_HeaderBorder", item), "SpadeView code-behind relies on PART_HeaderBorder.");
            Assert.IsTrue(FindVisualChildren<TextBlock>(item).Any(x => x.Text == "Fields"), "The code item name was not rendered.");
        }

        [STATestMethod]
        public void SpadeView_ShowsBusyState()
        {
            var view = new SpadeView { DataContext = new FakeSpadeViewModel { IsLoading = true } };

            Layout(view);

            // IsVisible needs a real window, so check the indicator's own visibility instead.
            var busyIndicator = FindVisualChildren<ProgressBar>(view).Single();
            Assert.AreEqual(Visibility.Visible, ((UIElement)VisualTreeHelper.GetParent(busyIndicator)).Visibility, "The busy indicator is not shown while loading.");
            Assert.IsTrue(FindVisualChildren<TextBlock>(view).Any(x => x.Text == SteveCadwallader.CodeMaid.Properties.Resources.Loading), "The loading status is not shown.");
        }

        private static void AssertWindowLoads(System.Func<Window> createWindow)
        {
            Window window;
            try
            {
                window = CreateOutsideVisualStudio(createWindow);
            }
            catch (System.Windows.Markup.XamlParseException ex)
            {
                Assert.Fail($"XAML failed to load at {ex.BaseUri} line {ex.LineNumber}, position {ex.LinePosition}: {ex.InnerException?.InnerException?.Message ?? ex.Message}");
                return;
            }

            try
            {
                window.ApplyTemplate();
                Layout(window);
                LoadAllResources(window);

                Assert.IsTrue(VsTheme.GetUseVsTheme(window), "Dialogs should opt in to Visual Studio theming.");
            }
            finally
            {
                window.Close();
            }
        }

        /// <summary>
        /// Creates a Visual Studio <c>DialogWindow</c> in a test host.
        /// </summary>
        /// <remarks>
        /// VS's own DialogWindowBaseStyle.xaml reads <c>DpiHelper.BitmapScalingMode</c>, which asks
        /// VS for its settings service. Outside Visual Studio that service is missing, so the first
        /// dialog created on a thread fails inside VS's style and later ones fall back to the default.
        /// Retry once for exactly that failure; any CodeMaid XAML error still fails the test.
        /// </remarks>
        private static Window CreateOutsideVisualStudio(System.Func<Window> createWindow)
        {
            try
            {
                return createWindow();
            }
            catch (System.Windows.Markup.XamlParseException ex)
                when (ex.BaseUri?.ToString().Contains("Microsoft.VisualStudio.Shell.15.0;component/UI/Styles/DialogWindowBaseStyle.xaml") == true
                      && ex.ToString().Contains("IVsSettingsManager"))
            {
                return createWindow();
            }
        }

        /// <summary>
        /// WPF creates resources lazily, on first lookup. Force every resource reachable from the
        /// logical tree to be created, so a broken resource is found even if nothing uses it yet
        /// (for example the option page styles, which only apply once a page is shown).
        /// </summary>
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

        private static void Layout(UIElement element)
        {
            element.Measure(new Size(1000, 700));
            element.Arrange(new Rect(0, 0, 1000, 700));
            element.UpdateLayout();
        }

        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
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

        /// <summary>
        /// Exposes the properties SpadeView binds to, without a Visual Studio code model.
        /// </summary>
        public sealed class FakeSpadeViewModel
        {
            public object Document => null;

            public bool IsLoading { get; set; }

            public bool IsRefreshing { get; set; }

            public string NameFilter => null;

            public List<BaseCodeItem> OrganizedCodeItems { get; set; } = new List<BaseCodeItem>();

            public IList<BaseCodeItem> SelectedItems { get; } = new List<BaseCodeItem>();
        }
    }
}
