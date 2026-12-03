using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Styles;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using SteveCadwallader.CodeMaid.Helpers;

namespace SteveCadwallader.CodeMaid.UI
{
    /// <summary>
    /// Applies the Visual Studio themed dialog styles to the standard WPF controls inside an element.
    /// </summary>
    /// <remarks>
    /// Set <c>ui:VsTheme.UseVsTheme="True"</c> on the root of a dialog (before any
    /// <c>Resources</c> element, so set it as an attribute). Implicit styles are merged into the
    /// element's resources for each control type, based on the matching Visual Studio style when
    /// it is available. A plain style is used otherwise, so the dialog still opens outside of
    /// Visual Studio (for example in the XAML designer) and nested styles can always use
    /// <c>BasedOn="{StaticResource {x:Type CheckBox}}"</c>.
    /// </remarks>
    public static class VsTheme
    {
        /// <summary>
        /// Makes sure the pack:// URIs below can be created and loaded, in case nothing in WPF has
        /// set them up yet (always done inside Visual Studio): PackUriHelper registers the URI
        /// scheme, and the Application class registers the pack:// web request handler that loads
        /// resources. Keep this field first, as static fields are initialized in order.
        /// </summary>
        private static readonly bool IsPackUriRegistered = RegisterPackUri();

        private static bool RegisterPackUri()
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            _ = Application.Current;
            return true;
        }

        private static readonly Uri SharedDialogResourcesUri = new(
            $"/{typeof(VsTheme).Assembly.GetName().Name};component/UI/Themes/ThemedDialog.xaml", UriKind.Relative);

        /// <summary>
        /// The attached property that enables Visual Studio theming for an element and its children.
        /// </summary>
        public static readonly DependencyProperty UseVsThemeProperty = DependencyProperty.RegisterAttached(
            "UseVsTheme", typeof(bool), typeof(VsTheme), new PropertyMetadata(false, OnUseVsThemeChanged));

        /// <summary>
        /// Gets the value of the <see cref="UseVsThemeProperty" /> attached property.
        /// </summary>
        /// <param name="element">The element.</param>
        /// <returns>True if Visual Studio theming is enabled, otherwise false.</returns>
        public static bool GetUseVsTheme(DependencyObject element) => (bool)element.GetValue(UseVsThemeProperty);

        /// <summary>
        /// Sets the value of the <see cref="UseVsThemeProperty" /> attached property.
        /// </summary>
        /// <param name="element">The element.</param>
        /// <param name="value">True to enable Visual Studio theming, otherwise false.</param>
        public static void SetUseVsTheme(DependencyObject element, bool value) => element.SetValue(UseVsThemeProperty, value);

        /// <summary>
        /// The attached property that shields a Visual Studio control hosted inside a themed
        /// element (e.g. the search control) from the implicit styles <see cref="UseVsThemeProperty" />
        /// adds, so the control keeps its own Visual Studio look and size.
        /// </summary>
        public static readonly DependencyProperty UseNativeStylesProperty = DependencyProperty.RegisterAttached(
            "UseNativeStyles", typeof(bool), typeof(VsTheme), new PropertyMetadata(false, OnUseNativeStylesChanged));

        /// <summary>
        /// Gets the value of the <see cref="UseNativeStylesProperty" /> attached property.
        /// </summary>
        /// <param name="element">The element.</param>
        /// <returns>True if the element's children keep their own styles, otherwise false.</returns>
        public static bool GetUseNativeStyles(DependencyObject element) => (bool)element.GetValue(UseNativeStylesProperty);

        /// <summary>
        /// Sets the value of the <see cref="UseNativeStylesProperty" /> attached property.
        /// </summary>
        /// <param name="element">The element.</param>
        /// <param name="value">True to let the element's children keep their own styles.</param>
        public static void SetUseNativeStyles(DependencyObject element, bool value) => element.SetValue(UseNativeStylesProperty, value);

        private static void OnUseNativeStylesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is FrameworkElement element) || !(bool)e.NewValue) return;

            // An empty implicit style for every type the theme styles hides the theme's style, so
            // the controls below fall back to their own default (Visual Studio) style, exactly as
            // they would in a window without CodeMaid's theme.
            var resetStyles = new ResourceDictionary();
            foreach (var type in GetImplicitStyleTypes(CreateThemeResources(element)))
            {
                try
                {
                    resetStyles[type] = new Style(type);
                }
                catch (ArgumentException)
                {
                    // Not a type that can be styled; nothing to reset.
                }
            }

            element.Resources.MergedDictionaries.Add(resetStyles);
        }

        private static IEnumerable<Type> GetImplicitStyleTypes(ResourceDictionary resources)
        {
            var types = new HashSet<Type>();
            var pending = new Stack<ResourceDictionary>();
            pending.Push(resources);

            while (pending.Count > 0)
            {
                var dictionary = pending.Pop();

                foreach (var key in dictionary.Keys.OfType<Type>())
                {
                    if (dictionary[key] is Style)
                    {
                        types.Add(key);
                    }
                }

                foreach (var merged in dictionary.MergedDictionaries)
                {
                    pending.Push(merged);
                }
            }

            return types;
        }

        private static void OnUseVsThemeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is FrameworkElement element) || !(bool)e.NewValue) return;

            element.Resources.MergedDictionaries.Add(CreateThemeResources(element));

            if (element is Control control)
            {
                // Dynamic references, so an open dialog or document tab follows a VS theme change.
                control.SetResourceReference(Control.BackgroundProperty, ThemedDialogColors.WindowPanelBrushKey);
                control.SetResourceReference(Control.ForegroundProperty, ShellColors.TextFillPrimaryBrushKey);
                control.SetResourceReference(TextElement.FontFamilyProperty, VsFonts.EnvironmentFontFamilyKey);
                control.SetResourceReference(TextElement.FontSizeProperty, VsFonts.EnvironmentFontSizeKey);
                control.UseLayoutRounding = true;
            }
        }

        /// <summary>
        /// The Visual Studio dictionaries that define the themed dialog and scroll bar styles.
        /// </summary>
        /// <remarks>
        /// Visual Studio does not put these styles in the application resources, so a dialog cannot
        /// find them by key on its own and would keep the default Windows look on a themed
        /// background. They are loaded from the Visual Studio assemblies that own them, the same way
        /// the Community Visual Studio Toolkit does. Outside of Visual Studio they cannot load.
        /// </remarks>
        private static readonly Uri[] VsStyleDictionaryUris =
        [
            new("pack://application:,,,/Microsoft.VisualStudio.Platform.WindowManagement;component/Themes/ThemedDialogDefaultStyles.xaml", UriKind.Absolute),
            new("pack://application:,,,/Microsoft.VisualStudio.Shell.UI.Internal;component/Styles/ScrollBarStyle.xaml", UriKind.Absolute),
        ];

        /// <summary>
        /// The loaded Visual Studio style dictionaries, per UI thread (WPF resources belong to one thread).
        /// </summary>
        [ThreadStatic]
        private static ResourceDictionary _vsStyles;

        private static ResourceDictionary VsStyles => _vsStyles ?? (_vsStyles = LoadVsStyles());

        private static ResourceDictionary LoadVsStyles()
        {
            var styles = new ResourceDictionary();

            foreach (var uri in VsStyleDictionaryUris)
            {
                try
                {
                    styles.MergedDictionaries.Add(new ResourceDictionary { Source = uri });
                }
                catch (Exception ex)
                {
                    // Expected outside of Visual Studio. Inside it, the dialog falls back to the default
                    // look: these are internal Visual Studio dictionaries that a VS update may move or
                    // rename, so report it where it can be noticed.
                    ReportStyleLoadFailure($"Unable to load Visual Studio styles from {uri}, CodeMaid dialogs fall back to the default look: {ex.Message}");
                }
            }

            return styles;
        }

        /// <summary>
        /// Reports that Visual Studio styles could not be loaded: to the trace listeners always, and
        /// to the CodeMaid output pane when running inside Visual Studio.
        /// </summary>
        /// <param name="message">The message to report.</param>
        private static void ReportStyleLoadFailure(string message)
        {
            System.Diagnostics.Trace.WriteLine($"CodeMaid: {message}");

            try
            {
                OutputWindowHelper.WarningWriteLine(message);
            }
            catch (Exception)
            {
                // No output pane outside of Visual Studio (e.g. unit tests, the XAML designer).
            }
        }

        private static ResourceDictionary CreateThemeResources(FrameworkElement element)
        {
            var resources = new ResourceDictionary();

            // Visual Studio's own styles first, so the resources their templates use are in scope.
            resources.MergedDictionaries.Add(VsStyles);

            // Shared keyed styles (heading, footer); referenced with DynamicResource by the dialogs.
            resources.MergedDictionaries.Add(new ResourceDictionary { Source = SharedDialogResourcesUri });

            // The controls Visual Studio draws its own UI with (Fluent), including the keyed accent,
            // dialog and bordered list box styles.
            var fluent = FluentStyles;
            resources.MergedDictionaries.Add(fluent);

            AddStyle<Button>(resources, element, fluent, VsResourceKeys.ThemedDialogButtonStyleKey);
            AddStyle<CheckBox>(resources, element, fluent, VsResourceKeys.ThemedDialogCheckBoxStyleKey);
            AddStyle<ComboBox>(resources, element, fluent, VsResourceKeys.ThemedDialogComboBoxStyleKey);
            AddStyle<ComboBoxItem>(resources, element, fluent, VsResourceKeys.ComboBoxItemStyleKey);
            AddStyle<GroupBox>(resources, element, fluent, VsResourceKeys.SectionHeaderGroupBoxStyleKey);
            AddStyle<Hyperlink>(resources, element, fluent, VsResourceKeys.ThemedDialogHyperlinkStyleKey);
            AddStyle<Label>(resources, element, fluent, VsResourceKeys.ThemedDialogLabelStyleKey);
            AddStyle<ListBox>(resources, element, fluent, VsResourceKeys.ThemedDialogListBoxStyleKey);
            AddStyle<ListBoxItem>(resources, element, fluent, null);
            AddStyle<ProgressBar>(resources, element, fluent, VsResourceKeys.ProgressBarStyleKey);
            AddStyle<RadioButton>(resources, element, fluent, VsResourceKeys.ThemedDialogRadioButtonStyleKey);
            AddStyle<ScrollBar>(resources, element, fluent, VsResourceKeys.ScrollBarStyleKey);
            AddStyle<ScrollViewer>(resources, element, fluent, VsResourceKeys.ScrollViewerStyleKey);
            AddStyle<TabControl>(resources, element, fluent, null);
            AddStyle<TabItem>(resources, element, fluent, null);
            AddStyle<TextBox>(resources, element, fluent, VsResourceKeys.ThemedDialogTextBoxStyleKey);
            AddStyle<ToggleButton>(resources, element, fluent, VsResourceKeys.ThemedDialogToggleButtonStyleKey);
            AddStyle<ToolTip>(resources, element, fluent, null);
            AddStyle<TreeView>(resources, element, fluent, VsResourceKeys.ThemedDialogTreeViewStyleKey);
            AddStyle<TreeViewItem>(resources, element, fluent, VsResourceKeys.ThemedDialogTreeViewItemStyleKey);

            // Spacing around stacked check boxes and radio buttons on option pages: the controls are
            // already 24px tall, like the rows in VS Tools > Options, so only horizontal spacing.
            resources[OptionsChoiceMarginKey] = new Thickness(5, 0, 5, 0);

            // Secondary text (descriptions, hints, breadcrumbs) in the color Visual Studio uses for it.
            var secondaryText = new Style(typeof(TextBlock));
            secondaryText.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension(SecondaryTextBrushKey)));
            secondaryText.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            resources[SecondaryTextStyleKey] = secondaryText;

            return resources;
        }

        /// <summary>
        /// The resource key of the keyed style for secondary text, referenced as
        /// <c>{DynamicResource CodeMaidSecondaryTextStyle}</c> (or StaticResource for BasedOn).
        /// </summary>
        public const string SecondaryTextStyleKey = "CodeMaidSecondaryTextStyle";

        /// <summary>
        /// The brush Visual Studio uses for secondary text, e.g. the setting descriptions in
        /// Tools &gt; Options.
        /// </summary>
        internal static object SecondaryTextBrushKey => ShellColors.TextFillSecondaryBrushKey;

        /// <summary>
        /// The resource key of the button style for the primary (default) action, e.g. Save.
        /// </summary>
        public const string AccentButtonStyleKey = "CodeMaidAccentButtonStyle";

        /// <summary>
        /// The resource key of the button style for the other dialog actions, e.g. Discard changes.
        /// </summary>
        public const string DialogButtonStyleKey = "CodeMaidDialogButtonStyle";

        /// <summary>
        /// The resource key of the list box style for lists of editable content (with a border).
        /// </summary>
        public const string BorderedListBoxStyleKey = "CodeMaidBorderedListBoxStyle";

        /// <summary>
        /// The resource key of the tab control style for tabs of editable content (the selected
        /// page drawn as a bordered card).
        /// </summary>
        public const string BorderedTabControlStyleKey = "CodeMaidBorderedTabControlStyle";

        /// <summary>
        /// The resource key of the margin around check boxes and radio buttons on option pages.
        /// </summary>
        public const string OptionsChoiceMarginKey = "CodeMaidOptionsChoiceMargin";

        private static readonly Uri FluentStylesUri = new(
            $"/{typeof(VsTheme).Assembly.GetName().Name};component/UI/Themes/FluentStyles.xaml", UriKind.Relative);

        /// <summary>
        /// The CodeMaid copies of the Visual Studio 2026 control styles, per UI thread.
        /// </summary>
        [ThreadStatic]
        private static ResourceDictionary _fluentStyles;

        /// <summary>
        /// Gets the CodeMaid copies of the Visual Studio 2026 (Fluent) control styles.
        /// </summary>
        internal static ResourceDictionary FluentStyles => _fluentStyles ?? (_fluentStyles = new ResourceDictionary { Source = FluentStylesUri });

        private static void AddStyle<T>(ResourceDictionary resources, FrameworkElement element, ResourceDictionary fluent, object vsStyleKey)
        {
            // The CodeMaid copy of the Fluent style when there is one, otherwise the Visual Studio
            // style by key, then Visual Studio's implicit style for the type, then anything in scope.
            object[] candidates = fluent.Contains(typeof(T))
                ? [fluent[typeof(T)]]
                : vsStyleKey != null
                    ? [VsStyles[vsStyleKey], VsStyles[typeof(T)], element.TryFindResource(vsStyleKey)]
                    : [VsStyles[typeof(T)]];

            var vsStyle = candidates.OfType<Style>().FirstOrDefault(x => IsCompatible(x, typeof(T)));

            var style = vsStyle != null ? new Style(typeof(T), vsStyle) : new Style(typeof(T));

            resources[typeof(T)] = style;
        }

        private static bool IsCompatible(Style style, Type targetType)
        {
            return style.TargetType == null || style.TargetType.IsAssignableFrom(targetType);
        }
    }
}
