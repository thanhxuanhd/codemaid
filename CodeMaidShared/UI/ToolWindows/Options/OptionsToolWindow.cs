using Microsoft.Internal.VisualStudio.PlatformUI;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using SteveCadwallader.CodeMaid.Integration.Events;
using SteveCadwallader.CodeMaid.Properties;
using SteveCadwallader.CodeMaid.UI.Dialogs.Options;
using SteveCadwallader.CodeMaid.UI.ToolWindows.Spade;
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SteveCadwallader.CodeMaid.UI.ToolWindows.Options
{
    /// <summary>
    /// The CodeMaid Options, hosted as a document tab in the editor well (like Visual Studio's own
    /// Tools &gt; Options in Visual Studio 2026) instead of a modal dialog.
    /// </summary>
    /// <remarks>
    /// The pane lives for the rest of the session once created: closing the tab only hides it. A
    /// new <see cref="OptionsViewModel" /> is created each time the tab is shown after being
    /// closed, so it always starts from the saved settings.
    /// </remarks>
    [Guid(PackageGuids.GuidCodeMaidToolWindowOptionsString)]
    public sealed class OptionsToolWindow : ToolWindowPane, IVsWindowFrameNotify3
    {
        private readonly OptionsView _view;

        private OptionsViewModel _viewModel;

        private IVsWindowSearchHost _searchHost;

        /// <summary>
        /// Initializes a new instance of the <see cref="OptionsToolWindow" /> class.
        /// </summary>
        public OptionsToolWindow()
            : base(null)
        {
            Caption = Resources.CodeMaidOptions;
            BitmapImageMoniker = KnownMonikers.Settings;

            _view = new OptionsView();
            Content = _view;
        }

        /// <summary>
        /// Gets the package that owns the tool window.
        /// </summary>
        private new CodeMaidPackage Package => base.Package as CodeMaidPackage;

        /// <summary>
        /// Shows the options tab, activating it if it is already open.
        /// </summary>
        /// <param name="pageType">The type of the page to select, or null to keep the current page.</param>
        public void Show(Type pageType = null)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            EnsureViewModel(pageType);
            _viewModel.SelectPage(pageType);

            ErrorHandler.ThrowOnFailure(((IVsWindowFrame)Frame).Show());
        }

        /// <summary>
        /// Called after the window frame is created, once the package is available.
        /// </summary>
        public override void OnToolWindowCreated()
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            base.OnToolWindowCreated();

            EnsureViewModel(null);
            CreateSearchHost();
        }

        /// <summary>
        /// Puts the standard Visual Studio search control above the page tree, so the filter looks
        /// and behaves like the search in Tools &gt; Options (watermark, clear button, Ctrl+E,
        /// instant search). The pane itself does not enable search, so VS does not add a second
        /// search box to the top of the tab.
        /// </summary>
        private void CreateSearchHost()
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (_searchHost != null) return;

            if (GetService(typeof(SVsWindowSearchHostFactory)) is IVsWindowSearchHostFactory factory)
            {
                _searchHost = factory.CreateWindowSearchHost(_view.SearchHostContainer);
                _searchHost.SetupSearch(new OptionsWindowSearch(ApplySearchText));

                _view.UseVisualStudioSearch();
                _view.ActivateSearch = () =>
                {
                    ThreadHelper.ThrowIfNotOnUIThread();
                    _searchHost.Activate();
                };
            }
        }

        /// <summary>
        /// Applies the search text to the view model. Search tasks run on a background thread.
        /// </summary>
        /// <param name="searchText">The search text, or null when the search is cleared.</param>
        private void ApplySearchText(string searchText)
        {
            // Fire and forget on purpose: the search task must not wait for the UI thread, and
            // FileAndForget reports any failure.
#pragma warning disable VSSDK007 // Await/join tasks created from ThreadHelper.JoinableTaskFactory.RunAsync
            ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

                if (_viewModel != null)
                {
                    _viewModel.SearchText = searchText;
                }
            }).FileAndForget("CodeMaid/Options/Search");
#pragma warning restore VSSDK007
        }

        /// <summary>
        /// Keeps the search control in step when the view model clears the search itself (e.g.
        /// when navigating to a page that the current search hides).
        /// </summary>
        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (e.PropertyName == nameof(OptionsViewModel.SearchText) &&
                string.IsNullOrEmpty(_viewModel?.SearchText) &&
                !string.IsNullOrEmpty(_searchHost?.SearchQuery?.SearchString))
            {
                _searchHost.SearchAsync(null);
            }
        }

        /// <summary>
        /// Creates the view model if there is none, e.g. the first time or after the tab was closed.
        /// </summary>
        /// <param name="initiallySelectedPageType">The type of the page to select initially.</param>
        private void EnsureViewModel(Type initiallySelectedPageType)
        {
            if (_viewModel != null || Package == null) return;

            _viewModel = new OptionsViewModel(Package, initiallySelectedPageType);
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _view.DataContext = _viewModel;

            if (SolutionEventListener.Instance != null)
            {
                SolutionEventListener.Instance.OnSolutionOpened += _viewModel.OnSolutionOpened;
                SolutionEventListener.Instance.OnSolutionClosed += _viewModel.OnSolutionClosed;
            }
        }

        /// <summary>
        /// Drops the view model, so pending edits are not kept once the tab is closed.
        /// </summary>
        private void ReleaseViewModel()
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (_viewModel == null) return;

            if (SolutionEventListener.Instance != null)
            {
                SolutionEventListener.Instance.OnSolutionOpened -= _viewModel.OnSolutionOpened;
                SolutionEventListener.Instance.OnSolutionClosed -= _viewModel.OnSolutionClosed;
            }

            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.Detach();
            _view.DataContext = null;
            _viewModel = null;

            // The next view model starts unfiltered, so clear the search control too.
            _searchHost?.SearchAsync(null);
        }

        /// <summary>
        /// Releases the view model when the pane is disposed (e.g. on shutdown).
        /// </summary>
        /// <param name="disposing">True if disposing managed resources.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                // Only when disposing: Dispose(false) may run on the finalizer thread.
#pragma warning disable VSTHRD108 // Assert thread affinity unconditionally
                ThreadHelper.ThrowIfNotOnUIThread();
#pragma warning restore VSTHRD108

                ReleaseViewModel();
            }

            base.Dispose(disposing);
        }

        #region IVsWindowFrameNotify3 Members

        /// <summary>
        /// Called when the tab is being closed. Offers to save pending changes, and cancels the
        /// close if the user chooses Cancel.
        /// </summary>
        /// <param name="pgrfSaveOptions">The save options.</param>
        /// <returns>S_OK to close, or E_ABORT to keep the tab open.</returns>
        public int OnClose(ref uint pgrfSaveOptions)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (_viewModel != null && !_viewModel.ConfirmClose())
            {
                return VSConstants.E_ABORT;
            }

            ReleaseViewModel();

            return VSConstants.S_OK;
        }

        public int OnDockableChange(int fDockable, int x, int y, int w, int h) => VSConstants.S_OK;

        public int OnMove(int x, int y, int w, int h) => VSConstants.S_OK;

        public int OnShow(int fShow) => VSConstants.S_OK;

        public int OnSize(int x, int y, int w, int h) => VSConstants.S_OK;

        #endregion IVsWindowFrameNotify3 Members

        /// <summary>
        /// The search behind the options filter: instant search over the page names, with the
        /// standard Visual Studio search control settings.
        /// </summary>
        private sealed class OptionsWindowSearch : IVsWindowSearch
        {
            private readonly Action<string> _applySearchText;

            public OptionsWindowSearch(Action<string> applySearchText)
            {
                _applySearchText = applySearchText;
            }

            public Guid Category => PackageGuids.GuidCodeMaidToolWindowOptions;

            public IVsEnumWindowSearchFilters SearchFiltersEnum => null;

            public IVsEnumWindowSearchOptions SearchOptionsEnum => null;

            public bool SearchEnabled => true;

            public IVsSearchTask CreateSearch(uint dwCookie, IVsSearchQuery pSearchQuery, IVsSearchCallback pSearchCallback)
                => new MemberSearchTask(dwCookie, pSearchQuery, pSearchCallback, _applySearchText);

            public void ClearSearch() => _applySearchText(null);

            public void ProvideSearchSettings(IVsUIDataSource pSearchSettings)
            {
                Utilities.SetValue(pSearchSettings, SearchSettingsDataSource.PropertyNames.SearchStartType, (uint)VSSEARCHSTARTTYPE.SST_INSTANT);
                Utilities.SetValue(pSearchSettings, SearchSettingsDataSource.PropertyNames.SearchUseMRU, false);
                Utilities.SetValue(pSearchSettings, SearchSettingsDataSource.PropertyNames.SearchPopupAutoDropdown, false);
                Utilities.SetValue(pSearchSettings, SearchSettingsDataSource.PropertyNames.ControlMinWidth, 100U);
                Utilities.SetValue(pSearchSettings, SearchSettingsDataSource.PropertyNames.ControlMaxWidth, uint.MaxValue);
                Utilities.SetValue(pSearchSettings, SearchSettingsDataSource.PropertyNames.SearchWatermark, Resources.OptionsSearchPlaceholder + " (Ctrl+E)");
            }

            public bool OnNavigationKeyDown(uint dwNavigationKey, uint dwModifiers) => false;
        }
    }
}
