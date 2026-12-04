using System.Collections.Generic;

namespace JobSearchBuilder.Models
{
    public class FormSnapshot
    {
        public string Url { get; set; }
        public string Title { get; set; }
        public List<FormField> Fields { get; set; }

        public FormSnapshot()
        {
            Url = string.Empty;
            Title = string.Empty;
            Fields = new List<FormField>();
        }
    }
}
