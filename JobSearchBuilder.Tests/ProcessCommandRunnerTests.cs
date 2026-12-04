using JobSearchBuilder.Models;
using JobSearchBuilder.Services;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class ProcessCommandRunnerTests
    {
        [TestCase("simple", "simple")]
        [TestCase("", "\"\"")]
        [TestCase(null, "\"\"")]
        [TestCase("two words", "\"two words\"")]
        [TestCase("say \"hi\"", "\"say \\\"hi\\\"\"")]
        [TestCase("C:\\path\\", "C:\\path\\")]
        [TestCase("C:\\my path\\", "\"C:\\my path\\\\\"")]
        [TestCase("a\\\"b", "\"a\\\\\\\"b\"")]
        [TestCase("R&D|50%", "R&D|50%")]
        public void QuoteArgument_Input_ProducesWindowsArgvQuoting(string input, string expected)
        {
            Assert.That(ProcessCommandRunner.QuoteArgument(input), Is.EqualTo(expected));
        }

        [Test]
        public void BuildArguments_JoinsQuotedArgumentsWithSpaces()
        {
            string line = ProcessCommandRunner.BuildArguments(new[] { "browser", "fill", "--", "#x", "two words" });

            Assert.That(line, Is.EqualTo("browser fill -- #x \"two words\""));
        }

        [Test]
        public async Task RunAsync_ArgumentsWithShellCharacters_ArriveUnchanged()
        {
            ProcessCommandRunner runner = new ProcessCommandRunner(
                "node",
                new List<string> { "-e", "process.stdout.write(JSON.stringify(process.argv.slice(1)))" });

            string[] tricky =
            {
                "R&D | echo pwned > x.txt",
                "50% \"quoted\" ^caret",
                "C:\\Users\\me\\My Resume.pdf",
                "trailing\\",
                "[{\"url\":[\"*://jobs.lever.co/*\"]}]",
                "--looks-like-option",
                ""
            };

            CommandResult result;
            try
            {
                result = await runner.RunAsync(tricky, 30000);
            }
            catch (OpenCliException ex) when (ex.Code == OpenCliException.CodeNodeNotFound)
            {
                Assert.Ignore("Node.js is not installed on this machine.");
                return;
            }

            Assert.That(result.TimedOut, Is.False);
            Assert.That(result.ExitCode, Is.EqualTo(0), result.StandardError);
            string[] received = JArray.Parse(result.StandardOutput).Select(t => (string)t).ToArray();
            Assert.That(received, Is.EqualTo(tricky));
        }

        [Test]
        public async Task RunAsync_ProcessExceedsTimeout_ReturnsTimedOut()
        {
            ProcessCommandRunner runner = new ProcessCommandRunner(
                "node",
                new List<string> { "-e", "setTimeout(function(){}, 20000)" });

            CommandResult result;
            try
            {
                result = await runner.RunAsync(new List<string>(), 500);
            }
            catch (OpenCliException ex) when (ex.Code == OpenCliException.CodeNodeNotFound)
            {
                Assert.Ignore("Node.js is not installed on this machine.");
                return;
            }

            Assert.That(result.TimedOut, Is.True);
        }

        [Test]
        public void RunAsync_MissingExecutable_ThrowsNodeNotFound()
        {
            ProcessCommandRunner runner = new ProcessCommandRunner("definitely-not-a-real-node-binary-xyz");

            OpenCliException ex = Assert.ThrowsAsync<OpenCliException>(() => runner.RunAsync(new List<string>(), 5000));

            Assert.That(ex.Code, Is.EqualTo(OpenCliException.CodeNodeNotFound));
        }
    }
}
