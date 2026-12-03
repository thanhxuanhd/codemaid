using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;

namespace SteveCadwallader.CodeMaid.UI.Dialogs.Options
{
    /// <summary>
    /// Interaction logic for OptionsView.xaml, the CodeMaid Options document tab.
    /// </summary>
    public partial class OptionsView
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="OptionsView" /> class.
        /// </summary>
        public OptionsView()
        {
            Application.ResourceAssembly = Assembly.GetExecutingAssembly();

            InitializeComponent();

            DataContextChanged += OnDataContextChanged;
            pageTree.AddHandler(TreeViewItem.ExpandedEvent, new RoutedEventHandler((s, e) => ScheduleHighlight(false)));
        }

        /// <summary>
        /// The searchable text of each page type, read once from the page's template.
        /// </summary>
        private readonly Dictionary<Type, IReadOnlyCollection<string>> _searchTermsByPageType = [];

        /// <summary>
        /// A flag indicating if a highlight update is already queued.
        /// </summary>
        private bool _isHighlightScheduled;

        /// <summary>
        /// A flag indicating if the queued highlight update should scroll the first match into view.
        /// </summary>
        private bool _bringFirstMatchIntoView;

        private OptionsViewModel ViewModel => DataContext as OptionsViewModel;

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.OldValue is OptionsViewModel oldViewModel)
            {
                oldViewModel.PropertyChanged -= OnViewModelPropertyChanged;
                oldViewModel.SearchTermsProvider = null;
            }

            if (e.NewValue is OptionsViewModel newViewModel)
            {
                newViewModel.SearchTermsProvider = GetSearchTerms;
                newViewModel.PropertyChanged += OnViewModelPropertyChanged;
            }
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(OptionsViewModel.SearchText) ||
                e.PropertyName == nameof(OptionsViewModel.SelectedPage))
            {
                ScheduleHighlight(true);
            }
        }

        /// <summary>
        /// Queues an update of the search highlights, once the tree and page have been laid out.
        /// </summary>
        /// <param name="bringFirstMatchIntoView">True to scroll the first match on the page into view.</param>
        private void ScheduleHighlight(bool bringFirstMatchIntoView)
        {
            _bringFirstMatchIntoView |= bringFirstMatchIntoView;
            if (_isHighlightScheduled) return;

            _isHighlightScheduled = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                _isHighlightScheduled = false;
                bool bringIntoView = _bringFirstMatchIntoView;
                _bringFirstMatchIntoView = false;

                var searchText = ViewModel?.SearchText;

                SearchHighlighter.Apply(pageTree, searchText);
                var firstMatch = SearchHighlighter.Apply(pagePresenter, searchText);

                if (bringIntoView)
                {
                    firstMatch?.BringIntoView();
                }
            }));
        }

        /// <summary>
        /// Gets the searchable text of a page: the labels, headers and hints its template shows.
        /// </summary>
        /// <param name="page">The page.</param>
        /// <returns>The text shown on the page.</returns>
        private IEnumerable<string> GetSearchTerms(OptionsPageViewModel page)
        {
            if (page == null) return [];

            var pageType = page.GetType();
            if (!_searchTermsByPageType.TryGetValue(pageType, out var terms))
            {
                terms = ReadSearchTerms(pageType);
                _searchTermsByPageType[pageType] = terms;
            }

            return terms;
        }

        /// <summary>
        /// Reads the static text of a page type's template (without data, so only the text the
        /// template itself defines, which is what describes each option).
        /// </summary>
        /// <param name="pageType">The page type.</param>
        /// <returns>The text found in the template.</returns>
        private IReadOnlyCollection<string> ReadSearchTerms(Type pageType)
        {
            var terms = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);

            try
            {
                if (pagePresenter.TryFindResource(new DataTemplateKey(pageType)) is DataTemplate template &&
                    template.LoadContent() is DependencyObject content)
                {
                    CollectText(content, terms);
                }
            }
            catch (Exception ex)
            {
                // The page can still be found by its name.
                Trace.WriteLine($"CodeMaid: unable to read the searchable text of {pageType.Name}: {ex.Message}");
            }

            return terms;
        }

        private static void CollectText(object node, ISet<string> terms)
        {
            switch (node)
            {
                case string text:
                    AddTerm(text, terms, isAccessText: true);
                    return;

                case TextBlock textBlock:
                    AddTerm(textBlock.Text, terms);
                    foreach (var run in textBlock.Inlines.OfType<Run>())
                    {
                        AddTerm(run.Text, terms);
                    }
                    break;

                case HeaderedContentControl headered when headered.Header is string header:
                    AddTerm(header, terms, isAccessText: true);
                    break;
            }

            if (node is ContentControl contentControl && contentControl.Content is string content)
            {
                AddTerm(content, terms, isAccessText: true);
            }

            if (node is DependencyObject dependencyObject)
            {
                foreach (var child in LogicalTreeHelper.GetChildren(dependencyObject))
                {
                    CollectText(child, terms);
                }
            }
        }

        private static void AddTerm(string text, ISet<string> terms, bool isAccessText = false)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            // In control content, access keys ("_Name") are not part of the text that is shown.
            if (isAccessText)
            {
                text = text.Replace("__", "\0").Replace("_", string.Empty).Replace("\0", "_");
            }

            terms.Add(text.Trim());
        }

        /// <summary>
        /// Gets the element that hosts the Visual Studio search control above the page tree.
        /// </summary>
        internal ContentControl SearchHostContainer => searchHostContainer;

        /// <summary>
        /// Gets or sets the action that moves focus to the Visual Studio search control (Ctrl+E).
        /// </summary>
        internal Action ActivateSearch { get; set; }

        /// <summary>
        /// Switches the filter to the Visual Studio search control placed in
        /// <see cref="SearchHostContainer" />, hiding the fallback text box.
        /// </summary>
        internal void UseVisualStudioSearch()
        {
            searchHostContainer.Visibility = Visibility.Visible;
            fallbackSearchBox.Visibility = Visibility.Collapsed;
        }

        /// <summary>
        /// Moves focus to the filter on Ctrl+E, the Visual Studio shortcut for searching a window.
        /// </summary>
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.E && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (ActivateSearch != null)
                {
                    ActivateSearch();
                }
                else
                {
                    fallbackSearchBox.Focus();
                }

                e.Handled = true;
                return;
            }

            base.OnPreviewKeyDown(e);
        }

        /// <summary>
        /// Clears the search when Escape is pressed in the search box.
        /// </summary>
        private void OnSearchBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && DataContext is OptionsViewModel viewModel && !string.IsNullOrEmpty(viewModel.SearchText))
            {
                viewModel.SearchText = null;
                e.Handled = true;
            }
        }
    }
}
