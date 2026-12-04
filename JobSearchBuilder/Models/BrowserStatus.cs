using System.Collections.Generic;

namespace JobSearchBuilder.Models
{
    public class BrowserStatus
    {
        public string CliVersion { get; set; }
        public string ExtensionVersion { get; set; }
        public bool DaemonRunning { get; set; }
        public bool ExtensionConnected { get; set; }
        public List<string> Issues { get; set; }

        public bool IsReady
        {
            get { return DaemonRunning && ExtensionConnected; }
        }

        public BrowserStatus()
        {
            CliVersion = string.Empty;
            ExtensionVersion = string.Empty;
            Issues = new List<string>();
        }
    }
}
