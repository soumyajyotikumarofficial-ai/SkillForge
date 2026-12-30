# SkillForge implementation report

P1 through P4 are implemented. Local verification details and remaining live-service checks appear below. See the P5 checkpoint below for the local walkthrough.

## Backend changes
Under skillforge_phase1/backend
- Migrations/20261024140000_ConsolidateCandidateSkills.cs merges delimited values. Migrations/20261024150000_BackfillResumeSkillsToCandidateProfile.cs preserves legacy rows and proficiency. Existing migration history is unchanged. Recover deleted data from a verified backup before considering a corrective migration.
- Controllers/JobController.cs restricts manual sync to Admin. Confirm admin provisioning. Controllers/CandidateMatchingController.cs requires Recruiter. Controllers/MatchingController.cs returns 410 for the obsolete canned match.
- Controllers/RecruitmentEmailController.cs checks recruiter ownership, selected shortlist membership and audit scope. Corporate verification and discovery consent were added in P1.
- Services/EmailNotificationService.cs and Services/GmailSmtpService.cs prefer Smtp settings with Email compatibility. Use one complete configuration from a secret store. No provider was contacted for verification.
- Added skillforge_phase1/tests/Skills.ps1 for isolated PostgreSQL 16 SQL checks. Run in a separate PowerShell process. Test clusters are under the temp directory.
- CODEX_PROGRESS.md tracks the remaining work. Frontend, branding, credentials and existing application data untouched.

## Running locally
After reviewing pending migrations against an isolated database, run dotnet run from skillforge_phase1/backend. Run npm ci then npm run dev from skillforge_phase1/frontend. Startup unverified.

## Earlier P0 verification
SDK 10.0.405 and Node v24.22.3. Restore succeeded with NuGet audit disabled. Initial Debug build encountered a file lock. No xUnit results. npm ci, Vite build, Playwright and showcase pending. No recording or screenshots produced. No live PostgreSQL application, SMTP, Gemini, Google or Apify verification.

## Verified P0 checkpoint
Restore succeeded with NuGet audit disabled. After a concurrent build lock, Debug and Release builds succeeded with zero warnings and errors. dotnet test -c Release --no-build exited 0 with no test results. No xUnit pass claimed. git diff --check showed only line ending notices.
The first fixture used the wrong resume table name. Corrected to CandidateResumes. Running powershell.exe -NoProfile -File skillforge_phase1/tests/Skills.ps1 passed on isolated PostgreSQL 16. Both migrations ran twice against temporary tables. Assertions verified merged profiles, retained row count and Go proficiency. Both servers stopped. No application database changes. Full EF history and already applied deployments remain unverified.
See smtp.env.example for SMTP keys. The later hiring suite exercised the full migration chain.

## Latest verification for P1 and P2

- Extended AccountCredential and the candidate and recruiter auth controllers with shared profile access, server-issued role tokens, session revocation after reset, explicit Google linking, personal verification, corporate confirmation and independent authority review. Reviewer IDs must be configured. The user must verify the personal email before adding a profile or enabling recruiter discovery.
- AccountController, HiringController, CandidateController, recruiter job/project and recruitment email controllers, CandidateMatchingController, Program, Data/SkillForgeDbContext, Models/Models, AIService, CandidateMatchingService, RecruiterAIService and the two mail services contain the backend changes. New migrations are 20261227010000_Hiring and 20261227011000_Consent. Application startup applies them automatically. Test a backup before deploying to an existing database.
- PostgreSQL now enforces at most two current slots and one application per candidate and vacancy. Replacements create new versions. Archived source files and an application history remain available under ownership rules. Legacy versions without source files provide the existing parsed JSON. New uploads are limited to 5 MB. Discovery is opt-in. Public listings require verified authority and an unexpired published job. The initial manual review flow requires a trusted separate reviewer.
- Updated the Vite landing, login and dashboard HTML files, src/hiring.js and hiring.css, package.json and lockfile. Preserved branding, existing dashboard controls, job matching and external job links. Added frontend/frontend-app/hiring.spec.js, tests/hiring.py, test-output exclusions and HIRING.md.
- Debug and Release backend builds succeeded with 0 errors and 0 warnings. Vite production build passed. Playwright was added as a dev dependency. The existing installed Chrome timed out on a click. Playwright Chromium headless shell passed 1 of 1 scenarios against the Release API in 5.3 minutes. The test uses synthetic API-created accounts and preauthenticated browser contexts. Browser steps cover public vacancy discovery, application, recruiter review, shortlisting and candidate status. No showcase recording was produced.
- The Python integration suite passed against PostgreSQL 16, including a separate run with the full migration chain on a fresh database. The browser run used a copy of an isolated migrated template. Tested native registration and login, one-use codes, manual review, role switching, password reset and old token rejection, upload concurrency, invalid PDF rejection, TXT analysis and replacement, application ownership, duplicate rejection, status history, recommendations, pause, close, expiry, fresher draft editing and withdrawal. Fixed a legacy mandatory Recruiters.PasswordHash column exposed by registration testing. git diff --check passed with a line-ending notice.
- No production database, credentials or Git remotes changed. Google sign-in, real SMTP, live Gemini and Apify are unverified. Tests used a local outbox and local resume estimates. Valid PDF and DOCX extraction and browser-based provider login were not exercised. This suite is not xUnit. No live recruitment email was sent.
- Setup, startup, verification configuration and test commands are in skillforge_phase1/HIRING.md. See the subsequent P3 and P4 checkpoint for planning and portal verification.

## P3 and P4 verification

Implemented a project intake form, structured Gemini plan validation, workload-based local estimator, effort and feasibility, role-level experience and priorities, milestones, risks and alternatives. Reviewers can edit counts and retained skills, save revisions, approve the latest plan and review role-specific drafts. The plan locks on approval. Publication requires separate review and verified hiring authority. Progress counts come from linked applications. Matching evaluates current resumes, identifies the strongest version per opted-in candidate and shows gaps. Scores are estimates for human review.

Database changes are in backend/Migrations/20261227020000_ProjectPlanning.cs. Existing project records receive an initial history entry. Migrated approvals use creation time as a historical approximation. Older incompatible plan content requires a fresh analysis to generate new vacancies. Newly generated jobs retain project and version references. Application data is unchanged. The application database was not migrated during these tests.

The isolated PostgreSQL 16 API suite passed on the Release build. It covers differing web and mobile outputs, computed totals, invalid and stale approval, owner isolation, saved versions, duplicate approval, draft publication protection, consent-filtered matching, deduplication and selection progress. A web deliverable left in a mobile test was corrected. The first browser run used the wrong tab to reach project planning. The corrected Playwright Chromium run passed 1/1 in 2.4 minutes, including application and shortlisting, creating a project, editing headcount, approval, page reload, history and opening a draft. The Vite production build and Release build succeeded. Release reported zero warnings and errors. Demo bootstrap, both native sign-ins, two published vacancies and a labeled synthetic candidate match passed against a separate local demo database. Paid providers and real email delivery were disabled. No recording or publication occurred.

Changed backend project, job, account, hiring, job search and candidate controllers, RecruiterWorkflowDtos, SkillForgeDbContext, Models, Program, AIService, ApifyJobService, RecruiterAIService and interface, GmailSmtpService, EmailNotificationService and run-backend.ps1. Added StaffingPlan, DemoData and the ProjectPlanning migration. Updated frontend/frontend-app project, candidate and recruiter dashboards, src/hiring.js and CSS, hiring.spec.js, tests/hiring.py, .env.example and HIRING.md. Existing account and hiring tests remain in scope. These tests use Python, PostgreSQL and Playwright. No xUnit result is claimed.

Startup and test commands are in skillforge_phase1/HIRING.md. The root .env was absent. No live Gemini, SMTP, Google or Apify credentials were available for end-to-end provider verification. Configure secrets locally, separately verify each provider with consent and review a backup before applying migrations on a populated installation. The local estimator does not solve budget or existing capacity allocation. Next scheduled feature scope is P5 coverage and showcase recording, separate from this implementation.
Final Debug and Release builds succeeded with zero warnings and errors. PowerShell launcher syntax and git diff --check passed. The earlier timed-out browser run used an obsolete test step. The corrected test passed against the Release API.

## 2026-12-27 security and P5 checkpoint

New registrations follow the reset limits of 10 characters minimum and 72 UTF-8 bytes maximum. JWT validation requires the session version. Native authentication and account challenge and Google sign-in posts share a 40-request per minute fixed window per remote IP per API instance. Check proxy addressing before deployment. Restricted job redirects to HTTP(S) without credentials, removed exception details from job, resume and SMTP responses, removed raw Gemini and Apify response logs and added Gemini instructions for untrusted content. Prompt handling still needs live validation.

Release and Vite production builds passed. The fresh PostgreSQL 16 API-only run passed including password boundaries and HTTP 429. Playwright passed 1/1 in 4.4 minutes on the earlier Release build using synthetic preauthenticated sessions. Later password, error handling, rate-limit scope and screenshot scrolling changes were not re-run in Chromium. Both temporary servers confirmed shutdown. The first exceeded pg_ctl's default timeout, now increased. The application database was untouched.

See skillforge_phase1/HIRING.md for reproduction. skillforge_phase1/SkillForge-showcase.mp4 is a silent 32-second walkthrough made from eight Playwright screenshots, verified at 768 frames. No continuous browser recording or publication. A direct synthetic Gemini 2.5 Flash request with the available GOOGLE_API_KEY returned HTTP 400 API_KEY_INVALID. Configure a valid GEMINI_API_KEY for app verification. No root .env or Google OAuth, Apify or SMTP environment settings were available. Provider login, live inference, Apify and real email remain unverified.

## Live provider checks, 2026-12-27

The launcher now falls back to the Git-ignored root secrets.env when .env is absent. Direct provider checks with these settings supersede the earlier invalid Gemini key result. Gemini 2.5 Flash returned the expected synthetic reply. Apify authenticated and the Indeed actor returned one listing with positionName, company, location, description and URL. Gmail accepted STARTTLS and SMTP authentication. No message was sent. Google discovery responded and the client ID format passed. Interactive OAuth, email delivery and end-to-end calls through the running backend remain unverified. No application database was used.

## P5 full browser recording and live checks

The new SkillForge video, cover and post are in skillforge_phase1/LinkedIn. The silent H.264 edit is 1600 by 900, 25 fps, 81 seconds and 2025 decoded frames. The expanded Playwright run passed 1/1 in 1.5 minutes with synthetic sessions. It shows assessment, application, review, shortlist, interview scheduling, selection history, a second candidate withdrawing, pause and reopening, project revision, approval and private draft review. Additional API-only scenarios are summarized on screen. No social post was published.

The ProviderCheck Release build passed with zero warnings and errors. The isolated API returned a Gemini assessment and an Apify listing through Playwright requests. One verification email was accepted and the recipient confirmed arrival. The automated Chrome sign-in attempt timed out. The successful retry used regular Chrome with an isolated local login page and Playwright API calls. Google sign-in and authenticated account access both returned 200. Invalid tokens were rejected. Private login and inbox screens are excluded. The disposable databases stopped. See HIRING.md for reproduction.

## P6 implementation and operation

AccountController, AuthController, RecruiterAuthController and Program share portal session issuance, enforce session version and profile ownership, and retain separate hiring authority approval. Verified users can add profiles in Account. Company email and website are optional. Submit company information for independent reviewer approval. Set Reviewers__0 to the authorized reviewer account ID. A recruiter cannot review their own account. Legacy JobController global writes and candidate listing now require Admin. Use HiringController for recruiter-owned vacancies.

Models/Models.cs, Data/SkillForgeDbContext.cs, migration 20261229053436_RecruitmentDelivery, its designer and the snapshot add contact, preferences, approved logo storage and Notices. The SQL normalizes account addresses and rejects conflicting or incomplete data transactionally. Inspect a backup for conflicting normalized email addresses before upgrading. No accounts are merged. Startup runs migrations. The snapshot includes earlier SQL changes. No migration warning suppression remains.

HiringController and RecruiterJobController / RecruiterProjectController persist notices with their state changes. Services/NoticeDelivery.cs and EmailNotificationService.cs use the configured SMTP account. Configure PublicOrigin to the HTTPS frontend origin for dashboard links. Pending records retry up to six attempts and are locked per worker. SMTP acceptance followed by a crash before database commit can still cause redelivery. Direct selections of synthetic candidates without accounts cannot deliver mail.

JobSearchController and ApifyJobService support source filtering, in-process caching and pagination. Keep APIFY_API_TOKEN and the existing Indeed settings. Optional APIFY_INDEED_ACTOR_ID overrides the legacy actor. Leave APIFY_LINKEDIN_ACTOR_ID empty until the authorized actor and schema are available. The provisional LinkedIn request uses keywords, location and maxItems. Verify both request and response against that actor before enabling. No LinkedIn credentials are required. Older stored listings without provenance remain labeled as saved listings.

Vite login.html, both dashboard HTML files and src/hiring.js and hiring.css add profile completion, role switching, filtering and notification history. The approved landing page and logo remain unchanged. Removed the PDF extraction and diff artifacts from tracking. Existing history may still contain them.

### Run from the repository root in PowerShell
Use PostgreSQL 16, .NET 10 and Node with the existing private root environment file configured per .env.example. Run the backend and Vite in separate terminals.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\skillforge_phase1\backend\run-backend.ps1
```

```powershell
npm.cmd --prefix skillforge_phase1/frontend/frontend-app ci
npm.cmd --prefix skillforge_phase1/frontend/frontend-app run dev
```

### Isolated verification and recording
Use the existing Playwright Chromium shell plus FFmpeg, Python, Pillow and imageio-ffmpeg. The runner creates a disposable loopback PostgreSQL cluster. Use -ApiOnly to skip the browser. The editor replaces local LinkedIn assets only.

```powershell
Set-Location skillforge_phase1
dotnet build backend/SkillForge.API.csproj -c Release
npm.cmd --prefix frontend/frontend-app run build
$env:SF_FILM=Join-Path (Get-Location) 'frontend/frontend-app/test-results/full'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/Showcase.ps1
if ($LASTEXITCODE -eq 0) { python tests/linkedin.py }
Remove-Item Env:SF_FILM
```

## P6 validation on 29 December 2026

- Release and Debug builds succeeded with no compiler warnings or errors. Vite production build passed. EF reported no pending model changes. The standalone dotnet test command exited 0 and reported no cases.
- The first API run correctly refused an unverified application. Updated the synthetic guest fixture to complete account verification. The subsequent Debug API-only and Release browser suites passed on disposable PostgreSQL 16 databases. Both servers stopped. Fresh migrations succeeded through 20261229053436_RecruitmentDelivery. An upgrade from a populated deployment remains untested.
- tests/hiring.py covers both portal logins, duplicate registration, failed authentication, optional company email, reviewer approval, role switching, cross-account isolation, concurrent resume limits and immutable submissions, publication, self-application denial, applications, withdrawals, selection, repeated actions, project planning and matching, password reset, rate limiting and provider mapping. Final Release also exercised valid, invalid and unauthorized PNG uploads. The worker simulated a first-attempt failure and later delivery. No production SMTP messages were sent.
- frontend/frontend-app/hiring.spec.js passed 1/1 in 1.8 minutes on the final Release run. It used native candidate login, a synthetic recruiter session, local resume and planning estimates, provider fixtures and simulated notifications. After recording, a separate Playwright capture supplied the unobstructed landing page. Its screenshot step was added to the spec for future runs without repeating the entire suite. tests/linkedin.py rendered LinkedIn/SkillForge.mp4 and SkillForge-cover.png. Decoded 2,600 frames over 104 seconds and reviewed sampled frames. LinkedIn/LinkedIn-post.txt is a draft only.
- The live Google flow was not exercised in P6. Tests checked the disabled Google endpoint. Gemini, Indeed, Gmail and LinkedIn were not contacted. The fixture test checks source mapping and rejects an unrelated LinkedIn hostname. Actual actor downtime, quota behavior, inbox delivery, real logo display and live AI output remain unverified. The external adapters share the existing Apify client and bounded process cache. The LinkedIn actor ID, schema and provider permissions are outstanding. Synthetic recordings intentionally show no live data. Candidate matching is exercised in the API suite. The video shows application review and selection.
- Independent hiring approval is required even when a company address is present. Previous corporate challenge endpoints remain available for compatibility. Optional contact and preferences are profile metadata. Use PublicOrigin for HTTPS email links. SMTP cannot guarantee exactly-once delivery after an ambiguous provider response. Review notices and their retention before production use.

The standalone tests/Skills.ps1 regression also passed on isolated PostgreSQL 16. Both skills migrations ran twice against temporary tables and the server stopped cleanly. Git whitespace checks passed with line-ending notices.

## Personalized walkthrough and LinkedIn adapter update

- Configured curious_coder/linkedin-jobs-scraper in backend/appsettings.json and documented overrides in .env.example. Services/ApifyJobService.cs maps the actor response, limits retrieval and validates job destinations. An explicitly empty APIFY_LINKEDIN_ACTOR_ID disables it. Live retrieval requires an Apify token and provider access.
- From skillforge_phase1, `dotnet run --project tests/ResumeCheck -c Debug --no-restore` passed the resume and LinkedIn fixture checks in tests/ResumeCheck/Program.cs. No live LinkedIn or Indeed request was made for this recording.
- Isolated Playwright walkthrough covered application, selection, simulated alerts, role switching, publishing and project planning. Live Gemini assessed a contact-filtered text extract after the PDF upload attempt failed. The score applies to the edited copy. Staffing estimates were local. Employers and login identities were synthetic. No SMTP delivery.
- Local output under skillforge_phase1/Showcase is excluded via .gitignore for privacy. SkillForge-Walkthrough.mp4 decoded to 5,980 frames over 299 seconds. SkillForge-Screenshots.zip passed its integrity check with 40 numbered PNGs and Chapters.txt. The outreach and matching captures share the same visible candidate list. The isolated recording server was stopped.
