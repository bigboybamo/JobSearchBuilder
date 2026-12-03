using System;
using System.Collections.Generic;
using System.Linq;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// Job sites whose application forms the pre-fill feature supports. Kept separate from
    /// the search ATS groups in appsettings.json: searching works on many platforms, but
    /// form filling has only been verified on these.
    /// </summary>
    public static class SupportedAtsPlatforms
    {
        public const string Greenhouse = "Greenhouse";
        public const string Lever = "Lever";
        public const string Ashby = "Ashby";

        private static readonly Dictionary<string, string> PlatformByHost = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "job-boards.greenhouse.io", Greenhouse },
            { "job-boards.eu.greenhouse.io", Greenhouse },
            { "boards.greenhouse.io", Greenhouse },
            { "jobs.lever.co", Lever },
            { "jobs.eu.lever.co", Lever },
            { "jobs.ashbyhq.com", Ashby }
        };

        /// <summary>Returns the platform name for a job page URL, or an empty string when unsupported.</summary>
        public static string Detect(string url)
        {
            Uri uri;
            if (string.IsNullOrWhiteSpace(url)
                || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri)
                || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            {
                return string.Empty;
            }

            string platform;
            return PlatformByHost.TryGetValue(uri.Host, out platform) ? platform : string.Empty;
        }

        /// <summary>Browser match patterns covering every supported job host.</summary>
        public static List<string> TabUrlPatterns
        {
            get { return PlatformByHost.Keys.Select(host => "*://" + host + "/*").ToList(); }
        }

        public static string SupportedNames
        {
            get { return Greenhouse + ", " + Lever + " and " + Ashby; }
        }
    }
}
