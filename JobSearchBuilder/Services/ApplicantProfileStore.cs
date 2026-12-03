using JobSearchBuilder.Models;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// Saves the applicant's details as JSON in a per-user folder. Writes go to a temporary
    /// file first and then replace the original, so a failed save never corrupts saved details.
    /// An unreadable file is reported, never silently overwritten. Contents are never logged.
    /// </summary>
    public class ApplicantProfileStore
    {
        private const string LogComponent = "Applicant";

        public string FilePath { get; private set; }

        public ApplicantProfileStore(string filePath = null)
        {
            FilePath = string.IsNullOrWhiteSpace(filePath) ? DefaultFilePath : filePath;
        }

        public static string DefaultFilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "JobSearchBuilder",
                    "applicant.json");
            }
        }

        public bool Exists
        {
            get { return File.Exists(FilePath); }
        }

        /// <summary>
        /// Returns the saved details, or an empty profile when none have been saved yet.
        /// Throws <see cref="InvalidDataException"/> when the file exists but cannot be read.
        /// </summary>
        public ApplicantProfile Load()
        {
            if (!File.Exists(FilePath))
                return new ApplicantProfile();

            ApplicantProfile profile;
            try
            {
                profile = JsonConvert.DeserializeObject<ApplicantProfile>(File.ReadAllText(FilePath));
            }
            catch (JsonException ex)
            {
                AppLog.Warning(LogComponent, "Load", "Saved details file is not valid JSON.");
                throw new InvalidDataException(
                    "Your saved details could not be read. The file may be damaged:\r\n" + FilePath, ex);
            }

            return Normalize(profile ?? new ApplicantProfile());
        }

        public void Save(ApplicantProfile profile)
        {
            if (profile == null) throw new ArgumentNullException("profile");

            string directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            string json = JsonConvert.SerializeObject(Normalize(profile), Formatting.Indented);
            string tempPath = FilePath + ".tmp";
            File.WriteAllText(tempPath, json);

            if (File.Exists(FilePath))
                File.Replace(tempPath, FilePath, null);
            else
                File.Move(tempPath, FilePath);

            AppLog.Info(LogComponent, "Save", "Saved applicant details.");
        }

        private static ApplicantProfile Normalize(ApplicantProfile profile)
        {
            profile.FirstName = Clean(profile.FirstName);
            profile.LastName = Clean(profile.LastName);
            profile.Email = Clean(profile.Email);
            profile.Phone = Clean(profile.Phone);
            profile.City = Clean(profile.City);
            profile.Country = Clean(profile.Country);
            profile.Location = Clean(profile.Location);
            profile.LinkedInUrl = Clean(profile.LinkedInUrl);
            profile.GitHubUrl = Clean(profile.GitHubUrl);
            profile.PortfolioUrl = Clean(profile.PortfolioUrl);
            profile.CurrentCompany = Clean(profile.CurrentCompany);
            profile.CurrentTitle = Clean(profile.CurrentTitle);
            profile.WorkAuthorization = Clean(profile.WorkAuthorization);
            profile.RequiresSponsorship = Clean(profile.RequiresSponsorship);
            profile.AuthorizedToWork = Clean(profile.AuthorizedToWork);
            profile.Gender = Clean(profile.Gender);
            profile.HispanicOrLatino = Clean(profile.HispanicOrLatino);
            profile.VeteranStatus = Clean(profile.VeteranStatus);
            profile.DisabilityStatus = Clean(profile.DisabilityStatus);
            profile.NoticePeriod = Clean(profile.NoticePeriod);
            profile.SalaryExpectation = Clean(profile.SalaryExpectation);
            profile.ResumePath = Clean(profile.ResumePath);
            profile.CoverLetterPath = Clean(profile.CoverLetterPath);
            profile.ProfessionalSummary = Clean(profile.ProfessionalSummary);

            Dictionary<string, string> answers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (profile.StandardAnswers != null)
            {
                foreach (KeyValuePair<string, string> answer in profile.StandardAnswers)
                {
                    string question = Clean(answer.Key);
                    string value = Clean(answer.Value);
                    if (question.Length > 0 && value.Length > 0)
                        answers[question] = value;
                }
            }
            profile.StandardAnswers = answers;
            return profile;
        }

        private static string Clean(string value)
        {
            return (value ?? string.Empty).Trim();
        }
    }
}
