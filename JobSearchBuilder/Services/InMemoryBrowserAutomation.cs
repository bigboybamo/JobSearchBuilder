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
        public bool FillVerifies { get; set; }
        public Exception NextException { get; set; }

        /// <summary>Forms returned by successive ReadFormAsync calls; <see cref="Form"/> once empty.</summary>
        public Queue<FormSnapshot> FormSequence { get; private set; }

        /// <summary>Exceptions thrown every time the named operation (e.g. "fill") is called.</summary>
        public Dictionary<string, Exception> FailOn { get; private set; }

        public List<Call> Calls { get; private set; }
        public IList<string> LastUrlPatterns { get; private set; }

        public InMemoryBrowserAutomation()
        {
            Status = new BrowserStatus { DaemonRunning = true, ExtensionConnected = true };
            Tabs = new List<BrowserTab>();
            ActiveTab = new BrowserTab();
            Form = new FormSnapshot();
            RoleMatches = new List<BrowserElementMatch>();
            FillVerifies = true;
            FormSequence = new Queue<FormSnapshot>();
            FailOn = new Dictionary<string, Exception>(StringComparer.Ordinal);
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

        public Task<BrowserTab> BindActiveTabAsync(string session)
        {
            Record("bind", session, null, null);
            return Task.FromResult(ActiveTab);
        }

        public Task UnbindAsync(string session)
        {
            Record("unbind", session, null, null);
            return Task.FromResult(0);
        }

        public Task<FormSnapshot> ReadFormAsync(string session)
        {
            Record("readForm", session, null, null);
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
            Calls.Add(new Call { Operation = operation, Session = session, Selector = selector, Value = value });

            Exception failure;
            if (FailOn.TryGetValue(operation, out failure))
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
