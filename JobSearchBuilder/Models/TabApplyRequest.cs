namespace JobSearchBuilder.Models
{
    /// <summary>One tab the user chose to pre-fill.</summary>
    public class TabApplyRequest
    {
        public BrowserTab Tab { get; set; }

        /// <summary>
        /// "Yes" or "No" when the applicant's sponsorship setting is "Ask each time";
        /// empty to use the saved setting.
        /// </summary>
        public string SponsorshipAnswer { get; set; }

        public TabApplyRequest()
        {
            Tab = new BrowserTab();
            SponsorshipAnswer = string.Empty;
        }
    }
}
