using JobSearchBuilder.Models;
using NUnit.Framework;
using System.Collections.Generic;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class ApplicantProfileTests
    {
        [Test]
        public void GetFieldValues_FilledProfile_KeysValuesByFieldKey()
        {
            ApplicantProfile profile = new ApplicantProfile
            {
                FirstName = " Ada ",
                LastName = "Lovelace",
                Email = "ada@example.com",
                RequiresSponsorship = "No"
            };

            Dictionary<string, string> values = profile.GetFieldValues();

            Assert.That(values[ApplicantFieldKeys.FirstName], Is.EqualTo("Ada"));
            Assert.That(values[ApplicantFieldKeys.FullName], Is.EqualTo("Ada Lovelace"));
            Assert.That(values[ApplicantFieldKeys.Email], Is.EqualTo("ada@example.com"));
            Assert.That(values[ApplicantFieldKeys.RequiresSponsorship], Is.EqualTo("No"));
        }

        [Test]
        public void GetFieldValues_EmptyFields_AreOmitted()
        {
            ApplicantProfile profile = new ApplicantProfile { Email = "ada@example.com", Phone = "  " };

            Dictionary<string, string> values = profile.GetFieldValues();

            Assert.That(values.ContainsKey(ApplicantFieldKeys.Phone), Is.False);
            Assert.That(values.ContainsKey(ApplicantFieldKeys.FullName), Is.False);
            Assert.That(values.Count, Is.EqualTo(1));
        }

        [Test]
        public void GetFieldValues_StandardAnswers_UseAnswerPrefix()
        {
            ApplicantProfile profile = new ApplicantProfile();
            profile.StandardAnswers["How did you hear about this job?"] = "LinkedIn";

            Dictionary<string, string> values = profile.GetFieldValues();

            Assert.That(values["answer:How did you hear about this job?"], Is.EqualTo("LinkedIn"));
        }

        [Test]
        public void GetFieldValues_FilesAndSummary_AreExcluded()
        {
            ApplicantProfile profile = new ApplicantProfile
            {
                ResumePath = "C:\\cv.pdf",
                ProfessionalSummary = "Ten years of .NET"
            };

            Assert.That(profile.GetFieldValues(), Is.Empty);
        }

        [Test]
        public void GetFilePaths_ResumeAndCoverLetter_KeyedByFieldKey()
        {
            ApplicantProfile profile = new ApplicantProfile { ResumePath = "C:\\cv.pdf" };

            Dictionary<string, string> files = profile.GetFilePaths();

            Assert.That(files[ApplicantFieldKeys.Resume], Is.EqualTo("C:\\cv.pdf"));
            Assert.That(files.ContainsKey(ApplicantFieldKeys.CoverLetter), Is.False);
        }
    }
}
