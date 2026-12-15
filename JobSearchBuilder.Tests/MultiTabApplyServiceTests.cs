using JobSearchBuilder.Models;
using JobSearchBuilder.Services;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class MultiTabApplyServiceTests
    {
        private string _tempRoot;
        private InMemoryLlmProvider _provider;
        private InMemoryBrowserAutomation _browser;
        private MultiTabApplyService _service;
        private ApplicantProfile _applicant;
        private RecordingProgress _progress;

        private BrowserTab _greenhouse;
        private BrowserTab _lever;
        private BrowserTab _ashby;
        private BrowserTab _userTab;

        private sealed class RecordingProgress : IProgress<TabApplyProgress>
        {
            public readonly List<TabApplyProgress> Reports = new List<TabApplyProgress>();

            public void Report(TabApplyProgress value)
            {
                lock (Reports)
                    Reports.Add(value);
            }

            public TabApplyProgress Last(long tabId)
            {
                return Reports.Last(r => r.TabId == tabId);
            }
        }

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "JobSearchBuilderTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_tempRoot, "application_assist"));
            File.WriteAllText(Path.Combine(_tempRoot, "application_assist", "v2.xml"), "<prompt><instructions>map fields</instructions></prompt>");

            _greenhouse = new BrowserTab { TabId = 1, WindowId = 10, Url = "https://job-boards.greenhouse.io/acme/jobs/1", Title = "Acme" };
            _lever = new BrowserTab { TabId = 2, WindowId = 10, Url = "https://jobs.lever.co/globex/2", Title = "Globex" };
            _ashby = new BrowserTab { TabId = 3, WindowId = 20, Url = "https://jobs.ashbyhq.com/initech/3", Title = "Initech" };
            _userTab = new BrowserTab { TabId = 99, WindowId = 10, Url = "https://mail.example.com/inbox", Title = "Inbox" };

            _browser = new InMemoryBrowserAutomation();
            _browser.Tabs.AddRange(new[] { _greenhouse, _lever, _ashby });
            _browser.ActiveTab = _greenhouse;
            _browser.Form.Fields.Add(new FormField { Selector = "#email", Label = "Email", FieldType = FormFieldType.Text });

            _provider = new InMemoryLlmProvider();
            RespondWith("#email", ApplicantFieldKeys.Email);

            ApplicationAssistService assist = new ApplicationAssistService(_provider, new PromptLoader(_tempRoot), _browser, ms => Task.FromResult(0));
            _service = new MultiTabApplyService(_browser, assist);
            _progress = new RecordingProgress();

            _applicant = new ApplicantProfile { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, true);
        }

        private void RespondWith(params string[] refAndSource)
        {
            JArray items = new JArray();
            for (int i = 0; i < refAndSource.Length; i += 2)
                items.Add(new JObject { { "ref", refAndSource[i] }, { "source", refAndSource[i + 1] }, { "generated_value", "" } });

            _provider.NextResponse = new LlmResponse
            {
                ToolCallName = ApplicationFieldToolContract.ToolName,
                ToolCallArguments = new JObject { { "mappings", items } }.ToString()
            };
        }

        private static List<TabApplyRequest> Requests(params BrowserTab[] tabs)
        {
            return tabs.Select(t => new TabApplyRequest { Tab = t }).ToList();
        }

        private Task Run(IList<TabApplyRequest> requests)
        {
            return _service.RunAsync(_applicant, requests, _progress, CancellationToken.None);
        }

        private List<string> Values(string operation)
        {
            return _browser.Calls.Where(c => c.Operation == operation).Select(c => c.Value).ToList();
        }

        private List<string> Sessions(string operation)
        {
            return _browser.Calls.Where(c => c.Operation == operation).Select(c => c.Session).ToList();
        }

        [Test]
        public async Task RunAsync_ThreeTabs_EachBoundToOwnSessionFilledAndUnbound()
        {
            await Run(Requests(_greenhouse, _lever, _ashby));

            Assert.That(Sessions("bind"), Is.EqualTo(new[] { "jobsearchbuilder-1", "jobsearchbuilder-2", "jobsearchbuilder-3" }));
            Assert.That(Sessions("fill"), Is.EquivalentTo(new[] { "jobsearchbuilder-1", "jobsearchbuilder-2", "jobsearchbuilder-3" }));
            Assert.That(Sessions("unbind"), Is.EquivalentTo(new[] { "jobsearchbuilder-1", "jobsearchbuilder-2", "jobsearchbuilder-3" }));
            foreach (BrowserTab tab in new[] { _greenhouse, _lever, _ashby })
            {
                TabApplyProgress last = _progress.Last(tab.TabId);
                Assert.That(last.State, Is.EqualTo(TabApplyState.Done), "Tab " + tab.TabId);
                Assert.That(last.Result.Count(FieldOutcomeStatus.Filled), Is.EqualTo(1));
            }
            Assert.That(_progress.Last(2).Result.Platform, Is.EqualTo("Lever"));
        }

        [Test]
        public async Task RunAsync_ReportsQueuedAttachingFillingDoneInOrder()
        {
            await Run(Requests(_greenhouse));

            Assert.That(_progress.Reports.Select(r => r.State), Is.EqualTo(new[]
            {
                TabApplyState.Queued, TabApplyState.Attaching, TabApplyState.Filling, TabApplyState.Done
            }));
        }

        [Test]
        public async Task RunAsync_WindowInFrontFirst_OtherWindowFocusedOnceBeforeItsTabs()
        {
            _browser.ActiveTab = _ashby;

            await Run(Requests(_greenhouse, _ashby, _lever));

            Assert.That(Values("activateTab"), Is.EqualTo(new[] { "3", "1", "2" }));
            Assert.That(Values("focusWindow"), Is.EqualTo(new[] { "10" }));

            int focusIndex = _browser.Calls.FindIndex(c => c.Operation == "focusWindow");
            int firstWindow10Bind = _browser.Calls.FindIndex(c => c.Operation == "bind" && c.Session == "jobsearchbuilder-1");
            Assert.That(focusIndex, Is.LessThan(firstWindow10Bind));
        }

        [Test]
        public async Task RunAsync_AllTabsInFrontWindow_NeverFocusesAWindow()
        {
            await Run(Requests(_greenhouse, _lever));

            Assert.That(Values("focusWindow"), Is.Empty);
        }

        [Test]
        public async Task RunAsync_DifferentTabBoundEveryTime_RetriedThenFailsOnlyThatTabAndDetachesIt()
        {
            // The user keeps clicking the Greenhouse tab, so activating the Lever tab never sticks.
            _browser.ActivateUpdatesActiveTab = false;

            await Run(Requests(_greenhouse, _lever));

            Assert.That(_progress.Last(1).State, Is.EqualTo(TabApplyState.Done));
            Assert.That(_progress.Last(2).State, Is.EqualTo(TabApplyState.Failed));
            Assert.That(_progress.Last(2).Message, Is.EqualTo(MultiTabApplyService.TabChangedMessage));
            Assert.That(Values("activateTab").Count(v => v == "2"), Is.EqualTo(MultiTabApplyService.MaxAttachAttempts));
            Assert.That(Sessions("bind").Count(s => s == "jobsearchbuilder-2"), Is.EqualTo(MultiTabApplyService.MaxAttachAttempts));
            Assert.That(Sessions("fill"), Is.EqualTo(new[] { "jobsearchbuilder-1" }));
            Assert.That(Sessions("readForm"), Has.None.EqualTo("jobsearchbuilder-2"));
            Assert.That(Sessions("unbind"), Does.Contain("jobsearchbuilder-2"));
        }

        [Test]
        public async Task RunAsync_UserSwitchesTabRightAfterBind_TabStillFilled()
        {
            // The user goes back to a tab that is not a job page as soon as the job tab is attached.
            _browser.Tabs.Add(_userTab);
            _browser.AfterBind = session => _browser.ActiveTab = _userTab;

            await Run(Requests(_lever));

            Assert.That(_progress.Last(2).State, Is.EqualTo(TabApplyState.Done));
            Assert.That(_progress.Last(2).Result.Url, Is.EqualTo(_lever.Url));
            Assert.That(Values("activateTab"), Is.EqualTo(new[] { "2" }));
            Assert.That(Sessions("fill"), Is.EqualTo(new[] { "jobsearchbuilder-2" }));
        }

        [Test]
        public async Task RunAsync_DifferentTabBoundOnce_AttachRetriedAndTabFilled()
        {
            // The user switched tabs between activate and bind, so the first bind took their tab.
            _browser.BindResults.Enqueue(_userTab);

            await Run(Requests(_lever));

            Assert.That(_progress.Last(2).State, Is.EqualTo(TabApplyState.Done));
            Assert.That(Values("activateTab"), Is.EqualTo(new[] { "2", "2" }));
            Assert.That(Sessions("bind"), Is.EqualTo(new[] { "jobsearchbuilder-2", "jobsearchbuilder-2" }));
            Assert.That(Sessions("fill"), Is.EqualTo(new[] { "jobsearchbuilder-2" }));

            int firstUnbind = _browser.Calls.FindIndex(c => c.Operation == "unbind");
            int secondBind = _browser.Calls.FindLastIndex(c => c.Operation == "bind");
            Assert.That(firstUnbind, Is.LessThan(secondBind), "The wrong tab is detached before the retry.");
        }

        [Test]
        public async Task RunAsync_BindWithoutTabIdMatchingUrl_TabFilled()
        {
            // Older OpenCLI extensions report only the attached tab's URL.
            _browser.BindResults.Enqueue(new BrowserTab { Url = _lever.Url + "/", Title = "Globex" });

            await Run(Requests(_lever));

            Assert.That(_progress.Last(2).State, Is.EqualTo(TabApplyState.Done));
            Assert.That(Values("activateTab"), Is.EqualTo(new[] { "2" }));
        }

        [Test]
        public async Task RunAsync_BindWithoutTabIdOtherUrlEveryTime_FailsAndNothingFilled()
        {
            for (int i = 0; i < MultiTabApplyService.MaxAttachAttempts; i++)
                _browser.BindResults.Enqueue(new BrowserTab { Url = _userTab.Url, Title = _userTab.Title });

            await Run(Requests(_lever));

            Assert.That(_progress.Last(2).State, Is.EqualTo(TabApplyState.Failed));
            Assert.That(_progress.Last(2).Message, Is.EqualTo(MultiTabApplyService.TabChangedMessage));
            Assert.That(Sessions("fill"), Is.Empty);
        }

        [Test]
        public async Task RunAsync_BindWithoutTabIdUrlOpenInTwoTabs_FailsAndNothingFilled()
        {
            // The same posting is open twice; without a tab id the attached one is unknown.
            _browser.Tabs.Add(new BrowserTab { TabId = 7, WindowId = 10, Url = _lever.Url, Title = "Globex" });
            for (int i = 0; i < MultiTabApplyService.MaxAttachAttempts; i++)
                _browser.BindResults.Enqueue(new BrowserTab { Url = _lever.Url, Title = "Globex" });

            await Run(Requests(_lever));

            Assert.That(_progress.Last(2).State, Is.EqualTo(TabApplyState.Failed));
            Assert.That(_progress.Last(2).Message, Is.EqualTo(MultiTabApplyService.TabChangedMessage));
            Assert.That(Sessions("fill"), Is.Empty);
        }

        [Test]
        public async Task RunAsync_TabCheckThrowsAfterBind_DetachesAndFailsThatTab()
        {
            _browser.BindResults.Enqueue(new BrowserTab { Url = _lever.Url, Title = "Globex" });
            _browser.FailOn["findTabs"] = new OpenCliException("timeout", 1, "OpenCLI did not answer in time.");

            await Run(Requests(_lever));

            Assert.That(_progress.Last(2).State, Is.EqualTo(TabApplyState.Failed));
            Assert.That(_progress.Last(2).Message, Is.EqualTo("OpenCLI did not answer in time."));
            Assert.That(Sessions("unbind"), Is.EqualTo(new[] { "jobsearchbuilder-2" }));
            Assert.That(Sessions("fill"), Is.Empty);
        }

        [Test]
        public async Task RunAsync_DifferentWindowBoundOnce_RetryRefocusesJobWindowFirst()
        {
            // The user clicked into window 20 between activate and bind.
            _browser.BindResults.Enqueue(_ashby);

            await Run(Requests(_lever));

            Assert.That(_progress.Last(2).State, Is.EqualTo(TabApplyState.Done));
            Assert.That(Values("focusWindow"), Is.EqualTo(new[] { "10" }));
            int focus = _browser.Calls.FindIndex(c => c.Operation == "focusWindow");
            int secondBind = _browser.Calls.FindLastIndex(c => c.Operation == "bind");
            Assert.That(focus, Is.LessThan(secondBind));
        }

        [Test]
        public async Task RunAsync_RefocusRefusedOnRetry_StillRetriesAndFills()
        {
            _browser.BindResults.Enqueue(_userTab);
            _browser.FailOn["focusWindow"] = new OpenCliException("managed_resource_conflict", 1, "The operation touches an active OpenCLI session.");

            await Run(Requests(_lever));

            Assert.That(_progress.Last(2).State, Is.EqualTo(TabApplyState.Done));
            Assert.That(Sessions("fill"), Is.EqualTo(new[] { "jobsearchbuilder-2" }));
        }

        [Test]
        public async Task RunAsync_OneTabFails_OthersStillFilled()
        {
            _browser.FailOnSession["jobsearchbuilder-2"] = new OpenCliException("page_crashed", 1, "The page stopped responding.");

            await Run(Requests(_greenhouse, _lever, _ashby));

            Assert.That(_progress.Last(1).State, Is.EqualTo(TabApplyState.Done));
            Assert.That(_progress.Last(2).State, Is.EqualTo(TabApplyState.Failed));
            Assert.That(_progress.Last(2).Message, Is.EqualTo("The page stopped responding."));
            Assert.That(_progress.Last(3).State, Is.EqualTo(TabApplyState.Done));
        }

        [Test]
        public async Task RunAsync_AttachRefused_FailsThatTabAndContinues()
        {
            _browser.FailOn["focusWindow"] = new OpenCliException("managed_resource_conflict", 1, "The operation touches an active OpenCLI session.");

            await Run(Requests(_greenhouse, _ashby));

            Assert.That(_progress.Last(1).State, Is.EqualTo(TabApplyState.Done));
            Assert.That(_progress.Last(3).State, Is.EqualTo(TabApplyState.Failed));
            Assert.That(Sessions("bind"), Is.EqualTo(new[] { "jobsearchbuilder-1" }));
        }

        [Test]
        public async Task RunAsync_SponsorshipAnswerPerTab_UsedForThatTabOnly()
        {
            _applicant.RequiresSponsorship = ApplicantProfile.SponsorshipAskEachTime;
            _browser.Form.Fields.Add(new FormField { Selector = "#visa", Label = "Will you require sponsorship?", FieldType = FormFieldType.Text });
            RespondWith("#email", ApplicantFieldKeys.Email, "#visa", ApplicantFieldKeys.RequiresSponsorship);

            List<TabApplyRequest> requests = new List<TabApplyRequest>
            {
                new TabApplyRequest { Tab = _greenhouse, SponsorshipAnswer = "Yes" },
                new TabApplyRequest { Tab = _lever, SponsorshipAnswer = "No" }
            };

            await Run(requests);

            List<string> visaFills = _browser.Calls
                .Where(c => c.Operation == "fill" && c.Selector == "#visa")
                .Select(c => c.Session + "=" + c.Value)
                .ToList();
            Assert.That(visaFills, Is.EquivalentTo(new[] { "jobsearchbuilder-1=Yes", "jobsearchbuilder-2=No" }));
            Assert.That(_applicant.RequiresSponsorship, Is.EqualTo(ApplicantProfile.SponsorshipAskEachTime), "The saved setting is unchanged.");
        }

        [Test]
        public async Task RunAsync_CancelledBeforeStart_NoTabTouchedAllCancelled()
        {
            CancellationTokenSource cts = new CancellationTokenSource();
            cts.Cancel();

            await _service.RunAsync(_applicant, Requests(_greenhouse, _lever), _progress, cts.Token);

            Assert.That(Values("activateTab"), Is.Empty);
            Assert.That(Sessions("bind"), Is.Empty);
            Assert.That(_progress.Last(1).State, Is.EqualTo(TabApplyState.Cancelled));
            Assert.That(_progress.Last(2).State, Is.EqualTo(TabApplyState.Cancelled));
        }

        [Test]
        public async Task RunAsync_QueriesTabsWithSupportedPatternsOnly()
        {
            await Run(Requests(_greenhouse));

            Assert.That(_browser.LastUrlPatterns, Is.EqualTo(SupportedAtsPlatforms.TabUrlPatterns));
        }
    }
}
