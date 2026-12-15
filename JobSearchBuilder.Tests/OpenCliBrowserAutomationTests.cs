using JobSearchBuilder.Models;
using JobSearchBuilder.Services;
using Newtonsoft.Json;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class OpenCliBrowserAutomationTests
    {
        private const string Session = "jobsearchbuilder";

        private RecordingCommandRunner _runner;
        private OpenCliSettings _settings;
        private OpenCliBrowserAutomation _automation;
        private RecordingAppLogger _logger;

        [SetUp]
        public void SetUp()
        {
            _runner = new RecordingCommandRunner();
            _settings = new OpenCliSettings { TimeoutSeconds = 30 };
            _automation = new OpenCliBrowserAutomation(_runner, _settings);
            _logger = new RecordingAppLogger();
            AppLog.Configure(_logger);
        }

        [TearDown]
        public void TearDown()
        {
            AppLog.Configure(null);
        }

        [Test]
        public async Task GetStatusAsync_DoctorOutput_MapsStatus()
        {
            _runner.Enqueue("{\"ok\":true,\"data\":{\"cliVersion\":\"2.0.3\",\"daemonRunning\":true,\"extensionConnected\":false,\"issues\":[\"Daemon is running but the extension is not connected.\"]}}");

            BrowserStatus status = await _automation.GetStatusAsync();

            Assert.That(_runner.LastArguments, Is.EqualTo(new[] { "doctor" }));
            Assert.That(status.CliVersion, Is.EqualTo("2.0.3"));
            Assert.That(status.DaemonRunning, Is.True);
            Assert.That(status.ExtensionConnected, Is.False);
            Assert.That(status.IsReady, Is.False);
            Assert.That(status.Issues, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task FindTabsAsync_Patterns_SendsScopedQueryAndMapsTabs()
        {
            _runner.Enqueue("{\"ok\":true,\"data\":[{\"id\":1900869206,\"windowId\":1900869065,\"active\":true,\"title\":\"Job Application\",\"url\":\"https://job-boards.greenhouse.io/x/jobs/1\"}]}");

            List<BrowserTab> tabs = await _automation.FindTabsAsync(new[] { "*://job-boards.greenhouse.io/*", "*://jobs.lever.co/*" });

            Assert.That(_runner.LastArguments, Is.EqualTo(new[]
            {
                "browser", "chrome", "call", "--", "tabs.query",
                "[{\"url\":[\"*://job-boards.greenhouse.io/*\",\"*://jobs.lever.co/*\"]}]"
            }));
            Assert.That(tabs, Has.Count.EqualTo(1));
            Assert.That(tabs[0].TabId, Is.EqualTo(1900869206L));
            Assert.That(tabs[0].WindowId, Is.EqualTo(1900869065L));
            Assert.That(tabs[0].Active, Is.True);
            Assert.That(tabs[0].Url, Is.EqualTo("https://job-boards.greenhouse.io/x/jobs/1"));
        }

        [Test]
        public async Task FindTabsAsync_LastFocusedWindowOnly_AddsWindowFilterToScopedQuery()
        {
            _runner.Enqueue("{\"ok\":true,\"data\":[]}");

            await _automation.FindTabsAsync(new[] { "*://jobs.lever.co/*" }, true);

            Assert.That(_runner.LastArguments, Is.EqualTo(new[]
            {
                "browser", "chrome", "call", "--", "tabs.query",
                "[{\"url\":[\"*://jobs.lever.co/*\"],\"lastFocusedWindow\":true}]"
            }));
        }

        [Test]
        public async Task ActivateTabAsync_TabId_CallsTabsUpdateWithActiveOnly()
        {
            _runner.Enqueue("{\"ok\":true,\"data\":{\"id\":1900869206,\"active\":true}}");

            await _automation.ActivateTabAsync(1900869206L);

            Assert.That(_runner.LastArguments, Is.EqualTo(new[]
            {
                "browser", "chrome", "call", "--", "tabs.update", "[1900869206,{\"active\":true}]"
            }));
        }

        [Test]
        public async Task FocusWindowAsync_WindowId_CallsWindowsUpdateWithFocusedOnly()
        {
            _runner.Enqueue("{\"ok\":true,\"data\":{\"id\":1900869065,\"focused\":true}}");

            await _automation.FocusWindowAsync(1900869065L);

            Assert.That(_runner.LastArguments, Is.EqualTo(new[]
            {
                "browser", "chrome", "call", "--", "windows.update", "[1900869065,{\"focused\":true}]"
            }));
        }

        [Test]
        public void ActivateTabAsync_NoTabId_ThrowsWithoutRunningCommand()
        {
            Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _automation.ActivateTabAsync(0));
            Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _automation.FocusWindowAsync(0));
            Assert.That(_runner.LastArguments, Is.Null);
        }

        [Test]
        public void FindTabsAsync_NoPatterns_ThrowsWithoutRunningCommand()
        {
            Assert.ThrowsAsync<ArgumentException>(() => _automation.FindTabsAsync(new List<string>()));
            Assert.ThrowsAsync<ArgumentException>(() => _automation.FindTabsAsync(new[] { " " }));
            Assert.That(_runner.Invocations, Is.Empty);
        }

        [Test]
        public async Task BindActiveTabAsync_ReturnsBoundTab()
        {
            _runner.Enqueue("{\"ok\":true,\"data\":{\"session\":\"jobsearchbuilder\",\"url\":\"https://job-boards.greenhouse.io/x/jobs/1\",\"title\":\"Job Application\"}}");

            BrowserTab tab = await _automation.BindActiveTabAsync(Session);

            Assert.That(_runner.LastArguments, Is.EqualTo(new[] { "browser", "bind", "--session", Session }));
            Assert.That(tab.Url, Is.EqualTo("https://job-boards.greenhouse.io/x/jobs/1"));
            Assert.That(tab.TabId, Is.EqualTo(0), "Older extensions do not report the tab id.");
        }

        [Test]
        public async Task BindActiveTabAsync_IdentityWithTabId_ReturnsTabId()
        {
            _runner.Enqueue("{\"ok\":true,\"data\":{\"session\":\"jobsearchbuilder\",\"url\":\"https://jobs.lever.co/x/2\",\"title\":\"Apply\","
                + "\"identity\":{\"tabId\":1234,\"url\":\"https://jobs.lever.co/x/2\",\"title\":\"Apply\",\"origin\":\"https://jobs.lever.co\"}}}");

            BrowserTab tab = await _automation.BindActiveTabAsync(Session);

            Assert.That(tab.TabId, Is.EqualTo(1234));
            Assert.That(tab.Url, Is.EqualTo("https://jobs.lever.co/x/2"));
        }

        [Test]
        public async Task FillAsync_ValueStartingWithDash_PlacedAfterTerminator()
        {
            _runner.Enqueue("{\"ok\":true,\"data\":{\"filled\":true,\"verified\":true}}");

            bool verified = await _automation.FillAsync(Session, "#salary", "--help & R&D 50%");

            Assert.That(verified, Is.True);
            Assert.That(_runner.LastArguments, Is.EqualTo(new[]
            {
                "browser", "fill", "--session", Session, "--", "#salary", "--help & R&D 50%"
            }));
        }

        [Test]
        public async Task FillAsync_NotVerified_ReturnsFalse()
        {
            _runner.Enqueue("{\"ok\":true,\"data\":{\"filled\":true,\"verified\":false}}");

            Assert.That(await _automation.FillAsync(Session, "#email", "a@b.c"), Is.False);
        }

        [Test]
        public async Task PageCommand_ProfileConfigured_AddsProfileOption()
        {
            _settings.Profile = "Job Hunt";
            _runner.Enqueue("{\"ok\":true,\"data\":{\"clicked\":true}}");

            await _automation.ClickAsync(Session, "#react-select-country-option-232");

            Assert.That(_runner.LastArguments, Is.EqualTo(new[]
            {
                "browser", "click", "--session", Session, "--profile", "Job Hunt", "--", "#react-select-country-option-232"
            }));
        }

        private const string HiddenPageError =
            "{\"ok\":false,\"error\":{\"code\":\"COMMAND_EXEC\",\"message\":\"Native input requires a visible browser page; input was not dispatched.\",\"exitCode\":1}}";

        [Test]
        public async Task ClickAsync_PageHidden_FallsBackToDomClick()
        {
            _runner.Enqueue(HiddenPageError, 1);
            _runner.Enqueue("{\"ok\":true,\"data\":{\"clicked\":true}}");

            await _automation.ClickAsync(Session, "#react-select-gender-option-1");

            List<string> fallback = _runner.Invocations[1];
            Assert.That(fallback.Take(5), Is.EqualTo(new[] { "browser", "eval", "--session", Session, "--" }));
            Assert.That(fallback.Last(), Does.Contain("document.querySelector(\"#react-select-gender-option-1\")"));
        }

        [Test]
        public void ClickAsync_PageHiddenAndElementMissing_Throws()
        {
            _runner.Enqueue(HiddenPageError, 1);
            _runner.Enqueue("{\"ok\":true,\"data\":{\"clicked\":false}}");

            OpenCliException ex = Assert.ThrowsAsync<OpenCliException>(() => _automation.ClickAsync(Session, "#gone"));
            Assert.That(ex.Code, Is.EqualTo("selector_not_found"));
        }

        [Test]
        public void ClickAsync_OtherError_DoesNotFallBack()
        {
            _runner.Enqueue("{\"ok\":false,\"error\":{\"code\":\"selector_not_found\",\"message\":\"no match\",\"exitCode\":1}}", 1);

            Assert.ThrowsAsync<OpenCliException>(() => _automation.ClickAsync(Session, "#x"));
            Assert.That(_runner.Invocations, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task TypeAsync_PageHidden_FallsBackToFillAndAcceptsReformattedValue()
        {
            _runner.Enqueue(HiddenPageError, 1);
            _runner.Enqueue("{\"ok\":false,\"error\":{\"code\":\"value_mismatch\",\"message\":\"The input did not retain the requested value.\",\"exitCode\":1}}", 1);

            await _automation.TypeAsync(Session, "#candidate-location", "Lagos, Nigeria");

            Assert.That(_runner.Invocations[1], Is.EqualTo(new[]
            {
                "browser", "fill", "--session", Session, "--", "#candidate-location", "Lagos, Nigeria"
            }));
        }

        [Test]
        public async Task CheckAsync_PageHidden_FallsBackToDomClickThatSkipsTickedBoxes()
        {
            _runner.Enqueue(HiddenPageError, 1);
            _runner.Enqueue("{\"ok\":true,\"data\":{\"clicked\":true}}");

            await _automation.CheckAsync(Session, "#consent");

            Assert.That(_runner.Invocations[1].Last(), Does.Contain("el.checked === true"));
        }

        [TestCase("#a\"); alert(1); (\"")]
        [TestCase("[id=\"x\\\"]")]
        public void BuildDispatchClickScript_SelectorIsEmbeddedAsStringLiteral(string selector)
        {
            string script = OpenCliBrowserAutomation.BuildDispatchClickScript(selector, false);

            Assert.That(script, Does.Contain("document.querySelector(" + JsonConvert.SerializeObject(selector) + ")"));
        }

        [Test]
        public async Task SelectAsync_Option_PlacedAfterTerminator()
        {
            _runner.Enqueue("{\"ok\":true,\"data\":{\"selected\":true}}");

            await _automation.SelectAsync(Session, "#notice", "One month");

            Assert.That(_runner.LastArguments, Is.EqualTo(new[]
            {
                "browser", "select", "--session", Session, "--", "#notice", "One month"
            }));
        }

        [Test]
        public async Task PageCommand_UsesConfiguredTimeout()
        {
            await _automation.UnbindAsync(Session);

            Assert.That(_runner.LastTimeoutMilliseconds, Is.EqualTo(30000));
        }

        [Test]
        public async Task ReadFormAsync_StateOutput_ParsesFields()
        {
            _runner.Enqueue(ScrollInfo(0, 900, 2400));
            _runner.Enqueue("{\"ok\":true,\"data\":{\"url\":\"https://job-boards.greenhouse.io/x/jobs/1\",\"snapshot\":\"url: https://job-boards.greenhouse.io/x/jobs/1\\ntitle: Apply\\n---\\n<label id=email-label for=email />\\nEmail\\n[9]<input id=email aria-required=true type=text />\"}}");

            FormSnapshot form = await _automation.ReadFormAsync(Session);

            Assert.That(_runner.LastArguments, Is.EqualTo(new[] { "browser", "state", "--session", Session }));
            Assert.That(form.Url, Is.EqualTo("https://job-boards.greenhouse.io/x/jobs/1"));
            Assert.That(form.Fields.Single().Selector, Is.EqualTo("#email"));
            Assert.That(form.Fields.Single().Label, Is.EqualTo("Email"));
        }

        private static string ScrollInfo(int top, int viewport, int height)
        {
            return "{\"ok\":true,\"data\":{\"top\":" + top + ",\"viewport\":" + viewport + ",\"height\":" + height + "}}";
        }

        private static string StateWith(params string[] inputIds)
        {
            string lines = string.Join("\n", inputIds.Select((id, i) => "[" + (i + 1) + "]<input id=" + id + " aria-label=" + id + " type=text />"));
            return "{\"ok\":true,\"data\":{\"url\":\"https://job-boards.greenhouse.io/x/jobs/1\",\"snapshot\":\"url: https://job-boards.greenhouse.io/x/jobs/1\ntitle: Apply\n---\n" + lines + "\"}}";
        }

        [Test]
        public async Task ReadFormAsync_ShortPage_ReadsOnceWithoutScrolling()
        {
            _runner.Enqueue(ScrollInfo(0, 900, 2900));
            _runner.Enqueue(StateWith("email"));

            await _automation.ReadFormAsync(Session);

            Assert.That(_runner.Invocations.Select(a => a[1]), Is.EqualTo(new[] { "eval", "state" }));
        }

        [Test]
        public async Task ReadFormAsync_LongPage_ReadsInStepsRestoresScrollAndMerges()
        {
            // 8800 px page, user scrolled to 1500: fields far below are outside OpenCLI's reach.
            _runner.Enqueue(ScrollInfo(1500, 900, 8800));
            _runner.Enqueue("{\"ok\":true,\"data\":{\"top\":0}}");
            _runner.Enqueue(StateWith("first_name", "last_name"));
            _runner.Enqueue("{\"ok\":true,\"data\":{\"top\":3000}}");
            _runner.Enqueue(StateWith("last_name", "email", "phone"));
            _runner.Enqueue("{\"ok\":true,\"data\":{\"top\":6000}}");
            _runner.Enqueue(StateWith("phone", "veteran_status"));
            _runner.Enqueue("{\"ok\":true,\"data\":{\"top\":1500}}");
            _runner.Enqueue(StateWith("first_name", "last_name", "email"));

            FormSnapshot form = await _automation.ReadFormAsync(Session);

            Assert.That(_runner.Invocations.Select(a => a[1]), Is.EqualTo(new[]
            {
                "eval", "eval", "state", "eval", "state", "eval", "state", "eval", "state"
            }));
            List<string> scrolls = _runner.Invocations.Where(a => a[1] == "eval").Skip(1).Select(a => a.Last()).ToList();
            Assert.That(scrolls, Is.EqualTo(new[]
            {
                OpenCliBrowserAutomation.BuildScrollToScript(0),
                OpenCliBrowserAutomation.BuildScrollToScript(3000),
                OpenCliBrowserAutomation.BuildScrollToScript(6000),
                OpenCliBrowserAutomation.BuildScrollToScript(1500)
            }));
            Assert.That(form.Fields.Select(f => f.Selector),
                Is.EqualTo(new[] { "#first_name", "#last_name", "#email", "#phone", "#veteran_status" }));
        }

        [Test]
        public async Task ReadFormAsync_ScrollInfoFails_FallsBackToSingleRead()
        {
            _runner.Enqueue("{\"ok\":false,\"error\":{\"code\":\"COMMAND_EXEC\",\"message\":\"eval blocked\"}}", 1);
            _runner.Enqueue(StateWith("email"));

            FormSnapshot form = await _automation.ReadFormAsync(Session);

            Assert.That(form.Fields.Single().Selector, Is.EqualTo("#email"));
        }

        [Test]
        public void BuildScrollToScript_NegativeTop_ClampsToZero()
        {
            Assert.That(OpenCliBrowserAutomation.BuildScrollToScript(-50), Does.Contain("top: 0,"));
        }

        [Test]
        public async Task FindByRoleAsync_FindOutput_MapsEntries()
        {
            _runner.Enqueue("{\"ok\":true,\"data\":{\"entries\":[{\"attrs\":{\"id\":\"react-select-country-option-232\",\"role\":\"option\"},\"ref\":1055,\"role\":\"option\",\"tag\":\"div\",\"text\":\"United Kingdom +44\",\"visible\":true}]}}");

            List<BrowserElementMatch> matches = await _automation.FindByRoleAsync(Session, "option");

            Assert.That(_runner.LastArguments, Is.EqualTo(new[]
            {
                "browser", "find", "--session", Session, "--role", "option", "--limit", "200"
            }));
            Assert.That(matches.Single().Id, Is.EqualTo("react-select-country-option-232"));
            Assert.That(matches.Single().Ref, Is.EqualTo(1055));
            Assert.That(matches.Single().Text, Is.EqualTo("United Kingdom +44"));
            Assert.That(matches.Single().Visible, Is.True);
        }

        [TestCase("#question_123")]
        [TestCase("[id=\"a\\\"b\"]")]
        [TestCase("'); alert(1); ('")]
        public void BuildComboboxOptionsScript_Selector_IsEmbeddedAsStringLiteral(string selector)
        {
            string script = OpenCliBrowserAutomation.BuildComboboxOptionsScript(selector);

            Assert.That(script, Does.Contain("document.querySelector(" + JsonConvert.SerializeObject(selector) + ")"));
            Assert.That(script, Does.StartWith("(async () => {"));
        }

        [Test]
        public void BuildComboboxOptionsScript_NeverClicksAnOption()
        {
            string script = OpenCliBrowserAutomation.BuildComboboxOptionsScript("#veteran_status");

            Assert.That(script, Does.Not.Contain(".click("));
            Assert.That(script, Does.Contain("'ArrowDown'"));
        }

        [Test]
        public async Task ReadComboboxOptionsAsync_EvalOutput_MapsOptionsAndMenuState()
        {
            _runner.Enqueue("{\"ok\":true,\"data\":{\"found\":true,\"open\":true,\"loading\":false,\"options\":["
                + "{\"id\":\"react-select-3-option-0\",\"text\":\"I am not a protected veteran\"},"
                + "{\"id\":\"react-select-3-option-1\",\"text\":\"I don't wish to answer\"}]}}");

            ComboboxOptions read = await _automation.ReadComboboxOptionsAsync(Session, "#veteran_status");

            List<string> args = _runner.LastArguments;
            Assert.That(args.Take(5), Is.EqualTo(new[] { "browser", "eval", "--session", Session, "--" }));
            Assert.That(args.Last(), Is.EqualTo(OpenCliBrowserAutomation.BuildComboboxOptionsScript("#veteran_status")));
            Assert.That(read.Found, Is.True);
            Assert.That(read.MenuOpen, Is.True);
            Assert.That(read.Loading, Is.False);
            Assert.That(read.Options.Select(o => o.Id), Is.EqualTo(new[] { "react-select-3-option-0", "react-select-3-option-1" }));
            Assert.That(read.Options.All(o => o.Visible), Is.True);
            Assert.That(_logger.Entries.Any(e => (e.Message ?? string.Empty).Contains("protected veteran")), Is.False,
                "Option text is form content and is never logged.");
        }

        [Test]
        public async Task ReadComboboxOptionsAsync_FieldNotFound_ReturnsNotFound()
        {
            _runner.Enqueue("{\"ok\":true,\"data\":{\"found\":false}}");

            ComboboxOptions read = await _automation.ReadComboboxOptionsAsync(Session, "#gone");

            Assert.That(read.Found, Is.False);
            Assert.That(read.Options, Is.Empty);
        }

        [Test]
        public async Task ReadComboboxOptionsAsync_NumericRef_ReturnsNotFoundWithoutRunning()
        {
            ComboboxOptions read = await _automation.ReadComboboxOptionsAsync(Session, "1055");

            Assert.That(read.Found, Is.False);
            Assert.That(_runner.Invocations, Is.Empty);
        }

        [Test]
        public async Task UploadFileAsync_ExistingFile_SendsPath()
        {
            string file = Path.GetTempFileName();
            try
            {
                _runner.Enqueue("{\"ok\":true,\"data\":{\"uploaded\":true,\"files\":1}}");

                await _automation.UploadFileAsync(Session, "#resume", file);

                Assert.That(_runner.LastArguments, Is.EqualTo(new[]
                {
                    "browser", "upload", "--session", Session, "--", "#resume", file
                }));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public void UploadFileAsync_MissingFile_ThrowsWithoutRunningCommand()
        {
            Assert.ThrowsAsync<FileNotFoundException>(() =>
                _automation.UploadFileAsync(Session, "#resume", Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf")));
            Assert.That(_runner.Invocations, Is.Empty);
        }

        [Test]
        public void UploadFileAsync_NotAllowed_ThrowsFileAccessMessage()
        {
            string file = Path.GetTempFileName();
            try
            {
                _runner.Enqueue("{\"ok\":false,\"error\":{\"code\":\"UNKNOWN\",\"message\":\"{\\\"code\\\":-32000,\\\"message\\\":\\\"Not allowed\\\"}\",\"exitCode\":1}}", 1);

                OpenCliException ex = Assert.ThrowsAsync<OpenCliException>(() => _automation.UploadFileAsync(Session, "#resume", file));

                Assert.That(ex.Message, Does.Contain("Allow access to file URLs"));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public void Failure_LogsCodeButNeverArgumentValues()
        {
            _runner.Enqueue("{\"ok\":false,\"error\":{\"code\":\"selector_not_found\",\"message\":\"no match for secret-value@example.com\",\"exitCode\":1}}", 1);

            Assert.ThrowsAsync<OpenCliException>(() => _automation.FillAsync(Session, "#email", "secret-value@example.com"));

            Assert.That(_logger.Entries, Is.Not.Empty);
            Assert.That(_logger.Entries.Any(e => e.Message.Contains("selector_not_found")), Is.True);
            Assert.That(_logger.Entries.Any(e => (e.Message ?? string.Empty).Contains("secret-value")), Is.False);
        }

        [Test]
        public void PageCommand_Timeout_ThrowsTimeout()
        {
            _runner.EnqueueTimeout();

            OpenCliException ex = Assert.ThrowsAsync<OpenCliException>(() => _automation.BindActiveTabAsync(Session));

            Assert.That(ex.Code, Is.EqualTo(OpenCliException.CodeTimeout));
        }

        [Test]
        public void PageCommand_MissingSession_Throws()
        {
            Assert.ThrowsAsync<ArgumentException>(() => _automation.ReadFormAsync(" "));
        }
    }
}
