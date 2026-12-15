using JobSearchBuilder.Interfaces;
using JobSearchBuilder.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// <see cref="IBrowserAutomation"/> backed by the OpenCLI command line tool.
    /// Options are always placed before a "--" terminator so that values beginning with "-"
    /// are never parsed as options. Argument values are never logged: they carry applicant data.
    /// </summary>
    public class OpenCliBrowserAutomation : IBrowserAutomation
    {
        private const string LogComponent = "OpenCli";
        private const int FindLimit = 200;
        private const string HiddenPageMessage = "requires a visible browser page";
        private const string CodeValueMismatch = "value_mismatch";

        // "browser state" lists only elements within this many pixels of the viewport, so
        // long pages are read in steps. A step below the covered height leaves no gaps.
        private const int SnapshotReachPixels = 2000;
        private const int FormScrollStepPixels = 3000;
        private const int MaxFormScanReads = 10;

        private const string ScrollInfoScript = "(() => ({ top: Math.round(window.scrollY), viewport: window.innerHeight,"
            + " height: Math.max(document.documentElement.scrollHeight, document.body ? document.body.scrollHeight : 0) }))()";

        private readonly ICommandRunner _runner;
        private readonly OpenCliSettings _settings;

        public OpenCliBrowserAutomation(ICommandRunner runner, OpenCliSettings settings)
        {
            if (runner == null) throw new ArgumentNullException("runner");
            if (settings == null) throw new ArgumentNullException("settings");

            _runner = runner;
            _settings = settings;
        }

        /// <summary>
        /// Builds an instance that runs OpenCLI's entry script with node.exe.
        /// Throws <see cref="OpenCliException"/> when OpenCLI is not installed.
        /// </summary>
        public static OpenCliBrowserAutomation Create(OpenCliSettings settings)
        {
            if (settings == null) throw new ArgumentNullException("settings");

            string script = OpenCliLocator.ResolveScriptPath(settings.ScriptPath, OpenCliLocator.DefaultNpmGlobalDirectory);
            ProcessCommandRunner runner = new ProcessCommandRunner(settings.NodePath, new List<string> { script });
            return new OpenCliBrowserAutomation(runner, settings);
        }

        public async Task<BrowserStatus> GetStatusAsync()
        {
            JToken data = await RunAsync("doctor", new List<string> { "doctor" }).ConfigureAwait(false);
            JObject root = data as JObject ?? new JObject();

            BrowserStatus status = new BrowserStatus
            {
                CliVersion = (string)root["cliVersion"] ?? string.Empty,
                ExtensionVersion = (string)root["extensionVersion"] ?? string.Empty,
                DaemonRunning = ReadBool(root, "daemonRunning"),
                ExtensionConnected = ReadBool(root, "extensionConnected")
            };

            JArray issues = root["issues"] as JArray;
            if (issues != null)
            {
                foreach (JToken issue in issues)
                {
                    string text = (string)issue;
                    if (!string.IsNullOrWhiteSpace(text))
                        status.Issues.Add(text.Trim());
                }
            }

            return status;
        }

        public Task<List<BrowserTab>> FindTabsAsync(IList<string> urlPatterns)
        {
            return FindTabsAsync(urlPatterns, false);
        }

        public async Task<List<BrowserTab>> FindTabsAsync(IList<string> urlPatterns, bool lastFocusedWindowOnly)
        {
            if (urlPatterns == null || urlPatterns.Count == 0)
                throw new ArgumentException("At least one URL pattern is required; tabs are never queried unscoped.", "urlPatterns");

            JArray patterns = new JArray();
            foreach (string pattern in urlPatterns)
            {
                if (!string.IsNullOrWhiteSpace(pattern))
                    patterns.Add(pattern.Trim());
            }
            if (patterns.Count == 0)
                throw new ArgumentException("At least one non-empty URL pattern is required.", "urlPatterns");

            JObject query = new JObject(new JProperty("url", patterns));
            if (lastFocusedWindowOnly)
                query.Add("lastFocusedWindow", true);

            JToken data = await RunChromeCallAsync("tabs.query", new JArray(query)).ConfigureAwait(false);

            List<BrowserTab> tabs = new List<BrowserTab>();
            JArray items = data as JArray;
            if (items == null)
                return tabs;

            foreach (JObject item in items.Children<JObject>())
            {
                tabs.Add(new BrowserTab
                {
                    TabId = ReadLong(item, "id"),
                    WindowId = ReadLong(item, "windowId"),
                    Active = ReadBool(item, "active"),
                    Url = (string)item["url"] ?? string.Empty,
                    Title = (string)item["title"] ?? string.Empty
                });
            }
            return tabs;
        }

        public async Task ActivateTabAsync(long tabId)
        {
            if (tabId <= 0) throw new ArgumentOutOfRangeException("tabId", "A browser tab id is required.");
            await RunChromeCallAsync("tabs.update", new JArray(tabId, new JObject(new JProperty("active", true)))).ConfigureAwait(false);
        }

        public async Task FocusWindowAsync(long windowId)
        {
            if (windowId <= 0) throw new ArgumentOutOfRangeException("windowId", "A browser window id is required.");
            await RunChromeCallAsync("windows.update", new JArray(windowId, new JObject(new JProperty("focused", true)))).ConfigureAwait(false);
        }

        public async Task<BrowserTab> BindActiveTabAsync(string session)
        {
            JToken data = await RunPageCommandAsync("browser bind", "bind", session, null, null).ConfigureAwait(false);
            JObject root = data as JObject ?? new JObject();

            // Newer extensions report the attached tab's id under "identity"; older ones omit it.
            JObject identity = root["identity"] as JObject;
            return new BrowserTab
            {
                TabId = identity == null ? 0 : ReadLong(identity, "tabId"),
                Active = true,
                Url = (string)root["url"] ?? string.Empty,
                Title = (string)root["title"] ?? string.Empty
            };
        }

        public async Task UnbindAsync(string session)
        {
            await RunPageCommandAsync("browser unbind", "unbind", session, null, null).ConfigureAwait(false);
        }

        /// <summary>
        /// Reads the form's fields. "browser state" only reports elements near the viewport,
        /// so a page taller than that is read in steps from the top, then scrolled back to
        /// where it was and read once more, and the results are merged.
        /// </summary>
        public async Task<FormSnapshot> ReadFormAsync(string session)
        {
            JObject scroll = await TryGetScrollInfoAsync(session).ConfigureAwait(false);
            int top = ReadInt(scroll, "top");
            int viewport = ReadInt(scroll, "viewport");
            int height = ReadInt(scroll, "height");

            bool fitsInOneRead = scroll == null || viewport <= 0 || height <= 0
                || (top - SnapshotReachPixels <= 0 && top + viewport + SnapshotReachPixels >= height);
            if (fitsInOneRead)
                return await ReadSnapshotAsync(session).ConfigureAwait(false);

            List<FormSnapshot> scan = new List<FormSnapshot>();
            for (int position = 0; scan.Count < MaxFormScanReads; position += FormScrollStepPixels)
            {
                await ScrollToAsync(session, position).ConfigureAwait(false);
                scan.Add(await ReadSnapshotAsync(session).ConfigureAwait(false));
                if (position + viewport + SnapshotReachPixels >= height)
                    break;
            }

            // Back to where the user left the page. The last read is the one whose numeric
            // refs stay valid for filling.
            await ScrollToAsync(session, top).ConfigureAwait(false);
            FormSnapshot final = await ReadSnapshotAsync(session).ConfigureAwait(false);

            AppLog.Debug(LogComponent, "browser state", "Read a long page in " + (scan.Count + 1) + " steps.");
            return FormSnapshotParser.Merge(scan, final);
        }

        private async Task<FormSnapshot> ReadSnapshotAsync(string session)
        {
            JToken data = await RunPageCommandAsync("browser state", "state", session, null, null).ConfigureAwait(false);
            JObject root = data as JObject ?? new JObject();

            FormSnapshot snapshot = FormSnapshotParser.Parse((string)root["snapshot"] ?? string.Empty);
            string url = (string)root["url"];
            if (!string.IsNullOrWhiteSpace(url))
                snapshot.Url = url;
            return snapshot;
        }

        /// <summary>Scroll position and page size, or null when the page could not be asked.</summary>
        private async Task<JObject> TryGetScrollInfoAsync(string session)
        {
            try
            {
                JToken data = await RunPageCommandAsync("browser eval (scroll info)", "eval", session, null,
                    new List<string> { ScrollInfoScript }).ConfigureAwait(false);
                return data as JObject;
            }
            catch (OpenCliException ex)
            {
                if (ex.ExitCode == OpenCliResultParser.ExitBridgeDown || ex.ExitCode == OpenCliResultParser.ExitTimeout
                    || ex.Code == OpenCliException.CodeTimeout)
                    throw;
                // Fall back to a single read of what is near the viewport.
                return null;
            }
        }

        /// <summary>The script that scrolls the page instantly to one position; only the number varies.</summary>
        public static string BuildScrollToScript(int top)
        {
            return "(() => { window.scrollTo({ top: " + Math.Max(0, top) + ", left: window.scrollX, behavior: 'instant' }); return { top: Math.round(window.scrollY) }; })()";
        }

        private Task<JToken> ScrollToAsync(string session, int top)
        {
            return RunPageCommandAsync("browser eval (scroll)", "eval", session, null,
                new List<string> { BuildScrollToScript(top) });
        }

        public async Task<bool> FillAsync(string session, string selector, string value)
        {
            RequireSelector(selector);
            JToken data = await RunPageCommandAsync("browser fill", "fill", session, null,
                new List<string> { selector, value ?? string.Empty }).ConfigureAwait(false);
            return ReadBool(data as JObject ?? new JObject(), "verified");
        }

        public async Task TypeAsync(string session, string selector, string text)
        {
            RequireSelector(selector);
            try
            {
                await RunPageCommandAsync("browser type", "type", session, null,
                    new List<string> { selector, text ?? string.Empty }).ConfigureAwait(false);
            }
            catch (OpenCliException ex)
            {
                if (!IsHiddenPageError(ex))
                    throw;

                // Edge is covered (usually by this app), so keystrokes cannot be sent. "fill"
                // sets the value through the page and fires the same input event a search box
                // listens to. Dropdowns may reformat the text, so a mismatch is not a failure.
                try
                {
                    await FillAsync(session, selector, text).ConfigureAwait(false);
                }
                catch (OpenCliException fillError)
                {
                    if (!string.Equals(fillError.Code, CodeValueMismatch, StringComparison.OrdinalIgnoreCase))
                        throw;
                }
            }
        }

        public async Task SelectAsync(string session, string selector, string option)
        {
            RequireSelector(selector);
            if (string.IsNullOrWhiteSpace(option)) throw new ArgumentException("Option is required.", "option");

            await RunPageCommandAsync("browser select", "select", session, null,
                new List<string> { selector, option }).ConfigureAwait(false);
        }

        public async Task<List<BrowserElementMatch>> FindByRoleAsync(string session, string role)
        {
            if (string.IsNullOrWhiteSpace(role)) throw new ArgumentException("Role is required.", "role");

            List<string> options = new List<string> { "--role", role, "--limit", FindLimit.ToString() };
            JToken data = await RunPageCommandAsync("browser find", "find", session, options, null).ConfigureAwait(false);

            List<BrowserElementMatch> matches = new List<BrowserElementMatch>();
            JObject root = data as JObject;
            JArray entries = root == null ? null : root["entries"] as JArray;
            if (entries == null)
                return matches;

            foreach (JObject entry in entries.Children<JObject>())
            {
                JObject attrs = entry["attrs"] as JObject ?? new JObject();
                JToken refToken = entry["ref"];
                matches.Add(new BrowserElementMatch
                {
                    Ref = refToken != null && refToken.Type == JTokenType.Integer ? (int)refToken : 0,
                    Id = (string)attrs["id"] ?? string.Empty,
                    Role = (string)entry["role"] ?? string.Empty,
                    Tag = (string)entry["tag"] ?? string.Empty,
                    Text = (string)entry["text"] ?? string.Empty,
                    Visible = ReadBool(entry, "visible")
                });
            }
            return matches;
        }

        public async Task<ComboboxOptions> ReadComboboxOptionsAsync(string session, string selector)
        {
            RequireSelector(selector);
            if (!CanDispatchTo(selector))
                return new ComboboxOptions();

            JToken data = await RunPageCommandAsync("browser eval (combobox options)", "eval", session, null,
                new List<string> { BuildComboboxOptionsScript(selector) }).ConfigureAwait(false);

            JObject root = data as JObject ?? new JObject();
            ComboboxOptions result = new ComboboxOptions
            {
                Found = ReadBool(root, "found"),
                MenuOpen = ReadBool(root, "open"),
                Loading = ReadBool(root, "loading")
            };

            JArray options = root["options"] as JArray;
            if (options != null)
            {
                foreach (JObject option in options.Children<JObject>())
                {
                    result.Options.Add(new BrowserElementMatch
                    {
                        Id = (string)option["id"] ?? string.Empty,
                        Role = "option",
                        Text = (string)option["text"] ?? string.Empty,
                        Visible = true
                    });
                }
            }
            return result;
        }

        /// <summary>
        /// Builds the fixed script that opens one searchable dropdown (if closed) and reads the
        /// options of its own list. Only the selector varies, embedded as a JSON string literal.
        /// </summary>
        /// <remarks>
        /// Native clicks are refused while Edge is covered, and a page-script click may not open
        /// the list because the page cannot take focus. A dispatched ArrowDown opens react-select
        /// lists without focus; a mousedown on the control is the second try. The list is found
        /// through the input's aria-controls, else near the field (never anywhere on the page),
        /// so its options need no visibility filter. The awaits let React render the open list.
        /// </remarks>
        public static string BuildComboboxOptionsScript(string selector)
        {
            return "(async () => {"
                + " const el = document.querySelector(" + JsonConvert.SerializeObject(selector) + ");"
                + " if (!el) return { found: false };"
                + " const usable = lb => lb && !(lb.id || '').startsWith('iti-');"
                + " const findListbox = () => {"
                + " const ids = ((el.getAttribute('aria-controls') || '') + ' ' + (el.getAttribute('aria-owns') || '')).split(/\\s+/).filter(Boolean);"
                + " for (const id of ids) { const lb = document.getElementById(id); if (usable(lb)) return lb; }"
                + " let node = el.parentElement;"
                + " for (let i = 0; node && i < 5; i++, node = node.parentElement) {"
                + " const lb = Array.from(node.querySelectorAll('[role=\"listbox\"]')).find(usable);"
                + " if (lb) return lb; }"
                + " return null; };"
                + " const settle = async () => { for (let i = 0; i < 5; i++) await Promise.resolve(); };"
                + " let listbox = findListbox();"
                + " if (!listbox && el.getAttribute('aria-expanded') !== 'true') {"
                + " if (typeof el.focus === 'function') el.focus({ preventScroll: true });"
                + " el.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', code: 'ArrowDown', keyCode: 40, which: 40,"
                + " bubbles: true, cancelable: true, composed: true }));"
                + " await settle();"
                + " listbox = findListbox();"
                + " if (!listbox) {"
                + " const control = el.closest('[class*=\"control\"]') || el;"
                + " control.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, composed: true, view: window, button: 0, buttons: 1 }));"
                + " await settle();"
                + " listbox = findListbox(); } }"
                + " const menu = listbox ? (listbox.parentElement || listbox) : null;"
                + " const options = listbox ? Array.from(listbox.querySelectorAll('[role=\"option\"]')).slice(0, 200)"
                + ".map(o => ({ id: o.id || '', text: (o.textContent || '').trim() })) : [];"
                + " const loading = !!menu && options.length === 0 && /loading/i.test(menu.textContent || '');"
                + " return { found: true, open: !!listbox || el.getAttribute('aria-expanded') === 'true', loading: loading, options: options };"
                + " })()";
        }

        public async Task ClickAsync(string session, string selector)
        {
            RequireSelector(selector);
            try
            {
                await RunPageCommandAsync("browser click", "click", session, null,
                    new List<string> { selector }).ConfigureAwait(false);
            }
            catch (OpenCliException ex)
            {
                if (!IsHiddenPageError(ex) || !CanDispatchTo(selector))
                    throw;
                await DispatchClickAsync(session, selector).ConfigureAwait(false);
            }
        }

        public async Task CheckAsync(string session, string selector)
        {
            RequireSelector(selector);
            try
            {
                await RunPageCommandAsync("browser check", "check", session, null,
                    new List<string> { selector }).ConfigureAwait(false);
            }
            catch (OpenCliException ex)
            {
                if (!IsHiddenPageError(ex) || !CanDispatchTo(selector))
                    throw;
                await DispatchClickAsync(session, selector, onlyIfUnchecked: true).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// True when OpenCLI refused native mouse or keyboard input because the page is not
        /// visible: the Edge window is minimised or covered (usually by this app).
        /// </summary>
        public static bool IsHiddenPageError(OpenCliException ex)
        {
            return ex != null && ex.Message.IndexOf(HiddenPageMessage, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Builds the fixed script that clicks one element with DOM events, which works while
        /// the page is hidden. Only the selector varies, and it is embedded as a JSON string
        /// literal, so it can never become code.
        /// </summary>
        public static string BuildDispatchClickScript(string selector, bool onlyIfUnchecked)
        {
            return "(() => {"
                + " const el = document.querySelector(" + JsonConvert.SerializeObject(selector) + ");"
                + " if (!el) return { clicked: false };"
                + (onlyIfUnchecked ? " if (el.checked === true) return { clicked: true };" : string.Empty)
                + " el.scrollIntoView({ block: 'center' });"
                + " const r = el.getBoundingClientRect();"
                + " const init = { bubbles: true, cancelable: true, composed: true, view: window, button: 0, buttons: 1,"
                + " clientX: r.left + r.width / 2, clientY: r.top + r.height / 2 };"
                + " const up = Object.assign({}, init, { buttons: 0 });"
                + " try { el.dispatchEvent(new PointerEvent('pointerdown', init)); } catch (e) {}"
                + " el.dispatchEvent(new MouseEvent('mousedown', init));"
                + " if (typeof el.focus === 'function') el.focus();"
                + " try { el.dispatchEvent(new PointerEvent('pointerup', up)); } catch (e) {}"
                + " el.dispatchEvent(new MouseEvent('mouseup', up));"
                + " el.click();"
                + " return { clicked: true };"
                + " })()";
        }

        private async Task DispatchClickAsync(string session, string selector, bool onlyIfUnchecked = false)
        {
            JToken data = await RunPageCommandAsync("browser eval (dom click)", "eval", session, null,
                new List<string> { BuildDispatchClickScript(selector, onlyIfUnchecked) }).ConfigureAwait(false);

            if (!ReadBool(data as JObject ?? new JObject(), "clicked"))
                throw new OpenCliException("selector_not_found", 0, "A field on the form could not be found. Read the page again and retry.");
        }

        /// <summary>Numeric refs only exist inside OpenCLI, so they cannot be clicked from page script.</summary>
        private static bool CanDispatchTo(string selector)
        {
            foreach (char c in selector)
            {
                if (!char.IsDigit(c))
                    return true;
            }
            return false;
        }

        public async Task UploadFileAsync(string session, string selector, string filePath)
        {
            RequireSelector(selector);
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("File path is required.", "filePath");
            if (!System.IO.File.Exists(filePath))
                throw new System.IO.FileNotFoundException("The file to upload was not found.", filePath);

            JToken data = await RunPageCommandAsync("browser upload", "upload", session, null,
                new List<string> { selector, filePath }).ConfigureAwait(false);

            if (!ReadBool(data as JObject ?? new JObject(), "uploaded"))
                throw new OpenCliException("upload_failed", 0, "The file could not be attached to the form. Attach it manually in Edge.");
        }

        private Task<JToken> RunChromeCallAsync(string method, JArray positionalArgs)
        {
            List<string> args = new List<string> { "browser", "chrome", "call" };
            AddProfile(args);
            args.Add("--");
            args.Add(method);
            args.Add(positionalArgs.ToString(Formatting.None));
            return RunAsync("browser chrome call " + method, args);
        }

        private Task<JToken> RunPageCommandAsync(
            string operation,
            string subcommand,
            string session,
            IList<string> options,
            IList<string> positionals)
        {
            if (string.IsNullOrWhiteSpace(session)) throw new ArgumentException("Session name is required.", "session");

            List<string> args = new List<string> { "browser", subcommand, "--session", session };
            AddProfile(args);
            if (options != null)
                args.AddRange(options);

            if (positionals != null && positionals.Count > 0)
            {
                args.Add("--");
                args.AddRange(positionals);
            }

            return RunAsync(operation, args);
        }

        private async Task<JToken> RunAsync(string operation, List<string> args)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            CommandResult result = await _runner.RunAsync(args, TimeoutMilliseconds).ConfigureAwait(false);

            try
            {
                JToken data = OpenCliResultParser.ParseData(result);
                AppLog.Debug(LogComponent, operation, "Completed in " + stopwatch.ElapsedMilliseconds + " ms.");
                return data;
            }
            catch (OpenCliException ex)
            {
                // Code and exit code only: OpenCLI messages can echo field values.
                AppLog.Warning(LogComponent, operation,
                    "Failed after " + stopwatch.ElapsedMilliseconds + " ms. Code: " + ex.Code + ", exit code: " + ex.ExitCode + ".");
                throw;
            }
        }

        private int TimeoutMilliseconds
        {
            get
            {
                int seconds = _settings.TimeoutSeconds > 0 ? _settings.TimeoutSeconds : 60;
                return seconds * 1000;
            }
        }

        private void AddProfile(List<string> args)
        {
            if (!string.IsNullOrWhiteSpace(_settings.Profile))
            {
                args.Add("--profile");
                args.Add(_settings.Profile.Trim());
            }
        }

        private static void RequireSelector(string selector)
        {
            if (string.IsNullOrWhiteSpace(selector)) throw new ArgumentException("Selector is required.", "selector");
        }

        private static bool ReadBool(JObject root, string key)
        {
            JToken token = root[key];
            return token != null && token.Type == JTokenType.Boolean && (bool)token;
        }

        private static int ReadInt(JObject root, string key)
        {
            JToken token = root == null ? null : root[key];
            return token != null && token.Type == JTokenType.Integer ? (int)token : 0;
        }

        private static long ReadLong(JObject root, string key)
        {
            JToken token = root[key];
            return token != null && token.Type == JTokenType.Integer ? (long)token : 0;
        }
    }
}
