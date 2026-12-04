namespace JobSearchBuilder.Models
{
    public enum FieldOutcomeStatus
    {
        /// <summary>Filled from the applicant's saved details.</summary>
        Filled,

        /// <summary>Filled with text the AI drafted; the user should review it.</summary>
        Generated,

        /// <summary>A file was attached.</summary>
        Uploaded,

        /// <summary>Left for the user to complete.</summary>
        Skipped,

        /// <summary>Filling was attempted but did not work.</summary>
        Failed
    }
}
