namespace JobSearchBuilder.Models
{
    /// <summary>
    /// What happened to one form field. Deliberately holds no field value, so results can be
    /// shown or logged without exposing applicant details.
    /// </summary>
    public class ApplicationFieldOutcome
    {
        public string Selector { get; set; }
        public string Label { get; set; }
        public bool Required { get; set; }
        public FieldOutcomeStatus Status { get; set; }
        public string Note { get; set; }

        public ApplicationFieldOutcome()
        {
            Selector = string.Empty;
            Label = string.Empty;
            Note = string.Empty;
        }
    }
}
