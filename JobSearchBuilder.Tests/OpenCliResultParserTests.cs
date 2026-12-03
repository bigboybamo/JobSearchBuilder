using JobSearchBuilder.Models;
using JobSearchBuilder.Services;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class OpenCliResultParserTests
    {
        private static CommandResult Output(string stdout, int exitCode = 0)
        {
            return new CommandResult { StandardOutput = stdout, ExitCode = exitCode };
        }

        [Test]
        public void ParseData_SuccessEnvelope_ReturnsData()
        {
            JToken data = OpenCliResultParser.ParseData(Output(
                "{\"ok\":true,\"data\":{\"filled\":true,\"verified\":true,\"actual\":\"SpikeTest\"}}"));

            Assert.That((bool)data["verified"], Is.True);
            Assert.That((string)data["actual"], Is.EqualTo("SpikeTest"));
        }

        [Test]
        public void ParseData_SuccessWithArrayData_ReturnsArray()
        {
            JToken data = OpenCliResultParser.ParseData(Output("{\"ok\":true,\"data\":[]}"));

            Assert.That(data.Type, Is.EqualTo(JTokenType.Array));
        }

        [Test]
        public void ParseData_ErrorEnvelope_ThrowsWithCodeAndExitCode()
        {
            OpenCliException ex = Assert.Throws<OpenCliException>(() => OpenCliResultParser.ParseData(Output(
                "{\"ok\":false,\"error\":{\"code\":\"selector_not_found\",\"message\":\"CSS selector \\\"#resume\\\" matched 0 elements\",\"exitCode\":1,\"hint\":\"Re-run state\"}}",
                1)));

            Assert.That(ex.Code, Is.EqualTo("selector_not_found"));
            Assert.That(ex.ExitCode, Is.EqualTo(1));
            Assert.That(ex.Hint, Is.EqualTo("Re-run state"));
            Assert.That(ex.Message, Does.Contain("could not be found"));
        }

        [Test]
        public void ParseData_ErrorWithoutExitCode_UsesProcessExitCode()
        {
            OpenCliException ex = Assert.Throws<OpenCliException>(() => OpenCliResultParser.ParseData(Output(
                "{\"ok\":false,\"error\":{\"code\":\"x\",\"message\":\"Browser Bridge extension not connected\"}}", 69)));

            Assert.That(ex.ExitCode, Is.EqualTo(69));
            Assert.That(ex.Message, Does.Contain("extension is not connected"));
        }

        [Test]
        public void ParseData_TimedOut_ThrowsTimeout()
        {
            OpenCliException ex = Assert.Throws<OpenCliException>(() =>
                OpenCliResultParser.ParseData(new CommandResult { TimedOut = true }));

            Assert.That(ex.Code, Is.EqualTo(OpenCliException.CodeTimeout));
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("not json")]
        [TestCase("{\"something\":1}")]
        public void ParseData_UnexpectedOutput_ThrowsInvalidOutput(string stdout)
        {
            OpenCliException ex = Assert.Throws<OpenCliException>(() => OpenCliResultParser.ParseData(Output(stdout)));

            Assert.That(ex.Code, Is.EqualTo(OpenCliException.CodeInvalidOutput));
        }

        [TestCase("", 69, "", "extension is not connected")]
        [TestCase("", 75, "", "timed out")]
        [TestCase("", 77, "", "sign in")]
        [TestCase("", 78, "", "opencli doctor")]
        [TestCase("", 66, "", "found nothing")]
        [TestCase("UNKNOWN", 1, "{\"code\":-32000,\"message\":\"Not allowed\"}", "Allow access to file URLs")]
        [TestCase("not_a_select", 1, "Not a <select>", "searchable dropdown")]
        [TestCase("attach_failed", 1, "attach failed: The extensions gallery cannot be scripted.", "Click the job application tab")]
        [TestCase("weird", 1, "Something odd", "OpenCLI reported an error: Something odd")]
        [TestCase("weird", 3, "", "exit code 3")]
        public void DescribeError_KnownFailures_ReturnActionableMessage(string code, int exitCode, string message, string expected)
        {
            string description = OpenCliResultParser.DescribeError(code, exitCode, message);

            Assert.That(description, Does.Contain(expected));
        }
    }
}
