namespace JobSearchBuilder.Models
{
    public class CommandResult
    {
        public int ExitCode { get; set; }
        public string StandardOutput { get; set; }
        public string StandardError { get; set; }
        public bool TimedOut { get; set; }

        public CommandResult()
        {
            StandardOutput = string.Empty;
            StandardError = string.Empty;
        }
    }
}
