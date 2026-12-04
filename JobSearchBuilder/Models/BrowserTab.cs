namespace JobSearchBuilder.Models
{
    /// <summary>
    /// A browser tab as reported by OpenCLI. <see cref="TabId"/> and <see cref="WindowId"/>
    /// are the browser's native ids and are zero when the source (e.g. "browser bind") omits them.
    /// </summary>
    public class BrowserTab
    {
        public long TabId { get; set; }
        public long WindowId { get; set; }
        public bool Active { get; set; }
        public string Url { get; set; }
        public string Title { get; set; }

        public BrowserTab()
        {
            Url = string.Empty;
            Title = string.Empty;
        }
    }
}
