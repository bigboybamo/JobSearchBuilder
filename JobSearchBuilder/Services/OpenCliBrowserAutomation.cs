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

        public async Task<List<BrowserTab>> FindTabsAsync(IList<string> urlPatterns)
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

            string queryJson = new JArray(new JObject(new JProperty("url", patterns))).ToString(Formatting.None);

            List<string> args = new List<string> { "browser", "chrome", "call" };
            AddProfile(args);
            args.Add("--");
            args.Add("tabs.query");
            args.Add(queryJson);

            JToken data = await RunAsync("browser chrome call tabs.query", args).ConfigureAwait(false);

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

        public async Task<BrowserTab> BindActiveTabAsync(string session)
        {
            JToken data = await RunPageCommandAsync("browser bind", "bind", session, null, null).ConfigureAwait(false);
            JObject root = data as JObject ?? new JObject();
            return new BrowserTab
            {
                Active = true,
                Url = (string)root["url"] ?? string.Empty,
                Title = (string)root["title"] ?? string.Empty
            };
        }

        public async Task UnbindAsync(string session)
        {
            await RunPageCommandAsync("browser unbind", "unbind", session, null, null).ConfigureAwait(false);
        }

        public async Task<FormSnapshot> ReadFormAsync(string session)
        {
            JToken data = await RunPageCommandAsync("browser state", "state", session, null, null).ConfigureAwait(false);
            JObject root = data as JObject ?? new JObject();

            FormSnapshot snapshot = FormSnapshotParser.Parse((string)root["snapshot"] ?? string.Empty);
            string url = (string)root["url"];
            if (!string.IsNullOrWhiteSpace(url))
                snapshot.Url = url;
            return snapshot;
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
            await RunPageCommandAsync("browser type", "type", session, null,
                new List<string> { selector, text ?? string.Empty }).ConfigureAwait(false);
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

        public async Task ClickAsync(string session, string selector)
        {
            RequireSelector(selector);
            await RunPageCommandAsync("browser click", "click", session, null,
                new List<string> { selector }).ConfigureAwait(false);
        }

        public async Task CheckAsync(string session, string selector)
        {
            RequireSelector(selector);
            await RunPageCommandAsync("browser check", "check", session, null,
                new List<string> { selector }).ConfigureAwait(false);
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

        private static long ReadLong(JObject root, string key)
        {
            JToken token = root[key];
            return token != null && token.Type == JTokenType.Integer ? (long)token : 0;
        }
    }
}
