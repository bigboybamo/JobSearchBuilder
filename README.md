# JobSearchBuilder

A Windows desktop application that builds targeted Google search queries for job hunting. Instead of trawling job boards one by one, JobSearchBuilder generates a single `site:`-scoped Google query that searches directly inside the career portals of the most popular Applicant Tracking Systems (ATS) — Greenhouse, Lever, Workable, Ashby, Workday, and more.

---

## How it works

Google supports the `site:` operator to restrict results to a specific domain. JobSearchBuilder assembles a query that combines multiple `site:` filters with your tech stack, role, seniority, location, visa, and remote preferences:

```
(
  site:boards.greenhouse.io
  OR site:jobs.lever.co
  OR site:apply.workable.com
)
("C#" OR ".NET" OR "ASP.NET Core")
(Developer OR Engineer)
(Senior)
("United Kingdom" OR UK OR London OR Manchester)
("visa sponsorship" OR "sponsor visa")
(remote OR hybrid)
```

Clicking **Open in Google** fires this query with `&tbs=li:1` (past 24 hours) so only fresh postings appear.

---

## Features

- **Search profiles** — save, edit and delete named profiles so you can switch between different job searches instantly
- **Five keyword categories** — Tech Stack, Roles, Locations, Visa filters, Remote/Hybrid filters
- **ATS source groups** — pick which job board platforms to search; groups can be combined freely
- **Live query preview** — the query rebuilds as you type, before you save anything
- **One-click Google search** — opens the assembled query directly in your browser
- **Copy to clipboard** — paste the raw query into any search engine
- **Persistent storage** — profiles are saved to a local SQL Server database and survive restarts

### AI features

These need an AI provider (Anthropic, OpenAI, or Gemini). See [AI provider](#3-ai-provider).

- **Describe Role**: type a plain English description of the role you want (e.g. "Senior .NET developer, fully remote, UTC+1, no clearance"). The app fills in every chip category for you.
- **Bulk Describe**: paste several role descriptions, one per line, and get a profile for each. Apply a result to the current profile or save it as a new one.
- **Review Query**: checks the assembled query for problems and suggests improvements.
- **Chip suggestions**: suggests terms as you type into a keyword box.
- **Application pre-fill (Choose Tabs)**: fills in job application forms open in Microsoft Edge from your saved **My Details**. It never submits; you review each form and submit it yourself. Also needs OpenCLI. See [Application pre-fill](#4-application-pre-fill-optional).

---

## Prerequisites

| Requirement | Version |
|---|---|
| Windows | 10 or 11 |
| .NET Framework | 4.8 |
| SQL Server | Any edition (Express, Developer, LocalDB) |
| AI provider API key | Optional. Needed for the [AI features](#ai-features) |
| Node.js, OpenCLI and Microsoft Edge | Optional. Needed for [application pre-fill](#4-application-pre-fill-optional) |

---

## Setup

### 1. Database

Run `Scripts/CreateTables.sql` against your SQL Server instance. The script creates the `JobSearchBuilder` database and all three tables if they don't already exist, and seeds a default **UK Sponsorship .NET** profile so the app isn't empty on first launch.

```powershell
sqlcmd -S .\SQLEXPRESS -i Scripts\CreateTables.sql
```

### 2. Connection string

Edit `appsettings.json` and set `ConnectionString` to match your instance:

```json
{
  "ConnectionString": "Server=.\\SQLEXPRESS;Database=JobSearchBuilder;Integrated Security=true;TrustServerCertificate=True;"
}
```

### 3. AI provider

Search building, profiles, and Open in Google / Copy work without an AI provider. Every [AI feature](#ai-features) needs one: Describe Role, Bulk Describe, Review Query, chip suggestions, and application pre-fill.

Set the API key for the active provider as an environment variable. For local development you can put it in a `.env` file at the repo root instead (it is gitignored); an environment variable takes precedence over `.env`.

```
ANTHROPIC_API_KEY=sk-ant-...
OPENAI_API_KEY=sk-...        # only needed if switching to OpenAI
GEMINI_API_KEY=...           # only needed if switching to Gemini
```

Only the key for the active provider (set in `appsettings.json` under `Ai.Provider`) needs to be populated. The model for each provider is set under `Ai.Models`.

Without a key, the app still starts. Describe Role, Bulk Describe, Review Query, and Choose Tabs show an *"AI provider is unavailable"* message when used, and chip suggestions simply don't appear.

### 4. Application pre-fill (optional)

**Choose Tabs** fills in the job applications you have open in Microsoft Edge. It needs:

1. **An AI provider** (step 3).
2. **OpenCLI** and its browser extension:
   ```powershell
   npm install -g @jackwener/opencli
   ```
   Then install the **OpenCLI** Browser Bridge extension in Edge from the [Chrome Web Store](https://chromewebstore.google.com/detail/opencli/ildkmabpimmkaediidaifkhjpohdnifk) (Edge can install Chrome Web Store extensions). Run `opencli doctor` to check that the extension is connected.
3. **My Details**: open **My Details** in the app and save at least your first name, last name, and email. Add a resume to have it attached.

Then open the job postings in Edge, click **Choose Tabs**, tick the tabs to fill, and click **Apply**. Each form is filled but **never submitted**. Review every field, especially answers marked as drafted by AI, and submit it yourself in Edge.

Supported platforms (single-page application forms):

| Platform | Pages matched |
|---|---|
| Greenhouse | `job-boards.greenhouse.io`, `job-boards.eu.greenhouse.io`, `boards.greenhouse.io` |
| Lever | `jobs.lever.co`, `jobs.eu.lever.co` |
| Ashby | `jobs.ashbyhq.com` |
| Workable | `apply.workable.com` |
| BambooHR | `*.bamboohr.com` |
| SmartRecruiters | `jobs.smartrecruiters.com` |
| Recruitee | `*.recruitee.com` |
| Teamtailor | `*.teamtailor.com` |
| Personio | `*.jobs.personio.com`, `*.jobs.personio.de` |
| Breezy | `*.breezy.hr` |
| Pinpoint | `*.pinpointhq.com` |
| JazzHR | `*.applytojob.com` |

Portals that need a sign-in or several steps (Workday, SuccessFactors, Oracle Cloud, and similar) are not supported. You can still search them.

**What the AI sees:** the form's field labels and the *names* of your saved details (for example "email" or "phone"). It never sees the values. Values are filled in locally by the app. The AI also drafts answers to free-text questions such as "Why do you want to work here?"; the app marks these for you to review.

Pre-fill settings live in `appsettings.json` under `OpenCli`:

| Setting | Default | Meaning |
|---|---|---|
| `NodePath` | `node` | Path to `node.exe` |
| `ScriptPath` | empty | OpenCLI entry script; empty finds the global npm install |
| `Profile` | empty | OpenCLI profile alias, if you use more than one browser profile |
| `EdgeProfileDirectory` | empty | Edge profile that **Open in Google** opens, e.g. `Profile 1` |
| `TimeoutSeconds` | `60` | Time limit for each browser command |
| `MaxParallelFills` | `1` | How many browser operations run at once when filling several tabs |

### 5. Build & run

Open `JobSearchBuilder.sln` in Visual Studio 2022 and press **F5**, or build from the command line:

```powershell
msbuild JobSearchBuilder.sln /p:Configuration=Release
```

---

## Project structure

```
JobSearchBuilder/
├── Interfaces/
│   └── IProfileStore.cs           # Profile persistence contract
├── Models/
│   ├── AtsSourceGroup.cs          # A named set of ATS domains
│   ├── SearchProfile.cs           # All the criteria for one search
│   └── SearchQuery.cs             # Query result model
├── Services/
│   ├── AppSettingsLoader.cs       # Reads appsettings.json
│   ├── IDbConnectionFactory.cs    # Database connection abstraction
│   ├── SqlConnectionFactory.cs    # SQL Server implementation
│   ├── SqlProfileStore.cs         # Persists profiles to SQL Server
│   ├── InMemoryProfileStore.cs    # In-memory store (used in unit tests)
│   └── QueryBuilder.cs            # Assembles the Google query string
├── Scripts/
│   └── CreateTables.sql           # One-time database setup script
├── MainForm.cs                    # Main UI
└── appsettings.json               # Runtime configuration
```

---

## Database schema

```
SearchProfiles          ProfileKeywords             ProfileSourceGroups
─────────────────       ──────────────────────      ───────────────────────
Id   (PK, identity)     Id   (PK, identity)         ProfileId  (PK, FK)
Name                    ProfileId  (FK → cascade)   SourceGroupId  (PK)
Seniority               Category   (Stack | Role
CreatedAt                           Location | Visa
UpdatedAt                           Remote)
                        Keyword
```

All keyword lists are stored in a single `ProfileKeywords` table distinguished by `Category`, keeping the schema flat and easy to query.

---

## Adding ATS source groups

ATS groups are defined in `appsettings.json` under `AtsSourceGroups`. Add a new entry to cover additional platforms:

```json
{
  "Id": 6,
  "Name": "ATS Set #6 – Personio / Factorial",
  "Domains": [
    "jobs.personio.com",
    "jobs.factorialhr.com"
  ]
}
```

No code changes required — the app reads the groups at startup.

---

## Logs

The app writes structured logs (one JSON object per entry, each followed by a line of underscores) to one file per day, for example `applog_12_02_26.log` for 12 February 2026:

```
%LOCALAPPDATA%\JobSearchBuilder\logs\applog_dd_MM_yy.log
```

Paste that path into File Explorer to open it. Logs record startup and shutdown, AI provider selection, Describe Role, Bulk Describe, Review Query, application pre-fill (timings and field counts only), profile database operations, country loading, and unhandled exceptions.

Configure logging in `appsettings.json` under `Logging`:

| Setting | Default | Meaning |
|---|---|---|
| `MinimumLevel` | `Information` | `Debug`, `Information`, `Warning`, `Error`, or `Critical` |
| `Directory` | empty | Log folder; empty uses the path above |
| `MaxFileSizeKb` | `1024` | A day's file rolls to `applog_dd_MM_yy.1.log` at this size, replacing any earlier overflow file for that day |
| `RetainedFileCount` | `5` | Previous days' logs to keep, not counting today; older days are deleted |

Logs never include role descriptions, prompts, provider response bodies, your saved details, or form content such as dropdown options. API keys, authorization headers, and connection string values are redacted.

---

## Running the tests

```powershell
dotnet test JobSearchBuilder.Tests
```

The test suite uses an in-memory SQLite database so no SQL Server is needed to run tests. Tests cover `SqlProfileStore` (insert, update, delete, all read operations) and `QueryBuilder` (query assembly and Google URL generation).

---

## Default search profile

The setup script seeds one profile out of the box:

| Field | Value |
|---|---|
| Name | UK Sponsorship .NET |
| Seniority | Senior |
| Stack | C#, .NET, ASP.NET Core |
| Roles | Developer, Engineer |
| Locations | United Kingdom, UK, London, Manchester, Leeds, Birmingham |
| Visa | visa sponsorship, sponsor visa |
| Remote | remote, hybrid |
| ATS groups | Set #1 (Greenhouse / Lever / Workable), Set #2 (BambooHR / Rippling / Ashby) |

Edit or delete it once you have the app running and want to tailor it to your own search.
