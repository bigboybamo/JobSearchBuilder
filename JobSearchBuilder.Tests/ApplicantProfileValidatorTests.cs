using JobSearchBuilder.Models;
using JobSearchBuilder.Services;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class ApplicantProfileValidatorTests
    {
        private string _tempRoot;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "JobSearchBuilderTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, true);
        }

        private string CreateFile(string name)
        {
            string path = Path.Combine(_tempRoot, name);
            File.WriteAllText(path, "x");
            return path;
        }

        [Test]
        public void Validate_EmptyProfile_HasNoProblems()
        {
            Assert.That(ApplicantProfileValidator.Validate(new ApplicantProfile()), Is.Empty);
        }

        [Test]
        public void Validate_ValidProfile_HasNoProblems()
        {
            ApplicantProfile profile = new ApplicantProfile
            {
                Email = "ada@example.co.uk",
                LinkedInUrl = "https://www.linkedin.com/in/ada",
                GitHubUrl = "http://github.com/ada",
                RequiresSponsorship = "yes",
                ResumePath = CreateFile("cv.pdf"),
                CoverLetterPath = CreateFile("letter.docx")
            };

            Assert.That(ApplicantProfileValidator.Validate(profile), Is.Empty);
        }

        [TestCase("ada")]
        [TestCase("ada@")]
        [TestCase("@example.com")]
        [TestCase("ada@example")]
        [TestCase("ada@example.")]
        [TestCase("ada @example.com")]
        [TestCase("a@b@example.com")]
        public void Validate_MalformedEmail_ReportsProblem(string email)
        {
            List<string> problems = ApplicantProfileValidator.Validate(new ApplicantProfile { Email = email });

            Assert.That(problems, Has.Some.Contains("Email"));
        }

        [TestCase("linkedin.com/in/ada")]
        [TestCase("ftp://example.com")]
        [TestCase("not a url")]
        public void Validate_InvalidUrl_ReportsProblem(string url)
        {
            List<string> problems = ApplicantProfileValidator.Validate(new ApplicantProfile { LinkedInUrl = url });

            Assert.That(problems, Has.Some.Contains("LinkedIn URL"));
        }

        [Test]
        public void Validate_MissingResumeFile_ReportsNotFound()
        {
            List<string> problems = ApplicantProfileValidator.Validate(
                new ApplicantProfile { ResumePath = Path.Combine(_tempRoot, "missing.pdf") });

            Assert.That(problems, Has.Some.Contains("Resume file was not found"));
        }

        [Test]
        public void Validate_UnsupportedResumeType_ReportsType()
        {
            List<string> problems = ApplicantProfileValidator.Validate(
                new ApplicantProfile { ResumePath = CreateFile("cv.png") });

            Assert.That(problems, Has.Some.Contains("PDF, Word, text or RTF"));
        }

        [Test]
        public void Validate_IllegalPathCharacters_ReportsInvalidPath()
        {
            List<string> problems = ApplicantProfileValidator.Validate(
                new ApplicantProfile { CoverLetterPath = "C:\\bad|name.pdf" });

            Assert.That(problems, Has.Some.Contains("not a valid file path"));
        }

        [Test]
        public void Validate_SponsorshipOtherThanYesNo_ReportsProblem()
        {
            List<string> problems = ApplicantProfileValidator.Validate(new ApplicantProfile { RequiresSponsorship = "Maybe" });

            Assert.That(problems, Has.Some.Contains("sponsorship"));
        }

        [Test]
        public void Validate_SponsorshipAskEachTimeAndSelfIdentificationChoices_AreAccepted()
        {
            ApplicantProfile profile = new ApplicantProfile
            {
                RequiresSponsorship = ApplicantProfile.SponsorshipAskEachTime,
                AuthorizedToWork = "yes",
                HispanicOrLatino = "No",
                VeteranStatus = ApplicantProfile.ChoiceDecline,
                DisabilityStatus = "No",
                Gender = "Prefer to describe"
            };

            Assert.That(ApplicantProfileValidator.Validate(profile), Is.Empty);
        }

        [Test]
        public void Validate_InvalidSelfIdentificationChoices_ReportProblems()
        {
            ApplicantProfile profile = new ApplicantProfile
            {
                AuthorizedToWork = ApplicantProfile.ChoiceDecline,
                VeteranStatus = "Maybe",
                DisabilityStatus = "Sometimes"
            };

            List<string> problems = ApplicantProfileValidator.Validate(profile);

            Assert.That(problems, Has.Some.Contains("Authorized to work"));
            Assert.That(problems, Has.Some.Contains("Veteran status"));
            Assert.That(problems, Has.Some.Contains("Disability status"));
        }

        [Test]
        public void GetMissingForApplying_EmptyProfile_ListsNameAndEmail()
        {
            List<string> missing = ApplicantProfileValidator.GetMissingForApplying(new ApplicantProfile());

            Assert.That(missing, Is.EqualTo(new[] { "First name", "Last name", "Email" }));
        }

        [Test]
        public void GetMissingForApplying_CompleteProfile_ReturnsEmpty()
        {
            ApplicantProfile profile = new ApplicantProfile { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };

            Assert.That(ApplicantProfileValidator.GetMissingForApplying(profile), Is.Empty);
        }

        [Test]
        public void Validate_Null_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => ApplicantProfileValidator.Validate(null));
        }
    }
}
