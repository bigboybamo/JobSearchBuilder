using JobSearchBuilder.Interfaces;
using JobSearchBuilder.Models;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// Wraps an <see cref="IBrowserAutomation"/> so that at most a fixed number of browser
    /// operations run at the same time. With a limit of one, operations from several tab
    /// sessions take turns while the AI calls between them still run in parallel.
    /// </summary>
    public class GatedBrowserAutomation : IBrowserAutomation
    {
        private readonly IBrowserAutomation _inner;
        private readonly SemaphoreSlim _gate;

        public GatedBrowserAutomation(IBrowserAutomation inner, int maxConcurrentOperations)
        {
            if (inner == null) throw new ArgumentNullException("inner");
            if (maxConcurrentOperations < 1)
                throw new ArgumentOutOfRangeException("maxConcurrentOperations", "At least one operation must be allowed.");

            _inner = inner;
            _gate = new SemaphoreSlim(maxConcurrentOperations, maxConcurrentOperations);
        }

        public Task<BrowserStatus> GetStatusAsync()
        {
            return RunAsync(() => _inner.GetStatusAsync());
        }

        public Task<List<BrowserTab>> FindTabsAsync(IList<string> urlPatterns)
        {
            return RunAsync(() => _inner.FindTabsAsync(urlPatterns));
        }

        public Task<List<BrowserTab>> FindTabsAsync(IList<string> urlPatterns, bool lastFocusedWindowOnly)
        {
            return RunAsync(() => _inner.FindTabsAsync(urlPatterns, lastFocusedWindowOnly));
        }

        public Task ActivateTabAsync(long tabId)
        {
            return RunAsync(() => _inner.ActivateTabAsync(tabId));
        }

        public Task FocusWindowAsync(long windowId)
        {
            return RunAsync(() => _inner.FocusWindowAsync(windowId));
        }

        public Task<BrowserTab> BindActiveTabAsync(string session)
        {
            return RunAsync(() => _inner.BindActiveTabAsync(session));
        }

        public Task UnbindAsync(string session)
        {
            return RunAsync(() => _inner.UnbindAsync(session));
        }

        public Task<FormSnapshot> ReadFormAsync(string session)
        {
            return RunAsync(() => _inner.ReadFormAsync(session));
        }

        public Task<bool> FillAsync(string session, string selector, string value)
        {
            return RunAsync(() => _inner.FillAsync(session, selector, value));
        }

        public Task TypeAsync(string session, string selector, string text)
        {
            return RunAsync(() => _inner.TypeAsync(session, selector, text));
        }

        public Task SelectAsync(string session, string selector, string option)
        {
            return RunAsync(() => _inner.SelectAsync(session, selector, option));
        }

        public Task<List<BrowserElementMatch>> FindByRoleAsync(string session, string role)
        {
            return RunAsync(() => _inner.FindByRoleAsync(session, role));
        }

        public Task<ComboboxOptions> ReadComboboxOptionsAsync(string session, string selector)
        {
            return RunAsync(() => _inner.ReadComboboxOptionsAsync(session, selector));
        }

        public Task ClickAsync(string session, string selector)
        {
            return RunAsync(() => _inner.ClickAsync(session, selector));
        }

        public Task CheckAsync(string session, string selector)
        {
            return RunAsync(() => _inner.CheckAsync(session, selector));
        }

        public Task UploadFileAsync(string session, string selector, string filePath)
        {
            return RunAsync(() => _inner.UploadFileAsync(session, selector, filePath));
        }

        private async Task RunAsync(Func<Task> operation)
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                await operation().ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task<T> RunAsync<T>(Func<Task<T>> operation)
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                return await operation().ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }
    }
}
