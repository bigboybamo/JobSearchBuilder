using JobSearchBuilder.Interfaces;
using JobSearchBuilder.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace JobSearchBuilder.Tests
{
    /// <summary>
    /// Returns canned OpenCLI output and records the argument lists it was given.
    /// </summary>
    internal class RecordingCommandRunner : ICommandRunner
    {
        private readonly Queue<CommandResult> _results = new Queue<CommandResult>();

        public List<List<string>> Invocations { get; } = new List<List<string>>();
        public int LastTimeoutMilliseconds { get; private set; }

        public void Enqueue(string stdout, int exitCode = 0)
        {
            _results.Enqueue(new CommandResult { StandardOutput = stdout, ExitCode = exitCode });
        }

        public void EnqueueTimeout()
        {
            _results.Enqueue(new CommandResult { TimedOut = true, ExitCode = -1 });
        }

        public List<string> LastArguments
        {
            get { return Invocations.Count == 0 ? null : Invocations[Invocations.Count - 1]; }
        }

        public Task<CommandResult> RunAsync(IList<string> arguments, int timeoutMilliseconds)
        {
            Invocations.Add(new List<string>(arguments));
            LastTimeoutMilliseconds = timeoutMilliseconds;
            CommandResult result = _results.Count > 0
                ? _results.Dequeue()
                : new CommandResult { StandardOutput = "{\"ok\":true,\"data\":{}}" };
            return Task.FromResult(result);
        }
    }
}
