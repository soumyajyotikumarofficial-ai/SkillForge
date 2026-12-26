# SkillForge Phase 1 - Quick Start Guide

**Status**: Incremental implementation; production readiness is not claimed
**Last Updated**: December 26, 2026

> The feature notes and test examples below are historical and predate the
> PostgreSQL-only configuration. For current setup, credentials, and supported
> commands, follow [README.md](./README.md). Do not run the legacy SQLite
> cleanup instructions against the current database.

---

## 🚀 Quick Start (5 Minutes)

### 1. **Configure local credentials once**
```powershell
Copy-Item .env.example .env
notepad .env
```
Set `POSTGRES_PASSWORD` and a random `JWT_KEY` (at least 32 characters).
Optionally add Gemini and Apify credentials. `.env` is ignored by Git and is
loaded automatically by Docker Compose and `run-backend.ps1`.

### 2. **Start PostgreSQL and the API**
From the repository root:
```powershell
docker compose up --build
```
The API is exposed on http://localhost:10000.

### 3. **Start the frontend**
```powershell
Set-Location .\skillforge_phase1\frontend\frontend-app
npm install
npm run dev
```
Open http://localhost:5173/.

### 4. **Access Swagger API docs**
http://localhost:10000/swagger

---

## ✅ What Works Now

### Feature: Candidate Expansion & Seeding
- ✅ 40+ candidates auto-seeded
- ✅ 8 job categories (Frontend, Backend, ML, DevOps, Mobile, QA, Data, FullStack)
- ✅ Multiple countries & salary ranges

**Test It**:
```bash
docker compose exec postgres psql -U postgres -d skillforge -c 'SELECT COUNT(*) FROM "Candidates";'
```

---

### Feature: Candidate Matching
- ✅ Smart algorithm (60% skill filter)
- ✅ YOE and seniority validation
- ✅ Talent gap detection

**Test It**:
```bash
curl.exe "http://localhost:10000/api/candidatematching/match-for-role?requiredSkills=React&seniorityLevel=Senior&minYoe=5"
```

**Expected Response**:
```json
{
  "candidates": [
    {
      "id": 1,
      "name": "John Doe",
      "role": "Frontend Engineer",
      "matchScore": 92,
      "skills": "React, TypeScript, Node.js"
    }
  ],
  "totalMatches": 5,
  "talentGapDetected": false
}
```

---

### Feature: Career Pages
- ✅ 30+ companies registered
- ✅ Job search merges Apify + career pages
- ✅ No duplicate listings

**Test It**:
```bash
curl.exe "http://localhost:10000/api/jobsearch/search?keyword=React&location=Remote"
```

---

### Feature: SkillForge AI brand and themes
- Original SkillForge AI wordmark, app mark, favicon, and vector social export
- Shared light/dark themes with a persistent preference
- Responsive candidate, recruiter, project hiring, sign-in, and landing pages
- Motion respects `prefers-reduced-motion`

**Test It**:
1. Open http://localhost:5173
2. Look for subtle animated logo watermarks in background
3. Should see smooth drift animation (not jerky)

---

### Feature: Local provider configuration
- Gemini, Apify, email, encryption, database, and JWT settings are loaded from
  environment variables.
- Keep populated values in the ignored root `.env`; do not edit appsettings or
  commit keys.

**Setup Required**:
1. Copy `.env.example` to `.env` once.
2. Set provider keys and the database/JWT values there.
3. Start locally with Docker Compose or `run-backend.ps1`.

---

### Feature: Automated Email System
- ✅ Gmail SMTP configured
- ✅ Two email templates (job & project)
- ✅ Email audit logging
- ✅ REST API endpoints

**Setup Required**:
1. Create a Gmail app password (if using Gmail SMTP).
2. Set `EMAIL_SENDER` and `EMAIL_PASSWORD` in `.env`.
3. Start the backend; database migrations are applied by the current startup.

---

## 🔧 Optional email configuration

Configure email and encryption values in the ignored root `.env` as shown by
`.env.example`. Do not put them in `appsettings.json`.

---

## 📧 Test Email Sending

```bash
# Send company job offer email
curl -X POST \
  "http://localhost:10000/api/recruitmentemail/send-company-offer/1/1" \
  -H "Authorization: Bearer {YOUR_JWT_TOKEN}" \
  -H "Content-Type: application/json"

# Expected response (200 OK):
{
  "success": true,
  "message": "Email sent successfully to candidate@example.com",
  "messageId": "...",
  "sentAt": "2026-09-04T10:30:00Z"
}
```

---

## ⚠️ Legacy SQLite cleanup scripts

`REMOVE_SABUJ_CREDENTIALS.sql` targets the old SQLite database and contains
destructive statements. Do not run it against the current PostgreSQL database.
Review and back up the actual PostgreSQL data before any account cleanup.

---

## 📁 Key Files to Know

| File | Purpose |
|------|---------|
| [Models/Models.cs](./skillforge_phase1/backend/Models/Models.cs) | All database models (includes Candidate, EmailAuditLog) |
| [Program.cs](./skillforge_phase1/backend/Program.cs) | Service registration & startup config |
| [appsettings.json](./skillforge_phase1/backend/appsettings.json) | Non-secret defaults; secrets are environment-based |
| [Services/CredentialEncryptionService.cs](./skillforge_phase1/backend/Services/CredentialEncryptionService.cs) | AES-256-GCM encryption |
| [Services/GmailSmtpService.cs](./skillforge_phase1/backend/Services/GmailSmtpService.cs) | Email sending (450+ lines) |
| [Controllers/RecruitmentEmailController.cs](./skillforge_phase1/backend/Controllers/RecruitmentEmailController.cs) | Email API endpoints |
| [Migrations/](./skillforge_phase1/backend/Migrations/) | Database migrations (auto-applied) |
| [src/logo-background.ts](./skillforge_phase1/frontend/frontend-app/src/logo-background.ts) | Logo animation component |
| [src/logo-background.css](./skillforge_phase1/frontend/frontend-app/src/logo-background.css) | Logo styling |

---

## 📖 Complete Documentation

1. **[PROJECT_STATUS_REPORT.md](./PROJECT_STATUS_REPORT.md)** ← Start here
   - Comprehensive status of all tasks
   - Test scenarios
   - Deployment checklist

2. **[IMPLEMENTATION_SUMMARY.md](./skillforge_phase1/backend/IMPLEMENTATION_SUMMARY.md)**
   - What was implemented
   - API reference
   - Setup instructions

3. **[CREDENTIAL_AND_EMAIL_FEATURES.md](./skillforge_phase1/backend/CREDENTIAL_AND_EMAIL_FEATURES.md)**
   - Feature documentation
   - Security considerations
   - Troubleshooting

4. **[EMAIL_CONFIGURATION_GUIDE.txt](./skillforge_phase1/backend/EMAIL_CONFIGURATION_GUIDE.txt)**
   - Gmail setup steps
   - Testing procedures
   - Production checklist

5. **[REMOVE_SABUJ_CREDENTIALS.sql](./skillforge_phase1/backend/REMOVE_SABUJ_CREDENTIALS.sql)**
   - Credential cleanup script

6. **[LOGO_BACKGROUND_README.md](./skillforge_phase1/frontend/frontend-app/src/LOGO_BACKGROUND_README.md)**
   - Logo component guide
   - Customization options

---

## ⏳ Verification still required

The API is configured to use PostgreSQL. Validate existing database records,
relationships, and migrations against a backed-up PostgreSQL instance before
production use. Provider calls also require the corresponding `.env` keys.

---

## 🧪 Local smoke checks

```powershell
dotnet build .\skillforge_phase1\backend\SkillForge.API.csproj
Set-Location .\skillforge_phase1\frontend\frontend-app
npm run build
```

---

## 💡 Common Issues & Solutions

### Issue: Database connection failed
Check that PostgreSQL is running, `.env` contains the same `POSTGRES_PASSWORD`
used when the database volume was initialized, and port 5432 is available.

### Issue: Email not sending
**Solution**: Check Gmail app password setup
Check `EMAIL_SENDER`, `EMAIL_PASSWORD`, SMTP configuration, and provider logs.
Live email delivery was not verified by this guide.

### Issue: Logo animation stutters
**Solution**: Check browser performance
```bash
# Open DevTools (F12)
# Performance tab
# Should see 60fps target
# Check if other JS is blocking animation frame
```

---

## 📞 Need Help?

1. **API Issues**: Check [IMPLEMENTATION_SUMMARY.md](./skillforge_phase1/backend/IMPLEMENTATION_SUMMARY.md) API Reference section
2. **Email Setup**: See [EMAIL_CONFIGURATION_GUIDE.txt](./skillforge_phase1/backend/EMAIL_CONFIGURATION_GUIDE.txt)
3. **Database Issues**: Check Migrations folder or [PROJECT_STATUS_REPORT.md](./PROJECT_STATUS_REPORT.md)
4. **Frontend Issues**: See [LOGO_BACKGROUND_README.md](./skillforge_phase1/frontend/frontend-app/src/LOGO_BACKGROUND_README.md)

---

## ✨ Summary

The active Vite frontend and ASP.NET API have buildable implementations. The
full staged architecture and live integrations still require additional
implementation and verification. Follow the repository README for startup;
do not treat compilation as production certification.

---

**Happy coding! 🚀**
