using JobSearchBuilder.Services;
using NUnit.Framework;
using System;
using System.IO;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class OpenCliLocatorTests
    {
        private string _npmRoot;
        private string _packageDir;

        [SetUp]
        public void SetUp()
        {
            _npmRoot = Path.Combine(Path.GetTempPath(), "JobSearchBuilderTests", Guid.NewGuid().ToString("N"));
            _packageDir = Path.Combine(_npmRoot, "node_modules", "@jackwener", "opencli");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_npmRoot))
                Directory.Delete(_npmRoot, true);
        }

        private string CreatePackage(string packageJson, string scriptRelativePath)
        {
            Directory.CreateDirectory(_packageDir);
            File.WriteAllText(Path.Combine(_packageDir, "package.json"), packageJson);
            string script = Path.Combine(_packageDir, scriptRelativePath.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(script));
            File.WriteAllText(script, "// entry");
            return script;
        }

        [Test]
        public void ResolveScriptPath_BinObject_ReturnsEntryScript()
        {
            string expected = CreatePackage("{\"bin\":{\"opencli\":\"dist/src/main.js\"}}", "dist/src/main.js");

            string resolved = OpenCliLocator.ResolveScriptPath(string.Empty, _npmRoot);

            Assert.That(resolved, Is.EqualTo(expected));
        }

        [Test]
        public void ResolveScriptPath_BinString_ReturnsEntryScript()
        {
            string expected = CreatePackage("{\"bin\":\"cli.js\"}", "cli.js");

            Assert.That(OpenCliLocator.ResolveScriptPath(null, _npmRoot), Is.EqualTo(expected));
        }

        [Test]
        public void ResolveScriptPath_ConfiguredPathExists_ReturnsIt()
        {
            string script = CreatePackage("{}", "custom.js");

            Assert.That(OpenCliLocator.ResolveScriptPath(script, "C:\\does-not-matter"), Is.EqualTo(script));
        }

        [Test]
        public void ResolveScriptPath_ConfiguredPathMissing_ThrowsNotInstalled()
        {
            OpenCliException ex = Assert.Throws<OpenCliException>(() =>
                OpenCliLocator.ResolveScriptPath(Path.Combine(_npmRoot, "missing.js"), _npmRoot));

            Assert.That(ex.Code, Is.EqualTo(OpenCliException.CodeNotInstalled));
        }

        [Test]
        public void ResolveScriptPath_PackageMissing_ThrowsWithInstallInstructions()
        {
            OpenCliException ex = Assert.Throws<OpenCliException>(() => OpenCliLocator.ResolveScriptPath(string.Empty, _npmRoot));

            Assert.That(ex.Code, Is.EqualTo(OpenCliException.CodeNotInstalled));
            Assert.That(ex.Message, Does.Contain("npm install -g @jackwener/opencli"));
        }

        [Test]
        public void ResolveScriptPath_ScriptFileMissing_ThrowsNotInstalled()
        {
            Directory.CreateDirectory(_packageDir);
            File.WriteAllText(Path.Combine(_packageDir, "package.json"), "{\"bin\":{\"opencli\":\"dist/src/main.js\"}}");

            Assert.Throws<OpenCliException>(() => OpenCliLocator.ResolveScriptPath(string.Empty, _npmRoot));
        }
    }
}
