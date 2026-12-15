using JobSearchBuilder.Interfaces;
using JobSearchBuilder.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// Pre-fills several job application tabs the user chose. OpenCLI can only attach to the
    /// tab in front, so each chosen tab is brought to the front once, attached to its own
    /// session and filled in the background while the next one is attached. Nothing is submitted.
    /// </summary>
    /// <remarks>
    /// OpenCLI refuses to switch or focus a window that holds an attached tab, so tabs are
    /// attached window by window, starting with the window already in front.
    /// </remarks>
    public class MultiTabApplyService
    {
        private const string LogComponent = "ApplyAssist";

        public const string TabChangedMessage = "You switched tabs while this application was being attached. Click Apply to retry it.";

        /// <summary>
        /// How many times a tab is brought to the front and attached before it is reported as
        /// failed. A quick tab switch between the two steps attaches the wrong tab once.
        /// </summary>
        public const int MaxAttachAttempts = 3;

        private readonly IBrowserAutomation _browser;
        private readonly ApplicationAssistService _assist;

        public MultiTabApplyService(IBrowserAutomation browser, ApplicationAssistService assist)
        {
            if (browser == null) throw new ArgumentNullException("browser");
            if (assist == null) throw new ArgumentNullException("assist");

            _browser = browser;
            _assist = assist;
        }

        /// <summary>
        /// Attaches and fills every requested tab. Never throws for a single tab: each one
        /// ends as Done, Failed or Cancelled through <paramref name="progress"/>.
        /// </summary>
        public async Task RunAsync(
            ApplicantProfile applicant,
            IList<TabApplyRequest> requests,
            IProgress<TabApplyProgress> progress,
            CancellationToken cancellationToken)
        {
            if (applicant == null) throw new ArgumentNullException("applicant");
            if (requests == null) throw new ArgumentNullException("requests");

            List<TabApplyRequest> chosen = requests.Where(r => r != null && r.Tab != null && r.Tab.TabId > 0).ToList();
            foreach (TabApplyRequest request in chosen)
                Report(progress, request.Tab.TabId, TabApplyState.Queued, null, null);

            AppLog.Info(LogComponent, "MultiTab", "Started for " + chosen.Count + " tab(s).");

            long currentWindow = await GetFrontWindowIdAsync().ConfigureAwait(false);

            // Stable sort: the window in front first, then the others in the order chosen.
            List<IGrouping<long, TabApplyRequest>> windows = chosen
                .GroupBy(r => r.Tab.WindowId)
                .OrderBy(g => g.Key == currentWindow ? 0 : 1)
                .ToList();

            List<Task> fills = new List<Task>();
            foreach (IGrouping<long, TabApplyRequest> window in windows)
            {
                foreach (TabApplyRequest request in window)
                {
                    long tabId = request.Tab.TabId;
                    if (cancellationToken.IsCancellationRequested)
                    {
                        Report(progress, tabId, TabApplyState.Cancelled, null, null);
                        continue;
                    }

                    Report(progress, tabId, TabApplyState.Attaching, null, null);
                    string session = ApplicationAssistService.SessionFor(tabId);

                    BrowserTab bound;
                    try
                    {
                        if (window.Key > 0 && window.Key != currentWindow)
                        {
                            await _browser.FocusWindowAsync(window.Key).ConfigureAwait(false);
                            currentWindow = window.Key;
                        }

                        bound = await AttachAsync(request.Tab, session).ConfigureAwait(false);
                    }
                    catch (OpenCliException ex)
                    {
                        AppLog.Warning(LogComponent, "MultiTab", "Attach failed. Code: " + ex.Code + ", exit code: " + ex.ExitCode + ".");
                        Report(progress, tabId, TabApplyState.Failed, ex.Message, null);
                        continue;
                    }

                    if (bound == null)
                    {
                        AppLog.Warning(LogComponent, "MultiTab", "Attach failed: a different tab was attached on every attempt.");
                        Report(progress, tabId, TabApplyState.Failed, TabChangedMessage, null);
                        continue;
                    }

                    Report(progress, tabId, TabApplyState.Filling, null, null);
                    fills.Add(FillAsync(CopyFor(applicant, request), session, bound, progress, cancellationToken));
                }
            }

            await Task.WhenAll(fills).ConfigureAwait(false);
            AppLog.Info(LogComponent, "MultiTab", "Finished for " + chosen.Count + " tab(s).");
        }

        /// <summary>
        /// Brings the tab to the front and attaches the session to it, retrying when a different
        /// tab got attached (the user switched tabs between the two steps). Returns null, with the
        /// session detached, when every attempt attached a different tab.
        /// </summary>
        /// <remarks>
        /// Only the tab the session attached to is checked, never the tab in front now: the user
        /// may move to another tab as soon as the bind is done without affecting the fill.
        /// </remarks>
        private async Task<BrowserTab> AttachAsync(BrowserTab requested, string session)
        {
            for (int attempt = 1; attempt <= MaxAttachAttempts; attempt++)
            {
                if (attempt > 1)
                    await RefocusWindowQuietlyAsync(requested.WindowId).ConfigureAwait(false);

                await _browser.ActivateTabAsync(requested.TabId).ConfigureAwait(false);
                BrowserTab bound = await _browser.BindActiveTabAsync(session).ConfigureAwait(false);

                bool matches;
                try
                {
                    matches = await IsRequestedTabAsync(requested.TabId, bound).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Never leave a session attached to a tab that was not confirmed.
                    await UnbindQuietlyAsync(session).ConfigureAwait(false);
                    throw;
                }

                if (matches)
                {
                    return new BrowserTab
                    {
                        TabId = requested.TabId,
                        WindowId = requested.WindowId,
                        Active = true,
                        Url = bound.Url,
                        Title = string.IsNullOrEmpty(bound.Title) ? requested.Title : bound.Title
                    };
                }

                await UnbindQuietlyAsync(session).ConfigureAwait(false);
                AppLog.Debug(LogComponent, "MultiTab", "Attempt " + attempt + " of " + MaxAttachAttempts + " attached a different tab.");
            }
            return null;
        }

        /// <summary>
        /// Brings the job tab's window back to the front before a retry, in case the user moved
        /// to another window. OpenCLI refuses this while the window holds an attached tab; the
        /// retry then goes ahead without it.
        /// </summary>
        private async Task RefocusWindowQuietlyAsync(long windowId)
        {
            if (windowId <= 0)
                return;
            try
            {
                await _browser.FocusWindowAsync(windowId).ConfigureAwait(false);
            }
            catch (OpenCliException)
            {
                // Expected once a tab in that window is attached; the tab check still guards the fill.
            }
        }

        /// <summary>
        /// Whether the session attached to the requested tab. OpenCLI reports the attached tab's
        /// id when its extension is new enough; otherwise the attached URL must belong to the
        /// requested tab and to no other open job tab, since two tabs with the same URL cannot
        /// be told apart.
        /// </summary>
        private async Task<bool> IsRequestedTabAsync(long tabId, BrowserTab bound)
        {
            if (bound == null)
                return false;
            if (bound.TabId > 0)
                return bound.TabId == tabId;
            if (string.IsNullOrEmpty(bound.Url))
                return false;

            List<BrowserTab> tabs = await _browser.FindTabsAsync(SupportedAtsPlatforms.TabUrlPatterns, false).ConfigureAwait(false);
            List<BrowserTab> sameUrl = tabs.Where(t => SameUrl(t.Url, bound.Url)).ToList();
            return sameUrl.Count == 1 && sameUrl[0].TabId == tabId;
        }

        private async Task FillAsync(
            ApplicantProfile applicant,
            string session,
            BrowserTab tab,
            IProgress<TabApplyProgress> progress,
            CancellationToken cancellationToken)
        {
            try
            {
                ApplicationAssistResult result = await _assist.PrefillBoundTabAsync(applicant, session, tab, cancellationToken).ConfigureAwait(false);
                Report(progress, tab.TabId, TabApplyState.Done, null, result);
            }
            catch (OperationCanceledException)
            {
                Report(progress, tab.TabId, TabApplyState.Cancelled, null, null);
            }
            catch (OpenCliException ex)
            {
                AppLog.Warning(LogComponent, "MultiTab", "Fill failed. Code: " + ex.Code + ", exit code: " + ex.ExitCode + ".");
                Report(progress, tab.TabId, TabApplyState.Failed, ex.Message, null);
            }
            catch (InvalidOperationException ex)
            {
                // Expected stops (no form, wrong page, missing details) carry a user-facing message.
                AppLog.Warning(LogComponent, "MultiTab", "Fill stopped: " + ex.Message);
                Report(progress, tab.TabId, TabApplyState.Failed, ex.Message, null);
            }
            catch (Exception ex)
            {
                AppLog.Error(LogComponent, "MultiTab", "Fill failed.", ex);
                Report(progress, tab.TabId, TabApplyState.Failed, "Could not fill this application: " + ex.Message, null);
            }
        }

        private async Task<long> GetFrontWindowIdAsync()
        {
            try
            {
                List<BrowserTab> front = await _browser.FindTabsAsync(SupportedAtsPlatforms.TabUrlPatterns, true).ConfigureAwait(false);
                return front.Select(t => t.WindowId).FirstOrDefault();
            }
            catch (OpenCliException)
            {
                // Unknown: every window is then focused before its first tab, which still works.
                return 0;
            }
        }

        private async Task UnbindQuietlyAsync(string session)
        {
            try
            {
                await _browser.UnbindAsync(session).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Best effort: detaching never changes the user's tab.
            }
        }

        private static ApplicantProfile CopyFor(ApplicantProfile applicant, TabApplyRequest request)
        {
            ApplicantProfile copy = applicant.Clone();
            if (!string.IsNullOrWhiteSpace(request.SponsorshipAnswer))
                copy.RequiresSponsorship = request.SponsorshipAnswer.Trim();
            return copy;
        }

        private static bool SameUrl(string a, string b)
        {
            return string.Equals((a ?? string.Empty).TrimEnd('/'), (b ?? string.Empty).TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
        }

        private static void Report(IProgress<TabApplyProgress> progress, long tabId, TabApplyState state, string message, ApplicationAssistResult result)
        {
            if (progress == null)
                return;
            progress.Report(new TabApplyProgress { TabId = tabId, State = state, Message = message ?? string.Empty, Result = result });
        }
    }
}
