# application_assist Prompt Changelog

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

**v1 is the active prompt.**
