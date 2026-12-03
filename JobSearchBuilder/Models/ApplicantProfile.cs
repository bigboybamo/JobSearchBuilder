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
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string Email { get; set; }
        public string Phone { get; set; }
        public string City { get; set; }
        public string Country { get; set; }
        public string LinkedInUrl { get; set; }
        public string GitHubUrl { get; set; }
        public string PortfolioUrl { get; set; }
        public string CurrentCompany { get; set; }
        public string CurrentTitle { get; set; }
        public string WorkAuthorization { get; set; }

        /// <summary>"Yes", "No", or empty when not set.</summary>
        public string RequiresSponsorship { get; set; }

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
            LinkedInUrl = string.Empty;
            GitHubUrl = string.Empty;
            PortfolioUrl = string.Empty;
            CurrentCompany = string.Empty;
            CurrentTitle = string.Empty;
            WorkAuthorization = string.Empty;
            RequiresSponsorship = string.Empty;
            NoticePeriod = string.Empty;
            SalaryExpectation = string.Empty;
            ResumePath = string.Empty;
            CoverLetterPath = string.Empty;
            ProfessionalSummary = string.Empty;
            StandardAnswers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public string FullName
        {
            get { return ((FirstName ?? string.Empty).Trim() + " " + (LastName ?? string.Empty).Trim()).Trim(); }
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
            Add(values, ApplicantFieldKeys.LinkedInUrl, LinkedInUrl);
            Add(values, ApplicantFieldKeys.GitHubUrl, GitHubUrl);
            Add(values, ApplicantFieldKeys.PortfolioUrl, PortfolioUrl);
            Add(values, ApplicantFieldKeys.CurrentCompany, CurrentCompany);
            Add(values, ApplicantFieldKeys.CurrentTitle, CurrentTitle);
            Add(values, ApplicantFieldKeys.WorkAuthorization, WorkAuthorization);
            Add(values, ApplicantFieldKeys.RequiresSponsorship, RequiresSponsorship);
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
