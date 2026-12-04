using System.Collections.Generic;

namespace JobSearchBuilder.Models
{
    /// <summary>
    /// A fillable control on an application form. <see cref="Selector"/> is the stable
    /// target passed back to OpenCLI (a CSS id selector where possible, else a numeric ref).
    /// </summary>
    public class FormField
    {
        public string Selector { get; set; }
        public string Id { get; set; }
        public string Label { get; set; }
        public FormFieldType FieldType { get; set; }
        public string InputType { get; set; }
        public bool Required { get; set; }
        public List<string> Options { get; set; }

        public FormField()
        {
            Selector = string.Empty;
            Id = string.Empty;
            Label = string.Empty;
            InputType = string.Empty;
            Options = new List<string>();
        }
    }
}
