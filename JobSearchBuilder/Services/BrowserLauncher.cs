using System;
using System.Diagnostics;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// Builds the process start info for opening a search URL: the default browser, or a
    /// specific Edge profile when one is configured (so job postings land in the profile
    /// where the OpenCLI extension is installed).
    /// </summary>
    public static class BrowserLauncher
    {
        public static ProcessStartInfo CreateStartInfo(string url, string edgeProfileDirectory)
        {
            Uri uri;
            if (string.IsNullOrWhiteSpace(url)
                || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri)
                || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            {
                throw new ArgumentException("Only http and https addresses can be opened.", "url");
            }

            if (string.IsNullOrWhiteSpace(edgeProfileDirectory))
                return new ProcessStartInfo { FileName = url.Trim(), UseShellExecute = true };

            // "msedge" resolves through the App Paths registry key when UseShellExecute is true.
            return new ProcessStartInfo
            {
                FileName = "msedge",
                Arguments = ProcessCommandRunner.BuildArguments(new[]
                {
                    "--profile-directory=" + edgeProfileDirectory.Trim(),
                    url.Trim()
                }),
                UseShellExecute = true
            };
        }
    }
}
