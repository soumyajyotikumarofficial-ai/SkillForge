# SkillForge AI Implementation Tracker

| Phase | Status | Evidence / remaining work |
|---|---|---|
| 1. Repository investigation | Complete for current UI/config slice | Active Vite multi-page frontend and ASP.NET Core/Npgsql API identified; pre-existing worktree changes were preserved |
| 2. Build stabilization and secret handling | Implemented; verification partial | Root `.env` ignored by Git; Docker and local PowerShell launcher consume it; frontend and backend builds succeeded; PostgreSQL runtime not started |
| 3. PostgreSQL data infrastructure | Implemented; high-risk migration validation blocked | API uses Npgsql and PostgreSQL migrations are present. A skills-consolidation migration can discard legacy `CandidateSkills` rows when `Candidates.SkillsList` is already populated; its `Down` is empty. Do not apply migrations to user data until reviewed and tested on a backed-up database |
| 4. AI, live jobs, and matching | Implemented in code; runtime unverified | Gemini resume/recruiter AI, Apify search/background ingestion, and matching workflows exist; no live provider calls or database-backed API tests were run. Some matching/provider failure paths return empty results, which can look like successful “no matches” |
| 5. Brand and frontend design system | Implemented | Original SVG brand set, public landing route, shared light/dark themes, and responsive styling added |
| 6. Candidate portal | Enhanced; backend workflow reused | Resume and live-job flows remain; matched roles can be saved and removed with browser persistence |
| 7. Traditional recruiter hiring | Implemented in code; email path needs validation/fix | Job posting, matching, selection, and contact disclosure handlers exist. The shortlist mailer reads `Smtp:*`, while the supplied Docker/local environment wiring configures `Email:*`; the standard shortlist path can therefore skip email. Its send path also does not write the audit record used by the separate email controller |
| 8. Project hiring | Implemented in code; runtime unverified | Intake, staffing plan, approval, matching, candidate selection, and email audit code exist. Validate matching, ownership, email delivery, and persistence against PostgreSQL |
| 9. Unified identity and recruiter verification | Partial | Candidate/recruiter JWT and password-hash flows exist; Google OAuth, refresh-token lifecycle, and corporate verification are not implemented/verified. Static audit also found email and candidate-matching APIs without sufficient recruiter ownership/role checks, and candidate profile matching includes a placeholder endpoint |
| 10. Applications, pipeline, notifications, and analytics | Partial/pending | Existing email audit and project matching remain; full candidate application tracking and data-backed in-app analytics are not claimed |
| 11. Microservices and API gateway | Pending | Backend remains a single ASP.NET API; no independent service extraction or YARP gateway was added |
| 12. UI visual QA | Complete for the implemented UI slice | Playwright checked landing, login, candidate, recruiter, and project screens in light/dark at 1440, 768, 375, and 320px (40 combinations); no page overflow or client errors. Mocked recruiter comparison, project staffing/coverage, and candidate saved-role interactions were exercised; representative desktop/tablet/mobile screenshots were reviewed |
| 13. Automated tests and operations | Incomplete | Frontend/backend builds were recorded as successful, but no backend test project was found. No database-backed API/integration run, health-check/rate-limit verification, or provider test was completed |
| 14. Live provider verification | Pending | No root `.env` exists; configure PostgreSQL/JWT locally before API startup. Gemini, Apify, and SMTP credentials are needed only for their respective live integrations; no secrets or real resume were provided |
| 15. Documentation and regression matrix | Implemented for this slice | README, quick start, feature matrix, and this traceability tracker updated |

## Backend completion estimate (static audit)

**Estimated backend implementation coverage: about 47%** of the currently recoverable backend scope. This is a weighted estimate of implemented capabilities, not a claim that the application is production-ready. The detailed original backend requirement is not fully available in the current conversation context, so treat this as provisional.

| Backend area | Weight | Estimated completion |
|---|---:|---:|
| PostgreSQL schema, migrations, and data preservation | 20% | 40% |
| Authentication, identity, and authorization | 15% | 55% |
| Candidate profiles, resumes, AI, and matching | 15% | 65% |
| Apify/live job ingestion and career search | 15% | 65% |
| Company/project recruiting and email workflows | 15% | 50% |
| Security hardening and operations | 10% | 20% |
| Automated backend tests and service architecture | 10% | 15% |
| **Weighted estimate** | **100%** | **~47%** |

**Verification is lower than implementation coverage:** build/compile checks have passed, but backend end-to-end behavior is not verified against a running PostgreSQL database. Gemini, Apify, and SMTP behavior is also unverified. A build passing does not establish migration safety, API authorization, or live integration behavior.

### Backend audit findings to close

- Review and test `20261024140000_ConsolidateCandidateSkills`: it deletes all legacy skill rows after only copying them when the candidate's profile skill list is empty; its rollback is empty.
- Align shortlist email configuration with the `Email:*` values actually supplied by local/Docker configuration, and record company shortlist email attempts in the audit log.
- Enforce recruiter role and recruiter/resource ownership on recruitment email and candidate-matching endpoints; the manual job-sync endpoint is also anonymous.
- Replace the candidate profile placeholder and avoid returning successful empty match results when a provider/database operation failed.
- Add backend automated tests, then run migration and authenticated API tests on a backed-up PostgreSQL database before touching existing user data.

## Immediate priorities

- Fix/review the migration data-loss risk and email configuration/audit mismatch before claiming those workflows complete.
- Add a local ignored `.env` with PostgreSQL/JWT values; add Gemini/Apify/SMTP credentials only for the corresponding live tests.
- Validate migrations and existing record relationships against a backed-up PostgreSQL instance.
- Close authorization/ownership gaps and replace placeholder or success-shaped failure behavior.
- Decide and implement service boundaries incrementally; the current backend is not yet microservices.
- Close application tracking, recruiter verification, notification, and analytics gaps.
- Validate live provider and authenticated API workflows after PostgreSQL, API credentials, and SMTP are configured; use a non-sensitive sample resume for parsing tests.
- Add automated backend and frontend regression coverage where the project currently has none.
