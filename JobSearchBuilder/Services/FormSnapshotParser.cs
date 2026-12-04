using JobSearchBuilder.Models;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// Reduces the text tree returned by "opencli browser state" to the fillable form controls,
    /// so only field labels (not the job description or widget internals) reach the LLM.
    /// </summary>
    /// <remarks>
    /// Snapshot lines look like:
    ///   &lt;label id=email-label for=email /&gt;
    ///   Email
    ///   [9]&lt;input id=email aria-label=Email aria-required=true type=text /&gt;
    /// Attribute values are unquoted and may contain spaces, so a value runs until the next "name=".
    /// </remarks>
    public static class FormSnapshotParser
    {
        private const int MaxLabelLength = 300;

        private static readonly Regex ElementLine = new Regex(
            @"^\[(\d+)\]<(input|textarea|select)\b(.*)$", RegexOptions.IgnoreCase);

        private static readonly Regex LabelLine = new Regex(
            @"^(?:\[\d+\])?<label\b(.*)$", RegexOptions.IgnoreCase);

        private static readonly Regex OptionLine = new Regex(
            @"^(?:\[\d+\])?<option\b[^>]*>(.*?)</option>", RegexOptions.IgnoreCase);

        private static readonly Regex InlineText = new Regex(
            @"^(?:\[\d+\])?<(?:span|p|strong|b|em|legend|div|h\d)\b[^>]*>(.*?)</\w+>$", RegexOptions.IgnoreCase);

        // A value runs until the next "name=" or a bare boolean attribute such as "required".
        private static readonly Regex Attribute = new Regex(
            @"(?:^|\s)([A-Za-z_:][-A-Za-z0-9_:.]*)=(.*?)(?=\s+[A-Za-z_:][-A-Za-z0-9_:.]*=|\s+(?:required|disabled|checked|readonly|multiple|selected|autofocus|hidden)(?=\s|$)|$)");

        private static readonly Regex CssIdentifier = new Regex(@"^[A-Za-z_][-A-Za-z0-9_]*$");

        private static readonly HashSet<string> IgnoredInputTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "hidden", "submit", "button", "reset", "image", "search"
        };

        /// <summary>
        /// Combines snapshots of one page read at several scroll positions. <paramref name="scan"/>
        /// runs top to bottom; <paramref name="final"/> is the last read, the only one whose
        /// numeric-ref selectors are still valid, so ref-only fields are taken from it alone.
        /// Fields keep page order, each listed once.
        /// </summary>
        public static FormSnapshot Merge(IList<FormSnapshot> scan, FormSnapshot final)
        {
            if (final == null) throw new ArgumentNullException("final");

            FormSnapshot merged = new FormSnapshot { Url = final.Url, Title = final.Title };
            List<FormField> ordered = new List<FormField>();
            Dictionary<string, int> indexBySelector = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (FormSnapshot snapshot in scan ?? new List<FormSnapshot>())
            {
                if (snapshot == null)
                    continue;
                if (merged.Title.Length == 0)
                    merged.Title = snapshot.Title ?? string.Empty;

                foreach (FormField field in snapshot.Fields)
                {
                    if (IsSnapshotRef(field.Selector) || indexBySelector.ContainsKey(field.Selector))
                        continue;
                    indexBySelector[field.Selector] = ordered.Count;
                    ordered.Add(field);
                }
            }

            // Final fields replace their scanned copies; new ones go after the previous final field.
            int insertAt = 0;
            foreach (FormField field in final.Fields)
            {
                int existing;
                if (!IsSnapshotRef(field.Selector) && indexBySelector.TryGetValue(field.Selector, out existing))
                {
                    ordered[existing] = field;
                    insertAt = existing + 1;
                    continue;
                }

                ordered.Insert(insertAt, field);
                for (int i = insertAt; i < ordered.Count; i++)
                {
                    if (!IsSnapshotRef(ordered[i].Selector))
                        indexBySelector[ordered[i].Selector] = i;
                }
                insertAt++;
            }

            merged.Fields.AddRange(ordered);
            return merged;
        }

        /// <summary>True for numeric refs, which are only valid for the snapshot they came from.</summary>
        public static bool IsSnapshotRef(string selector)
        {
            if (string.IsNullOrEmpty(selector))
                return false;
            foreach (char c in selector)
            {
                if (!char.IsDigit(c))
                    return false;
            }
            return true;
        }

        public static FormSnapshot Parse(string snapshot)
        {
            FormSnapshot result = new FormSnapshot();
            if (string.IsNullOrWhiteSpace(snapshot))
                return result;

            Dictionary<string, string> labelsByFor = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenSelectors = new HashSet<string>(StringComparer.Ordinal);
            string pendingLabelFor = null;
            string pendingLabelText = string.Empty;
            bool collectingLabel = false;
            string lastClosedLabel = string.Empty;
            string textSinceLastField = string.Empty;
            FormField lastSelect = null;
            bool inHeader = true;

            foreach (string rawLine in snapshot.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0)
                    continue;

                if (inHeader)
                {
                    if (line == "---")
                    {
                        inHeader = false;
                        continue;
                    }
                    if (line.StartsWith("url:", StringComparison.OrdinalIgnoreCase))
                        result.Url = line.Substring(4).Trim();
                    else if (line.StartsWith("title:", StringComparison.OrdinalIgnoreCase))
                        result.Title = line.Substring(6).Trim();
                    else if (line.StartsWith("<"))
                        inHeader = false;
                    else
                        continue;

                    if (inHeader)
                        continue;
                }

                Match labelMatch = LabelLine.Match(line);
                if (labelMatch.Success)
                {
                    CloseLabel(labelsByFor, ref collectingLabel, pendingLabelFor, pendingLabelText, ref lastClosedLabel);
                    Dictionary<string, string> labelAttributes = ParseAttributes(StripTagEnd(labelMatch.Groups[1].Value));
                    pendingLabelFor = GetValue(labelAttributes, "for");
                    pendingLabelText = ExtractInnerText(line);
                    collectingLabel = true;
                    continue;
                }

                Match optionMatch = OptionLine.Match(line);
                if (optionMatch.Success)
                {
                    string optionText = optionMatch.Groups[1].Value.Trim();
                    if (lastSelect != null && optionText.Length > 0 && !lastSelect.Options.Contains(optionText))
                        lastSelect.Options.Add(optionText);
                    continue;
                }

                Match elementMatch = ElementLine.Match(line);
                if (elementMatch.Success)
                {
                    CloseLabel(labelsByFor, ref collectingLabel, pendingLabelFor, pendingLabelText, ref lastClosedLabel);

                    FormField field = BuildField(
                        elementMatch.Groups[1].Value,
                        elementMatch.Groups[2].Value,
                        StripTagEnd(elementMatch.Groups[3].Value),
                        labelsByFor,
                        lastClosedLabel,
                        textSinceLastField);

                    lastClosedLabel = string.Empty;
                    textSinceLastField = string.Empty;
                    lastSelect = null;

                    if (field == null || !seenSelectors.Add(field.Selector))
                        continue;

                    result.Fields.Add(field);
                    if (field.FieldType == FormFieldType.Select)
                        lastSelect = field;
                    continue;
                }

                // Any other interactive element (e.g. a phone country button) ends the label,
                // so widget contents such as country lists are not read as label text.
                if (line.StartsWith("[") && collectingLabel)
                    CloseLabel(labelsByFor, ref collectingLabel, pendingLabelFor, pendingLabelText, ref lastClosedLabel);

                string text = ToText(line);
                if (text.Length == 0)
                    continue;

                if (collectingLabel)
                    pendingLabelText = Append(pendingLabelText, text);
                textSinceLastField = KeepTail(Append(textSinceLastField, text));
            }

            return result;
        }

        private static FormField BuildField(
            string refNumber,
            string tag,
            string attributeText,
            Dictionary<string, string> labelsByFor,
            string lastClosedLabel,
            string textSinceLastField)
        {
            Dictionary<string, string> attributes = ParseAttributes(attributeText);
            string id = GetValue(attributes, "id");
            string name = GetValue(attributes, "name");
            string inputType = GetValue(attributes, "type").ToLowerInvariant();
            string role = GetValue(attributes, "role");

            if (IsIgnored(tag, id, name, inputType))
                return null;

            FormField field = new FormField
            {
                Id = id,
                InputType = inputType,
                Selector = BuildSelector(refNumber, id, name),
                FieldType = ResolveType(tag, inputType, role),
                Required = string.Equals(GetValue(attributes, "aria-required"), "true", StringComparison.OrdinalIgnoreCase)
                    || Regex.IsMatch(attributeText, @"(?:^|\s)required(?:\s|$)", RegexOptions.IgnoreCase)
            };

            string label;
            if (id.Length == 0 || !labelsByFor.TryGetValue(id, out label) || label.Length == 0)
            {
                label = FirstNonEmpty(
                    lastClosedLabel,
                    GetValue(attributes, "aria-label"),
                    GetValue(attributes, "placeholder"),
                    textSinceLastField,
                    name);
            }

            field.Label = Truncate(label);
            return field;
        }

        private static bool IsIgnored(string tag, string id, string name, string inputType)
        {
            if (string.Equals(tag, "input", StringComparison.OrdinalIgnoreCase) && IgnoredInputTypes.Contains(inputType))
                return true;

            // Phone-number country pickers (intl-tel-input) and captcha internals are not form answers.
            if (id.StartsWith("iti-", StringComparison.OrdinalIgnoreCase))
                return true;

            return id.IndexOf("recaptcha", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("recaptcha", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static FormFieldType ResolveType(string tag, string inputType, string role)
        {
            if (string.Equals(tag, "textarea", StringComparison.OrdinalIgnoreCase))
                return FormFieldType.TextArea;
            if (string.Equals(tag, "select", StringComparison.OrdinalIgnoreCase))
                return FormFieldType.Select;
            if (string.Equals(role, "combobox", StringComparison.OrdinalIgnoreCase))
                return FormFieldType.Combobox;

            switch (inputType)
            {
                case "file": return FormFieldType.File;
                case "checkbox": return FormFieldType.Checkbox;
                case "radio": return FormFieldType.Radio;
                default: return FormFieldType.Text;
            }
        }

        private static string BuildSelector(string refNumber, string id, string name)
        {
            if (id.Length > 0)
            {
                if (CssIdentifier.IsMatch(id))
                    return "#" + id;
                if (id.IndexOf('"') < 0 && id.IndexOf('\\') < 0)
                    return "[id=\"" + id + "\"]";
            }

            if (name.Length > 0 && name.IndexOf('"') < 0 && name.IndexOf('\\') < 0)
                return "[name=\"" + name + "\"]";

            // Numeric refs are only valid for the snapshot they came from.
            return refNumber;
        }

        private static Dictionary<string, string> ParseAttributes(string text)
        {
            Dictionary<string, string> attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match match in Attribute.Matches(text ?? string.Empty))
            {
                string key = match.Groups[1].Value;
                if (!attributes.ContainsKey(key))
                    attributes[key] = match.Groups[2].Value.Trim();
            }
            return attributes;
        }

        private static string StripTagEnd(string text)
        {
            string value = text ?? string.Empty;
            int close = value.IndexOf('>');
            if (close >= 0)
                value = value.Substring(0, close);
            return value.TrimEnd('/', ' ').Trim();
        }

        private static string ExtractInnerText(string line)
        {
            int close = line.IndexOf('>');
            int end = line.LastIndexOf("</", StringComparison.Ordinal);
            if (close < 0 || end <= close)
                return string.Empty;
            return ToText(line.Substring(close + 1, end - close - 1));
        }

        private static string ToText(string line)
        {
            if (line.StartsWith("<") || line.StartsWith("["))
            {
                Match inline = InlineText.Match(line);
                if (!inline.Success)
                    return string.Empty;
                line = inline.Groups[1].Value.Trim();
            }

            if (line == "*" || line.StartsWith("|"))
                return string.Empty;

            return line.TrimEnd('*', ' ').Trim();
        }

        private static void CloseLabel(
            Dictionary<string, string> labelsByFor,
            ref bool collectingLabel,
            string pendingLabelFor,
            string pendingLabelText,
            ref string lastClosedLabel)
        {
            if (!collectingLabel)
                return;

            collectingLabel = false;
            if (!string.IsNullOrEmpty(pendingLabelFor))
            {
                labelsByFor[pendingLabelFor] = pendingLabelText;
                lastClosedLabel = string.Empty;
            }
            else
            {
                lastClosedLabel = pendingLabelText;
            }
        }

        private static string GetValue(Dictionary<string, string> attributes, string key)
        {
            string value;
            return attributes.TryGetValue(key, out value) ? value ?? string.Empty : string.Empty;
        }

        private static string Append(string existing, string text)
        {
            return existing.Length == 0 ? text : existing + " " + text;
        }

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (string value in values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                    return value.Trim();
            }
            return string.Empty;
        }

        /// <summary>Keeps the text nearest the next field; earlier page text is irrelevant as a label.</summary>
        private static string KeepTail(string value)
        {
            if (value.Length <= MaxLabelLength)
                return value;
            return value.Substring(value.Length - MaxLabelLength).TrimStart();
        }

        private static string Truncate(string value)
        {
            if (value.Length <= MaxLabelLength)
                return value;
            return value.Substring(0, MaxLabelLength);
        }
    }
}
