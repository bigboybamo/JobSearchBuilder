using System;
using System.Collections.Generic;

namespace JobSearchBuilder.Models
{
    /// <summary>
    /// The user's own details used to pre-fill job applications. Stored locally in
    /// %LOCALAPPDATA%\JobSearchBuilder\applicant.json; never logged and never sent to the
    /// LLM except as field names (see <see cref="ApplicantFieldKeys"/>).
    /// </summary>
    public class ApplicantProfile
    {
        public const string ChoiceYes = "Yes";
        public const string ChoiceNo = "No";
        public const string ChoiceDecline = "Decline to self-identify";

        /// <summary>Sponsorship setting meaning "ask me before filling each application".</summary>
        public const string SponsorshipAskEachTime = "Ask each time";

        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string Email { get; set; }
        public string Phone { get; set; }
        public string City { get; set; }
        public string Country { get; set; }

        /// <summary>
        /// Location as dropdowns list it, e.g. "Lagos, Nigeria". When empty, city and country
        /// are combined instead.
        /// </summary>
        public string Location { get; set; }

        public string LinkedInUrl { get; set; }
        public string GitHubUrl { get; set; }
        public string PortfolioUrl { get; set; }
        public string CurrentCompany { get; set; }
        public string CurrentTitle { get; set; }
        public string WorkAuthorization { get; set; }

        /// <summary>"Yes", "No", <see cref="SponsorshipAskEachTime"/>, or empty when not set.</summary>
        public string RequiresSponsorship { get; set; }

        /// <summary>
        /// Answer to "Are you authorized to work in the country of this role without sponsorship?":
        /// "Yes", "No", or empty when not set.
        /// </summary>
        public string AuthorizedToWork { get; set; }

        /// <summary>Voluntary self-identification (US EEO). Free text, e.g. "Male", or <see cref="ChoiceDecline"/>.</summary>
        public string Gender { get; set; }

        /// <summary>"Yes", "No", <see cref="ChoiceDecline"/>, or empty when not set.</summary>
        public string HispanicOrLatino { get; set; }

        /// <summary>"Yes" (protected veteran), "No", <see cref="ChoiceDecline"/>, or empty when not set.</summary>
        public string VeteranStatus { get; set; }

        /// <summary>"Yes", "No", <see cref="ChoiceDecline"/>, or empty when not set.</summary>
        public string DisabilityStatus { get; set; }

        public string NoticePeriod { get; set; }
        public string SalaryExpectation { get; set; }
        public string ResumePath { get; set; }
        public string CoverLetterPath { get; set; }

        /// <summary>Short background used only as context when writing answers to custom questions.</summary>
        public string ProfessionalSummary { get; set; }

        /// <summary>Saved answers to recurring questions, keyed by question text.</summary>
        public Dictionary<string, string> StandardAnswers { get; set; }

        public ApplicantProfile()
        {
            FirstName = string.Empty;
            LastName = string.Empty;
            Email = string.Empty;
            Phone = string.Empty;
            City = string.Empty;
            Country = string.Empty;
            Location = string.Empty;
            LinkedInUrl = string.Empty;
            GitHubUrl = string.Empty;
            PortfolioUrl = string.Empty;
            CurrentCompany = string.Empty;
            CurrentTitle = string.Empty;
            WorkAuthorization = string.Empty;
            RequiresSponsorship = string.Empty;
            AuthorizedToWork = string.Empty;
            Gender = string.Empty;
            HispanicOrLatino = string.Empty;
            VeteranStatus = string.Empty;
            DisabilityStatus = string.Empty;
            NoticePeriod = string.Empty;
            SalaryExpectation = string.Empty;
            ResumePath = string.Empty;
            CoverLetterPath = string.Empty;
            ProfessionalSummary = string.Empty;
            StandardAnswers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>A copy that can be changed (e.g. a per-job sponsorship answer) without touching this one.</summary>
        public ApplicantProfile Clone()
        {
            ApplicantProfile copy = (ApplicantProfile)MemberwiseClone();
            copy.StandardAnswers = new Dictionary<string, string>(
                StandardAnswers ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
            return copy;
        }

        public string FullName
        {
            get { return ((FirstName ?? string.Empty).Trim() + " " + (LastName ?? string.Empty).Trim()).Trim(); }
        }

        /// <summary>The saved location, or "City, Country" when no location is saved.</summary>
        public string GetEffectiveLocation()
        {
            if (!string.IsNullOrWhiteSpace(Location))
                return Location.Trim();

            string city = (City ?? string.Empty).Trim();
            string country = (Country ?? string.Empty).Trim();
            if (city.Length > 0 && country.Length > 0)
                return city + ", " + country;
            return city.Length > 0 ? city : country;
        }

        /// <summary>True when the user wants to be asked about sponsorship for each application.</summary>
        public bool AsksSponsorshipEachTime()
        {
            return string.Equals((RequiresSponsorship ?? string.Empty).Trim(), SponsorshipAskEachTime, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Text values that can be typed into a form, keyed by <see cref="ApplicantFieldKeys"/>.
        /// Empty values are omitted. Files (resume, cover letter) and the professional summary
        /// are not included: files are uploaded, and the summary is generation context only.
        /// </summary>
        public Dictionary<string, string> GetFieldValues()
        {
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Add(values, ApplicantFieldKeys.FirstName, FirstName);
            Add(values, ApplicantFieldKeys.LastName, LastName);
            Add(values, ApplicantFieldKeys.FullName, FullName);
            Add(values, ApplicantFieldKeys.Email, Email);
            Add(values, ApplicantFieldKeys.Phone, Phone);
            Add(values, ApplicantFieldKeys.City, City);
            Add(values, ApplicantFieldKeys.Country, Country);
            Add(values, ApplicantFieldKeys.Location, GetEffectiveLocation());
            Add(values, ApplicantFieldKeys.LinkedInUrl, LinkedInUrl);
            Add(values, ApplicantFieldKeys.GitHubUrl, GitHubUrl);
            Add(values, ApplicantFieldKeys.PortfolioUrl, PortfolioUrl);
            Add(values, ApplicantFieldKeys.CurrentCompany, CurrentCompany);
            Add(values, ApplicantFieldKeys.CurrentTitle, CurrentTitle);
            Add(values, ApplicantFieldKeys.WorkAuthorization, WorkAuthorization);
            // "Ask each time" is resolved before filling; it is never typed into a form.
            if (!AsksSponsorshipEachTime())
                Add(values, ApplicantFieldKeys.RequiresSponsorship, RequiresSponsorship);
            Add(values, ApplicantFieldKeys.AuthorizedToWork, AuthorizedToWork);
            Add(values, ApplicantFieldKeys.Gender, Gender);
            Add(values, ApplicantFieldKeys.HispanicOrLatino, HispanicOrLatino);
            Add(values, ApplicantFieldKeys.VeteranStatus, VeteranStatus);
            Add(values, ApplicantFieldKeys.DisabilityStatus, DisabilityStatus);
            Add(values, ApplicantFieldKeys.NoticePeriod, NoticePeriod);
            Add(values, ApplicantFieldKeys.SalaryExpectation, SalaryExpectation);

            if (StandardAnswers != null)
            {
                foreach (KeyValuePair<string, string> answer in StandardAnswers)
                {
                    if (!string.IsNullOrWhiteSpace(answer.Key))
                        Add(values, ApplicantFieldKeys.AnswerPrefix + answer.Key.Trim(), answer.Value);
                }
            }

            return values;
        }

        /// <summary>Local file paths that can be uploaded, keyed by <see cref="ApplicantFieldKeys"/>.</summary>
        public Dictionary<string, string> GetFilePaths()
        {
            Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Add(files, ApplicantFieldKeys.Resume, ResumePath);
            Add(files, ApplicantFieldKeys.CoverLetter, CoverLetterPath);
            return files;
        }

        private static void Add(Dictionary<string, string> target, string key, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                target[key] = value.Trim();
        }
    }
}
