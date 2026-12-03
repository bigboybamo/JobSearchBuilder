using JobSearchBuilder.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// Schema, request message and response parsing for the map_application_fields tool.
    /// The request lists form fields and the names of the applicant's saved details, never
    /// their values; the only applicant text sent is the professional summary, as context
    /// for drafting answers to custom questions.
    /// </summary>
    public static class ApplicationFieldToolContract
    {
        public const string ToolName = "map_application_fields";

        public static string GetToolSchema()
        {
            return @"{
  ""type"": ""object"",
  ""properties"": {
    ""mappings"": {
      ""type"": ""array"",
      ""items"": {
        ""type"": ""object"",
        ""properties"": {
          ""ref"": { ""type"": ""string"", ""description"": ""The form field's ref, copied exactly from form_fields."" },
          ""source"": { ""type"": ""string"", ""description"": ""One name from applicant_fields or applicant_files, or 'generated', or 'skip'."" },
          ""generated_value"": { ""type"": ""string"", ""description"": ""Drafted answer when source is 'generated'; otherwise an empty string."" }
        },
        ""required"": [""ref"", ""source"", ""generated_value""],
        ""additionalProperties"": false
      }
    }
  },
  ""required"": [""mappings""],
  ""additionalProperties"": false
}";
        }

        public static string BuildUserMessage(FormSnapshot form, ApplicantProfile applicant)
        {
            if (form == null) throw new ArgumentNullException("form");
            if (applicant == null) throw new ArgumentNullException("applicant");

            JArray fields = new JArray();
            foreach (FormField field in form.Fields)
            {
                JObject item = new JObject
                {
                    { "ref", field.Selector },
                    { "label", field.Label },
                    { "type", field.FieldType.ToString().ToLowerInvariant() },
                    { "required", field.Required }
                };
                if (field.Options.Count > 0)
                    item["options"] = new JArray(field.Options);
                fields.Add(item);
            }

            JObject message = new JObject
            {
                { "job_title", form.Title ?? string.Empty },
                { "form_fields", fields },
                { "applicant_fields", new JArray(applicant.GetFieldValues().Keys.OrderBy(k => k, StringComparer.Ordinal)) },
                { "applicant_files", new JArray(applicant.GetFilePaths().Keys.OrderBy(k => k, StringComparer.Ordinal)) }
            };

            if (!string.IsNullOrWhiteSpace(applicant.ProfessionalSummary))
                message["applicant_background"] = applicant.ProfessionalSummary.Trim();

            return message.ToString(Formatting.Indented);
        }

        public static List<FieldMapping> ParseMappings(string argumentsJson)
        {
            if (string.IsNullOrWhiteSpace(argumentsJson))
                throw new InvalidOperationException("The field mapping result was empty.");

            JObject root;
            try
            {
                root = JObject.Parse(argumentsJson);
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException("The field mapping result was not valid JSON.", ex);
            }

            List<FieldMapping> mappings = new List<FieldMapping>();
            JArray items = (root["mappings"] ?? root["Mappings"]) as JArray;
            if (items == null)
                return mappings;

            foreach (JObject item in items.Children<JObject>())
            {
                string reference = ReadString(item, "ref", "Ref");
                if (reference.Length == 0)
                    continue;

                mappings.Add(new FieldMapping
                {
                    Ref = reference,
                    Source = ReadString(item, "source", "Source"),
                    GeneratedValue = ReadString(item, "generated_value", "GeneratedValue")
                });
            }

            return mappings;
        }

        private static string ReadString(JObject item, string snakeName, string pascalName)
        {
            JToken token = item[snakeName] ?? item[pascalName];
            if (token == null || token.Type == JTokenType.Null)
                return string.Empty;
            return ((string)token ?? string.Empty).Trim();
        }
    }
}
