namespace JobSearchBuilder.Models
{
    /// <summary>
    /// One element returned by "opencli browser find".
    /// </summary>
    public class BrowserElementMatch
    {
        public int Ref { get; set; }
        public string Id { get; set; }
        public string Role { get; set; }
        public string Tag { get; set; }
        public string Text { get; set; }
        public bool Visible { get; set; }

        public BrowserElementMatch()
        {
            Id = string.Empty;
            Role = string.Empty;
            Tag = string.Empty;
            Text = string.Empty;
        }
    }
}
