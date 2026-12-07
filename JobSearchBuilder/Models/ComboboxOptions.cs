using System.Collections.Generic;

namespace JobSearchBuilder.Models
{
    /// <summary>
    /// The options of one searchable dropdown, read from the menu that belongs to that field.
    /// </summary>
    public class ComboboxOptions
    {
        /// <summary>
        /// False when the field could not be read this way (it was not found, or the selector
        /// is an OpenCLI ref that page script cannot see). Callers then fall back to a page-wide search.
        /// </summary>
        public bool Found { get; set; }

        /// <summary>True when the field's option list was open when it was read.</summary>
        public bool MenuOpen { get; set; }

        /// <summary>True while the list shows a loading notice (results of a search still on their way).</summary>
        public bool Loading { get; set; }

        /// <summary>The options in the field's list, in order. All of them are treated as visible.</summary>
        public List<BrowserElementMatch> Options { get; set; }

        public ComboboxOptions()
        {
            Options = new List<BrowserElementMatch>();
        }
    }
}
