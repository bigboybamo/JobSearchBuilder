using JobSearchBuilder.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace JobSearchBuilder.Interfaces
{
    /// <summary>
    /// Drives the user's browser for application pre-fill. Deliberately has no "submit"
    /// operation: submitting an application is always left to the user.
    /// Page operations take a named session that was attached with <see cref="BindActiveTabAsync"/>.
    /// </summary>
    public interface IBrowserAutomation
    {
        Task<BrowserStatus> GetStatusAsync();

        /// <summary>
        /// Lists tabs whose URL matches one of the given match patterns
        /// (e.g. "*://job-boards.greenhouse.io/*"). Never queries tabs without a pattern.
        /// </summary>
        Task<List<BrowserTab>> FindTabsAsync(IList<string> urlPatterns);

        /// <summary>
        /// Like <see cref="FindTabsAsync(IList{string})"/>; when <paramref name="lastFocusedWindowOnly"/>
        /// is true, only tabs in the last-focused browser window are listed.
        /// </summary>
        Task<List<BrowserTab>> FindTabsAsync(IList<string> urlPatterns, bool lastFocusedWindowOnly);

        /// <summary>
        /// Makes a tab the active tab of its window. Used only for tabs the user chose, so that
        /// <see cref="BindActiveTabAsync"/> can attach to them. Refused for a tab already bound to a session.
        /// </summary>
        Task ActivateTabAsync(long tabId);

        /// <summary>Focuses a browser window. Refused while the window holds a bound tab.</summary>
        Task FocusWindowAsync(long windowId);

        /// <summary>
        /// Attaches the session to the active tab of the last-focused browser window and returns
        /// that tab. Its <see cref="BrowserTab.TabId"/> is zero when OpenCLI does not report it.
        /// </summary>
        Task<BrowserTab> BindActiveTabAsync(string session);

        /// <summary>Detaches the session without closing the user's tab.</summary>
        Task UnbindAsync(string session);

        Task<FormSnapshot> ReadFormAsync(string session);

        /// <summary>Sets a text value exactly. Returns true when OpenCLI verified the value stuck.</summary>
        Task<bool> FillAsync(string session, string selector, string value);

        Task TypeAsync(string session, string selector, string text);

        /// <summary>Chooses an option in a native &lt;select&gt; element by its visible text.</summary>
        Task SelectAsync(string session, string selector, string option);

        Task<List<BrowserElementMatch>> FindByRoleAsync(string session, string role);

        /// <summary>
        /// Opens a searchable dropdown's list if it is closed, then reads the options of the
        /// list that belongs to that field. Works while the browser window is covered, when
        /// native mouse and keyboard input is refused. Never chooses an option.
        /// </summary>
        Task<ComboboxOptions> ReadComboboxOptionsAsync(string session, string selector);

        Task ClickAsync(string session, string selector);

        Task CheckAsync(string session, string selector);

        Task UploadFileAsync(string session, string selector, string filePath);
    }
}
