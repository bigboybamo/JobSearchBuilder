using JobSearchBuilder.Interfaces;
using JobSearchBuilder.Models;
using JobSearchBuilder.Services;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class GatedBrowserAutomationTests
    {
        /// <summary>ReadFormAsync waits on a completion source per call; everything else completes at once.</summary>
        private sealed class BlockingBrowserAutomation : IBrowserAutomation
        {
            private int _running;
            private int _started;

            public readonly List<TaskCompletionSource<FormSnapshot>> Pending = new List<TaskCompletionSource<FormSnapshot>>();
            public int MaxRunning;

            public int Started { get { return Volatile.Read(ref _started); } }

            public async Task<FormSnapshot> ReadFormAsync(string session)
            {
                int index = Interlocked.Increment(ref _started) - 1;
                int running = Interlocked.Increment(ref _running);
                lock (Pending)
                    MaxRunning = Math.Max(MaxRunning, running);
                try
                {
                    return await Pending[index].Task.ConfigureAwait(false);
                }
                finally
                {
                    Interlocked.Decrement(ref _running);
                }
            }

            public Task<BrowserStatus> GetStatusAsync() { return Task.FromResult(new BrowserStatus()); }
            public Task<List<BrowserTab>> FindTabsAsync(IList<string> urlPatterns) { return Task.FromResult(new List<BrowserTab>()); }
            public Task<List<BrowserTab>> FindTabsAsync(IList<string> urlPatterns, bool lastFocusedWindowOnly) { return Task.FromResult(new List<BrowserTab>()); }
            public Task ActivateTabAsync(long tabId) { return Task.FromResult(0); }
            public Task FocusWindowAsync(long windowId) { return Task.FromResult(0); }
            public Task<BrowserTab> BindActiveTabAsync(string session) { return Task.FromResult(new BrowserTab()); }
            public Task UnbindAsync(string session) { return Task.FromResult(0); }
            public Task<bool> FillAsync(string session, string selector, string value) { return Task.FromResult(true); }
            public Task TypeAsync(string session, string selector, string text) { return Task.FromResult(0); }
            public Task SelectAsync(string session, string selector, string option) { return Task.FromResult(0); }
            public Task<List<BrowserElementMatch>> FindByRoleAsync(string session, string role) { return Task.FromResult(new List<BrowserElementMatch>()); }
            public Task<ComboboxOptions> ReadComboboxOptionsAsync(string session, string selector) { return Task.FromResult(new ComboboxOptions()); }
            public Task ClickAsync(string session, string selector) { return Task.FromResult(0); }
            public Task CheckAsync(string session, string selector) { return Task.FromResult(0); }
            public Task UploadFileAsync(string session, string selector, string filePath) { return Task.FromResult(0); }
        }

        private static BlockingBrowserAutomation CreateInner(int calls)
        {
            BlockingBrowserAutomation inner = new BlockingBrowserAutomation();
            for (int i = 0; i < calls; i++)
                inner.Pending.Add(new TaskCompletionSource<FormSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously));
            return inner;
        }

        [Test]
        public async Task ReadFormAsync_LimitOne_SecondCallWaitsForFirst()
        {
            BlockingBrowserAutomation inner = CreateInner(2);
            GatedBrowserAutomation gated = new GatedBrowserAutomation(inner, 1);

            Task<FormSnapshot> first = gated.ReadFormAsync("jobsearchbuilder-1");
            Task<FormSnapshot> second = gated.ReadFormAsync("jobsearchbuilder-2");

            Assert.That(inner.Started, Is.EqualTo(1), "The second call must wait at the gate.");

            inner.Pending[0].SetResult(new FormSnapshot());
            inner.Pending[1].SetResult(new FormSnapshot());
            await Task.WhenAll(first, second);

            Assert.That(inner.Started, Is.EqualTo(2));
            Assert.That(inner.MaxRunning, Is.EqualTo(1));
        }

        [Test]
        public async Task ReadFormAsync_LimitTwo_BothRunAtOnce()
        {
            BlockingBrowserAutomation inner = CreateInner(2);
            GatedBrowserAutomation gated = new GatedBrowserAutomation(inner, 2);

            Task<FormSnapshot> first = gated.ReadFormAsync("jobsearchbuilder-1");
            Task<FormSnapshot> second = gated.ReadFormAsync("jobsearchbuilder-2");

            Assert.That(inner.Started, Is.EqualTo(2));

            inner.Pending[0].SetResult(new FormSnapshot());
            inner.Pending[1].SetResult(new FormSnapshot());
            await Task.WhenAll(first, second);
            Assert.That(inner.MaxRunning, Is.EqualTo(2));
        }

        [Test]
        public void ReadFormAsync_InnerThrows_GateReleased()
        {
            InMemoryBrowserAutomation inner = new InMemoryBrowserAutomation();
            inner.FailOn["readForm"] = new OpenCliException("x", 1, "boom");
            GatedBrowserAutomation gated = new GatedBrowserAutomation(inner, 1);

            Assert.ThrowsAsync<OpenCliException>(() => gated.ReadFormAsync("s"));
            Assert.ThrowsAsync<OpenCliException>(() => gated.ReadFormAsync("s"), "A second call must not hang on the gate.");
        }

        [Test]
        public void Constructor_LimitBelowOne_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new GatedBrowserAutomation(new InMemoryBrowserAutomation(), 0));
        }
    }
}
