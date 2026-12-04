using JobSearchBuilder.Services;
using NUnit.Framework;
using System;
using System.Diagnostics;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class BrowserLauncherTests
    {
        private const string SearchUrl = "https://www.google.com/search?q=site%3Ajobs.lever.co+%22R%26D%22&num=50";

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        public void CreateStartInfo_NoEdgeProfile_OpensDefaultBrowserUnchanged(string profile)
        {
            ProcessStartInfo info = BrowserLauncher.CreateStartInfo(SearchUrl, profile);

            Assert.That(info.FileName, Is.EqualTo(SearchUrl));
            Assert.That(info.Arguments, Is.Empty);
            Assert.That(info.UseShellExecute, Is.True);
        }

        [Test]
        public void CreateStartInfo_EdgeProfile_LaunchesEdgeWithProfileAndUrl()
        {
            ProcessStartInfo info = BrowserLauncher.CreateStartInfo(SearchUrl, " Profile 2 ");

            Assert.That(info.FileName, Is.EqualTo("msedge"));
            Assert.That(info.Arguments, Is.EqualTo("\"--profile-directory=Profile 2\" " + SearchUrl));
            Assert.That(info.UseShellExecute, Is.True);
        }

        [TestCase("file:///C:/Windows/System32/calc.exe")]
        [TestCase("javascript:alert(1)")]
        [TestCase("not a url")]
        [TestCase("")]
        [TestCase(null)]
        public void CreateStartInfo_NonWebAddress_Throws(string url)
        {
            Assert.Throws<ArgumentException>(() => BrowserLauncher.CreateStartInfo(url, "Profile 2"));
        }
    }
}
