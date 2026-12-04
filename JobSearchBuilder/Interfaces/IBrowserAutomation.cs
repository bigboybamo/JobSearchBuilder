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

        Task CheckAsync(string session, string selector);

        Task UploadFileAsync(string session, string selector, string filePath);
    }
}
