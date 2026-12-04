using JobSearchBuilder.Models;
using JobSearchBuilder.Services;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class ApplicantProfileStoreTests
    {
        private string _tempRoot;
        private string _filePath;
        private ApplicantProfileStore _store;
        private RecordingAppLogger _logger;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "JobSearchBuilderTests", Guid.NewGuid().ToString("N"));
            _filePath = Path.Combine(_tempRoot, "nested", "applicant.json");
            _store = new ApplicantProfileStore(_filePath);
            _logger = new RecordingAppLogger();
            AppLog.Configure(_logger);
        }

        [TearDown]
        public void TearDown()
        {
            AppLog.Configure(null);
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, true);
        }

        [Test]
        public void Load_NoFile_ReturnsEmptyProfile()
        {
            ApplicantProfile profile = _store.Load();

            Assert.That(_store.Exists, Is.False);
            Assert.That(profile.FirstName, Is.Empty);
            Assert.That(profile.StandardAnswers, Is.Empty);
        }

        [Test]
        public void Save_ThenLoad_RoundTripsAllValues()
        {
            ApplicantProfile profile = new ApplicantProfile
            {
                FirstName = "Ada",
                LastName = "Lovelace",
                Email = "ada@example.com",
                RequiresSponsorship = "No",
                ResumePath = "C:\\docs\\cv.pdf",
                ProfessionalSummary = "Engineer"
            };
            profile.StandardAnswers["Notice period?"] = "One month";

            _store.Save(profile);
            ApplicantProfile loaded = _store.Load();

            Assert.That(_store.Exists, Is.True);
            Assert.That(loaded.FirstName, Is.EqualTo("Ada"));
            Assert.That(loaded.Email, Is.EqualTo("ada@example.com"));
            Assert.That(loaded.RequiresSponsorship, Is.EqualTo("No"));
            Assert.That(loaded.ResumePath, Is.EqualTo("C:\\docs\\cv.pdf"));
            Assert.That(loaded.ProfessionalSummary, Is.EqualTo("Engineer"));
            Assert.That(loaded.StandardAnswers["notice period?"], Is.EqualTo("One month"), "Answer lookup should ignore case.");
        }

        [Test]
        public void Save_ExistingFile_ReplacesItAndLeavesNoTempFile()
        {
            _store.Save(new ApplicantProfile { FirstName = "Ada" });
            _store.Save(new ApplicantProfile { FirstName = "Grace" });

            Assert.That(_store.Load().FirstName, Is.EqualTo("Grace"));
            Assert.That(File.Exists(_filePath + ".tmp"), Is.False);
        }

        [Test]
        public void Save_TrimsValuesAndDropsBlankAnswers()
        {
            ApplicantProfile profile = new ApplicantProfile { Email = "  ada@example.com  " };
            profile.StandardAnswers[" Question "] = " Answer ";
            profile.StandardAnswers["Empty"] = "  ";

            _store.Save(profile);
            ApplicantProfile loaded = _store.Load();

            Assert.That(loaded.Email, Is.EqualTo("ada@example.com"));
            Assert.That(loaded.StandardAnswers.Count, Is.EqualTo(1));
            Assert.That(loaded.StandardAnswers["Question"], Is.EqualTo("Answer"));
        }

        [Test]
        public void Load_NullValuesInFile_NormalizedToEmpty()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath));
            File.WriteAllText(_filePath, "{\"FirstName\":null,\"StandardAnswers\":null}");

            ApplicantProfile loaded = _store.Load();

            Assert.That(loaded.FirstName, Is.Empty);
            Assert.That(loaded.StandardAnswers, Is.Not.Null);
        }

        [Test]
        public void Load_CorruptFile_ThrowsAndLeavesFileUntouched()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath));
            File.WriteAllText(_filePath, "{ not json");

            Assert.Throws<InvalidDataException>(() => _store.Load());
            Assert.That(File.ReadAllText(_filePath), Is.EqualTo("{ not json"));
        }

        [Test]
        public void Save_NeverLogsProfileContent()
        {
            _store.Save(new ApplicantProfile { FirstName = "SecretName", Email = "secret@example.com" });

            Assert.That(_logger.Entries.Any(e => e.Message.Contains("Secret") || e.Message.Contains("secret@")), Is.False);
        }

        [Test]
        public void Save_Null_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => _store.Save(null));
        }

        [Test]
        public void DefaultFilePath_IsUnderLocalAppData()
        {
            string expected = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "JobSearchBuilder", "applicant.json");

            Assert.That(new ApplicantProfileStore().FilePath, Is.EqualTo(expected));
        }
    }
}
