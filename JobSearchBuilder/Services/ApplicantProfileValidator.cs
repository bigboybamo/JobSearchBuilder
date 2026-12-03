using JobSearchBuilder.Models;
using System;
using System.Collections.Generic;
using System.IO;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// Checks applicant details before they are saved or used to fill a form.
    /// </summary>
    public static class ApplicantProfileValidator
    {
        private static readonly HashSet<string> DocumentExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".doc", ".docx", ".txt", ".rtf"
        };

        /// <summary>
        /// Returns problems that should block saving: malformed values or missing files.
        /// Empty fields are allowed; see <see cref="GetMissingForApplying"/>.
        /// </summary>
        public static List<string> Validate(ApplicantProfile profile)
        {
            if (profile == null) throw new ArgumentNullException("profile");

            List<string> problems = new List<string>();

            if (!string.IsNullOrWhiteSpace(profile.Email) && !LooksLikeEmail(profile.Email))
                problems.Add("Email does not look like an email address.");

            CheckUrl(problems, "LinkedIn URL", profile.LinkedInUrl);
            CheckUrl(problems, "GitHub URL", profile.GitHubUrl);
            CheckUrl(problems, "Portfolio URL", profile.PortfolioUrl);

            CheckDocument(problems, "Resume", profile.ResumePath);
            CheckDocument(problems, "Cover letter", profile.CoverLetterPath);

            CheckChoice(problems, "Requires sponsorship", profile.RequiresSponsorship,
                ApplicantProfile.ChoiceYes, ApplicantProfile.ChoiceNo, ApplicantProfile.SponsorshipAskEachTime);
            CheckChoice(problems, "Authorized to work without sponsorship", profile.AuthorizedToWork,
                ApplicantProfile.ChoiceYes, ApplicantProfile.ChoiceNo);
            CheckChoice(problems, "Hispanic or Latino", profile.HispanicOrLatino,
                ApplicantProfile.ChoiceYes, ApplicantProfile.ChoiceNo, ApplicantProfile.ChoiceDecline);
            CheckChoice(problems, "Veteran status", profile.VeteranStatus,
                ApplicantProfile.ChoiceYes, ApplicantProfile.ChoiceNo, ApplicantProfile.ChoiceDecline);
            CheckChoice(problems, "Disability status", profile.DisabilityStatus,
                ApplicantProfile.ChoiceYes, ApplicantProfile.ChoiceNo, ApplicantProfile.ChoiceDecline);

            return problems;
        }

        /// <summary>The minimum details needed before pre-filling an application.</summary>
        public static List<string> GetMissingForApplying(ApplicantProfile profile)
        {
            if (profile == null) throw new ArgumentNullException("profile");

            List<string> missing = new List<string>();
            if (string.IsNullOrWhiteSpace(profile.FirstName)) missing.Add("First name");
            if (string.IsNullOrWhiteSpace(profile.LastName)) missing.Add("Last name");
            if (string.IsNullOrWhiteSpace(profile.Email)) missing.Add("Email");
            return missing;
        }

        private static void CheckChoice(List<string> problems, string label, string value, params string[] allowed)
        {
            string trimmed = (value ?? string.Empty).Trim();
            if (trimmed.Length == 0)
                return;

            foreach (string choice in allowed)
            {
                if (string.Equals(trimmed, choice, StringComparison.OrdinalIgnoreCase))
                    return;
            }

            problems.Add(label + " must be " + string.Join(", ", allowed) + ", or left blank.");
        }

        private static bool LooksLikeEmail(string value)
        {
            string email = value.Trim();
            int at = email.IndexOf('@');
            return at > 0
                && at == email.LastIndexOf('@')
                && email.IndexOf('.', at) > at + 1
                && !email.EndsWith(".")
                && email.IndexOf(' ') < 0;
        }

        private static void CheckUrl(List<string> problems, string label, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            Uri uri;
            if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                problems.Add(label + " must be a full web address starting with https://.");
            }
        }

        private static void CheckDocument(List<string> problems, string label, string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            string trimmed = path.Trim();
            string extension;
            try
            {
                extension = Path.GetExtension(trimmed);
            }
            catch (ArgumentException)
            {
                problems.Add(label + " is not a valid file path.");
                return;
            }

            if (!DocumentExtensions.Contains(extension))
            {
                problems.Add(label + " must be a PDF, Word, text or RTF file.");
                return;
            }

            if (!File.Exists(trimmed))
                problems.Add(label + " file was not found.");
        }
    }
}
