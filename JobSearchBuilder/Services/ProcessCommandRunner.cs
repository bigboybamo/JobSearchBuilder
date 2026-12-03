using JobSearchBuilder.Interfaces;
using JobSearchBuilder.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// Runs an executable directly (never through cmd.exe), so user-supplied text such as
    /// "R&amp;D" or "50%" cannot be interpreted as shell syntax. Output is read asynchronously
    /// to avoid pipe deadlocks, and the process is killed if it exceeds the timeout.
    /// </summary>
    public class ProcessCommandRunner : ICommandRunner
    {
        private static readonly char[] CharsNeedingQuotes = { ' ', '\t', '\n', '\v', '"' };

        private readonly string _fileName;
        private readonly List<string> _leadingArguments;

        public ProcessCommandRunner(string fileName, IList<string> leadingArguments = null)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentException("File name is required.", "fileName");

            _fileName = fileName;
            _leadingArguments = leadingArguments == null ? new List<string>() : new List<string>(leadingArguments);
        }

        public Task<CommandResult> RunAsync(IList<string> arguments, int timeoutMilliseconds)
        {
            if (arguments == null) throw new ArgumentNullException("arguments");
            if (timeoutMilliseconds <= 0) throw new ArgumentOutOfRangeException("timeoutMilliseconds");

            List<string> all = new List<string>(_leadingArguments);
            all.AddRange(arguments);
            return Task.Run(() => Run(all, timeoutMilliseconds));
        }

        private CommandResult Run(List<string> arguments, int timeoutMilliseconds)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = _fileName,
                Arguments = BuildArguments(arguments),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using (Process process = new Process { StartInfo = startInfo })
            {
                try
                {
                    process.Start();
                }
                catch (Win32Exception ex)
                {
                    throw new OpenCliException(OpenCliException.CodeNodeNotFound, 0,
                        "Node.js could not be started. Install Node.js 20.18 or later, or set OpenCli.NodePath in appsettings.json.",
                        null, ex);
                }

                Task<string> stdout = process.StandardOutput.ReadToEndAsync();
                Task<string> stderr = process.StandardError.ReadToEndAsync();

                if (!process.WaitForExit(timeoutMilliseconds))
                {
                    try
                    {
                        process.Kill();
                    }
                    catch (InvalidOperationException)
                    {
                        // The process exited between the timeout and the kill.
                    }
                    catch (Win32Exception)
                    {
                        // The process could not be terminated; nothing more to do.
                    }

                    return new CommandResult { TimedOut = true, ExitCode = -1 };
                }

                // The parameterless overload waits for the redirected streams to finish.
                process.WaitForExit();

                return new CommandResult
                {
                    ExitCode = process.ExitCode,
                    StandardOutput = stdout.Result,
                    StandardError = stderr.Result
                };
            }
        }

        public static string BuildArguments(IEnumerable<string> arguments)
        {
            if (arguments == null) return string.Empty;

            StringBuilder builder = new StringBuilder();
            foreach (string argument in arguments)
            {
                if (builder.Length > 0)
                    builder.Append(' ');
                builder.Append(QuoteArgument(argument));
            }
            return builder.ToString();
        }

        /// <summary>
        /// Quotes one argument using the rules CommandLineToArgvW (and Node.js) use to split
        /// a Windows command line, so the callee receives the exact original string.
        /// </summary>
        public static string QuoteArgument(string argument)
        {
            if (argument == null)
                argument = string.Empty;

            if (argument.Length > 0 && argument.IndexOfAny(CharsNeedingQuotes) < 0)
                return argument;

            StringBuilder builder = new StringBuilder();
            builder.Append('"');

            int index = 0;
            while (index < argument.Length)
            {
                int backslashes = 0;
                while (index < argument.Length && argument[index] == '\\')
                {
                    backslashes++;
                    index++;
                }

                if (index == argument.Length)
                {
                    // Backslashes before the closing quote must be doubled.
                    builder.Append('\\', backslashes * 2);
                    break;
                }

                if (argument[index] == '"')
                {
                    builder.Append('\\', backslashes * 2 + 1);
                    builder.Append('"');
                }
                else
                {
                    builder.Append('\\', backslashes);
                    builder.Append(argument[index]);
                }

                index++;
            }

            builder.Append('"');
            return builder.ToString();
        }
    }
}
