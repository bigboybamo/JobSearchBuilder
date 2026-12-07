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
    public class ApplicationAssistServiceTests
    {
        private const string JobUrl = "https://job-boards.greenhouse.io/acme/jobs/1";
        private const string Session = "jobsearchbuilder-1";

        private string _tempRoot;
        private string _resumePath;
        private InMemoryLlmProvider _provider;
        private InMemoryBrowserAutomation _browser;
        private ApplicationAssistService _service;
        private ApplicantProfile _applicant;
        private BrowserTab _tab;
        private List<int> _delays;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "JobSearchBuilderTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_tempRoot, "application_assist"));
            File.WriteAllText(Path.Combine(_tempRoot, "application_assist", "v2.xml"), "<prompt><instructions>map fields</instructions></prompt>");
            _resumePath = Path.Combine(_tempRoot, "cv.pdf");
            File.WriteAllText(_resumePath, "pdf");

            _provider = new InMemoryLlmProvider();
            _browser = new InMemoryBrowserAutomation();
            _tab = new BrowserTab { TabId = 1, WindowId = 10, Url = JobUrl, Title = "Job Application", Active = true };
            _delays = new List<int>();

            _service = new ApplicationAssistService(_provider, new PromptLoader(_tempRoot), _browser, ms =>
            {
                _delays.Add(ms);
                return Task.FromResult(0);
            });

            _applicant = new ApplicantProfile
            {
                FirstName = "Ada",
                LastName = "Lovelace",
                Email = "ada@example.com",
                Phone = "+44 7700 900123",
                Country = "United Kingdom",
                RequiresSponsorship = "No",
                NoticePeriod = "One month",
                ResumePath = _resumePath,
                ProfessionalSummary = "Payments engineer."
            };
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, true);
        }

        private FormField AddField(string selector, string label, FormFieldType type, bool required = false, params string[] options)
        {
            FormField field = new FormField { Selector = selector, Label = label, FieldType = type, Required = required };
            field.Options.AddRange(options);
            _browser.Form.Fields.Add(field);
            return field;
        }

        private void RespondWith(params object[] mappings)
        {
            JArray items = new JArray();
            for (int i = 0; i < mappings.Length; i += 3)
            {
                items.Add(new JObject
                {
                    { "ref", (string)mappings[i] },
                    { "source", (string)mappings[i + 1] },
                    { "generated_value", (string)mappings[i + 2] }
                });
            }

            _provider.NextResponse = new LlmResponse
            {
                ToolCallName = ApplicationFieldToolContract.ToolName,
                ToolCallArguments = new JObject { { "mappings", items } }.ToString()
            };
        }

        private Task<ApplicationAssistResult> Prefill()
        {
            return _service.PrefillBoundTabAsync(_applicant, Session, _tab, CancellationToken.None);
        }

        private List<InMemoryBrowserAutomation.Call> CallsOf(string operation)
        {
            return _browser.Calls.Where(c => c.Operation == operation).ToList();
        }

        private ApplicationFieldOutcome Outcome(ApplicationAssistResult result, string selector)
        {
            return result.Fields.Single(f => f.Selector == selector);
        }

        // ---- Preconditions -------------------------------------------------

        [Test]
        public void Prefill_MissingRequiredDetails_ThrowsUnbindsAndNeverReads()
        {
            _applicant.Email = string.Empty;

            InvalidOperationException ex = Assert.ThrowsAsync<InvalidOperationException>(() => Prefill());

            Assert.That(ex.Message, Does.Contain("Email"));
            Assert.That(_browser.Calls.Select(c => c.Operation), Is.EqualTo(new[] { "unbind" }));
        }

        [Test]
        public void Prefill_TabNotSupported_ThrowsUnbindsAndNeverReads()
        {
            _tab.Url = "https://mail.example.com/inbox";

            InvalidOperationException ex = Assert.ThrowsAsync<InvalidOperationException>(() => Prefill());

            Assert.That(ex.Message, Does.Contain("not a supported job application"));
            Assert.That(CallsOf("readForm"), Is.Empty);
            Assert.That(CallsOf("unbind").Single().Session, Is.EqualTo(Session));
        }

        [Test]
        public void Prefill_NeverBindsOrSwitchesTabsItself()
        {
            AddField("#email", "Email", FormFieldType.Text);
            RespondWith("#email", ApplicantFieldKeys.Email, "");

            Assert.DoesNotThrowAsync(() => Prefill());

            Assert.That(CallsOf("bind"), Is.Empty);
            Assert.That(CallsOf("activateTab"), Is.Empty);
            Assert.That(CallsOf("focusWindow"), Is.Empty);
        }

        [Test]
        public async Task Prefill_UsesGivenSessionForEveryCall()
        {
            AddField("#email", "Email", FormFieldType.Text);
            AddField("#cv", "Resume/CV", FormFieldType.File);
            RespondWith("#email", ApplicantFieldKeys.Email, "", "#cv", ApplicantFieldKeys.Resume, "");

            await Prefill();

            Assert.That(_browser.Calls.Where(c => c.Session != null).Select(c => c.Session).Distinct(), Is.EqualTo(new[] { Session }));
        }

        [Test]
        public void Prefill_Cancelled_StopsAndUnbinds()
        {
            AddField("#email", "Email", FormFieldType.Text);
            RespondWith("#email", ApplicantFieldKeys.Email, "");
            CancellationTokenSource cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.CatchAsync<OperationCanceledException>(() => _service.PrefillBoundTabAsync(_applicant, Session, _tab, cts.Token));

            Assert.That(CallsOf("fill"), Is.Empty);
            Assert.That(CallsOf("unbind"), Has.Count.EqualTo(1));
        }

        // ---- AI request ------------------------------------------------------

        [Test]
        public async Task Prefill_SendsForcedCachedBalancedRequest()
        {
            AddField("#email", "Email", FormFieldType.Text, true);
            RespondWith("#email", ApplicantFieldKeys.Email, "");

            await Prefill();

            LlmRequest request = _provider.LastRequest;
            Assert.That(request.ForceToolName, Is.EqualTo(ApplicationFieldToolContract.ToolName));
            Assert.That(request.EnableCaching, Is.True);
            Assert.That(request.ModelTier, Is.EqualTo("Balanced"));
            Assert.That(request.SystemPrompt, Does.Contain("map fields"));
            Assert.That(request.Tools.Single().Name, Is.EqualTo(ApplicationFieldToolContract.ToolName));
        }

        [Test]
        public async Task Prefill_RequestNeverContainsApplicantValues()
        {
            AddField("#email", "Email", FormFieldType.Text, true);
            AddField("#phone", "Phone", FormFieldType.Text);
            RespondWith("#email", ApplicantFieldKeys.Email, "");

            await Prefill();

            string sent = _provider.LastRequest.SystemPrompt + _provider.LastRequest.UserMessage;
            foreach (string secret in new[] { "Ada", "Lovelace", "ada@example.com", "7700 900123", "cv.pdf" })
                Assert.That(sent, Does.Not.Contain(secret), "Leaked: " + secret);
        }

        [Test]
        public void Prefill_WrongToolReturned_Throws()
        {
            AddField("#email", "Email", FormFieldType.Text);
            _provider.NextResponse = new LlmResponse { TextContent = "Sure!" };

            Assert.ThrowsAsync<InvalidOperationException>(() => Prefill());
            Assert.That(CallsOf("unbind"), Has.Count.EqualTo(1));
        }

        // ---- Filling ---------------------------------------------------------

        [Test]
        public async Task Prefill_MappedTextFields_FilledWithLocalValues()
        {
            AddField("#first_name", "First Name", FormFieldType.Text, true);
            AddField("#email", "Email", FormFieldType.Text, true);
            RespondWith("#first_name", ApplicantFieldKeys.FirstName, "", "#email", ApplicantFieldKeys.Email, "");

            ApplicationAssistResult result = await Prefill();

            List<InMemoryBrowserAutomation.Call> fills = CallsOf("fill");
            Assert.That(fills.Select(f => f.Selector + "=" + f.Value),
                Is.EqualTo(new[] { "#first_name=Ada", "#email=ada@example.com" }));
            Assert.That(fills.All(f => f.Session == Session), Is.True);
            Assert.That(result.Count(FieldOutcomeStatus.Filled), Is.EqualTo(2));
            Assert.That(result.Platform, Is.EqualTo("Greenhouse"));
        }

        [Test]
        public async Task Prefill_GeneratedAnswer_FilledMarkedAndWarned()
        {
            AddField("#why", "Why us?", FormFieldType.TextArea, true);
            RespondWith("#why", "generated", "I build payment systems.");

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("fill").Single().Value, Is.EqualTo("I build payment systems."));
            Assert.That(Outcome(result, "#why").Status, Is.EqualTo(FieldOutcomeStatus.Generated));
            Assert.That(result.Warnings, Has.Some.Contains("drafted by AI"));
        }

        [Test]
        public async Task Prefill_MappingForFieldNotOnForm_IsIgnored()
        {
            AddField("#email", "Email", FormFieldType.Text);
            RespondWith("#email", ApplicantFieldKeys.Email, "", "#submit_app", "generated", "click me");

            await Prefill();

            Assert.That(_browser.Calls.Any(c => c.Selector == "#submit_app"), Is.False);
        }

        [Test]
        public async Task Prefill_SkipAndUnknownSources_LeaveFieldsUntouched()
        {
            AddField("#gender", "Gender", FormFieldType.Combobox);
            AddField("#clearance", "Security clearance", FormFieldType.Text);
            AddField("#nickname", "Nickname", FormFieldType.Text);
            RespondWith("#gender", "skip", "", "#clearance", "applicant.made_up", "");

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("fill").Concat(CallsOf("type")), Is.Empty);
            Assert.That(result.Fields.All(f => f.Status == FieldOutcomeStatus.Skipped), Is.True);
            Assert.That(Outcome(result, "#nickname").Note, Does.Contain("Not matched"));
        }

        [Test]
        public async Task Prefill_ResumeMapped_UploadsFile()
        {
            AddField("#resume", "Resume/CV", FormFieldType.File, true);
            RespondWith("#resume", ApplicantFieldKeys.Resume, "");

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("upload").Single().Value, Is.EqualTo(_resumePath));
            Assert.That(Outcome(result, "#resume").Status, Is.EqualTo(FieldOutcomeStatus.Uploaded));
            Assert.That(result.Warnings, Has.None.Contains("resume was not attached"));
        }

        [Test]
        public async Task Prefill_FileFieldMappedToGeneratedText_NeverUploadsOrFills()
        {
            AddField("#resume", "Resume/CV", FormFieldType.File, true);
            RespondWith("#resume", "generated", "some text");

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("upload").Concat(CallsOf("fill")), Is.Empty);
            Assert.That(result.Warnings, Has.Some.Contains("resume was not attached"));
        }

        [Test]
        public async Task Prefill_ResumeFileMissing_MarksFailedAndWarns()
        {
            AddField("#resume", "Resume/CV", FormFieldType.File, true);
            RespondWith("#resume", ApplicantFieldKeys.Resume, "");
            File.Delete(_resumePath);

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("upload"), Is.Empty);
            Assert.That(Outcome(result, "#resume").Status, Is.EqualTo(FieldOutcomeStatus.Failed));
            Assert.That(result.Warnings, Has.Some.Contains("resume was not attached"));
            Assert.That(result.Warnings, Has.Some.Contains("required field(s) still need your answer"));
        }

        [Test]
        public async Task Prefill_Combobox_TypesThenClicksBestVisibleOption()
        {
            AddField("#country", "Country", FormFieldType.Combobox, true);
            RespondWith("#country", ApplicantFieldKeys.Country, "");
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "iti-0__item-gb", Text = "United Kingdom+44", Visible = true });
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "react-select-country-option-1", Text = "United States", Visible = true });
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "react-select-country-option-2", Text = "United Kingdom +44", Visible = false });
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "react-select-country-option-3", Text = "United Kingdom", Visible = true });

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("type").Single().Value, Is.EqualTo("United Kingdom"));
            Assert.That(CallsOf("click").Single().Selector, Is.EqualTo("#react-select-country-option-3"));
            Assert.That(Outcome(result, "#country").Status, Is.EqualTo(FieldOutcomeStatus.Filled));
        }

        [Test]
        public async Task Prefill_ComboboxWithoutMatchingOption_SkipsWithoutClickingAnOption()
        {
            AddField("#sponsor", "Do you require sponsorship?", FormFieldType.Combobox, true);
            RespondWith("#sponsor", ApplicantFieldKeys.RequiresSponsorship, "");
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "opt-1", Text = "Not sure", Visible = true });

            ApplicationAssistResult result = await Prefill();

            // Only the dropdown itself is clicked (to open it); no option is chosen.
            Assert.That(CallsOf("click").Select(c => c.Selector), Is.EqualTo(new[] { "#sponsor" }));
            Assert.That(Outcome(result, "#sponsor").Status, Is.EqualTo(FieldOutcomeStatus.Skipped));
        }

        [Test]
        public async Task Prefill_YesNoCombobox_OpensListAndPicksOptionByMeaning()
        {
            _applicant.VeteranStatus = "No";
            AddField("#veteran_status", "Veteran Status", FormFieldType.Combobox);
            RespondWith("#veteran_status", ApplicantFieldKeys.VeteranStatus, "");
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "vet-1", Text = "I identify as one or more of the classifications of protected veteran", Visible = true });
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "vet-2", Text = "I am not a protected veteran", Visible = true });
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "vet-3", Text = "I don't wish to answer", Visible = true });

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("type"), Is.Empty, "Typing 'No' would filter out the right option.");
            Assert.That(CallsOf("click").Select(c => c.Selector), Is.EqualTo(new[] { "#veteran_status", "#vet-2" }));
            Assert.That(Outcome(result, "#veteran_status").Status, Is.EqualTo(FieldOutcomeStatus.Filled));
        }

        [Test]
        public async Task Prefill_LocationCombobox_PicksOptionWithEveryWord()
        {
            _applicant.Location = "Lagos, Nigeria";
            AddField("#candidate-location", "Location (City)", FormFieldType.Combobox, true);
            RespondWith("#candidate-location", ApplicantFieldKeys.Location, "");
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "loc-1", Text = "Lagos, Portugal", Visible = true });
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "loc-2", Text = "Lagos, Lagos State, Nigeria", Visible = true });

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("type").First().Value, Is.EqualTo("Lagos, Nigeria"));
            Assert.That(CallsOf("click").Single().Selector, Is.EqualTo("#loc-2"));
            Assert.That(Outcome(result, "#candidate-location").Status, Is.EqualTo(FieldOutcomeStatus.Filled));
        }

        [Test]
        public async Task Prefill_LocationComboboxNoMatch_RetriesWithCityButNeverPicksOtherCountry()
        {
            _applicant.Location = "Lagos, Nigeria";
            AddField("#candidate-location", "Location (City)", FormFieldType.Combobox, true);
            RespondWith("#candidate-location", ApplicantFieldKeys.Location, "");
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "loc-1", Text = "Lagos, Portugal", Visible = true });

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("type").Select(c => c.Value), Is.EqualTo(new[] { "Lagos, Nigeria", "Lagos" }));
            Assert.That(CallsOf("fill").Single().Value, Is.Empty, "The box is cleared before searching the city.");
            Assert.That(CallsOf("click"), Is.Empty);
            Assert.That(Outcome(result, "#candidate-location").Status, Is.EqualTo(FieldOutcomeStatus.Skipped));
        }

        [Test]
        public async Task Prefill_YesNoComboboxNoOptions_TypesValueThenSkips()
        {
            _applicant.VeteranStatus = "No";
            AddField("#veteran_status", "Veteran Status", FormFieldType.Combobox);
            RespondWith("#veteran_status", ApplicantFieldKeys.VeteranStatus, "");

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("type").Select(c => c.Value), Is.EqualTo(new[] { "No" }));
            Assert.That(Outcome(result, "#veteran_status").Status, Is.EqualTo(FieldOutcomeStatus.Skipped));
            Assert.That(Outcome(result, "#veteran_status").Note, Is.EqualTo("No options were found. Choose one yourself."));
        }

        [Test]
        public async Task Prefill_ComboboxOptionsLoadSlowly_WaitsThenSkips()
        {
            AddField("#country", "Country", FormFieldType.Combobox);
            RespondWith("#country", ApplicantFieldKeys.Country, "");

            ApplicationAssistResult result = await Prefill();

            Assert.That(_delays, Has.Count.EqualTo(3));
            Assert.That(Outcome(result, "#country").Status, Is.EqualTo(FieldOutcomeStatus.Skipped));
        }

        // ---- Dropdown options read from the field's own list (Edge covered) ----

        private static ComboboxOptions Menu(bool open, bool loading, params string[] idTextPairs)
        {
            ComboboxOptions menu = new ComboboxOptions { Found = true, MenuOpen = open, Loading = loading };
            for (int i = 0; i < idTextPairs.Length; i += 2)
                menu.Options.Add(new BrowserElementMatch { Id = idTextPairs[i], Text = idTextPairs[i + 1], Visible = true });
            return menu;
        }

        [Test]
        public async Task Prefill_ComboboxNoAnswer_OptionsInFieldMenu_ClicksNotProtectedVeteran()
        {
            _applicant.VeteranStatus = "No";
            AddField("#veteran_status", "Veteran Status", FormFieldType.Combobox);
            RespondWith("#veteran_status", ApplicantFieldKeys.VeteranStatus, "");
            // A page-wide search reports nothing usable; the field's own list has the options.
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "other-1", Text = "No", Visible = false });
            _browser.ComboboxOptions = Menu(true, false,
                "react-select-veteran_status-option-0", "I identify as one or more of the classifications of protected veteran",
                "react-select-veteran_status-option-1", "I am not a protected veteran",
                "react-select-veteran_status-option-2", "I don't wish to answer");

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("comboboxOptions").First().Selector, Is.EqualTo("#veteran_status"));
            Assert.That(CallsOf("findByRole"), Is.Empty);
            Assert.That(CallsOf("type"), Is.Empty);
            Assert.That(CallsOf("click").Select(c => c.Selector),
                Is.EqualTo(new[] { "#veteran_status", "#react-select-veteran_status-option-1" }));
            Assert.That(Outcome(result, "#veteran_status").Status, Is.EqualTo(FieldOutcomeStatus.Filled));
            Assert.That(_delays, Is.Empty);
        }

        [Test]
        public async Task Prefill_ComboboxMenuNeverOpens_NoteSaysListDidNotOpen()
        {
            _applicant.VeteranStatus = "No";
            AddField("#veteran_status", "Veteran Status", FormFieldType.Combobox);
            RespondWith("#veteran_status", ApplicantFieldKeys.VeteranStatus, "");
            _browser.ComboboxOptions = Menu(false, false);

            ApplicationAssistResult result = await Prefill();

            Assert.That(Outcome(result, "#veteran_status").Status, Is.EqualTo(FieldOutcomeStatus.Skipped));
            Assert.That(Outcome(result, "#veteran_status").Note, Is.EqualTo("The list didn't open. Choose one yourself."));
            Assert.That(CallsOf("click").Select(c => c.Selector), Is.EqualTo(new[] { "#veteran_status" }));
        }

        [Test]
        public async Task Prefill_ComboboxNoMatch_NoteListsOptions()
        {
            _applicant.Gender = "Non-binary";
            AddField("#gender", "Gender", FormFieldType.Combobox);
            RespondWith("#gender", ApplicantFieldKeys.Gender, "");
            _browser.ComboboxOptions = Menu(true, false,
                "g-0", "Male", "g-1", "Female", "g-2", "Decline To Self Identify");

            ApplicationAssistResult result = await Prefill();

            Assert.That(Outcome(result, "#gender").Status, Is.EqualTo(FieldOutcomeStatus.Skipped));
            Assert.That(Outcome(result, "#gender").Note, Is.EqualTo(
                "None of these options matched your answer: Male | Female | Decline To Self Identify. Choose one yourself."));
            Assert.That(CallsOf("click"), Is.Empty);
        }

        [Test]
        public async Task Prefill_ComboboxManyLongOptions_NoteIsShortened()
        {
            _applicant.Gender = "Non-binary";
            AddField("#gender", "Gender", FormFieldType.Combobox);
            RespondWith("#gender", ApplicantFieldKeys.Gender, "");
            List<string> pairs = new List<string>();
            for (int i = 0; i < 8; i++)
            {
                pairs.Add("g-" + i);
                pairs.Add("Option " + i + " " + new string('x', 80));
            }
            _browser.ComboboxOptions = Menu(true, false, pairs.ToArray());

            ApplicationAssistResult result = await Prefill();

            string note = Outcome(result, "#gender").Note;
            Assert.That(note, Does.Contain("Option 5"));
            Assert.That(note, Does.Not.Contain("Option 6"));
            Assert.That(note, Does.Contain(" | ..."));
            Assert.That(note.Length, Is.LessThan(500));
        }

        [Test]
        public async Task Prefill_ComboboxLocationLoading_WaitsThenPicksCity()
        {
            _applicant.Location = "Lagos, Nigeria";
            AddField("#candidate-location", "Location (City)", FormFieldType.Combobox, true);
            RespondWith("#candidate-location", ApplicantFieldKeys.Location, "");
            for (int i = 0; i < 5; i++)
                _browser.ComboboxReads.Enqueue(Menu(true, true));
            _browser.ComboboxReads.Enqueue(Menu(true, false,
                "loc-1", "Lagos, Portugal", "loc-2", "Lagos, Lagos State, Nigeria"));

            ApplicationAssistResult result = await Prefill();

            Assert.That(_delays, Has.Count.EqualTo(5), "Keeps waiting past the usual three tries while results load.");
            Assert.That(CallsOf("type").Select(c => c.Value), Is.EqualTo(new[] { "Lagos, Nigeria" }));
            Assert.That(CallsOf("click").Single().Selector, Is.EqualTo("#loc-2"));
            Assert.That(Outcome(result, "#candidate-location").Status, Is.EqualTo(FieldOutcomeStatus.Filled));
        }

        [Test]
        public async Task Prefill_ComboboxStillLoading_StopsWaitingEventually()
        {
            AddField("#country", "Country", FormFieldType.Combobox);
            RespondWith("#country", ApplicantFieldKeys.Country, "");
            _browser.ComboboxOptions = Menu(true, true);

            ApplicationAssistResult result = await Prefill();

            Assert.That(_delays, Has.Count.EqualTo(7));
            Assert.That(Outcome(result, "#country").Note, Is.EqualTo("The list showed no options. Choose one yourself."));
        }

        [Test]
        public async Task Prefill_ComboboxNotFoundByScript_FallsBackToFindByRole()
        {
            AddField("#country", "Country", FormFieldType.Combobox, true);
            RespondWith("#country", ApplicantFieldKeys.Country, "");
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "react-select-country-option-3", Text = "United Kingdom", Visible = true });

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("comboboxOptions"), Has.Count.EqualTo(1));
            Assert.That(CallsOf("findByRole"), Has.Count.EqualTo(1));
            Assert.That(CallsOf("click").Single().Selector, Is.EqualTo("#react-select-country-option-3"));
            Assert.That(Outcome(result, "#country").Status, Is.EqualTo(FieldOutcomeStatus.Filled));
        }

        [Test]
        public async Task Prefill_ComboboxReadScriptFails_FallsBackToFindByRole()
        {
            AddField("#country", "Country", FormFieldType.Combobox, true);
            RespondWith("#country", ApplicantFieldKeys.Country, "");
            _browser.FailOn["comboboxOptions"] = new OpenCliException("COMMAND_EXEC", 1, "eval failed");
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "react-select-country-option-3", Text = "United Kingdom", Visible = true });

            ApplicationAssistResult result = await Prefill();

            Assert.That(Outcome(result, "#country").Status, Is.EqualTo(FieldOutcomeStatus.Filled));
        }

        [Test]
        public async Task Prefill_ComboboxOptionWithoutId_SkipsNamingTheOption()
        {
            _applicant.VeteranStatus = "No";
            AddField("#veteran_status", "Veteran Status", FormFieldType.Combobox);
            RespondWith("#veteran_status", ApplicantFieldKeys.VeteranStatus, "");
            _browser.ComboboxOptions = Menu(true, false, "", "I am not a protected veteran");

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("click").Select(c => c.Selector), Is.EqualTo(new[] { "#veteran_status" }));
            Assert.That(Outcome(result, "#veteran_status").Note, Is.EqualTo("Pick \"I am not a protected veteran\" yourself."));
        }

        [Test]
        public async Task Prefill_NativeSelect_ChoosesMatchingOptionText()
        {
            AddField("#notice", "Notice period", FormFieldType.Select, false, "Immediately", "One month notice", "Three months");
            RespondWith("#notice", ApplicantFieldKeys.NoticePeriod, "");

            await Prefill();

            Assert.That(CallsOf("select").Single().Value, Is.EqualTo("One month notice"));
        }

        [Test]
        public async Task Prefill_Checkbox_TickedOnlyForAffirmativeValue()
        {
            _applicant.StandardAnswers["Can you work weekends?"] = "Yes";
            _applicant.StandardAnswers["Do you own a car?"] = "No";
            AddField("#weekends", "Weekend work", FormFieldType.Checkbox);
            AddField("#car", "Car owner", FormFieldType.Checkbox);
            RespondWith("#weekends", "answer:Can you work weekends?", "", "#car", "answer:Do you own a car?", "");

            await Prefill();

            Assert.That(CallsOf("check").Select(c => c.Selector), Is.EqualTo(new[] { "#weekends" }));
        }

        [Test]
        public async Task Prefill_RadioButton_AlwaysLeftForUser()
        {
            AddField("#relocate_yes", "Relocate? Yes", FormFieldType.Radio);
            RespondWith("#relocate_yes", "generated", "Yes");

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("click").Concat(CallsOf("check")), Is.Empty);
            Assert.That(Outcome(result, "#relocate_yes").Status, Is.EqualTo(FieldOutcomeStatus.Skipped));
        }

        [Test]
        public async Task Prefill_FillNotVerified_MarksFailed()
        {
            AddField("#email", "Email", FormFieldType.Text, true);
            RespondWith("#email", ApplicantFieldKeys.Email, "");
            _browser.FillVerifies = false;

            ApplicationAssistResult result = await Prefill();

            Assert.That(Outcome(result, "#email").Status, Is.EqualTo(FieldOutcomeStatus.Failed));
            Assert.That(result.RequiredStillOpen.Single().Selector, Is.EqualTo("#email"));
        }

        [Test]
        public async Task Prefill_FieldError_MarkedFailedAndOtherFieldsContinue()
        {
            AddField("#email", "Email", FormFieldType.Text);
            AddField("#resume", "Resume", FormFieldType.File);
            RespondWith("#email", ApplicantFieldKeys.Email, "", "#resume", ApplicantFieldKeys.Resume, "");
            _browser.FailOn["fill"] = new OpenCliException("selector_not_found", 1, "A form field could not be found on the page.");

            ApplicationAssistResult result = await Prefill();

            Assert.That(Outcome(result, "#email").Status, Is.EqualTo(FieldOutcomeStatus.Failed));
            Assert.That(Outcome(result, "#email").Note, Does.Contain("could not be found"));
            Assert.That(Outcome(result, "#resume").Status, Is.EqualTo(FieldOutcomeStatus.Uploaded));
        }

        [Test]
        public void Prefill_BrowserDisconnects_AbortsAndUnbinds()
        {
            AddField("#email", "Email", FormFieldType.Text);
            AddField("#phone", "Phone", FormFieldType.Text);
            RespondWith("#email", ApplicantFieldKeys.Email, "", "#phone", ApplicantFieldKeys.Phone, "");
            _browser.FailOn["fill"] = new OpenCliException("x", OpenCliResultParser.ExitBridgeDown, "Extension not connected.");

            Assert.ThrowsAsync<OpenCliException>(() => Prefill());

            Assert.That(CallsOf("fill"), Has.Count.EqualTo(1), "Stops after the first disconnect.");
            Assert.That(CallsOf("unbind"), Has.Count.EqualTo(1));
        }

        [Test]
        public async Task Prefill_Success_UnbindsAndNeverClicksSubmit()
        {
            AddField("#email", "Email", FormFieldType.Text);
            RespondWith("#email", ApplicantFieldKeys.Email, "");

            await Prefill();

            Assert.That(_browser.Calls.Last().Operation, Is.EqualTo("unbind"));
            Assert.That(CallsOf("click"), Is.Empty);
        }

        // ---- Description page -> form --------------------------------------

        [Test]
        public async Task Prefill_DescriptionPage_ClicksApplyThenReadsForm()
        {
            FormSnapshot form = new FormSnapshot { Title = "Apply" };
            form.Fields.Add(new FormField { Selector = "#email", Label = "Email", FieldType = FormFieldType.Text });
            _browser.FormSequence.Enqueue(new FormSnapshot());
            _browser.FormSequence.Enqueue(new FormSnapshot());
            _browser.Form = form;
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "submit-btn", Text = "Submit application", Visible = true });
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "hidden-apply", Text = "Apply", Visible = false });
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "apply-link", Text = "Apply for this job", Visible = true });
            RespondWith("#email", ApplicantFieldKeys.Email, "");

            ApplicationAssistResult result = await Prefill();

            Assert.That(CallsOf("click").Single().Selector, Is.EqualTo("#apply-link"));
            Assert.That(CallsOf("readForm"), Has.Count.EqualTo(3));
            Assert.That(_delays, Has.Count.EqualTo(2));
            Assert.That(result.Count(FieldOutcomeStatus.Filled), Is.EqualTo(1));
        }

        [Test]
        public void Prefill_NoFormAndNoApplyButton_Throws()
        {
            _browser.RoleMatches.Add(new BrowserElementMatch { Id = "other", Text = "Share this job", Visible = true });

            InvalidOperationException ex = Assert.ThrowsAsync<InvalidOperationException>(() => Prefill());

            Assert.That(ex.Message, Does.Contain("No application form was found"));
            Assert.That(CallsOf("click"), Is.Empty);
            Assert.That(_provider.LastRequest, Is.Null);
        }

        // ---- Helpers ---------------------------------------------------------

        [TestCase("Apply", true)]
        [TestCase(" apply now ", true)]
        [TestCase("Apply for this job", true)]
        [TestCase("Application", true)]
        [TestCase("I'm interested", true)]
        [TestCase("Submit application", false)]
        [TestCase("Apply & submit", false)]
        [TestCase("Share", false)]
        [TestCase(null, false)]
        public void IsApplyText_Text_DetectsOnlyApplyLinks(string text, bool expected)
        {
            Assert.That(ApplicationAssistService.IsApplyText(text), Is.EqualTo(expected));
        }

        [TestCase("No", new[] { "Not sure", "No, I do not require sponsorship", "Yes" }, "No, I do not require sponsorship")]
        [TestCase("no", new[] { "Yes", "No" }, "No")]
        [TestCase("United Kingdom", new[] { "United Kingdom +44", "United States" }, "United Kingdom +44")]
        [TestCase("One month", new[] { "Immediately", "Up to one month" }, "Up to one month")]
        [TestCase("No", new[] { "Not sure", "None" }, null)]
        [TestCase("", new[] { "Yes" }, null)]
        public void MatchOption_Value_PicksWholeWordMatch(string value, string[] options, string expected)
        {
            Assert.That(ApplicationAssistService.MatchOption(options, value), Is.EqualTo(expected));
        }

        [TestCase("No", new[] { "I identify as one or more of the classifications of protected veteran", "I am not a protected veteran", "I don't wish to answer" }, "I am not a protected veteran")]
        [TestCase("Yes", new[] { "I identify as one or more of the classifications of protected veteran", "I am not a protected veteran", "I don't wish to answer" }, "I identify as one or more of the classifications of protected veteran")]
        [TestCase("Decline to self-identify", new[] { "I identify as one or more of the classifications of protected veteran", "I am not a protected veteran", "I don’t wish to answer" }, "I don’t wish to answer")]
        [TestCase("No", new[] { "Yes, I have a disability (or previously had a disability)", "No, I do not have a disability and have not had one in the past", "I do not want to answer" }, "No, I do not have a disability and have not had one in the past")]
        [TestCase("Decline to self-identify", new[] { "Yes", "No", "Decline To Self Identify" }, "Decline To Self Identify")]
        [TestCase("Yes", new[] { "Select...", "Yes", "No" }, "Yes")]
        [TestCase("Male", new[] { "Female", "Male", "Decline To Self Identify" }, "Male")]
        [TestCase("Lagos, Nigeria", new[] { "Lagos, Portugal", "Lagos Island, Lagos State, Nigeria", "Lagos, Lagos State, Nigeria" }, "Lagos, Lagos State, Nigeria")]
        [TestCase("Lagos, Nigeria", new[] { "Lagos, Portugal" }, null)]
        public void MatchChoice_Value_PicksOptionByMeaning(string value, string[] options, string expected)
        {
            Assert.That(ApplicationAssistService.MatchChoice(options, value), Is.EqualTo(expected));
        }
    }
}
