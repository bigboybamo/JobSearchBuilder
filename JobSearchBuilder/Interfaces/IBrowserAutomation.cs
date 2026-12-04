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

        /// <summary>Attaches the session to the active tab of the last-focused browser window.</summary>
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

        Task ClickAsync(string session, string selector);

        /// <summary>
        /// Sends one key (<c>ArrowDown</c> or <c>Escape</c>) to an element as page events. Unlike
        /// typing, this works while Edge is covered, and it needs no focus: ArrowDown opens a
        /// searchable dropdown, Escape closes it. Returns false when the element is not found
        /// or the selector is a numeric snapshot ref.
        /// </summary>
        Task<bool> PressKeyAsync(string session, string selector, string key);

        Task CheckAsync(string session, string selector);

        Task UploadFileAsync(string session, string selector, string filePath);
    }
}
