using System;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// An OpenCLI failure. <see cref="Exception.Message"/> is a user-facing explanation that is
    /// safe to show in a MessageBox; <see cref="Code"/> and <see cref="ExitCode"/> are for logs.
    /// </summary>
    public class OpenCliException : Exception
    {
        public const string CodeNodeNotFound = "node_not_found";
        public const string CodeNotInstalled = "opencli_not_installed";
        public const string CodeTimeout = "timeout";
        public const string CodeInvalidOutput = "invalid_output";

        public string Code { get; private set; }
        public int ExitCode { get; private set; }
        public string Hint { get; private set; }

        public OpenCliException(string code, int exitCode, string message, string hint = null, Exception innerException = null)
            : base(message, innerException)
        {
            Code = code ?? string.Empty;
            ExitCode = exitCode;
            Hint = hint ?? string.Empty;
        }
    }
}
