using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillForge.API.Services;
using SkillForge.Data;
using SkillForge.Models;

namespace SkillForge.Controllers;

[ApiController, Route("api/hiring"), Authorize]
public class HiringController(SkillForgeDbContext db) : ControllerBase
{
    int AccountId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    int RecruiterId => int.Parse(User.FindFirstValue("recruiterId")!);
    IQueryable<CompanyJobRequest> PublicJobs => db.CompanyJobRequests.Where(j => j.State == "Published" &&
        j.Deadline > DateTime.UtcNow && j.CompanyName == j.Recruiter!.CompanyName && j.Recruiter.Verification == "Verified" && j.Recruiter.Credential!.EmailVerified);

    public record Vacancy(string RoleTitle, string JobDescription, string RequiredSkills, string PreferredSkills,
        string TechnologyStack, string HiringType, int MinYears, int MaxYears, int Vacancies,
        string Locations, string WorkModes, int NoticeDays, bool Immediate, string EmploymentType,
        string SalaryRange, DateTime Deadline);

    static string State(CompanyJobRequest job) => job.State is "Published" or "Paused" && job.Deadline <= DateTime.UtcNow
        ? "Expired" : job.State;
    static string[] Skills(string text) => text.Split(',',StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    static object ViewJob(CompanyJobRequest j) => new {
        j.Id,j.ProjectId,j.PlanVersionId,j.NeedsReview,j.CompanyName,j.RoleTitle,j.JobDescription,j.RequiredSkills,j.PreferredSkills,j.TechnologyStack,
        j.HiringType,j.MinYears,j.MaxYears,j.Vacancies,j.Locations,j.WorkModes,j.NoticeDays,j.Immediate,
        j.EmploymentType,j.SalaryRange,j.Deadline,state=State(j),source="SkillForge"
    };

    [HttpGet("jobs"), AllowAnonymous]
    public async Task<IActionResult> Public() =>
        Ok((await PublicJobs.AsNoTracking().OrderByDescending(j => j.CreatedAt).ToListAsync()).Select(ViewJob));

    [HttpGet("recommendations"), Authorize(Roles = "Candidate")]
    public async Task<IActionResult> Recommendations(string? role, string? locations, string? mode, int? notice)
    {
        var candidate = await db.Candidates.SingleAsync(c => c.CredentialId == AccountId);
        var resume = await db.CandidateResumes.Where(r => r.CandidateId == candidate.CandidateId &&
            r.Slot != null && r.IsActive).Select(r => r.ParsedResumeJson).SingleOrDefaultAsync();
        if (resume == null) return BadRequest(new { error = "Upload a resume to get recommendations." });
        var parsed = JsonSerializer.Deserialize<ResumeAnalysisResult>(resume, JsonSerializerOptions.Web);
        var skills = parsed?.Skills ?? [];
        var target = string.IsNullOrWhiteSpace(role) ? parsed?.Candidate.Role ?? "" : role;
        var places = Skills(string.IsNullOrWhiteSpace(locations) ? candidate.Location : locations);
        var years = int.TryParse(System.Text.RegularExpressions.Regex.Match(parsed?.Candidate.YearsOfExperience ?? "", @"\d+").Value, out var y)
            ? y : candidate.YearsOfExperienceInt;
        var workMode = string.IsNullOrWhiteSpace(mode) ? candidate.PreferredWorkMode : mode;
        var jobs = await PublicJobs.AsNoTracking().Where(j => j.Recruiter!.CredentialId != AccountId).ToListAsync();
        return Ok(jobs.Select(job =>
        {
            var required = Skills(job.RequiredSkills);
            var matched = required.Intersect(skills,StringComparer.OrdinalIgnoreCase).ToArray();
            var reasons = new List<string>();
            var score = 50 * matched.Length / Math.Max(required.Length,1);
            if (matched.Length > 0) reasons.Add(string.Join(", ",matched));
            void Bonus(bool condition, string reason, int points)
            {
                if (condition) { reasons.Add(reason); score += points; }
            }
            Bonus(target.Length > 0 && job.RoleTitle.Contains(target,StringComparison.OrdinalIgnoreCase),"target role",10);
            Bonus(places.Any(p => job.Locations.Contains(p,StringComparison.OrdinalIgnoreCase)),"location",10);
            Bonus(workMode.Length > 0 && job.WorkModes.Contains(workMode,StringComparison.OrdinalIgnoreCase),"work mode",10);
            Bonus(years >= job.MinYears && years <= job.MaxYears,"experience",10);
            Bonus(notice >= 0 && notice <= job.NoticeDays && (!job.Immediate || notice == 0),"notice period",10);
            return new { job = ViewJob(job), score, reasons, gaps = required.Except(matched,StringComparer.OrdinalIgnoreCase) };
        }).OrderByDescending(x => x.score));
    }

    [HttpGet("mine"), Authorize(Roles = "Recruiter")]
    public async Task<IActionResult> Mine() => Ok((await db.CompanyJobRequests.AsNoTracking()
        .Where(j => j.RecruiterId == RecruiterId).OrderByDescending(j => j.Id).ToListAsync()).Select(ViewJob));

    [HttpPost("draft"), Authorize(Roles = "Recruiter")]
    public async Task<IActionResult> Save(Vacancy v, int? id)
    {
        if (v.MinYears < 0 || v.MaxYears < v.MinYears || v.MaxYears > 70 || v.Vacancies is < 1 or > 10000 ||
            v.NoticeDays is < 0 or > 365 || v.HiringType is not ("Fresher" or "Experienced") ||
            v.HiringType == "Fresher" && v.MinYears != 0 || v.Deadline.ToUniversalTime() <= DateTime.UtcNow ||
            Skills(v.RequiredSkills).Length == 0 || new[] {v.RoleTitle,v.JobDescription,v.WorkModes,v.Locations,v.EmploymentType}
                .Any(string.IsNullOrWhiteSpace))
            return BadRequest(new {error="Check job details, experience range, vacancies and future deadline."});
        await using var tx = await db.Database.BeginTransactionAsync();
        var recruiter = await db.Recruiters.SingleAsync(r => r.Id == RecruiterId && r.CredentialId == AccountId);
        var j = new CompanyJobRequest { RecruiterId = recruiter.Id };
        if (id.HasValue)
        {
            await LockJob(id.Value);
            var found = await db.CompanyJobRequests.SingleOrDefaultAsync(x => x.Id == id && x.RecruiterId == recruiter.Id);
            if (found == null) return NotFound();
            if (found.State != "Draft") return Conflict();
            j = found;
        }
        else db.CompanyJobRequests.Add(j);
        db.Entry(j).CurrentValues.SetValues(v);
        j.NeedsReview = false;
        j.CompanyName = recruiter.CompanyName;
        j.YearsOfExperience = $"{v.MinYears}-{v.MaxYears}";
        j.Deadline = v.Deadline.ToUniversalTime();
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(ViewJob(j));
    }

    Task LockJob(int id) => db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(502,{id})");

    [HttpPost("jobs/{id:int}/{state}"), Authorize(Policy = "Verified")]
    public async Task<IActionResult> Transition(int id, string state)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockJob(id);
        var j = await db.CompanyJobRequests.SingleOrDefaultAsync(x => x.Id == id && x.RecruiterId == RecruiterId);
        if (j == null) return NotFound();
        if ((State(j),state) is not (("Draft" or "Paused","Published") or ("Published","Paused") or
            ("Published" or "Paused" or "Draft","Closed"))) return Conflict();
        if (state == "Published")
        {
            var company = await db.Recruiters.Where(r => r.Id == RecruiterId).Select(r => r.CompanyName).SingleAsync();
            if (j.NeedsReview || j.Deadline == null || j.Deadline <= DateTime.UtcNow || j.Vacancies < 1 || j.CompanyName != company)
                return BadRequest(new {error="Complete your draft with current company details and deadline first."});
        }
        j.State = state;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(ViewJob(j));
    }

    [HttpPost("apply/{id:int}"), Authorize(Roles = "Candidate")]
    public async Task<IActionResult> Apply(int id, int resumeId, int? notice=null)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        if (notice is <0 or >365) return BadRequest();
        await LockJob(id);
        var j = await PublicJobs.Include(x=>x.Recruiter).SingleOrDefaultAsync(x => x.Id == id && x.Recruiter!.CredentialId != AccountId);
        if (j == null) return NotFound();
        var candidate = await db.Candidates.SingleAsync(c => c.CredentialId == AccountId);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(501,{candidate.CandidateId})");
        var resume = await db.CandidateResumes.SingleOrDefaultAsync(r => r.CandidateId == candidate.CandidateId &&
            r.Slot != null && r.CandidateResumeId == resumeId);
        if (resume == null || !await db.CandidateResumes.AnyAsync(r => r.CandidateId == candidate.CandidateId && r.Slot != null && r.IsActive))
            return BadRequest(new {error="Choose one of your current resumes."});
        if (await db.Applications.AnyAsync(a => a.JobId == id && a.CandidateId == candidate.CandidateId))
            return Conflict(new {error="You already applied to this vacancy."});
        var parsed = JsonSerializer.Deserialize<ResumeAnalysisResult>(resume.ParsedResumeJson,JsonSerializerOptions.Web);
        var required = Skills(j.RequiredSkills);
        var matched = required.Intersect(parsed?.Skills ?? [],StringComparer.OrdinalIgnoreCase).Count();
        var application = new JobApplication { JobId=id, CandidateId=candidate.CandidateId, ResumeVersionId=resumeId,
            MatchScore = required.Length == 0 ? null : 100 * matched / required.Length,
            History = [new ApplicationEvent { Status="Applied" }] };
        if (!await db.AccountCredentials.AnyAsync(x=>x.Id==AccountId && x.EmailVerified)) return Forbid();
        db.Applications.Add(application);
        db.Notices.Add(new RecruitmentNotice {
            Id=$"apply/{id}/{candidate.CandidateId}", RecipientId=j.Recruiter!.CredentialId!.Value, RecruiterId=j.RecruiterId,
            Title="Application received",
            Details=$"{candidate.FullName} - SF-C-{candidate.CandidateId:D5}\n{j.RoleTitle} - Job {id}\nExperience (years): {candidate.YearsOfExperience}\nRelevant skills: {string.Join(", ",required.Intersect(parsed?.Skills ?? [],StringComparer.OrdinalIgnoreCase))}\nResume R{resume.Slot} - version {resumeId} - {application.AppliedAt:u}" + (notice.HasValue?$"\nNotice: {notice} days":"")
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(new { application.Id,application.Status });
    }

    [HttpGet("applications"), Authorize(Roles = "Candidate")]
    public async Task<IActionResult> Applications()
    {
        var id = await db.Candidates.Where(c => c.CredentialId == AccountId).Select(c => c.CandidateId).SingleAsync();
        return Ok(await List(db.Applications.Where(a => a.CandidateId == id)));
    }

    [HttpGet("jobs/{id:int}/applications"), Authorize(Policy = "Verified")]
    public async Task<IActionResult> Inbox(int id)
    {
        if (!await db.CompanyJobRequests.AnyAsync(j => j.Id == id && j.RecruiterId == RecruiterId)) return NotFound();
        return Ok(await List(db.Applications.Where(a => a.JobId == id)));
    }

    static async Task<object> List(IQueryable<JobApplication> query) => await query.OrderByDescending(a => a.AppliedAt)
        .Select(a => new { a.Id,a.JobId,a.Job.RoleTitle,a.Job.CompanyName,a.CandidateId,a.ResumeVersionId,
            a.Resume.FileName,a.AppliedAt,a.Status,a.MatchScore, history=a.History.OrderBy(e=>e.Id)
                .Select(e=>new {e.Status,e.At}).ToList() }).ToListAsync();

    [HttpGet("applications/{id:int}/resume"), Authorize(Policy = "Verified")]
    public async Task<IActionResult> Document(int id)
    {
        var resume = await db.Applications.Where(a => a.Id == id && a.Job.RecruiterId == RecruiterId &&
            a.Status != "Withdrawn").Select(a => a.Resume).SingleOrDefaultAsync();
        if (resume == null) return NotFound();
        return resume.Document == null ? File(System.Text.Encoding.UTF8.GetBytes(resume.ParsedResumeJson),
            "application/json","assessment.json") : File(resume.Document,"application/octet-stream",resume.FileName);
    }

    [HttpPost("applications/{id:int}/withdraw"), Authorize(Roles = "Candidate")]
    public async Task<IActionResult> Withdraw(int id)
    {
        var candidate = await db.Candidates.SingleAsync(c => c.CredentialId == AccountId);
        return await Change(await db.Applications.SingleOrDefaultAsync(a => a.Id == id && a.CandidateId == candidate.CandidateId),"Withdrawn");
    }

    [HttpPost("applications/{id:int}/status"), Authorize(Policy = "Verified")]
    public async Task<IActionResult> Advance(int id, string status)
    {
        if (status == "Withdrawn") return Forbid();
        return await Change(await db.Applications.SingleOrDefaultAsync(a => a.Id == id && a.Job.RecruiterId == RecruiterId),status);
    }

    async Task<IActionResult> Change(JobApplication? a, string status)
    {
        if (a == null) return NotFound();
        if (a.Status is "Selected" or "Rejected" or "Withdrawn" ||
            status is not ("Rejected" or "Withdrawn") && (a.Status,status) is not
            (("Applied","Under Review") or ("Under Review","Shortlisted") or
            ("Shortlisted","Interview Scheduled") or ("Interview Scheduled","Selected"))) return Conflict();
        if (status is "Shortlisted" or "Selected")
        {
            var j = await db.CompanyJobRequests.SingleAsync(j=>j.Id==a.JobId);
            var c = await db.Candidates.SingleAsync(c=>c.CandidateId==a.CandidateId);
            if (c.CredentialId is int recipient)
                db.Notices.Add(NoticeDelivery.ForJob($"application/{a.Id}/{status}",recipient,j,status));
        }
        a.Status = status;
        a.History.Add(new ApplicationEvent { Status=status });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        return Ok(new {a.Status});
    }
}
