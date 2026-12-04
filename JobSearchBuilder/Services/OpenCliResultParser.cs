using JobSearchBuilder.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// Parses OpenCLI's JSON envelope ({"ok":true,"data":...} or {"ok":false,"error":{...}})
    /// and maps failures to <see cref="OpenCliException"/> with user-facing messages.
    /// </summary>
    public static class OpenCliResultParser
    {
        public const int ExitEmpty = 66;
        public const int ExitBridgeDown = 69;
        public const int ExitTimeout = 75;
        public const int ExitAuthRequired = 77;
        public const int ExitConfigError = 78;

        public static JToken ParseData(CommandResult result)
        {
            if (result == null) throw new ArgumentNullException("result");

            if (result.TimedOut)
                throw new OpenCliException(OpenCliException.CodeTimeout, ExitTimeout,
                    "OpenCLI did not respond in time. Check that Edge is open and the OpenCLI extension is connected, then try again.");

            string output = (result.StandardOutput ?? string.Empty).Trim();
            if (output.Length == 0)
                throw CreateInvalidOutput(result.ExitCode, null);

            JObject envelope;
            try
            {
                envelope = JObject.Parse(output);
            }
            catch (JsonException ex)
            {
                throw CreateInvalidOutput(result.ExitCode, ex);
            }

            JToken ok = envelope["ok"];
            if (ok != null && ok.Type == JTokenType.Boolean && (bool)ok)
                return envelope["data"] ?? JValue.CreateNull();

            JObject error = envelope["error"] as JObject;
            if (error == null)
                throw CreateInvalidOutput(result.ExitCode, null);

            string code = (string)error["code"] ?? string.Empty;
            string message = (string)error["message"] ?? string.Empty;
            string hint = (string)error["hint"] ?? string.Empty;
            JToken exitToken = error["exitCode"];
            int exitCode = exitToken != null && exitToken.Type == JTokenType.Integer
                ? (int)exitToken
                : result.ExitCode;

            throw new OpenCliException(code, exitCode, DescribeError(code, exitCode, message), hint);
        }

        /// <summary>Turns an OpenCLI error into a message a user can act on.</summary>
        public static string DescribeError(string code, int exitCode, string message)
        {
            code = code ?? string.Empty;
            message = message ?? string.Empty;

            if (exitCode == ExitBridgeDown || message.IndexOf("extension not connected", StringComparison.OrdinalIgnoreCase) >= 0)
                return "The OpenCLI browser extension is not connected. Open Edge with the OpenCLI Browser Bridge extension enabled, then try again.";

            if (exitCode == ExitTimeout)
                return "OpenCLI timed out talking to the browser. Check the job tab is still open, then try again.";

            if (exitCode == ExitAuthRequired)
                return "The site needs you to sign in. Log in to the job site in Edge, then try again.";

            if (exitCode == ExitConfigError)
                return "OpenCLI is not configured correctly. Run \"opencli doctor\" in a terminal to see what is wrong.";

            if (exitCode == ExitEmpty)
                return "OpenCLI found nothing to work with on that page.";

            if (message.IndexOf("Not allowed", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Edge blocked the file upload. In edge://extensions, open Details for the OpenCLI extension and turn on \"Allow access to file URLs\".";

            if (string.Equals(code, "selector_not_found", StringComparison.OrdinalIgnoreCase))
                return "A form field could not be found on the page. The page may have changed; reload the form and try again.";

            if (string.Equals(code, "not_a_select", StringComparison.OrdinalIgnoreCase))
                return "That field is a searchable dropdown, not a standard list.";

            if (string.Equals(code, "attach_failed", StringComparison.OrdinalIgnoreCase))
                return "OpenCLI cannot control the current tab. Click the job application tab in Edge and try again.";

            return message.Length > 0
                ? "OpenCLI reported an error: " + message
                : "OpenCLI reported an error (exit code " + exitCode + ").";
        }

        private static OpenCliException CreateInvalidOutput(int exitCode, Exception inner)
        {
            return new OpenCliException(OpenCliException.CodeInvalidOutput, exitCode,
                "OpenCLI returned an unexpected response. Run \"opencli doctor\" in a terminal to check the installation.",
                null, inner);
        }
    }
}
