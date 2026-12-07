using JobSearchBuilder.Interfaces;
using JobSearchBuilder.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// Pre-fills the job application open in the user's browser. It never submits: there is
    /// no submit operation, and the only element ever clicked is either an "Apply" link (to
    /// reveal the form) or a dropdown option the AI cannot choose freely.
    /// </summary>
    /// <remarks>
    /// Privacy: the LLM receives the form's field labels and the names of the applicant's
    /// saved details, and answers with a mapping; values are filled in locally. The model can
    /// only target fields the form parser found, so it can never point at a submit button.
    /// </remarks>
    public class ApplicationAssistService
    {
        /// <summary>Prefix of the OpenCLI session names; each tab gets its own session.</summary>
        public const string SessionPrefix = "jobsearchbuilder-";

        private const string PromptName = "application_assist";
        private const string PromptVersion = "v2";
        private const string LogComponent = "ApplyAssist";
        private const int FormReadRetries = 3;
        private const int FormReadRetryDelayMs = 1500;
        private const int OptionReadRetries = 3;
        private const int LoadingOptionReadRetries = 7;
        private const int OptionReadRetryDelayMs = 700;
        private const int NoteOptionLimit = 6;
        private const int NoteOptionLength = 60;

        private static readonly Regex CssIdentifier = new Regex(@"^[A-Za-z_][-A-Za-z0-9_]*$");

        private static readonly HashSet<string> ApplyTexts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "apply", "apply now", "apply for this job", "apply for this position", "apply for this role", "application",
            "i'm interested", "i am interested"
        };

        private static readonly HashSet<string> AffirmativeValues = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "yes", "y", "true", "1", "agree", "i agree", "accept", "i accept", "checked"
        };

        private enum ChoiceKind { None, Yes, No, Decline }

        // Checked in this order: "I don't wish to answer" is a decline, not a no.
        private static readonly Regex DeclineOption = new Regex(
            @"\b(decline|prefer not|rather not|choose not|do not wish|don't wish|not wish|do not want to|don't want to|not to (answer|disclose|say|self))",
            RegexOptions.IgnoreCase);
        private static readonly Regex NoOption = new Regex(
            @"^\s*no\b|\b(i am|i'm|am) not\b|\b(do|does|did|will|would|have) not\b|\b(don't|doesn't|won't|haven't)\b",
            RegexOptions.IgnoreCase);
        private static readonly Regex YesOption = new Regex(
            @"^\s*yes\b|\bi (am|have|identify|will|do|would)\b|\bi'm\b",
            RegexOptions.IgnoreCase);

        private readonly ILlmProvider _provider;
        private readonly PromptLoader _promptLoader;
        private readonly IBrowserAutomation _browser;
        private readonly Func<int, Task> _delay;

        public ApplicationAssistService(
            ILlmProvider provider,
            PromptLoader promptLoader,
            IBrowserAutomation browser,
            Func<int, Task> delay = null)
        {
            if (provider == null) throw new ArgumentNullException("provider");
            if (promptLoader == null) throw new ArgumentNullException("promptLoader");
            if (browser == null) throw new ArgumentNullException("browser");

            _provider = provider;
            _promptLoader = promptLoader;
            _browser = browser;
            _delay = delay ?? (milliseconds => Task.Delay(milliseconds));
        }

        /// <summary>The OpenCLI session name used for one browser tab.</summary>
        public static string SessionFor(long tabId)
        {
            return SessionPrefix + tabId;
        }

        /// <summary>
        /// Pre-fills the tab already bound to <paramref name="session"/> (see
        /// <see cref="IBrowserAutomation.BindActiveTabAsync"/>), then detaches the session.
        /// <paramref name="tab"/> is the tab that was bound; its URL decides the platform.
        /// </summary>
        public async Task<ApplicationAssistResult> PrefillBoundTabAsync(
            ApplicantProfile applicant,
            string session,
            BrowserTab tab,
            CancellationToken cancellationToken)
        {
            if (applicant == null) throw new ArgumentNullException("applicant");
            if (string.IsNullOrWhiteSpace(session)) throw new ArgumentException("Session name is required.", "session");
            if (tab == null) throw new ArgumentNullException("tab");

            Stopwatch stopwatch = Stopwatch.StartNew();
            try
            {
                List<string> missing = ApplicantProfileValidator.GetMissingForApplying(applicant);
                if (missing.Count > 0)
                    throw new InvalidOperationException("Add these to My Details first: " + string.Join(", ", missing) + ".");

                string platform = SupportedAtsPlatforms.Detect(tab.Url);
                if (platform.Length == 0)
                    throw new InvalidOperationException("This tab is not a supported job application. Open a "
                        + SupportedAtsPlatforms.SupportedNames + " job posting, then try again.");

                ApplicationAssistResult result = new ApplicationAssistResult { Platform = platform, Url = tab.Url };

                FormSnapshot form = await ReadFormRevealingIfNeededAsync(session).ConfigureAwait(false);
                if (form.Fields.Count == 0)
                    throw new InvalidOperationException("No application form was found on this page. "
                        + "Click Apply on the job posting, then try again.");

                result.JobTitle = form.Title;
                if (!string.IsNullOrWhiteSpace(form.Url))
                    result.Url = form.Url;

                cancellationToken.ThrowIfCancellationRequested();
                List<FieldMapping> mappings = await MapFieldsAsync(form, applicant).ConfigureAwait(false);
                await ApplyMappingsAsync(session, form, mappings, applicant, result, cancellationToken).ConfigureAwait(false);

                AppLog.Info(LogComponent, "Prefill", "Completed in " + stopwatch.ElapsedMilliseconds + " ms. Platform: " + platform
                    + ", fields: " + result.Fields.Count
                    + ", filled: " + result.Count(FieldOutcomeStatus.Filled)
                    + ", generated: " + result.Count(FieldOutcomeStatus.Generated)
                    + ", uploaded: " + result.Count(FieldOutcomeStatus.Uploaded)
                    + ", skipped: " + result.Count(FieldOutcomeStatus.Skipped)
                    + ", failed: " + result.Count(FieldOutcomeStatus.Failed) + ".");
                return result;
            }
            finally
            {
                try
                {
                    await _browser.UnbindAsync(session).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Best effort: detaching never changes the user's tab, and a failure here
                    // must not hide the real outcome of the pre-fill.
                }
            }
        }

        private async Task<FormSnapshot> ReadFormRevealingIfNeededAsync(string session)
        {
            FormSnapshot form = await _browser.ReadFormAsync(session).ConfigureAwait(false);
            if (form.Fields.Count > 0)
                return form;

            // Description-only page: Lever links to /apply, Ashby has an "Application" tab,
            // SmartRecruiters shows "I'm interested".
            if (!await ClickApplyAsync(session).ConfigureAwait(false))
                return form;

            for (int attempt = 0; attempt < FormReadRetries; attempt++)
            {
                await _delay(FormReadRetryDelayMs).ConfigureAwait(false);
                form = await _browser.ReadFormAsync(session).ConfigureAwait(false);
                if (form.Fields.Count > 0)
                    return form;
            }

            return form;
        }

        private async Task<bool> ClickApplyAsync(string session)
        {
            List<BrowserElementMatch> candidates = new List<BrowserElementMatch>();
            candidates.AddRange(await _browser.FindByRoleAsync(session, "link").ConfigureAwait(false));
            candidates.AddRange(await _browser.FindByRoleAsync(session, "button").ConfigureAwait(false));

            BrowserElementMatch apply = candidates.FirstOrDefault(c => c.Visible && IsApplyText(c.Text));
            if (apply == null)
                return false;

            await _browser.ClickAsync(session, ToSelector(apply)).ConfigureAwait(false);
            return true;
        }

        public static bool IsApplyText(string text)
        {
            string value = (text ?? string.Empty).Trim();
            if (value.IndexOf("submit", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;
            return ApplyTexts.Contains(value);
        }

        private async Task<List<FieldMapping>> MapFieldsAsync(FormSnapshot form, ApplicantProfile applicant)
        {
            LlmRequest request = new LlmRequest
            {
                SystemPrompt = _promptLoader.Load(PromptName, PromptVersion),
                UserMessage = ApplicationFieldToolContract.BuildUserMessage(form, applicant),
                ForceToolName = ApplicationFieldToolContract.ToolName,
                ModelTier = "Balanced",
                EnableCaching = true,
                Tools = new List<LlmToolDefinition>
                {
                    new LlmToolDefinition
                    {
                        Name = ApplicationFieldToolContract.ToolName,
                        Description = "Maps each job application form field to one of the applicant's saved details, a drafted answer, or skip.",
                        InputSchema = ApplicationFieldToolContract.GetToolSchema()
                    }
                }
            };

            LlmResponse response = await _provider.SendAsync(request).ConfigureAwait(false);
            if (response == null)
                throw new InvalidOperationException("The AI provider returned no response.");

            if (!string.Equals(response.ToolCallName, ApplicationFieldToolContract.ToolName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The AI provider did not return a field mapping.");

            Debug.WriteLine("ApplyAssist cache read tokens: " + response.CacheReadTokens);
            return ApplicationFieldToolContract.ParseMappings(response.ToolCallArguments);
        }

        private async Task ApplyMappingsAsync(
            string session,
            FormSnapshot form,
            List<FieldMapping> mappings,
            ApplicantProfile applicant,
            ApplicationAssistResult result,
            CancellationToken cancellationToken)
        {
            HashSet<string> knownSelectors = new HashSet<string>(form.Fields.Select(f => f.Selector), StringComparer.Ordinal);
            Dictionary<string, FieldMapping> mappingBySelector = new Dictionary<string, FieldMapping>(StringComparer.Ordinal);
            int ignored = 0;
            foreach (FieldMapping mapping in mappings)
            {
                // The model may only target fields the parser found on the form.
                if (!knownSelectors.Contains(mapping.Ref))
                {
                    ignored++;
                    continue;
                }
                if (!mappingBySelector.ContainsKey(mapping.Ref))
                    mappingBySelector[mapping.Ref] = mapping;
            }
            if (ignored > 0)
                AppLog.Warning(LogComponent, "Prefill", "Ignored " + ignored + " mapping(s) for fields not on the form.");

            Dictionary<string, string> values = applicant.GetFieldValues();
            Dictionary<string, string> files = applicant.GetFilePaths();

            foreach (FormField field in form.Fields)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ApplicationFieldOutcome outcome = new ApplicationFieldOutcome
                {
                    Selector = field.Selector,
                    Label = field.Label,
                    Required = field.Required
                };

                FieldMapping mapping;
                if (!mappingBySelector.TryGetValue(field.Selector, out mapping))
                    SetOutcome(outcome, FieldOutcomeStatus.Skipped, "Not matched to any of your details.");
                else
                    await ApplyOneAsync(session, field, mapping, values, files, outcome).ConfigureAwait(false);

                result.Fields.Add(outcome);
            }

            bool resumeFieldOpen = result.Fields.Any(o =>
                o.Status != FieldOutcomeStatus.Uploaded
                && form.Fields.Any(f => f.Selector == o.Selector && f.FieldType == FormFieldType.File && IsResumeLabel(f.Label)));
            if (resumeFieldOpen)
                result.Warnings.Add("Your resume was not attached. Attach it in Edge before submitting.");

            int generated = result.Count(FieldOutcomeStatus.Generated);
            if (generated > 0)
                result.Warnings.Add(generated + " answer(s) were drafted by AI. Read and edit them before submitting.");

            int requiredOpen = result.RequiredStillOpen.Count;
            if (requiredOpen > 0)
                result.Warnings.Add(requiredOpen + " required field(s) still need your answer.");
        }

        private async Task ApplyOneAsync(
            string session,
            FormField field,
            FieldMapping mapping,
            Dictionary<string, string> values,
            Dictionary<string, string> files,
            ApplicationFieldOutcome outcome)
        {
            string source = mapping.Source ?? string.Empty;
            if (string.Equals(source, FieldMapping.SourceSkip, StringComparison.OrdinalIgnoreCase))
            {
                SetOutcome(outcome, FieldOutcomeStatus.Skipped, "Left for you to answer.");
                return;
            }

            try
            {
                if (field.FieldType == FormFieldType.File)
                {
                    await ApplyFileAsync(session, field, source, files, outcome).ConfigureAwait(false);
                    return;
                }

                bool generated = string.Equals(source, FieldMapping.SourceGenerated, StringComparison.OrdinalIgnoreCase);
                string value;
                if (generated)
                    value = mapping.GeneratedValue;
                else if (!values.TryGetValue(source, out value))
                    value = string.Empty;

                if (string.IsNullOrWhiteSpace(value))
                {
                    SetOutcome(outcome, FieldOutcomeStatus.Skipped, "Not matched to any of your details.");
                    return;
                }

                FieldOutcomeStatus success = generated ? FieldOutcomeStatus.Generated : FieldOutcomeStatus.Filled;
                switch (field.FieldType)
                {
                    case FormFieldType.Text:
                    case FormFieldType.TextArea:
                        bool verified = await _browser.FillAsync(session, field.Selector, value).ConfigureAwait(false);
                        if (verified)
                            SetOutcome(outcome, success, generated ? "Drafted by AI - please review." : string.Empty);
                        else
                            SetOutcome(outcome, FieldOutcomeStatus.Failed, "The value did not stick. Check this field.");
                        break;

                    case FormFieldType.Select:
                        await ApplySelectAsync(session, field, value, success, outcome).ConfigureAwait(false);
                        break;

                    case FormFieldType.Combobox:
                        await ApplyComboboxAsync(session, field, value, success, outcome).ConfigureAwait(false);
                        break;

                    case FormFieldType.Checkbox:
                        if (AffirmativeValues.Contains(value.Trim()))
                        {
                            await _browser.CheckAsync(session, field.Selector).ConfigureAwait(false);
                            SetOutcome(outcome, success, string.Empty);
                        }
                        else
                        {
                            SetOutcome(outcome, FieldOutcomeStatus.Skipped, "Left unticked.");
                        }
                        break;

                    default:
                        SetOutcome(outcome, FieldOutcomeStatus.Skipped, "Choose this option yourself.");
                        break;
                }
            }
            catch (OpenCliException ex)
            {
                // The browser is gone or unresponsive: stop rather than fail every field slowly.
                if (IsFatal(ex))
                    throw;

                SetOutcome(outcome, FieldOutcomeStatus.Failed, ex.Message);
            }
        }

        private async Task ApplyFileAsync(string session, FormField field, string source, Dictionary<string, string> files, ApplicationFieldOutcome outcome)
        {
            string path;
            if (!files.TryGetValue(source, out path))
            {
                SetOutcome(outcome, FieldOutcomeStatus.Skipped, "No matching file in My Details.");
                return;
            }

            if (!File.Exists(path))
            {
                SetOutcome(outcome, FieldOutcomeStatus.Failed, "The file saved in My Details was not found.");
                return;
            }

            await _browser.UploadFileAsync(session, field.Selector, path).ConfigureAwait(false);
            SetOutcome(outcome, FieldOutcomeStatus.Uploaded, Path.GetFileName(path));
        }

        private async Task ApplySelectAsync(string session, FormField field, string value, FieldOutcomeStatus success, ApplicationFieldOutcome outcome)
        {
            string option = field.Options.Count > 0 ? MatchChoice(field.Options, value) : value;
            if (option == null)
            {
                SetOutcome(outcome, FieldOutcomeStatus.Skipped, "No option matched. Choose one yourself.");
                return;
            }

            await _browser.SelectAsync(session, field.Selector, option).ConfigureAwait(false);
            SetOutcome(outcome, success, string.Empty);
        }

        private async Task ApplyComboboxAsync(string session, FormField field, string value, FieldOutcomeStatus success, ApplicationFieldOutcome outcome)
        {
            FieldOptions read = null;
            BrowserElementMatch best = null;

            if (ClassifyValue(value) != ChoiceKind.None)
            {
                // Yes/No/Decline answers are worded differently on every form ("I am not a
                // protected veteran"), so open the whole list rather than typing a filter that
                // would hide the right option. The click opens it when Edge is visible; the
                // read opens it from page script when Edge is covered and the click did not.
                await _browser.ClickAsync(session, field.Selector).ConfigureAwait(false);
                read = await ReadFieldOptionsAsync(session, field.Selector).ConfigureAwait(false);
                best = PickOption(read.Options, value);
            }

            if (best == null)
            {
                // Searchable dropdowns: type to filter, then click the best suggestion.
                await _browser.TypeAsync(session, field.Selector, value).ConfigureAwait(false);
                read = await ReadFieldOptionsAsync(session, field.Selector).ConfigureAwait(false);
                best = PickOption(read.Options, value);
            }

            int comma = value.IndexOf(',');
            if (best == null && comma > 0)
            {
                // Location search boxes often list "Lagos, Lagos State, Nigeria" for "Lagos" but
                // nothing for "Lagos, Nigeria". Search the first part, but still require every
                // word of the full value so "Lagos, Portugal" is never picked.
                await _browser.FillAsync(session, field.Selector, string.Empty).ConfigureAwait(false);
                await _browser.TypeAsync(session, field.Selector, value.Substring(0, comma).Trim()).ConfigureAwait(false);
                read = await ReadFieldOptionsAsync(session, field.Selector).ConfigureAwait(false);
                best = PickOption(read.Options, value);
            }

            if (best == null)
            {
                SetOutcome(outcome, FieldOutcomeStatus.Skipped, DescribeNoMatch(read));
                return;
            }

            if (best.Ref == 0 && string.IsNullOrEmpty(best.Id))
            {
                // The option has no id or ref to click it by.
                SetOutcome(outcome, FieldOutcomeStatus.Skipped, "Pick \"" + Shorten(best.Text.Trim(), NoteOptionLength) + "\" yourself.");
                return;
            }

            await _browser.ClickAsync(session, ToSelector(best)).ConfigureAwait(false);
            SetOutcome(outcome, success, string.Empty);
        }

        /// <summary>What one read of a dropdown's options found.</summary>
        private class FieldOptions
        {
            public List<BrowserElementMatch> Options = new List<BrowserElementMatch>();

            /// <summary>Null when unknown: the options came from a page-wide search.</summary>
            public bool? MenuOpen;
        }

        /// <summary>
        /// The options of one dropdown's own list, opening it from page script if needed.
        /// Waits briefly for options, and longer while a search shows "Loading". Falls back to a
        /// page-wide search for visible options when the field cannot be read that way.
        /// </summary>
        private async Task<FieldOptions> ReadFieldOptionsAsync(string session, string selector)
        {
            for (int attempt = 0; ; attempt++)
            {
                ComboboxOptions read;
                try
                {
                    read = await _browser.ReadComboboxOptionsAsync(session, selector).ConfigureAwait(false);
                }
                catch (OpenCliException ex)
                {
                    if (IsFatal(ex))
                        throw;
                    read = new ComboboxOptions();
                }

                if (!read.Found)
                    return new FieldOptions { Options = await ReadVisibleOptionsAsync(session).ConfigureAwait(false) };

                FieldOptions result = new FieldOptions
                {
                    Options = read.Options.Where(o => !string.IsNullOrWhiteSpace(o.Text)).ToList(),
                    MenuOpen = read.MenuOpen
                };

                bool waitLonger = read.Loading && attempt < LoadingOptionReadRetries;
                if ((result.Options.Count > 0 && !read.Loading) || (attempt >= OptionReadRetries && !waitLonger))
                    return result;

                await _delay(OptionReadRetryDelayMs).ConfigureAwait(false);
            }
        }

        /// <summary>Visible dropdown options anywhere on the page, waiting briefly for options that load as you type.</summary>
        private async Task<List<BrowserElementMatch>> ReadVisibleOptionsAsync(string session)
        {
            for (int attempt = 0; ; attempt++)
            {
                List<BrowserElementMatch> options = (await _browser.FindByRoleAsync(session, "option").ConfigureAwait(false))
                    .Where(o => o.Visible && !(o.Id ?? string.Empty).StartsWith("iti-", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (options.Count > 0 || attempt >= OptionReadRetries)
                    return options;

                await _delay(OptionReadRetryDelayMs).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// The note for a dropdown left unanswered. It is shown to the user only and never
        /// logged, because option text is form content.
        /// </summary>
        private static string DescribeNoMatch(FieldOptions read)
        {
            if (read == null || (read.Options.Count == 0 && read.MenuOpen == false))
                return "The list didn't open. Choose one yourself.";
            if (read.Options.Count == 0 && read.MenuOpen == true)
                return "The list showed no options. Choose one yourself.";
            if (read.Options.Count == 0)
                return "No options were found. Choose one yourself.";

            List<string> shown = read.Options
                .Select(o => Shorten(o.Text.Trim(), NoteOptionLength))
                .Take(NoteOptionLimit)
                .ToList();
            string more = read.Options.Count > NoteOptionLimit ? " | ..." : string.Empty;
            return "None of these options matched your answer: " + string.Join(" | ", shown) + more + ". Choose one yourself.";
        }

        private static string Shorten(string text, int maxLength)
        {
            return text.Length <= maxLength ? text : text.Substring(0, maxLength - 3).TrimEnd() + "...";
        }

        private static bool IsFatal(OpenCliException ex)
        {
            return ex.ExitCode == OpenCliResultParser.ExitBridgeDown || ex.ExitCode == OpenCliResultParser.ExitTimeout
                || ex.Code == OpenCliException.CodeTimeout;
        }

        private static BrowserElementMatch PickOption(List<BrowserElementMatch> options, string value)
        {
            string text = MatchChoice(options.Select(o => o.Text), value);
            return text == null ? null : options.First(o => o.Text == text);
        }

        /// <summary>
        /// Picks the option for a saved answer. Yes, No and "Decline to self-identify" match
        /// options by meaning ("No" picks "I am not a protected veteran", "Decline" picks
        /// "I don't wish to answer"); anything else falls back to <see cref="MatchOption"/>.
        /// </summary>
        public static string MatchChoice(IEnumerable<string> options, string value)
        {
            if (options == null)
                return null;

            List<string> list = options.Where(o => !string.IsNullOrWhiteSpace(o)).ToList();
            ChoiceKind wanted = ClassifyValue(value);
            if (wanted != ChoiceKind.None)
            {
                string byMeaning = list.FirstOrDefault(o => ClassifyOption(o) == wanted);
                if (byMeaning != null)
                    return byMeaning;
            }

            return MatchOption(list, value);
        }

        private static ChoiceKind ClassifyValue(string value)
        {
            string text = (value ?? string.Empty).Trim();
            if (text.Equals("yes", StringComparison.OrdinalIgnoreCase) || text.Equals("y", StringComparison.OrdinalIgnoreCase)
                || text.Equals("true", StringComparison.OrdinalIgnoreCase))
                return ChoiceKind.Yes;
            if (text.Equals("no", StringComparison.OrdinalIgnoreCase) || text.Equals("n", StringComparison.OrdinalIgnoreCase)
                || text.Equals("false", StringComparison.OrdinalIgnoreCase))
                return ChoiceKind.No;
            if (text.Length > 0 && DeclineOption.IsMatch(NormalizeApostrophes(text)))
                return ChoiceKind.Decline;
            return ChoiceKind.None;
        }

        private static ChoiceKind ClassifyOption(string option)
        {
            string text = NormalizeApostrophes(option ?? string.Empty);
            if (DeclineOption.IsMatch(text)) return ChoiceKind.Decline;
            if (NoOption.IsMatch(text)) return ChoiceKind.No;
            if (YesOption.IsMatch(text)) return ChoiceKind.Yes;
            return ChoiceKind.None;
        }

        private static string NormalizeApostrophes(string text)
        {
            return text.Replace('\u2019', '\'').Replace('\u2018', '\'');
        }

        /// <summary>
        /// Picks the option that best matches a value: exact text first, then an option that
        /// starts with the value as a whole word ("No" matches "No, I don't" but not "Not sure"),
        /// then one that contains it as a whole word, then the shortest option containing every
        /// word of the value ("Lagos, Nigeria" matches "Lagos, Lagos State, Nigeria").
        /// Returns null when nothing matches.
        /// </summary>
        public static string MatchOption(IEnumerable<string> options, string value)
        {
            string wanted = (value ?? string.Empty).Trim();
            if (wanted.Length == 0 || options == null)
                return null;

            List<string> list = options.Where(o => !string.IsNullOrWhiteSpace(o)).ToList();

            string exact = list.FirstOrDefault(o => string.Equals(o.Trim(), wanted, StringComparison.OrdinalIgnoreCase));
            if (exact != null)
                return exact;

            Regex startsWithWord = new Regex("^" + Regex.Escape(wanted) + @"(?![\p{L}\p{N}])", RegexOptions.IgnoreCase);
            string prefix = list.FirstOrDefault(o => startsWithWord.IsMatch(o.Trim()));
            if (prefix != null)
                return prefix;

            string contains = list.FirstOrDefault(o => ContainsWord(o, wanted));
            if (contains != null)
                return contains;

            string[] words = Regex.Split(wanted, @"[^\p{L}\p{N}]+").Where(w => w.Length > 0).ToArray();
            if (words.Length < 2)
                return null;

            return list
                .Where(o => words.All(w => ContainsWord(o, w)))
                .OrderBy(o => o.Length)
                .FirstOrDefault();
        }

        private static bool ContainsWord(string text, string word)
        {
            return Regex.IsMatch(text, @"(?<![\p{L}\p{N}])" + Regex.Escape(word) + @"(?![\p{L}\p{N}])", RegexOptions.IgnoreCase);
        }

        private static bool IsResumeLabel(string label)
        {
            string text = label ?? string.Empty;
            return text.IndexOf("resume", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("résumé", StringComparison.OrdinalIgnoreCase) >= 0
                || Regex.IsMatch(text, @"(?<![A-Za-z])CV(?![A-Za-z])", RegexOptions.IgnoreCase);
        }

        private static string ToSelector(BrowserElementMatch element)
        {
            if (!string.IsNullOrEmpty(element.Id))
            {
                if (CssIdentifier.IsMatch(element.Id))
                    return "#" + element.Id;
                if (element.Id.IndexOf('"') < 0 && element.Id.IndexOf('\\') < 0)
                    return "[id=\"" + element.Id + "\"]";
            }
            return element.Ref.ToString();
        }

        private static void SetOutcome(ApplicationFieldOutcome outcome, FieldOutcomeStatus status, string note)
        {
            outcome.Status = status;
            outcome.Note = note ?? string.Empty;
        }
    }
}
