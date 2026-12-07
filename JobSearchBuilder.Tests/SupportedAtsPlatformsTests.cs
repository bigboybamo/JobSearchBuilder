using JobSearchBuilder.Services;
using NUnit.Framework;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class SupportedAtsPlatformsTests
    {
        [TestCase("https://job-boards.greenhouse.io/acme/jobs/8556135002", "Greenhouse")]
        [TestCase("https://boards.greenhouse.io/acme/jobs/1", "Greenhouse")]
        [TestCase("https://job-boards.eu.greenhouse.io/acme/jobs/1", "Greenhouse")]
        [TestCase("https://jobs.lever.co/acme/abc-123/apply", "Lever")]
        [TestCase("https://jobs.eu.lever.co/acme/abc-123", "Lever")]
        [TestCase("https://jobs.ashbyhq.com/acme/abc/application", "Ashby")]
        [TestCase("HTTPS://JOBS.LEVER.CO/acme/1", "Lever")]
        [TestCase("https://apply.workable.com/acme/j/ABC123/apply/", "Workable")]
        [TestCase("https://acme.bamboohr.com/careers/42", "BambooHR")]
        [TestCase("https://jobs.smartrecruiters.com/Acme/7445-engineer", "SmartRecruiters")]
        [TestCase("https://acme.recruitee.com/o/backend-engineer", "Recruitee")]
        [TestCase("https://acme.teamtailor.com/jobs/123-engineer", "Teamtailor")]
        [TestCase("https://career.teamtailor.com/jobs/1", "Teamtailor")]
        [TestCase("https://acme.jobs.personio.com/job/123", "Personio")]
        [TestCase("https://acme.jobs.personio.de/job/123", "Personio")]
        [TestCase("https://acme.breezy.hr/p/abc-engineer", "Breezy")]
        [TestCase("https://acme.pinpointhq.com/en/postings/abc", "Pinpoint")]
        [TestCase("https://acme.applytojob.com/apply/abc/Engineer", "JazzHR")]
        public void Detect_SupportedHost_ReturnsPlatform(string url, string expected)
        {
            Assert.That(SupportedAtsPlatforms.Detect(url), Is.EqualTo(expected));
        }

        [TestCase("https://acme.wd5.myworkdayjobs.com/en-US/careers/job/1")]
        [TestCase("https://www.acme.com/careers?gh_jid=123")]
        [TestCase("https://greenhouse.io.evil.example/jobs/1")]
        [TestCase("https://evil.example/?u=https://jobs.lever.co/acme")]
        [TestCase("https://evilbamboohr.com/careers/1")]
        [TestCase("https://bamboohr.com.evil.example/careers/1")]
        [TestCase("https://acme.workable.com/jobs/1")]
        [TestCase("https://acme.lever.co/jobs/1")]
        [TestCase("https://acme.myworkdayjobs.com/careers/job/1")]
        [TestCase("https://career2.successfactors.eu/career?company=acme")]
        [TestCase("file:///C:/jobs.lever.co/form.html")]
        [TestCase("not a url")]
        [TestCase("")]
        [TestCase(null)]
        public void Detect_UnsupportedOrMalformed_ReturnsEmpty(string url)
        {
            Assert.That(SupportedAtsPlatforms.Detect(url), Is.Empty);
        }

        [Test]
        public void TabUrlPatterns_CoverEverySupportedHost()
        {
            Assert.That(SupportedAtsPlatforms.TabUrlPatterns, Does.Contain("*://job-boards.greenhouse.io/*"));
            Assert.That(SupportedAtsPlatforms.TabUrlPatterns, Does.Contain("*://jobs.lever.co/*"));
            Assert.That(SupportedAtsPlatforms.TabUrlPatterns, Does.Contain("*://jobs.ashbyhq.com/*"));
            Assert.That(SupportedAtsPlatforms.TabUrlPatterns, Does.Contain("*://apply.workable.com/*"));
            Assert.That(SupportedAtsPlatforms.TabUrlPatterns, Does.Contain("*://*.bamboohr.com/*"));
            Assert.That(SupportedAtsPlatforms.TabUrlPatterns, Has.All.StartsWith("*://").And.All.EndsWith("/*"));
        }

        [Test]
        public void SupportedNames_ListsEachPlatformOnce()
        {
            string names = SupportedAtsPlatforms.SupportedNames;

            Assert.That(names, Does.StartWith("Greenhouse, Lever, Ashby, Workable, BambooHR"));
            Assert.That(names, Does.EndWith(" and JazzHR"));
            Assert.That(names.Split(new[] { "Greenhouse" }, System.StringSplitOptions.None), Has.Length.EqualTo(2));
        }
    }
}
