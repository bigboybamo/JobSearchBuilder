namespace JobSearchBuilder.Models
{
    /// <summary>A status change for one tab during a multi-tab pre-fill run.</summary>
    public class TabApplyProgress
    {
        public long TabId { get; set; }
        public TabApplyState State { get; set; }

        /// <summary>User-facing reason when <see cref="State"/> is Failed; otherwise empty.</summary>
        public string Message { get; set; }

        /// <summary>The pre-fill outcome when <see cref="State"/> is Done; otherwise null.</summary>
        public ApplicationAssistResult Result { get; set; }

        public TabApplyProgress()
        {
            Message = string.Empty;
        }
    }
}
