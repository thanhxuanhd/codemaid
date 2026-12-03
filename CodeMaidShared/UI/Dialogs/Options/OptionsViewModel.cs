using Microsoft.VisualStudio.Shell;
using SteveCadwallader.CodeMaid.Helpers;
using SteveCadwallader.CodeMaid.Properties;
using SteveCadwallader.CodeMaid.UI.Dialogs.Options.Cleaning;
using SteveCadwallader.CodeMaid.UI.Dialogs.Options.Collapsing;
using SteveCadwallader.CodeMaid.UI.Dialogs.Options.Digging;
using SteveCadwallader.CodeMaid.UI.Dialogs.Options.Finding;
using SteveCadwallader.CodeMaid.UI.Dialogs.Options.Formatting;
using SteveCadwallader.CodeMaid.UI.Dialogs.Options.General;
using SteveCadwallader.CodeMaid.UI.Dialogs.Options.Progressing;
using SteveCadwallader.CodeMaid.UI.Dialogs.Options.Reorganizing;
using SteveCadwallader.CodeMaid.UI.Dialogs.Options.Switching;
using SteveCadwallader.CodeMaid.UI.Dialogs.Options.ThirdParty;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Windows;

namespace SteveCadwallader.CodeMaid.UI.Dialogs.Options
{
    /// <summary>
    /// The view model representing the state and commands available for configuring options.
    /// </summary>
    public class OptionsViewModel : Bindable
    {
        #region Fields

        private readonly SettingsContextHelper _settingsContextHelper;

        #endregion Fields

        #region Constructors

        /// <summary>
        /// Initializes a new instance of the <see cref="OptionsViewModel" /> class.
        /// </summary>
        /// <param name="package">The hosting package.</param>
        /// <param name="initiallySelectedPageType">The type of the initially selected page.</param>
        public OptionsViewModel(CodeMaidPackage package, Type initiallySelectedPageType = null)
        {
            _settingsContextHelper = SettingsContextHelper.GetInstance(package);

            ActiveSettings = (Settings)SettingsBase.Synchronized(new Settings());
            IsActiveSolutionSpecificSettings = _settingsContextHelper.LoadSolutionSpecificSettings(ActiveSettings);

            Package = package;
            Pages =
                        [
                            new GeneralViewModel(package, ActiveSettings)
                                {
                                    Children =
                                    [
                                        new FeaturesViewModel(package, ActiveSettings)
                                    ]
                                },
                            new CleaningParentViewModel(package, ActiveSettings)
                                {
                                    Children =
                                    [
                                        new CleaningGeneralViewModel(package, ActiveSettings),
                                        new CleaningFileTypesViewModel(package, ActiveSettings),
                                        new CleaningVisualStudioViewModel(package, ActiveSettings),
                                        new CleaningInsertViewModel(package, ActiveSettings),
                                        new CleaningRemoveViewModel(package, ActiveSettings),
                                        new CleaningUpdateViewModel(package, ActiveSettings)
                                    ]
                                },
                            new CollapsingViewModel(package, ActiveSettings),
                            new DiggingViewModel(package, ActiveSettings),
                            new FindingViewModel(package, ActiveSettings),
                            new FormattingViewModel(package, ActiveSettings),
                            new ProgressingViewModel(package, ActiveSettings),
                            new ReorganizingParentViewModel(package, ActiveSettings)
                            {
                                Children =
                                [
                                    new ReorganizingGeneralViewModel(package, ActiveSettings),
                                    new ReorganizingTypesViewModel(package, ActiveSettings),
                                    new ReorganizingRegionsViewModel(package, ActiveSettings)
                                ]
                            },
                            new SwitchingViewModel(package, ActiveSettings),
                            new ThirdPartyViewModel(package, ActiveSettings)
                        ];

            SelectPage(initiallySelectedPageType ?? typeof(GeneralViewModel));

            ReloadPagesFromSettings();

            // The options stay open next to the editor, so follow settings saved elsewhere in the
            // meantime (e.g. the "remember my choice" of a cleanup prompt).
            Settings.Default.SettingsSaving += OnPackageSettingsSaving;
        }

        /// <summary>
        /// A flag indicating if the options are saving the package settings themselves.
        /// </summary>
        private bool _isRefreshingPackageSettings;

        /// <summary>
        /// A flag indicating if this view model was detached from the package settings.
        /// </summary>
        private bool _isDetached;

        #endregion Constructors

        #region Properties

        /// <summary>
        /// Gets the active settings to be used throughout options.
        /// </summary>
        public Settings ActiveSettings
        {
            get { return GetPropertyValue<Settings>(); }
            private set { SetPropertyValue(value); }
        }

        /// <summary>
        /// Gets a name describing the active settings.
        /// </summary>
        [NotifiesOn("IsActiveSolutionSpecificSettings")]
        public string ActiveSettingsName => GetSettingsName(false);

        /// <summary>
        /// Gets the path to the active settings file.
        /// </summary>
        [NotifiesOn("IsActiveSolutionSpecificSettings")]
        public string ActiveSettingsPath => IsActiveSolutionSpecificSettings
            ? SettingsContextHelper.GetSolutionSettingsPath(ActiveSettings.Context)
            : SettingsContextHelper.GetUserSettingsPath();

        /// <summary>
        /// Gets or sets a flag indicating if there are any changes that need to be saved.
        /// </summary>
        public bool HasChanges
        {
            get { return GetPropertyValue<bool>(); }
            set
            {
                if (SetPropertyValue(value))
                {
                    SaveCommand.RaiseCanExecuteChanged();
                    DiscardChangesCommand.RaiseCanExecuteChanged();
                }
            }
        }

        /// <summary>
        /// Gets or sets the text used to search the options: pages whose name, or any option on
        /// them, contains the text are shown in the navigation tree.
        /// </summary>
        public string SearchText
        {
            get { return GetPropertyValue<string>(); }
            set
            {
                if (SetPropertyValue(value))
                {
                    HasNoSearchResults = !ApplySearchFilter(Pages, value, SearchTermsProvider);
                    SelectFirstMatchIfSelectionHidden(value);
                }
            }
        }

        /// <summary>
        /// Gets or sets the provider of the searchable text on a page (option labels, group
        /// headers, hints), so a search finds the options inside a page and not only its name.
        /// Set by the view, which knows how each page is presented.
        /// </summary>
        internal Func<OptionsPageViewModel, IEnumerable<string>> SearchTermsProvider { get; set; }

        /// <summary>
        /// Gets a flag indicating if the current search text does not match any page.
        /// </summary>
        public bool HasNoSearchResults
        {
            get { return GetPropertyValue<bool>(); }
            private set { SetPropertyValue(value); }
        }

        /// <summary>
        /// Gets the path of headers leading to the selected page (e.g. "Cleaning › Insert").
        /// </summary>
        [NotifiesOn("SelectedPage")]
        public string SelectedPagePath
        {
            get
            {
                var path = FindPath(Pages, SelectedPage);
                return path != null ? string.Join(" › ", path.Select(x => x.Header)) : null;
            }
        }

        /// <summary>
        /// Gets a name describing the inactive settings.
        /// </summary>
        [NotifiesOn("IsActiveSolutionSpecificSettings")]
        public string InactiveSettingsName => GetSettingsName(true);

        /// <summary>
        /// Gets or sets a flag indicating if solution-specific settings are active.
        /// </summary>
        public bool IsActiveSolutionSpecificSettings
        {
            get { return GetPropertyValue<bool>(); }
            set { SetPropertyValue(value); }
        }

        private IEnumerable<OptionsPageViewModel> _pages;

        /// <summary>
        /// Gets or sets the option pages.
        /// </summary>
        public IEnumerable<OptionsPageViewModel> Pages
        {
            get { return _pages; }
            set
            {
                if (_pages != value)
                {
                    foreach (var oldPage in (_pages ?? Enumerable.Empty<OptionsPageViewModel>()).Flatten())
                    {
                        oldPage.PropertyChanged -= OnPagePropertyChanged;
                    }

                    _pages = value;
                    RaisePropertyChanged();

                    foreach (var newPage in (_pages ?? Enumerable.Empty<OptionsPageViewModel>()).Flatten())
                    {
                        newPage.PropertyChanged += OnPagePropertyChanged;
                    }
                }
            }
        }

        /// <summary>
        /// Gets or sets the selected option page.
        /// </summary>
        public OptionsPageViewModel SelectedPage
        {
            get { return GetPropertyValue<OptionsPageViewModel>(); }
            set { SetPropertyValue(value); }
        }

        /// <summary>
        /// Gets or sets the hosting package.
        /// </summary>
        public CodeMaidPackage Package { get; private set; }

        #endregion Properties

        #region Export Command

        private DelegateCommand _exportCommand;

        /// <summary>
        /// Gets the export command.
        /// </summary>
        public DelegateCommand ExportCommand => _exportCommand ?? (_exportCommand = new DelegateCommand(OnExportCommandExecuted));

        /// <summary>
        /// Called when the <see cref="ExportCommand" /> is executed.
        /// </summary>
        /// <param name="parameter">The command parameter.</param>
        private void OnExportCommandExecuted(object parameter)
        {
            if (CheckToSavePendingChangesShouldCancelOperation())
            {
                return;
            }

            string activeSettingsName = ActiveSettingsName;
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = Resources.CodeMaidExport + activeSettingsName,
                FileName = "CodeMaid",
                DefaultExt = ".config",
                Filter = Resources.ConfigFilesConfigConfigAllFiles
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    File.Copy(ActiveSettingsPath, dialog.FileName, true);

                    MessageBox.Show(string.Format(Resources.CodeMaidHasSuccessfullyExported + activeSettingsName + Resources.To0, dialog.FileName),
                                     Resources.CodeMaidExport + activeSettingsName + Resources.Successful, MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    OutputWindowHelper.ExceptionWriteLine(Resources.UnableToExport + activeSettingsName, ex);
                    MessageBox.Show(Resources.CodeMaidWasUnableToExport + activeSettingsName + Resources.SeeOutputWindowForMoreDetails,
                                     Resources.CodeMaidExport + activeSettingsName + Resources.Unsuccessful, MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        #endregion Export Command

        #region Import Command

        private DelegateCommand _importCommand;

        /// <summary>
        /// Gets the import command.
        /// </summary>
        public DelegateCommand ImportCommand => _importCommand ?? (_importCommand = new DelegateCommand(OnImportCommandExecuted));

        /// <summary>
        /// Called when the <see cref="ImportCommand" /> is executed.
        /// </summary>
        /// <param name="parameter">The command parameter.</param>
        private void OnImportCommandExecuted(object parameter)
        {
            if (CheckToSavePendingChangesShouldCancelOperation())
            {
                return;
            }

            string activeSettingsName = ActiveSettingsName;
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = Resources.CodeMaidImport + activeSettingsName,
                DefaultExt = ".config",
                Filter = Resources.ConfigFilesConfigConfigAllFiles,
                CheckFileExists = true
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    File.Copy(dialog.FileName, ActiveSettingsPath, true);
                    File.SetAttributes(ActiveSettingsPath, File.GetAttributes(ActiveSettingsPath) & ~FileAttributes.ReadOnly);

                    RefreshPackageSettings();

                    ActiveSettings.Reload();
                    ReloadPagesFromSettings();

                    MessageBox.Show(string.Format(Resources.CodeMaidHasSuccessfullyImported1From0, dialog.FileName, activeSettingsName),
                                    Resources.CodeMaidImport + activeSettingsName + Resources.Successful, MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    OutputWindowHelper.ExceptionWriteLine(Resources._UnableToImport + activeSettingsName, ex);
                    MessageBox.Show(Resources.CodeMaidWasUnableToImport + activeSettingsName + Resources.SeeOutputWindowForMoreDetails,
                                    Resources.CodeMaidImport + activeSettingsName + Resources.Unsuccessful, MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        #endregion Import Command

        #region ResetToDefaults Command

        private DelegateCommand _resetToDefaultsCommand;

        /// <summary>
        /// Gets the reset to defaults command.
        /// </summary>
        public DelegateCommand ResetToDefaultsCommand => _resetToDefaultsCommand ?? (_resetToDefaultsCommand = new DelegateCommand(OnResetToDefaultsCommandExecuted));

        /// <summary>
        /// Called when the <see cref="ResetToDefaultsCommand" /> is executed.
        /// </summary>
        /// <param name="parameter">The command parameter.</param>
        private void OnResetToDefaultsCommandExecuted(object parameter)
        {
            string activeSettingsName = ActiveSettingsName;
            var result = MessageBox.Show(Resources.AreYouSureYouWantAll + activeSettingsName + Resources.OptionsViewModel_OnResetToDefaultsCommandExecuted_ToBeResetToTheirDefaults + Environment.NewLine + Environment.NewLine +
                                         Resources.ThisActionCannotBeUndone,
                                         Resources.CodeMaidConfirmationForReset + activeSettingsName,
                                         MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    File.Delete(ActiveSettingsPath);

                    RefreshPackageSettings();

                    ActiveSettings.Reload();
                    ReloadPagesFromSettings();

                    MessageBox.Show(string.Format(Resources.CodeMaidHasSuccessfullyReset + activeSettingsName + "."),
                                    Resources.CodeMaidReset + activeSettingsName + Resources.Successful, MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    OutputWindowHelper.ExceptionWriteLine(Resources.UnableToReset + ActiveSettingsName, ex);
                    MessageBox.Show(Resources.CodeMaidWasUnableToReset + activeSettingsName + Resources.SeeOutputWindowForMoreDetails,
                                    Resources.CodeMaidReset + activeSettingsName + Resources.Unsuccessful, MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        #endregion ResetToDefaults Command

        #region Save Command

        private DelegateCommand _saveCommand;

        /// <summary>
        /// Gets the save command.
        /// </summary>
        public DelegateCommand SaveCommand => _saveCommand ?? (_saveCommand = new DelegateCommand(OnSaveCommandExecuted, OnSaveCommandCanExecute));

        /// <summary>
        /// Called when the <see cref="SaveCommand" /> needs to determine if it can execute.
        /// </summary>
        /// <param name="parameter">The command parameter.</param>
        /// <returns>True if the command can execute, otherwise false.</returns>
        private bool OnSaveCommandCanExecute(object parameter)
        {
            return HasChanges;
        }

        /// <summary>
        /// Called when the <see cref="SaveCommand" /> is executed.
        /// </summary>
        /// <param name="parameter">The command parameter.</param>
        private void OnSaveCommandExecuted(object parameter)
        {
            Save();
        }

        /// <summary>
        /// Saves the current settings.
        /// </summary>
        private void Save()
        {
            foreach (var optionsPageViewModel in Pages.Flatten())
            {
                optionsPageViewModel.SaveSettings();
            }

            ActiveSettings.Save();

            RefreshPackageSettings();

            HasChanges = false;
        }

        #endregion Save Command

        #region DiscardChanges Command

        private DelegateCommand _discardChangesCommand;

        /// <summary>
        /// Gets the discard changes command.
        /// </summary>
        public DelegateCommand DiscardChangesCommand => _discardChangesCommand ?? (_discardChangesCommand = new DelegateCommand(OnDiscardChangesCommandExecuted, OnDiscardChangesCommandCanExecute));

        /// <summary>
        /// Called when the <see cref="DiscardChangesCommand" /> needs to determine if it can execute.
        /// </summary>
        /// <param name="parameter">The command parameter.</param>
        /// <returns>True if the command can execute, otherwise false.</returns>
        private bool OnDiscardChangesCommandCanExecute(object parameter)
        {
            return HasChanges;
        }

        /// <summary>
        /// Called when the <see cref="DiscardChangesCommand" /> is executed.
        /// </summary>
        /// <param name="parameter">The command parameter.</param>
        private void OnDiscardChangesCommandExecuted(object parameter)
        {
            // Settings may have been saved elsewhere while there were pending changes.
            ActiveSettings.Reload();
            ReloadPagesFromSettings();
        }

        #endregion DiscardChanges Command

        #region SwitchSettings Command

        private DelegateCommand _switchSettingsCommand;

        /// <summary>
        /// Gets the switch settings command.
        /// </summary>
        public DelegateCommand SwitchSettingsCommand => _switchSettingsCommand ?? (_switchSettingsCommand = new DelegateCommand(OnSwitchSettingsCommandExecuted, OnSwitchSettingsCommandCanExecute));

        /// <summary>
        /// Called when the <see cref="SwitchSettingsCommand" /> needs to determine if it can execute.
        /// </summary>
        /// <param name="parameter">The command parameter.</param>
        /// <returns>True if the command can execute, otherwise false.</returns>
        private bool OnSwitchSettingsCommandCanExecute(object parameter)
        {
            return IsActiveSolutionSpecificSettings || Package.IDE.Solution.IsOpen;
        }

        /// <summary>
        /// Called when the <see cref="SwitchSettingsCommand" /> is executed.
        /// </summary>
        /// <param name="parameter">The command parameter.</param>
        private void OnSwitchSettingsCommandExecuted(object parameter)
        {
            if (CheckToSavePendingChangesShouldCancelOperation())
            {
                return;
            }

            if (IsActiveSolutionSpecificSettings)
            {
                _settingsContextHelper.UnloadSolutionSpecificSettings(ActiveSettings);
                IsActiveSolutionSpecificSettings = false;
            }
            else
            {
                _settingsContextHelper.LoadSolutionSpecificSettings(ActiveSettings, true);
                IsActiveSolutionSpecificSettings = true;
            }

            ReloadPagesFromSettings();
        }

        #endregion SwitchSettings Command

        #region Methods

        /// <summary>
        /// Shows only the pages whose header, or any of whose options, contains the specified
        /// search text (ignoring case), along with the parents of any matching page. Parents of
        /// matches are expanded. A page whose header matches shows all of its children.
        /// </summary>
        /// <param name="pages">The pages to filter.</param>
        /// <param name="searchText">The search text, or null/whitespace to show every page.</param>
        /// <param name="searchTermsProvider">
        /// The provider of the searchable text on a page (its options), or null to match headers only.
        /// </param>
        /// <returns>True if any of the specified pages is visible, otherwise false.</returns>
        internal static bool ApplySearchFilter(IEnumerable<OptionsPageViewModel> pages, string searchText,
                                               Func<OptionsPageViewModel, IEnumerable<string>> searchTermsProvider = null)
        {
            bool anyVisible = false;
            bool hasSearch = !string.IsNullOrWhiteSpace(searchText);

            foreach (var page in pages ?? Enumerable.Empty<OptionsPageViewModel>())
            {
                bool isHeaderMatch = !hasSearch || IsHeaderMatch(page, searchText);
                bool isContentMatch = hasSearch && !isHeaderMatch && IsContentMatch(page, searchText, searchTermsProvider);

                // A matching header shows all of its children; otherwise children are filtered too.
                bool anyChildVisible = ApplySearchFilter(page.Children, isHeaderMatch ? null : searchText, searchTermsProvider);
                if (hasSearch && !isHeaderMatch && anyChildVisible)
                {
                    page.IsExpanded = true;
                }

                page.IsVisible = isHeaderMatch || isContentMatch || anyChildVisible;
                anyVisible |= page.IsVisible;
            }

            return anyVisible;
        }

        /// <summary>
        /// Determines whether the page itself (its header or one of its options) matches the search
        /// text, as opposed to only being shown because one of its children matches.
        /// </summary>
        /// <param name="page">The page.</param>
        /// <param name="searchText">The search text.</param>
        /// <param name="searchTermsProvider">The provider of the searchable text on a page, or null.</param>
        /// <returns>True if the page matches, otherwise false.</returns>
        internal static bool IsDirectMatch(OptionsPageViewModel page, string searchText,
                                           Func<OptionsPageViewModel, IEnumerable<string>> searchTermsProvider)
        {
            return string.IsNullOrWhiteSpace(searchText) ||
                   IsHeaderMatch(page, searchText) ||
                   IsContentMatch(page, searchText, searchTermsProvider);
        }

        private static bool IsHeaderMatch(OptionsPageViewModel page, string searchText) =>
            ContainsSearchText(page.Header, searchText);

        private static bool IsContentMatch(OptionsPageViewModel page, string searchText,
                                           Func<OptionsPageViewModel, IEnumerable<string>> searchTermsProvider)
        {
            var terms = searchTermsProvider?.Invoke(page);

            return terms != null && terms.Any(term => ContainsSearchText(term, searchText));
        }

        /// <summary>
        /// Determines whether the text contains the search text, ignoring case and surrounding whitespace.
        /// </summary>
        /// <param name="text">The text to look in.</param>
        /// <param name="searchText">The search text.</param>
        /// <returns>True if the text contains the search text, otherwise false.</returns>
        internal static bool ContainsSearchText(string text, string searchText) =>
            text != null && !string.IsNullOrWhiteSpace(searchText) &&
            text.IndexOf(searchText.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0;

        /// <summary>
        /// When a search hides the selected page, selects the first page that matches the search
        /// itself, so the options that matched are shown right away.
        /// </summary>
        /// <param name="searchText">The search text.</param>
        private void SelectFirstMatchIfSelectionHidden(string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText) || HasNoSearchResults) return;
            if (SelectedPage != null && SelectedPage.IsVisible) return;

            var firstMatch = InTreeOrder(Pages)
                .FirstOrDefault(x => x.IsVisible && IsDirectMatch(x, searchText, SearchTermsProvider));

            if (firstMatch != null)
            {
                SelectedPage = firstMatch;
            }
        }

        /// <summary>
        /// Enumerates the pages in the order they appear in the navigation tree (each page
        /// followed by its children).
        /// </summary>
        /// <param name="pages">The pages.</param>
        /// <returns>The pages and all of their descendants, in tree order.</returns>
        private static IEnumerable<OptionsPageViewModel> InTreeOrder(IEnumerable<OptionsPageViewModel> pages)
        {
            foreach (var page in pages ?? Enumerable.Empty<OptionsPageViewModel>())
            {
                yield return page;

                foreach (var descendant in InTreeOrder(page.Children))
                {
                    yield return descendant;
                }
            }
        }

        /// <summary>
        /// Finds the path of pages from the root to the specified page.
        /// </summary>
        /// <param name="pages">The pages to search.</param>
        /// <param name="target">The page to find.</param>
        /// <returns>The pages from the root to the target, otherwise null.</returns>
        internal static IList<OptionsPageViewModel> FindPath(IEnumerable<OptionsPageViewModel> pages, OptionsPageViewModel target)
        {
            if (target == null) return null;

            foreach (var page in pages ?? Enumerable.Empty<OptionsPageViewModel>())
            {
                if (page == target)
                {
                    return new List<OptionsPageViewModel> { page };
                }

                var childPath = FindPath(page.Children, target);
                if (childPath != null)
                {
                    childPath.Insert(0, page);
                    return childPath;
                }
            }

            return null;
        }

        /// <summary>
        /// Selects the page of the specified type, expanding its parents. Does nothing when no
        /// page type is specified.
        /// </summary>
        /// <param name="pageType">The type of the page to select.</param>
        public void SelectPage(Type pageType)
        {
            if (pageType == null) return;

            var page = Pages.Flatten().FirstOrDefault(x => x.GetType() == pageType);
            if (page == null) return;

            // Make sure the requested page is not hidden by a previous search.
            if (!page.IsVisible)
            {
                SearchText = null;
            }

            var path = FindPath(Pages, page);
            foreach (var parent in path.Take(path.Count - 1))
            {
                parent.IsExpanded = true;
            }

            SelectedPage = page;
        }

        /// <summary>
        /// Called before the options are closed, to give the user a chance to save pending changes.
        /// </summary>
        /// <returns>True if the options can be closed, false if the user canceled.</returns>
        public bool ConfirmClose()
        {
            return !CheckToSavePendingChangesShouldCancelOperation();
        }

        /// <summary>
        /// Called when a solution has been opened while the options are shown. Switches to the
        /// solution-specific settings if they exist and nothing is pending.
        /// </summary>
        internal void OnSolutionOpened()
        {
            if (!IsActiveSolutionSpecificSettings && !HasChanges &&
                _settingsContextHelper.LoadSolutionSpecificSettings(ActiveSettings))
            {
                IsActiveSolutionSpecificSettings = true;
                ReloadPagesFromSettings();
            }

            SwitchSettingsCommand.RaiseCanExecuteChanged();
        }

        /// <summary>
        /// Called when a solution has been closed while the options are shown. Solution-specific
        /// settings no longer apply, so offer to save them and switch back to the user settings.
        /// </summary>
        internal void OnSolutionClosed()
        {
            if (IsActiveSolutionSpecificSettings)
            {
                if (HasChanges)
                {
                    var result = MessageBox.Show(Resources.YouHavePendingChangesDoYouWantToSaveThemBeforeContinuing,
                        Resources.CodeMaidConfirmationToSavePendingChanges,
                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);

                    if (result == MessageBoxResult.Yes)
                    {
                        Save();
                    }
                }

                _settingsContextHelper.UnloadSolutionSpecificSettings(ActiveSettings);
                IsActiveSolutionSpecificSettings = false;
                ReloadPagesFromSettings();
            }

            SwitchSettingsCommand.RaiseCanExecuteChanged();
        }

        /// <summary>
        /// Checks if there are pending changes to be saved, conditionally prompts the user, saves
        /// if requested and returns if the user asked to cancel the operation.
        /// </summary>
        /// <returns>True if the operation should be canceled, otherwise false.</returns>
        private bool CheckToSavePendingChangesShouldCancelOperation()
        {
            if (HasChanges)
            {
                var result = MessageBox.Show(Resources.YouHavePendingChangesDoYouWantToSaveThemBeforeContinuing,
                    Resources.CodeMaidConfirmationToSavePendingChanges,
                    MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);

                switch (result)
                {
                    case MessageBoxResult.Yes:
                        Save();
                        break;

                    case MessageBoxResult.Cancel:
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Gets the active or inactive settings name depending on the specified inactive flag.
        /// </summary>
        /// <param name="inactive">A flag indicating if the inactive settings name is desired.</param>
        /// <returns>The active or inactive settings name.</returns>
        private string GetSettingsName(bool inactive)
        {
            return IsActiveSolutionSpecificSettings ^ inactive ? Resources.SolutionSpecificSettings : Resources.UserSettings;
        }

        /// <summary>
        /// Called when a page has raised a PropertyChanged event.
        /// </summary>
        /// <param name="sender">The sender.</param>
        /// <param name="e">
        /// The <see cref="System.ComponentModel.PropertyChangedEventArgs" /> instance containing
        /// the event data.
        /// </param>
        private void OnPagePropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            // Navigation state (search filtering, tree expansion) is not a settings change.
            if (e.PropertyName == nameof(OptionsPageViewModel.IsVisible) ||
                e.PropertyName == nameof(OptionsPageViewModel.IsExpanded))
            {
                return;
            }

            HasChanges = true;
        }

        /// <summary>
        /// Refreshes the default/package settings which are used throughout CodeMaid.
        /// </summary>
        /// <remarks>
        /// Reload is followed by a Save to maintain the presence of a file even when empty.
        /// </remarks>
        private void RefreshPackageSettings()
        {
            // Explicitly try to reload solution-specific settings in case they were newly created.
            if (!_settingsContextHelper.LoadSolutionSpecificSettings(Settings.Default))
            {
                Settings.Default.Reload();
            }

            _isRefreshingPackageSettings = true;
            try
            {
                Settings.Default.Save();
            }
            finally
            {
                _isRefreshingPackageSettings = false;
            }
        }

        /// <summary>
        /// Stops following the package settings. Called when the options are closed.
        /// </summary>
        internal void Detach()
        {
            _isDetached = true;
            Settings.Default.SettingsSaving -= OnPackageSettingsSaving;
        }

        /// <summary>
        /// Called when the package settings are about to be saved, by the options or elsewhere.
        /// </summary>
        /// <param name="sender">The sender.</param>
        /// <param name="e">The event arguments.</param>
        private void OnPackageSettingsSaving(object sender, CancelEventArgs e)
        {
            if (_isRefreshingPackageSettings || _isDetached || Package == null) return;

            // SettingsSaving is raised before the values are written, so refresh once the save is done.
            var joinableTaskFactory = Package.JoinableTaskFactory;
            joinableTaskFactory.RunAsync(async () =>
            {
                await joinableTaskFactory.SwitchToMainThreadAsync(alwaysYield: true);

                OnPackageSettingsSavedElsewhere();
            }).FileAndForget("CodeMaid/Options/RefreshAfterExternalSave");
        }

        /// <summary>
        /// Shows settings that were saved elsewhere while the options are open.
        /// </summary>
        /// <remarks>
        /// Pending changes are kept as they are. Saving them does not undo the other change either,
        /// as only the settings changed in the options are written (see
        /// <see cref="SettingToOptionMapping{TS, TO}.CopyOptionToSetting" />).
        /// </remarks>
        internal void OnPackageSettingsSavedElsewhere()
        {
            if (_isDetached || HasChanges) return;

            ActiveSettings.Reload();
            ReloadPagesFromSettings();
        }

        /// <summary>
        /// Reloads the option pages from settings.
        /// </summary>
        private void ReloadPagesFromSettings()
        {
            foreach (var optionsPageViewModel in Pages.Flatten())
            {
                optionsPageViewModel.LoadSettings();
            }

            HasChanges = false;
        }

        #endregion Methods
    }
}