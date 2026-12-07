using System;
using System.Collections.Generic;
using System.Linq;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// Job sites whose application forms the pre-fill feature supports. Kept separate from
    /// the search ATS groups in appsettings.json: searching works on many platforms, but
    /// form filling is offered only where the whole application is one page with standard
    /// fields. Portals that need a sign-in or several steps (Workday, SuccessFactors, Oracle
    /// Cloud and the like) are left out on purpose.
    /// </summary>
    public static class SupportedAtsPlatforms
    {
        public const string Greenhouse = "Greenhouse";
        public const string Lever = "Lever";
        public const string Ashby = "Ashby";
        public const string Workable = "Workable";
        public const string BambooHr = "BambooHR";
        public const string SmartRecruiters = "SmartRecruiters";
        public const string Recruitee = "Recruitee";
        public const string Teamtailor = "Teamtailor";
        public const string Personio = "Personio";
        public const string Breezy = "Breezy";
        public const string Pinpoint = "Pinpoint";
        public const string JazzHr = "JazzHR";

        private class HostRule
        {
            public string Host;
            public string Platform;

            /// <summary>
            /// True for platforms that give each company its own subdomain
            /// (acme.bamboohr.com). The host itself is matched too.
            /// </summary>
            public bool AnySubdomain;
        }

        private static readonly List<HostRule> Rules = new List<HostRule>
        {
            new HostRule { Host = "job-boards.greenhouse.io", Platform = Greenhouse },
            new HostRule { Host = "job-boards.eu.greenhouse.io", Platform = Greenhouse },
            new HostRule { Host = "boards.greenhouse.io", Platform = Greenhouse },
            new HostRule { Host = "jobs.lever.co", Platform = Lever },
            new HostRule { Host = "jobs.eu.lever.co", Platform = Lever },
            new HostRule { Host = "jobs.ashbyhq.com", Platform = Ashby },
            new HostRule { Host = "apply.workable.com", Platform = Workable },
            new HostRule { Host = "bamboohr.com", Platform = BambooHr, AnySubdomain = true },
            new HostRule { Host = "jobs.smartrecruiters.com", Platform = SmartRecruiters },
            new HostRule { Host = "recruitee.com", Platform = Recruitee, AnySubdomain = true },
            new HostRule { Host = "teamtailor.com", Platform = Teamtailor, AnySubdomain = true },
            new HostRule { Host = "jobs.personio.com", Platform = Personio, AnySubdomain = true },
            new HostRule { Host = "jobs.personio.de", Platform = Personio, AnySubdomain = true },
            new HostRule { Host = "breezy.hr", Platform = Breezy, AnySubdomain = true },
            new HostRule { Host = "pinpointhq.com", Platform = Pinpoint, AnySubdomain = true },
            // JazzHR application forms are served from each company's applytojob.com subdomain.
            new HostRule { Host = "applytojob.com", Platform = JazzHr, AnySubdomain = true }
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

            string host = uri.Host;
            HostRule rule = Rules.FirstOrDefault(r => Matches(r, host));
            return rule == null ? string.Empty : rule.Platform;
        }

        private static bool Matches(HostRule rule, string host)
        {
            if (string.Equals(host, rule.Host, StringComparison.OrdinalIgnoreCase))
                return true;

            // A dot boundary, so "evilbamboohr.com" never passes for "bamboohr.com".
            return rule.AnySubdomain && host.EndsWith("." + rule.Host, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Browser match patterns covering every supported job host.</summary>
        public static List<string> TabUrlPatterns
        {
            get { return Rules.Select(r => "*://" + (r.AnySubdomain ? "*." : string.Empty) + r.Host + "/*").ToList(); }
        }

        /// <summary>The supported platform names for messages, e.g. "Greenhouse, Lever and Ashby".</summary>
        public static string SupportedNames
        {
            get
            {
                List<string> names = Rules.Select(r => r.Platform).Distinct().ToList();
                return string.Join(", ", names.Take(names.Count - 1)) + " and " + names.Last();
            }
        }
    }
}
