# 🛠️ SkillForge

**SkillForge** is an AI-powered job matching platform that connects candidates and recruiters through intelligent resume analysis, live job aggregation, and preference-driven matching. Upload a resume, let Gemini AI score and summarize it, then get matched against a continuously updated feed of live job postings — filtered by work mode, country, location, and career aspirations.

---

## ✨ Features

### 👤 For Candidates
- **JWT-based authentication** — secure register/login flow with hashed credentials (BCrypt)
- **AI resume analysis** — upload a PDF/DOCX/TXT resume and get an instant AI-generated score, summary, extracted skills, and role detection powered by **Google Gemini**
- **Multi-resume management** — keep up to 2 resumes on file, switch the active one at any time, and pick up right where you left off across logins
- **Smart job matching** — matches are ranked by skill overlap against your active resume
- **Live search preferences** — filter matches by Work Mode (WFH / Hybrid / WFO), Country, up to 3 preferred Locations/States, and an optional Target Role — re-applied fresh on every search, never stale
- **Direct-to-company apply links** — jump straight to the original job posting

### 🧑‍💼 For Recruiters
- Dedicated recruiter authentication and dashboard
- Post new job openings
- Review matched candidates for posted roles

### ⚙️ Under the Hood
- **Live job ingestion engine** — a background worker that syncs fresh listings daily via the Apify job-scraper API, with configurable search queries, target countries/cities, de-duplication, and daily insert caps
- **Resume parsing pipeline** — extracts raw text from PDF/DOCX/TXT and sends it to Gemini for structured analysis (name, contact info, experience, qualifications, skills, and a 1–100 fit score)
- **Fuzzy, resilient matching** — location/country/skill matching tolerates missing or partial job metadata instead of silently returning empty result sets

---

## 🏗️ Tech Stack

| Layer            | Technology |
|------------------|------------|
| Backend API      | ASP.NET Core (.NET 10 preview), C# |
| Database         | SQLite via Entity Framework Core |
| Authentication   | JWT Bearer + BCrypt password hashing |
| AI Analysis      | Google Gemini API |
| Live Job Sourcing| Apify job-scraper actor |
| Frontend         | Vanilla HTML/CSS/JS dashboards (candidate + recruiter) |
| API Docs         | Swagger / Swashbuckle |

---

## 📂 Project Structure

```
SkillForge/
├── skillforge_phase1/
│   ├── ARCHITECTURE_AND_FLOW_GUIDE.md   # Deep-dive architecture & data-flow reference
│   ├── backend/                         # ASP.NET Core Web API
│   │   ├── Controllers/                 # Auth, Candidate, Recruiter, Job, Matching, AI
│   │   ├── Services/                    # AIService, ApifyJobService, LiveJobFetcherService, MatchingService
│   │   ├── Models/                      # EF Core entities (User, CandidateProfile, Job, Match, ...)
│   │   ├── Data/                        # SkillForgeDbContext
│   │   ├── Migrations/                  # EF Core migrations
│   │   └── appsettings.json             # DB, JWT, Gemini, and Apify configuration
│   └── frontend/
│       ├── frontend-app/                # Candidate & recruiter dashboards (vanilla JS)
│       └── angular-app/                 # Supplementary Angular frontend assets
└── README.md
```

For a detailed breakdown of the backend architecture, request flows, and data model relationships, see [ARCHITECTURE_AND_FLOW_GUIDE.md](skillforge_phase1/ARCHITECTURE_AND_FLOW_GUIDE.md).

---

## 🚀 Getting Started

### Prerequisites
- [.NET 10 SDK (preview)](https://dotnet.microsoft.com/download)
- Node.js (for the frontend dev server, if used)
- A [Google Gemini API key](https://ai.google.dev/) for resume analysis
- An [Apify API token](https://apify.com/) for live job ingestion (optional but recommended)

### 1. Configure the backend

Create a root-level `.env` once. Docker Compose reads it automatically and the
PowerShell backend launcher loads it for local `dotnet run` sessions. The file
is ignored by Git, so provider credentials stay on your machine and do not need
to be removed before pushing.

```powershell
Copy-Item .env.example .env
notepad .env
```

Set `POSTGRES_PASSWORD` and a unique `JWT_KEY` of at least 32 characters.
Add `GEMINI_API_KEY` and `APIFY_API_TOKEN` once to enable those live providers;
they may remain blank when you do not want to use them. Email settings are
optional. Do not put secrets in `appsettings.json`, Dockerfiles, or tracked files.

### 2. Run the PostgreSQL-backed stack

From the repository root, start the database and API with the configured
credentials:

```powershell
docker compose up --build
```

For a locally installed PostgreSQL instance instead, start it with the same
database password configured in `.env`, then run:

```powershell
.\skillforge_phase1\backend\run-backend.ps1
```

The launcher reads `.env` without prompting on each run. It validates the
PostgreSQL password and JWT key before starting the API.

### 3. Run the frontend

```powershell
cd skillforge_phase1/frontend/frontend-app
npm install
npm run dev
```

Open `http://localhost:5173/` and use the role picker to sign in or register.

---

## 🔑 Key API Endpoints

| Method | Endpoint | Description |
|--------|----------|-------------|
| `POST` | `/api/Auth/register` / `/api/Auth/login` | Candidate/recruiter authentication |
| `POST` | `/api/Candidate/resumes` | Upload a new resume (max 2 per candidate) |
| `GET`  | `/api/Candidate/resumes` | List saved resumes |
| `POST` | `/api/Candidate/resumes/{id}/activate` | Set the active resume |
| `DELETE` | `/api/Candidate/resumes/{id}` | Delete a saved resume |
| `GET`  | `/api/Candidate/job-matches` | Get ranked job matches for the active resume, filterable by `workMode`, `country`, `location1-3`, `roleAspiration` |
| `GET`  | `/api/Job` / `/api/Job/{id}` | Browse live job listings |
| `GET`  | `/api/Job/live-sync-status` | View the latest live-fetch metrics |
| `POST` | `/api/Job/run-daily-sync?force=true` | Manually trigger a live job sync |

---

## 🗺️ Roadmap

- [ ] Full recruiter dashboard (post jobs, review candidates, manage listings)
- [ ] Broader direct-to-company apply-link support beyond Indeed
- [ ] Richer skill-weighting and experience-aware match scoring

---

## 📄 License

This project is currently unlicensed for public distribution. Contact the repository owner for usage terms.
