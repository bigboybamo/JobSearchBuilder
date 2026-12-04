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
        public void Detect_SupportedHost_ReturnsPlatform(string url, string expected)
        {
            Assert.That(SupportedAtsPlatforms.Detect(url), Is.EqualTo(expected));
        }

        [TestCase("https://acme.wd5.myworkdayjobs.com/en-US/careers/job/1")]
        [TestCase("https://www.acme.com/careers?gh_jid=123")]
        [TestCase("https://greenhouse.io.evil.example/jobs/1")]
        [TestCase("https://evil.example/?u=https://jobs.lever.co/acme")]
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
            Assert.That(SupportedAtsPlatforms.TabUrlPatterns, Has.All.StartsWith("*://").And.All.EndsWith("/*"));
        }
    }
}
