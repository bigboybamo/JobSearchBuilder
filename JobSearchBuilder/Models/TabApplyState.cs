namespace JobSearchBuilder.Models
{
    /// <summary>Where one tab is in a multi-tab pre-fill run.</summary>
    public enum TabApplyState
    {
        Queued,
        Attaching,
        Filling,
        Done,
        Failed,
        Cancelled
    }
}
