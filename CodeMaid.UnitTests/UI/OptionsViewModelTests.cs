using Microsoft.VisualStudio.TestTools.UnitTesting;
using SteveCadwallader.CodeMaid.UI.Dialogs.Options;
using System.Collections.Generic;
using System.Linq;

namespace SteveCadwallader.CodeMaid.UnitTests.UI
{
    /// <summary>
    /// Tests the navigation helpers of the options tab (search filtering and the breadcrumb path),
    /// which do not need a Visual Studio package.
    /// </summary>
    [TestClass]
    public class OptionsViewModelTests
    {
        private FakePage _general;
        private FakePage _features;
        private FakePage _cleaning;
        private FakePage _cleaningInsert;
        private FakePage _cleaningRemove;
        private FakePage _digging;
        private FakePage[] _pages;

        [TestInitialize]
        public void Setup()
        {
            _features = new FakePage("Features");
            _general = new FakePage("General") { Children = [_features] };
            _cleaningInsert = new FakePage("Insert");
            _cleaningRemove = new FakePage("Remove");
            _cleaning = new FakePage("Cleaning") { Children = [_cleaningInsert, _cleaningRemove] };
            _digging = new FakePage("Digging");

            _pages = [_general, _cleaning, _digging];
        }

        private IEnumerable<FakePage> AllPages => [_general, _features, _cleaning, _cleaningInsert, _cleaningRemove, _digging];

        [TestMethod]
        public void ApplySearchFilter_EmptyText_ShowsEveryPage()
        {
            OptionsViewModel.ApplySearchFilter(_pages, "insert");

            bool anyVisible = OptionsViewModel.ApplySearchFilter(_pages, "  ");

            Assert.IsTrue(anyVisible);
            Assert.IsTrue(AllPages.All(x => x.IsVisible));
        }

        [TestMethod]
        public void ApplySearchFilter_MatchingChild_ShowsAndExpandsItsParent()
        {
            bool anyVisible = OptionsViewModel.ApplySearchFilter(_pages, "INS");

            Assert.IsTrue(anyVisible);
            Assert.IsTrue(_cleaning.IsVisible, "The parent of a match must stay visible.");
            Assert.IsTrue(_cleaning.IsExpanded, "The parent of a match should be expanded to show it.");
            Assert.IsTrue(_cleaningInsert.IsVisible);
            Assert.IsFalse(_cleaningRemove.IsVisible);
            Assert.IsFalse(_general.IsVisible);
            Assert.IsFalse(_features.IsVisible);
            Assert.IsFalse(_digging.IsVisible);
        }

        [TestMethod]
        public void ApplySearchFilter_MatchingParent_ShowsAllOfItsChildren()
        {
            OptionsViewModel.ApplySearchFilter(_pages, "clean");

            Assert.IsTrue(_cleaning.IsVisible);
            Assert.IsTrue(_cleaningInsert.IsVisible);
            Assert.IsTrue(_cleaningRemove.IsVisible);
            Assert.IsFalse(_digging.IsVisible);
        }

        [TestMethod]
        public void ApplySearchFilter_NoMatch_ReturnsFalse()
        {
            bool anyVisible = OptionsViewModel.ApplySearchFilter(_pages, "does not exist");

            Assert.IsFalse(anyVisible);
            Assert.IsTrue(AllPages.All(x => !x.IsVisible));
        }

        [TestMethod]
        public void ApplySearchFilter_MatchingOptionOnPage_ShowsThatPage()
        {
            var terms = new Dictionary<OptionsPageViewModel, string[]>
            {
                [_cleaningRemove] = ["Remove blank lines at the top of the file", "Remove end of line whitespace"],
                [_digging] = ["Show method parameters"],
            };

            bool anyVisible = OptionsViewModel.ApplySearchFilter(_pages, "WHITESPACE", x => terms.TryGetValue(x, out var t) ? t : null);

            Assert.IsTrue(anyVisible);
            Assert.IsTrue(_cleaningRemove.IsVisible, "A page containing a matching option must be shown.");
            Assert.IsTrue(_cleaning.IsVisible, "The parent of a page with a match must stay visible.");
            Assert.IsTrue(_cleaning.IsExpanded);
            Assert.IsFalse(_cleaningInsert.IsVisible);
            Assert.IsFalse(_digging.IsVisible);
            Assert.IsFalse(_general.IsVisible);
        }

        [TestMethod]
        public void ApplySearchFilter_MatchingOptionOnParent_DoesNotShowAllOfItsChildren()
        {
            var terms = new Dictionary<OptionsPageViewModel, string[]> { [_cleaning] = ["Run cleanup on save"] };

            OptionsViewModel.ApplySearchFilter(_pages, "on save", x => terms.TryGetValue(x, out var t) ? t : null);

            Assert.IsTrue(_cleaning.IsVisible);
            Assert.IsFalse(_cleaningInsert.IsVisible, "Only a header match shows every child page.");
            Assert.IsFalse(_cleaningRemove.IsVisible);
        }

        [TestMethod]
        public void IsDirectMatch_ParentShownOnlyForItsChild_IsNotADirectMatch()
        {
            var terms = new Dictionary<OptionsPageViewModel, string[]> { [_cleaningRemove] = ["Remove end of line whitespace"] };
            IEnumerable<string> Provider(OptionsPageViewModel x) => terms.TryGetValue(x, out var t) ? t : null;

            Assert.IsFalse(OptionsViewModel.IsDirectMatch(_cleaning, "whitespace", Provider));
            Assert.IsTrue(OptionsViewModel.IsDirectMatch(_cleaningRemove, "whitespace", Provider));
            Assert.IsTrue(OptionsViewModel.IsDirectMatch(_cleaningRemove, "remove", Provider));
        }

        [TestMethod]
        public void FindPath_ReturnsPagesFromRootToTarget()
        {
            var path = OptionsViewModel.FindPath(_pages, _cleaningRemove);

            Assert.AreSequenceEqual([_cleaning, _cleaningRemove], path.ToList());
        }

        [TestMethod]
        public void FindPath_UnknownOrNullPage_ReturnsNull()
        {
            Assert.IsNull(OptionsViewModel.FindPath(_pages, new FakePage("Other")));
            Assert.IsNull(OptionsViewModel.FindPath(_pages, null));
        }

        [TestMethod]
        public void NavigationState_IsNotReportedAsSettingChange()
        {
            // OptionsViewModel marks the options dirty on any other page property change, so the
            // navigation properties must be distinguishable by name.
            var changed = new List<string>();
            _cleaning.PropertyChanged += (s, e) => changed.Add(e.PropertyName);

            OptionsViewModel.ApplySearchFilter(_pages, "insert");

            CollectionAssert.IsSubsetOf(changed, new[] { nameof(OptionsPageViewModel.IsVisible), nameof(OptionsPageViewModel.IsExpanded) });
        }

        private sealed class FakePage(string header) : OptionsPageViewModel(null, null)
        {
            public override string Header { get; } = header;
        }
    }
}