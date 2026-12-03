using JobSearchBuilder.Models;
using JobSearchBuilder.Services;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class ApplicationFieldToolContractTests
    {
        private static ApplicantProfile Applicant()
        {
            ApplicantProfile profile = new ApplicantProfile
            {
                FirstName = "Ada",
                LastName = "Lovelace",
                Email = "ada.secret@example.com",
                Phone = "+44 7700 900123",
                SalaryExpectation = "95000",
                ResumePath = "C:\\private\\ada-cv.pdf",
                ProfessionalSummary = "Engineer building payment APIs."
            };
            profile.StandardAnswers["How did you hear about this job?"] = "A friend called Charles";
            return profile;
        }

        private static FormSnapshot Form()
        {
            FormSnapshot form = new FormSnapshot { Title = "Job Application for Engineer at Acme" };
            form.Fields.Add(new FormField { Selector = "#email", Label = "Email", FieldType = FormFieldType.Text, Required = true });
            form.Fields.Add(new FormField
            {
                Selector = "#notice",
                Label = "Notice period",
                FieldType = FormFieldType.Select,
                Options = new List<string> { "Immediately", "One month" }
            });
            return form;
        }

        [Test]
        public void GetToolSchema_IsValidJsonRequiringMappings()
        {
            JObject schema = JObject.Parse(ApplicationFieldToolContract.GetToolSchema());

            Assert.That(schema["required"].Values<string>(), Is.EqualTo(new[] { "mappings" }));
            Assert.That(schema["properties"]["mappings"]["items"]["required"].Values<string>(),
                Is.EquivalentTo(new[] { "ref", "source", "generated_value" }));
        }

        [Test]
        public void BuildUserMessage_ListsFieldsAndDetailNames()
        {
            JObject message = JObject.Parse(ApplicationFieldToolContract.BuildUserMessage(Form(), Applicant()));

            Assert.That((string)message["job_title"], Is.EqualTo("Job Application for Engineer at Acme"));
            Assert.That(message["form_fields"].Count(), Is.EqualTo(2));
            Assert.That((string)message["form_fields"][0]["ref"], Is.EqualTo("#email"));
            Assert.That((string)message["form_fields"][0]["type"], Is.EqualTo("text"));
            Assert.That((bool)message["form_fields"][0]["required"], Is.True);
            Assert.That(message["form_fields"][1]["options"].Values<string>(), Is.EqualTo(new[] { "Immediately", "One month" }));
            Assert.That(message["applicant_fields"].Values<string>(), Does.Contain(ApplicantFieldKeys.Email));
            Assert.That(message["applicant_fields"].Values<string>(), Does.Contain("answer:How did you hear about this job?"));
            Assert.That(message["applicant_files"].Values<string>(), Is.EqualTo(new[] { ApplicantFieldKeys.Resume }));
            Assert.That((string)message["applicant_background"], Is.EqualTo("Engineer building payment APIs."));
        }

        [Test]
        public void BuildUserMessage_NeverContainsApplicantValues()
        {
            string message = ApplicationFieldToolContract.BuildUserMessage(Form(), Applicant());

            foreach (string secret in new[] { "Ada", "Lovelace", "ada.secret@example.com", "7700 900123", "95000", "ada-cv.pdf", "Charles" })
                Assert.That(message, Does.Not.Contain(secret), "Leaked: " + secret);
        }

        [Test]
        public void BuildUserMessage_NoSummary_OmitsBackground()
        {
            ApplicantProfile applicant = Applicant();
            applicant.ProfessionalSummary = "  ";

            JObject message = JObject.Parse(ApplicationFieldToolContract.BuildUserMessage(Form(), applicant));

            Assert.That(message["applicant_background"], Is.Null);
        }

        [Test]
        public void ParseMappings_ValidArguments_ReturnsMappings()
        {
            List<FieldMapping> mappings = ApplicationFieldToolContract.ParseMappings(
                "{\"mappings\":[{\"ref\":\"#email\",\"source\":\"applicant.email\",\"generated_value\":\"\"}," +
                "{\"ref\":\"#why\",\"source\":\"generated\",\"generated_value\":\" I like it. \"}," +
                "{\"ref\":\"\",\"source\":\"skip\",\"generated_value\":\"\"}]}");

            Assert.That(mappings, Has.Count.EqualTo(2), "Entries without a ref are dropped.");
            Assert.That(mappings[0].Source, Is.EqualTo("applicant.email"));
            Assert.That(mappings[1].GeneratedValue, Is.EqualTo("I like it."));
        }

        [Test]
        public void ParseMappings_PascalCaseKeys_Accepted()
        {
            List<FieldMapping> mappings = ApplicationFieldToolContract.ParseMappings(
                "{\"Mappings\":[{\"Ref\":\"#email\",\"Source\":\"applicant.email\",\"GeneratedValue\":null}]}");

            Assert.That(mappings.Single().Ref, Is.EqualTo("#email"));
            Assert.That(mappings.Single().GeneratedValue, Is.Empty);
        }

        [TestCase("")]
        [TestCase("not json")]
        public void ParseMappings_InvalidInput_Throws(string json)
        {
            Assert.Throws<InvalidOperationException>(() => ApplicationFieldToolContract.ParseMappings(json));
        }
    }
}
