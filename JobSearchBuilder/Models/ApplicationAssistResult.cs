using System.Collections.Generic;
using System.Linq;

namespace JobSearchBuilder.Models
{
    /// <summary>
    /// Summary of one pre-fill run. The application is never submitted; the user reviews
    /// the form in the browser and submits it themselves.
    /// </summary>
    public class ApplicationAssistResult
    {
        public string Platform { get; set; }
        public string Url { get; set; }
        public string JobTitle { get; set; }
        public List<ApplicationFieldOutcome> Fields { get; set; }
        public List<string> Warnings { get; set; }

        public ApplicationAssistResult()
        {
            Platform = string.Empty;
            Url = string.Empty;
            JobTitle = string.Empty;
            Fields = new List<ApplicationFieldOutcome>();
            Warnings = new List<string>();
        }

        public int Count(FieldOutcomeStatus status)
        {
            return Fields.Count(f => f.Status == status);
        }

        /// <summary>Required fields that still need the user's attention.</summary>
        public List<ApplicationFieldOutcome> RequiredStillOpen
        {
            get
            {
                return Fields
                    .Where(f => f.Required && (f.Status == FieldOutcomeStatus.Skipped || f.Status == FieldOutcomeStatus.Failed))
                    .ToList();
            }
        }
    }
}
