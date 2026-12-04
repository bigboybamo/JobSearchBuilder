using JobSearchBuilder.Services;
using NUnit.Framework;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class OpenCliSettingsTests
    {
        [Test]
        public void ParseOpenCliSettings_SectionPresent_ReadsValues()
        {
            OpenCliSettings settings = AppSettingsLoader.ParseOpenCliSettings(
                "{\"OpenCli\":{\"NodePath\":\"C:\\\\node\\\\node.exe\",\"ScriptPath\":\"C:\\\\x\\\\main.js\",\"Profile\":\"Job Hunt\",\"EdgeProfileDirectory\":\"Profile 2\",\"TimeoutSeconds\":15}}");

            Assert.That(settings.EdgeProfileDirectory, Is.EqualTo("Profile 2"));
            Assert.That(settings.NodePath, Is.EqualTo("C:\\node\\node.exe"));
            Assert.That(settings.ScriptPath, Is.EqualTo("C:\\x\\main.js"));
            Assert.That(settings.Profile, Is.EqualTo("Job Hunt"));
            Assert.That(settings.TimeoutSeconds, Is.EqualTo(15));
        }

        [Test]
        public void ParseOpenCliSettings_SectionMissing_ReturnsDefaults()
        {
            OpenCliSettings settings = AppSettingsLoader.ParseOpenCliSettings("{}");

            Assert.That(settings.NodePath, Is.EqualTo("node"));
            Assert.That(settings.ScriptPath, Is.Empty);
            Assert.That(settings.Profile, Is.Empty);
            Assert.That(settings.EdgeProfileDirectory, Is.Empty);
            Assert.That(settings.TimeoutSeconds, Is.EqualTo(60));
        }

        [TestCase("{\"OpenCli\":{\"NodePath\":\"\",\"TimeoutSeconds\":0}}")]
        [TestCase("{\"OpenCli\":{\"NodePath\":\"  \",\"TimeoutSeconds\":\"abc\"}}")]
        public void ParseOpenCliSettings_InvalidValues_KeepDefaults(string json)
        {
            OpenCliSettings settings = AppSettingsLoader.ParseOpenCliSettings(json);

            Assert.That(settings.NodePath, Is.EqualTo("node"));
            Assert.That(settings.TimeoutSeconds, Is.EqualTo(60));
        }
    }
}
