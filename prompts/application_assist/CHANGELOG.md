# application_assist Prompt Changelog

## v2 — Location, sponsorship polarity, self-identification (2026-12-03)

**Why:** testing v1 on real Greenhouse forms showed three gaps:
1. Location dropdowns ("Location (City)") need "Lagos, Nigeria", not the city or country alone. New detail `applicant.location` (falls back to "City, Country" in the app).
2. Sponsorship comes in two opposite forms: "Will you now or in the future require sponsorship?" (`applicant.requires_sponsorship`) and "Are you authorized to work ... without employer sponsorship?" (new `applicant.authorized_to_work_without_sponsorship`). v2 names both with examples and tells the model never to swap them, and to skip a question that asks both at once.
3. The standard US EEO questions (gender, Hispanic or Latino, veteran status, disability) were always skipped. v2 maps them to new details (`applicant.gender`, `applicant.hispanic_or_latino`, `applicant.veteran_status`, `applicant.disability_status`) only when the user has saved them; race/ethnicity beyond the Hispanic question, sexual orientation, transgender identity and age are still skipped.

The model still sees only detail names. The app matches Yes/No/Decline answers to each form's own option wording locally (`ApplicationAssistService.MatchChoice`).

**Eval:** golden set updated (EEO with and without saved details, sponsorship polarity, location). Pending the required Promptfoo run (`promptfoo eval --config application_assist/eval.yaml` from `prompts/`).

**v2 is the active prompt.** Changing it invalidates the cached system block once; later calls cache as before.

## v1 — Initial field mapping (2026-12-03)

First version, for issue #55 (Apply to Current Tab).

**Design:**
1. The model maps each form field to the *name* of a saved applicant detail (`applicant.email`, `answer:<question>`, …), to `generated`, or to `skip`. It never sees the applicant's values; the app fills them in locally after the tool call.
2. The only applicant text sent is the optional professional summary (`applicant_background`), used to draft answers to motivation/experience questions.
3. Conservative defaults: demographic/EEO, criminal record, consent and legal fields, and radio buttons are always skipped. Salary, notice period, sponsorship and work authorisation are never drafted.
4. `tool_choice` is forced to `map_application_fields`; `EnableCaching = true`.

**Caching:** the system prompt is static. The form fields, detail names and summary all go in the user message, so the cached system block is byte-identical across calls. Changing any text in this file invalidates the cache.

**Promptfoo eval note:** `messages.yaml` mirrors this prompt but asks for the tool arguments as raw JSON, because the Promptfoo run does not register the tool. Keep the two in sync.

**Eval results:** Pending the required Promptfoo run (`promptfoo eval --config application_assist/eval.yaml` from `prompts/`).

**Superseded by v2.**
