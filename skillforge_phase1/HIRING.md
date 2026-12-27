# SkillForge accounts and hiring

Use the Vite application in frontend/frontend-app and the single .NET 10 API in backend. PostgreSQL 16 was used for integration tests. The migration history includes SQLite-era column names. The API uses Npgsql.

## Setup

1. Use a verified backup and rehearse migration on an isolated PostgreSQL copy before starting the API against an existing database. Startup applies migrations automatically. Existing company requests become private drafts. Resume rows are assigned slots in selected-first order. Older excess rows remain in history. Existing documents with only parsed JSON remain accessible as JSON. New uploads store original bytes in PostgreSQL. Restrict database and backup access accordingly.
2. Configure ConnectionStrings__DefaultConnection and a random Jwt__Key of at least 32 characters in the environment. Set the SMTP settings in ../smtp.env.example via environment variables, using STARTTLS. Keep the password out of the repository. Set Google__ClientId to the web client ID with your real frontend origin registered. Google email proof alone never authorizes hiring.
3. Choose one or more trusted reviewers with independent accounts. Set Reviewers__0, Reviewers__1 and so on to their existing numeric AccountCredentials.Id values after confirming identities. Never use a recruiter or candidate profile number as the account ID. Reviewers must verify their own personal email and cannot review their own profile. Without reviewers, corporate reviews remain pending.
4. Run dotnet restore and dotnet run from backend. In frontend/frontend-app run npm ci and npm run dev. Use http://localhost:5173 with the API on port 10000. Keep /api on the same origin through a reverse proxy or configure VITE_API_BASE_URL for the new panel. Serve production traffic over HTTPS.

## Walkthrough

- Select a role on the sign-in page. Use native credentials or Google. For an existing native account, sign in and verify the personal email before explicitly linking Google in Account. New Google users start in the candidate portal. The password reset form takes a mailed code and a new password of 10 or more characters, up to 72 UTF-8 bytes.
- Open Applications or Manage hiring and select Account. Verify your personal email. Save a recruiter profile with a distinct work address, company HTTPS website, name and designation. Verify the work address. Codes expire in 15 minutes. Profile edits require another verification. A reviewer must independently establish hiring authority before approving in Account. Check the work domain, company and role with an independent company contact.
- Use Account to switch roles. The two profiles retain separate numeric IDs. Opt into recruiter discovery only if you want unsolicited outreach. Applications share the chosen document with that vacancy owner regardless of discovery preference.
- Candidates upload a readable PDF, DOCX or TXT file up to 5 MB before completing onboarding or applying. Select or archive on the dashboard. Replace in Applications > Résumés. The current slots are distinct from the version ID recorded at submission. Removing the last current résumé returns the profile to incomplete onboarding. Archived versions are retained. Production deployment needs a retention policy for archived applicant records.
- Recruiters can use the original AI-assisted form or Manage hiring > New vacancy. Complete the draft and explicitly publish. The landing page lists public jobs. Pausing or closing hides a job. Expiration is evaluated against the UTC deadline at read and apply time.
- Candidates choose Open jobs in Applications. Job recommendations use the selected résumé, dashboard preferences and optional notice period. The submitted résumé determines the separate required-skill coverage shown on the application. The score is never an automatic hiring decision. External links do not create internal applications.
- Recruiters open Manage hiring > Applications on a vacancy. Review the submitted document, advance through review, shortlist and interview, then select or reject. Candidates can refresh Applications to see chronological updates or withdraw before a final decision. Withdrawal blocks further document retrieval through this workflow.

## Integration suite

Use an isolated local PostgreSQL test server with a role that can create databases. The suite creates a uniquely named database and leaves it for inspection. It never targets the application database. Use PGHOST=127.0.0.1, PGPORT, PGUSER and PGPASSWORD in a private test shell. PGBIN defaults to the PostgreSQL 16 Windows installation. Leave SF_TEST_TEMPLATE unset for a clean migration run.

Build backend with dotnet build and frontend/frontend-app with npm ci followed by npm run build. From backend run python ../tests/hiring.py. Set SF_BROWSER=1 to include the Playwright scenario in Chromium after running npx playwright install chromium --only-shell in frontend/frontend-app. Ports 19418 and 19419 must be free. The runner uses an isolated Testing process with a temporary mail outbox, synthetic identities and local résumé estimates. Never use the Testing environment in production.

## P3 workforce planner

Open Projects on the recruiter dashboard, or Manage hiring > Plan a project. Enter a name, industry, delivery date, technology stack and a scope with at least eight words. The deadline defines the available calendar time. Existing team, budget, scale, deliverables, compliance, priority role and skill hints are optional. Use a synthetic brief for demonstrations. With Gemini configured, project information is sent to the configured provider.

The planner labels the source. Local estimates group technologies and project requirements into workstreams. Estimated effort varies with stack breadth, scope size and scale. Available time drives the number of seats and the feasibility estimate. Local estimates do not convert an existing team description or budget into guaranteed capacity. Confirm staffing, cost, delivery milestones and project dependencies before approval.

1. Edit headcounts, remove roles or deselect skills. Keep at least one role and one required skill per role. Save a revision to preserve the original and the edited estimate.
2. Approve the latest version. This locks that plan and creates one private draft per accepted role. Historical approvals from before the migration remain accessible. Older incompatible estimates need a fresh analysis to generate vacancies.
3. Use the generated vacancy links to review requirements, adjust the proposed experience range, enter work terms and supply an application deadline. Save each draft and publish selected roles using a verified recruiter.
4. Find matching candidates on an approved plan. This view only searches opted-in profiles. It ranks eligible current resumes, retains one match per candidate and identifies the version. A shortlist in the application inbox is a separate decision from contacting a discovered candidate.
5. Select a saved project again to refresh vacancy, application, interview and selection counts. Selection counts do not include outreach or external link clicks.

## P4 configuration and offline demonstration

The PowerShell backend launcher reads the ignored root .env file. Copy .env.example only if that file does not already exist. For the launcher, set POSTGRES_PASSWORD for the local postgres user and JWT_KEY to a private random value of at least 32 characters. Run ./skillforge_phase1/backend/run-backend.ps1 from the repository root. The default database is skillforge on localhost port 5432. Use the Vite frontend in skillforge_phase1/frontend/frontend-app and run npm ci then npm run dev.

For a local demo create a separate empty PostgreSQL database called skillforge_demo. Set ASPNETCORE_ENVIRONMENT=Development, Demo__Enabled=true and a private Demo__Password of at least 12 characters. The launcher chooses skillforge_demo. The API checks the database name, host and environment before applying migrations. It listens on loopback, disables the scheduled fetcher, Google, Gemini, Apify and outbound email, and seeds two published vacancies and synthetic candidate profiles. Sign in via the normal password form as owner@example.invalid (Recruiter) or applicant@example.invalid (Candidate). Both use the password chosen when the database was first initialized. Keep all credentials and personal files out of recordings. Use synthetic uploads only.

For live operation leave Demo__Enabled=false. Configure GEMINI_API_KEY, APIFY_API_TOKEN, GOOGLE_CLIENT_ID, SMTP_HOST, SMTP_PORT, SMTP_FROM, SMTP_USERNAME and SMTP_PASSWORD in the local .env file. Use Gemini__Endpoint to override an existing configured model endpoint. Set Reviewers__0 to a trusted independent verified account ID. Legacy EMAIL_SENDER and EMAIL_PASSWORD aliases remain available. ASP.NET environment keys such as Gemini__ApiKey take precedence over aliases. Do not put credentials in frontend variables or commit .env.

The integration suite also exercises staffing estimates, stale and duplicate approvals and revisions, publication safeguards and project progress. Use SF_BUILD=Release after dotnet build -c Release. SF_BROWSER=1 enables the browser scenario. Browser tests use preauthenticated synthetic accounts and an isolated local PostgreSQL server.

## P5 synthetic walkthrough

Run from skillforge_phase1 with PostgreSQL 16, Python, Node, .NET 10 and Playwright Chromium installed. Use a separate PowerShell process so the temporary database environment stays local to the test.

```powershell
dotnet build backend/SkillForge.API.csproj -c Release
npm.cmd --prefix frontend/frontend-app run build
powershell.exe -NoProfile -File tests/Showcase.ps1
python -m pip install Pillow imageio-ffmpeg
python tests/render_showcase.py
```

Use -ApiOnly on Showcase.ps1 to skip Chromium. The script starts a disposable loopback cluster with random credentials and stops it on exit. Temporary cluster files and logs remain under TEMP. Use only the synthetic fixtures. The browser uses API-created sessions. The renderer uses Windows Segoe UI and writes SkillForge-showcase.mp4 from eight screenshots in frontend/frontend-app/test-results/showcase. It overwrites the previous export. There is no audio or external publication.

### Recording and provider checks

From skillforge_phase1 after the builds above, install Playwright Chromium and its FFmpeg dependency. Set SF_FILM to the absolute path of frontend/frontend-app/test-results/full before running tests/Showcase.ps1 in a separate PowerShell process. Use python tests/linkedin.py with Pillow and imageio-ffmpeg to render the captured WebM sessions. It replaces the LinkedIn output. The editor includes results from the December 2026 checks. Verify those statements before reusing the edit. Clear SF_FILM after recording.

The independent tests/Showcase.ps1 -ProviderCheck uses the root secrets.env and a disposable loopback PostgreSQL database. This explicitly makes billable Gemini and Apify requests. Leave SF_EMAIL_TO unset unless a single verification email is intended. SF_GOOGLE_ONLY=1 runs only the interactive Chrome login check with a local test page on http://localhost:5173. Google must authorize that JavaScript origin. The helper verifies the session with a protected API call and never exports a session token to the video. Close the temporary window afterwards. The launcher stops the cluster, but temporary files can include personal data. Keep the test directory private.
