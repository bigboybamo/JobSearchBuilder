using JobSearchBuilder.Models;
using JobSearchBuilder.Services;
using NUnit.Framework;
using System.Linq;

namespace JobSearchBuilder.Tests
{
    [TestFixture]
    public class FormSnapshotParserTests
    {
        // Shaped like real "opencli browser state" output from a Greenhouse form (spike, issue #55).
        private const string GreenhouseSnapshot =
@"url: https://job-boards.greenhouse.io/example/jobs/123
title: Job Application for Senior Engineer at Example
viewport: 1272x674
page_scroll: 4.7↑ 3.2↓
---
<body />
  <main />
    <ul />
      <li>5+ years of hands-on experience in C#</li>
    <h2>Apply for this job</h2>
    [6]<button aria-disabled=false />
      Autofill my application
    <form method=get action=/example/jobs/123 id=application-form />
      <label id=first_name-label for=first_name />
        First Name
        <span>*</span>
      [7]<input id=first_name aria-label=First Name aria-required=true type=text maxlength=255 autocomplete=given-name />
      <label id=email-label for=email />
        Email
        <span>*</span>
      [9]<input id=email aria-label=Email aria-required=true type=text maxlength=255 autocomplete=email />
      <label id=phone-label for=phone />
        Phone
      [17]<button aria-expanded=false aria-label=Select country aria-haspopup=dialog title=Select country />
      [18]<input id=iti-0__search-input type=search placeholder=Search role=combobox aria-label=Search />
      [24]<li id=iti-0__item-af tabindex=-1 role=option aria-selected=false />
        [22]<span>Afghanistan</span>
        [23]<span>+93</span>
      [998]<input id=phone aria-label=Phone aria-required=true type=tel maxlength=255 autocomplete=off />
      <label id=country-label for=country />
        Country
      [10]<input autocomplete=off id=country tabindex=0 type=text aria-expanded=false aria-haspopup=true aria-required=true role=combobox />
      <label id=resume-label />
        Resume/CV
      [1002]<button>Attach</button>
      [1003]<input id=resume type=file accept=.pdf,.doc,.docx,.txt,.rtf />
      [1012]<input id=question_111 aria-label=LinkedIn Profile aria-required=false type=text maxlength=255 />
      [1016]<input autocomplete=off id=question_222 tabindex=0 type=text aria-expanded=false aria-haspopup=true aria-required=true role=combobox />
      <label id=q3-label for=question_333 />
        Do you have any convictions which are currently unspent?
      [1020]<textarea id=question_333 aria-required=true />
      Gender
      [1030]<input autocomplete=off id=4024817002 tabindex=0 type=text aria-expanded=false aria-haspopup=true aria-required=false role=combobox />
      [1031]<input id=hidden_token type=hidden />
      <label for=notice />
        Notice period
      [1040]<select id=notice required />
        <option value=1>Immediately</option>
        <option value=2>One month</option>
      [1050]<input id=consent type=checkbox />
      [1054]<textarea id=g-recaptcha-response-100000 name=g-recaptcha-response />
      [1060]<button type=submit>Submit application</button>
";

        private FormSnapshot _snapshot;

        [SetUp]
        public void SetUp()
        {
            _snapshot = FormSnapshotParser.Parse(GreenhouseSnapshot);
        }

        private FormField Field(string id)
        {
            return _snapshot.Fields.FirstOrDefault(f => f.Id == id);
        }

        [Test]
        public void Parse_Header_ReadsUrlAndTitle()
        {
            Assert.That(_snapshot.Url, Is.EqualTo("https://job-boards.greenhouse.io/example/jobs/123"));
            Assert.That(_snapshot.Title, Is.EqualTo("Job Application for Senior Engineer at Example"));
        }

        [Test]
        public void Parse_GreenhouseForm_ReturnsOnlyFillableFieldsInOrder()
        {
            string[] ids = _snapshot.Fields.Select(f => f.Id).ToArray();

            Assert.That(ids, Is.EqualTo(new[]
            {
                "first_name", "email", "phone", "country", "resume", "question_111",
                "question_222", "question_333", "4024817002", "notice", "consent"
            }));
        }

        [Test]
        public void Parse_LabelWithFor_UsesLabelTextWithoutAsterisk()
        {
            Assert.That(Field("first_name").Label, Is.EqualTo("First Name"));
            Assert.That(Field("first_name").Required, Is.True);
        }

        [Test]
        public void Parse_PhoneWithCountryWidget_LabelExcludesCountryList()
        {
            Assert.That(Field("phone").Label, Is.EqualTo("Phone"));
            Assert.That(_snapshot.Fields.Any(f => f.Id.StartsWith("iti-")), Is.False);
        }

        [Test]
        public void Parse_LabelWithoutFor_AppliesToNextField()
        {
            Assert.That(Field("resume").Label, Is.EqualTo("Resume/CV"));
            Assert.That(Field("resume").FieldType, Is.EqualTo(FormFieldType.File));
        }

        [Test]
        public void Parse_AriaLabelOnly_UsesAriaLabel()
        {
            Assert.That(Field("question_111").Label, Is.EqualTo("LinkedIn Profile"));
            Assert.That(Field("question_111").Required, Is.False);
        }

        [Test]
        public void Parse_PlainTextBeforeField_UsedAsFallbackLabel()
        {
            Assert.That(Field("4024817002").Label, Is.EqualTo("Gender"));
        }

        [Test]
        public void Parse_Combobox_DetectedFromRole()
        {
            Assert.That(Field("country").FieldType, Is.EqualTo(FormFieldType.Combobox));
            Assert.That(Field("question_222").FieldType, Is.EqualTo(FormFieldType.Combobox));
        }

        [Test]
        public void Parse_IdStartingWithDigit_UsesAttributeSelector()
        {
            Assert.That(Field("4024817002").Selector, Is.EqualTo("[id=\"4024817002\"]"));
            Assert.That(Field("first_name").Selector, Is.EqualTo("#first_name"));
        }

        [Test]
        public void Parse_Select_CollectsOptionsAndBareRequiredAttribute()
        {
            FormField notice = Field("notice");

            Assert.That(notice.FieldType, Is.EqualTo(FormFieldType.Select));
            Assert.That(notice.Label, Is.EqualTo("Notice period"));
            Assert.That(notice.Required, Is.True);
            Assert.That(notice.Options, Is.EqualTo(new[] { "Immediately", "One month" }));
        }

        [Test]
        public void Parse_TextareaAndCheckbox_TypesResolved()
        {
            Assert.That(Field("question_333").FieldType, Is.EqualTo(FormFieldType.TextArea));
            Assert.That(Field("question_333").Label, Is.EqualTo("Do you have any convictions which are currently unspent?"));
            Assert.That(Field("consent").FieldType, Is.EqualTo(FormFieldType.Checkbox));
        }

        [Test]
        public void Parse_HiddenRecaptchaAndButtons_AreExcluded()
        {
            Assert.That(Field("hidden_token"), Is.Null);
            Assert.That(_snapshot.Fields.Any(f => f.Id.Contains("recaptcha")), Is.False);
        }

        [Test]
        public void Parse_ElementWithoutIdOrName_FallsBackToNumericRef()
        {
            FormSnapshot snapshot = FormSnapshotParser.Parse("---\n[42]<input type=text aria-label=City />");

            Assert.That(snapshot.Fields.Single().Selector, Is.EqualTo("42"));
            Assert.That(snapshot.Fields.Single().Label, Is.EqualTo("City"));
        }

        [TestCase(null)]
        [TestCase("")]
        public void Parse_EmptySnapshot_ReturnsNoFields(string snapshot)
        {
            Assert.That(FormSnapshotParser.Parse(snapshot).Fields, Is.Empty);
        }

        // ---- Merge -----------------------------------------------------------

        private static FormSnapshot Snapshot(params string[] selectors)
        {
            FormSnapshot snapshot = new FormSnapshot { Title = "Apply" };
            foreach (string selector in selectors)
                snapshot.Fields.Add(new FormField { Selector = selector, Label = selector, FieldType = FormFieldType.Text });
            return snapshot;
        }

        [Test]
        public void Merge_OverlappingScans_KeepsPageOrderWithoutDuplicates()
        {
            FormSnapshot merged = FormSnapshotParser.Merge(
                new[] { Snapshot("#first", "#last"), Snapshot("#last", "#email"), Snapshot("#email", "#phone") },
                Snapshot("#first", "#last"));

            Assert.That(merged.Fields.Select(f => f.Selector), Is.EqualTo(new[] { "#first", "#last", "#email", "#phone" }));
        }

        [Test]
        public void Merge_RefOnlyFields_TakenFromFinalReadOnly()
        {
            FormSnapshot merged = FormSnapshotParser.Merge(
                new[] { Snapshot("#first", "12"), Snapshot("#email", "40") },
                Snapshot("#first", "7", "#email"));

            Assert.That(merged.Fields.Select(f => f.Selector), Is.EqualTo(new[] { "#first", "7", "#email" }));
        }

        [Test]
        public void Merge_FinalFieldReplacesScannedCopy()
        {
            FormSnapshot final = Snapshot("#email");
            final.Fields[0].Label = "Email address";

            FormSnapshot merged = FormSnapshotParser.Merge(new[] { Snapshot("#email") }, final);

            Assert.That(merged.Fields.Single().Label, Is.EqualTo("Email address"));
        }

        [TestCase("12", true)]
        [TestCase("#email", false)]
        [TestCase("[name=\"q1\"]", false)]
        [TestCase("", false)]
        public void IsSnapshotRef_Selectors(string selector, bool expected)
        {
            Assert.That(FormSnapshotParser.IsSnapshotRef(selector), Is.EqualTo(expected));
        }
    }
}
