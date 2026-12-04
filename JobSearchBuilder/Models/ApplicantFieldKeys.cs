namespace JobSearchBuilder.Models
{
    /// <summary>
    /// Stable names for applicant details. The LLM only ever sees these names (never the
    /// values) and answers "this form field takes applicant.email"; values are filled in locally.
    /// </summary>
    public static class ApplicantFieldKeys
    {
        public const string FirstName = "applicant.first_name";
        public const string LastName = "applicant.last_name";
        public const string FullName = "applicant.full_name";
        public const string Email = "applicant.email";
        public const string Phone = "applicant.phone";
        public const string City = "applicant.city";
        public const string Country = "applicant.country";

        /// <summary>City and country as dropdowns list them, e.g. "Lagos, Nigeria".</summary>
        public const string Location = "applicant.location";
        public const string LinkedInUrl = "applicant.linkedin_url";
        public const string GitHubUrl = "applicant.github_url";
        public const string PortfolioUrl = "applicant.portfolio_url";
        public const string CurrentCompany = "applicant.current_company";
        public const string CurrentTitle = "applicant.current_title";
        public const string WorkAuthorization = "applicant.work_authorization";
        public const string RequiresSponsorship = "applicant.requires_sponsorship";
        public const string AuthorizedToWork = "applicant.authorized_to_work_without_sponsorship";
        public const string NoticePeriod = "applicant.notice_period";
        public const string SalaryExpectation = "applicant.salary_expectation";
        public const string Gender = "applicant.gender";
        public const string HispanicOrLatino = "applicant.hispanic_or_latino";
        public const string VeteranStatus = "applicant.veteran_status";
        public const string DisabilityStatus = "applicant.disability_status";
        public const string Resume = "applicant.resume";
        public const string CoverLetter = "applicant.cover_letter";

        /// <summary>Prefix for saved answers; the rest of the key is the question text.</summary>
        public const string AnswerPrefix = "answer:";
    }
}
