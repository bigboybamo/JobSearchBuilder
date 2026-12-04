namespace JobSearchBuilder.Models
{
    /// <summary>
    /// The AI's decision for one form field: which applicant detail fills it
    /// (<see cref="Source"/> is an <see cref="ApplicantFieldKeys"/> name, "generated" or "skip").
    /// </summary>
    public class FieldMapping
    {
        public const string SourceGenerated = "generated";
        public const string SourceSkip = "skip";

        public string Ref { get; set; }
        public string Source { get; set; }
        public string GeneratedValue { get; set; }

        public FieldMapping()
        {
            Ref = string.Empty;
            Source = string.Empty;
            GeneratedValue = string.Empty;
        }
    }
}
