using JobSearchBuilder.Interfaces;
using JobSearchBuilder.Models;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// Scripted test double for <see cref="IBrowserAutomation"/>, in the same style as
    /// <see cref="InMemoryLlmProvider"/>. Every call is recorded in <see cref="Calls"/>.
    /// </summary>
    public class InMemoryBrowserAutomation : IBrowserAutomation
    {
        public class Call
        {
            public string Operation { get; set; }
            public string Session { get; set; }
            public string Selector { get; set; }
            public string Value { get; set; }
        }

        public BrowserStatus Status { get; set; }
        public List<BrowserTab> Tabs { get; set; }
        public BrowserTab ActiveTab { get; set; }
        public FormSnapshot Form { get; set; }
        public List<BrowserElementMatch> RoleMatches { get; set; }

        /// <summary>
        /// Results of successive ReadComboboxOptionsAsync calls; once empty, <see cref="ComboboxOptions"/>.
        /// </summary>
        public Queue<ComboboxOptions> ComboboxReads { get; private set; }

        /// <summary>
        /// Returned by ReadComboboxOptionsAsync when <see cref="ComboboxReads"/> is empty. Defaults
        /// to "not found", so callers fall back to <see cref="RoleMatches"/>.
        /// </summary>
        public ComboboxOptions ComboboxOptions { get; set; }
        public bool FillVerifies { get; set; }
        public Exception NextException { get; set; }

        /// <summary>Forms returned by successive ReadFormAsync calls; <see cref="Form"/> once empty.</summary>
        public Queue<FormSnapshot> FormSequence { get; private set; }

        /// <summary>
        /// Forms keyed by session name. When a session has an entry, ReadFormAsync returns it
        /// instead of <see cref="Form"/>.
        /// </summary>
        public Dictionary<string, FormSnapshot> FormsBySession { get; private set; }

        /// <summary>
        /// When set, ActivateTabAsync makes the matching tab in <see cref="Tabs"/> the
        /// <see cref="ActiveTab"/>, so a later bind returns it.
        /// </summary>
        public bool ActivateUpdatesActiveTab { get; set; }

        /// <summary>
        /// Tabs returned by successive BindActiveTabAsync calls; <see cref="ActiveTab"/> once empty.
        /// Simulates the user switching tabs between activate and bind.
        /// </summary>
        public Queue<BrowserTab> BindResults { get; private set; }

        /// <summary>
        /// Called with the session name after each bind, e.g. to change <see cref="ActiveTab"/>
        /// as if the user switched tabs right after the bind.
        /// </summary>
        public Action<string> AfterBind { get; set; }

        /// <summary>Exceptions thrown every time the named operation (e.g. "fill") is called.</summary>
        public Dictionary<string, Exception> FailOn { get; private set; }

        /// <summary>Exceptions thrown by every page operation of the named session.</summary>
        public Dictionary<string, Exception> FailOnSession { get; private set; }

        public List<Call> Calls { get; private set; }
        public IList<string> LastUrlPatterns { get; private set; }

        public InMemoryBrowserAutomation()
        {
            Status = new BrowserStatus { DaemonRunning = true, ExtensionConnected = true };
            Tabs = new List<BrowserTab>();
            ActiveTab = new BrowserTab();
            Form = new FormSnapshot();
            RoleMatches = new List<BrowserElementMatch>();
            ComboboxReads = new Queue<ComboboxOptions>();
            ComboboxOptions = new ComboboxOptions();
            FillVerifies = true;
            FormSequence = new Queue<FormSnapshot>();
            FormsBySession = new Dictionary<string, FormSnapshot>(StringComparer.Ordinal);
            ActivateUpdatesActiveTab = true;
            BindResults = new Queue<BrowserTab>();
            FailOn = new Dictionary<string, Exception>(StringComparer.Ordinal);
            FailOnSession = new Dictionary<string, Exception>(StringComparer.Ordinal);
            Calls = new List<Call>();
        }

        public Task<BrowserStatus> GetStatusAsync()
        {
            Record("status", null, null, null);
            return Task.FromResult(Status);
        }

        public Task<List<BrowserTab>> FindTabsAsync(IList<string> urlPatterns)
        {
            LastUrlPatterns = urlPatterns;
            Record("findTabs", null, null, null);
            return Task.FromResult(new List<BrowserTab>(Tabs));
        }

        public Task<List<BrowserTab>> FindTabsAsync(IList<string> urlPatterns, bool lastFocusedWindowOnly)
        {
            if (!lastFocusedWindowOnly)
                return FindTabsAsync(urlPatterns);

            // The window in front is the active tab's window; Active follows ActiveTab.
            LastUrlPatterns = urlPatterns;
            Record("findTabsFocusedWindow", null, null, null);
            List<BrowserTab> inWindow = new List<BrowserTab>();
            foreach (BrowserTab tab in Tabs)
            {
                if (tab.WindowId != ActiveTab.WindowId)
                    continue;
                inWindow.Add(new BrowserTab
                {
                    TabId = tab.TabId,
                    WindowId = tab.WindowId,
                    Active = tab.TabId == ActiveTab.TabId,
                    Url = tab.Url,
                    Title = tab.Title
                });
            }
            return Task.FromResult(inWindow);
        }

        public Task ActivateTabAsync(long tabId)
        {
            Record("activateTab", null, null, tabId.ToString());
            if (ActivateUpdatesActiveTab)
            {
                BrowserTab tab = Tabs.Find(t => t.TabId == tabId);
                if (tab != null)
                    ActiveTab = tab;
            }
            return Task.FromResult(0);
        }

        public Task FocusWindowAsync(long windowId)
        {
            Record("focusWindow", null, null, windowId.ToString());
            return Task.FromResult(0);
        }

        public Task<BrowserTab> BindActiveTabAsync(string session)
        {
            Record("bind", session, null, null);
            BrowserTab bound = BindResults.Count > 0 ? BindResults.Dequeue() : ActiveTab;
            if (AfterBind != null)
                AfterBind(session);
            return Task.FromResult(bound);
        }

        public Task UnbindAsync(string session)
        {
            Record("unbind", session, null, null);
            return Task.FromResult(0);
        }

        public Task<FormSnapshot> ReadFormAsync(string session)
        {
            Record("readForm", session, null, null);
            FormSnapshot sessionForm;
            if (session != null && FormsBySession.TryGetValue(session, out sessionForm))
                return Task.FromResult(sessionForm);
            return Task.FromResult(FormSequence.Count > 0 ? FormSequence.Dequeue() : Form);
        }

        public Task<bool> FillAsync(string session, string selector, string value)
        {
            Record("fill", session, selector, value);
            return Task.FromResult(FillVerifies);
        }

        public Task TypeAsync(string session, string selector, string text)
        {
            Record("type", session, selector, text);
            return Task.FromResult(0);
        }

        public Task SelectAsync(string session, string selector, string option)
        {
            Record("select", session, selector, option);
            return Task.FromResult(0);
        }

        public Task<List<BrowserElementMatch>> FindByRoleAsync(string session, string role)
        {
            Record("findByRole", session, null, role);
            return Task.FromResult(new List<BrowserElementMatch>(RoleMatches));
        }

        public Task<ComboboxOptions> ReadComboboxOptionsAsync(string session, string selector)
        {
            Record("comboboxOptions", session, selector, null);
            return Task.FromResult(ComboboxReads.Count > 0 ? ComboboxReads.Dequeue() : ComboboxOptions);
        }

        public Task ClickAsync(string session, string selector)
        {
            Record("click", session, selector, null);
            return Task.FromResult(0);
        }

        public Task CheckAsync(string session, string selector)
        {
            Record("check", session, selector, null);
            return Task.FromResult(0);
        }

        public Task UploadFileAsync(string session, string selector, string filePath)
        {
            Record("upload", session, selector, filePath);
            return Task.FromResult(0);
        }

        private void Record(string operation, string session, string selector, string value)
        {
            lock (Calls)
                Calls.Add(new Call { Operation = operation, Session = session, Selector = selector, Value = value });

            Exception failure;
            if (FailOn.TryGetValue(operation, out failure))
                throw failure;
            if (session != null && operation != "bind" && operation != "unbind" && FailOnSession.TryGetValue(session, out failure))
                throw failure;

            if (NextException != null)
            {
                Exception exception = NextException;
                NextException = null;
                throw exception;
            }
        }
    }
}
