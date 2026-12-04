using JobSearchBuilder.Models;
using JobSearchBuilder.Services;
using NUnit.Framework;
using System.Threading.Tasks;

namespace JobSearchBuilder.Tests
{
    /// <summary>
    /// Runs against a real OpenCLI install. Explicit so CI never runs it; it only calls
    /// "doctor", which does not read or touch any browser tab.
    /// Run with: dotnet test --filter "TestCategory=Live"
    /// </summary>
    [TestFixture]
    [Explicit("Requires a local OpenCLI install.")]
    [Category("Live")]
    public class OpenCliLiveTests
    {
        [Test]
        public async Task GetStatusAsync_RealInstall_ReportsVersion()
        {
            OpenCliBrowserAutomation automation = OpenCliBrowserAutomation.Create(new OpenCliSettings());

            BrowserStatus status = await automation.GetStatusAsync();

            TestContext.WriteLine("CLI " + status.CliVersion + ", daemon " + status.DaemonRunning
                + ", extension " + status.ExtensionConnected + " " + status.ExtensionVersion);
            Assert.That(status.CliVersion, Is.Not.Empty);
        }
    }
}
