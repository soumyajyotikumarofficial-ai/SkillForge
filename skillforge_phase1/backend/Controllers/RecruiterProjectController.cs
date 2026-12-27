using System;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SkillForge.API.Services;
using SkillForge.Data;
using SkillForge.DTOs;
using SkillForge.Models;

namespace SkillForge.Controllers;

/// <summary>
/// Workflow B: "Recruitment for Project" - team/skill planning before candidate matching.
/// </summary>
[ApiController]
[Route("api/recruiter/projects")]
[Authorize(Roles = "Recruiter")]
public class RecruiterProjectController : ControllerBase
{
    private readonly SkillForgeDbContext _dbContext;
    private readonly ICompanyDescriptionService _companyDescriptionService;
    private readonly IProjectTeamPlannerService _teamPlannerService;
    private readonly IRecruiterCandidateMatchingService _candidateMatchingService;
    private readonly IEmailNotificationService _emailService;
    private readonly ILogger<RecruiterProjectController> _logger;

    public RecruiterProjectController(
        SkillForgeDbContext dbContext,
        ICompanyDescriptionService companyDescriptionService,
        IProjectTeamPlannerService teamPlannerService,
        IRecruiterCandidateMatchingService candidateMatchingService,
        IEmailNotificationService emailService,
        ILogger<RecruiterProjectController> logger)
    {
        _dbContext = dbContext;
        _companyDescriptionService = companyDescriptionService;
        _teamPlannerService = teamPlannerService;
        _candidateMatchingService = candidateMatchingService;
        _emailService = emailService;
        _logger = logger;
    }

    private int? GetRecruiterId()
    {
        var claim = User.FindFirstValue("recruiterId");
        return int.TryParse(claim, out var id) ? id : null;
    }

    // Step 1-2: capture project inputs, auto-generate the AI company description AND the
    // recommended team/skill breakdown (Step 1 of AI project analysis) - no candidates yet.
    [HttpPost]
    public async Task<IActionResult> CreateProjectRequest([FromBody] CreateProjectHiringRequestDto request)
    {
        var recruiterId = GetRecruiterId();
        if (recruiterId == null) return Unauthorized(new { error = "Invalid recruiter session." });

        if (request == null || string.IsNullOrWhiteSpace(request.ProjectDescription) || string.IsNullOrWhiteSpace(request.CompanyName))
        {
            return BadRequest(new { error = "ProjectDescription and CompanyName are required." });
        }
        if (string.IsNullOrWhiteSpace(request.TechStack) || string.IsNullOrWhiteSpace(request.CompanyType))
        {
            return BadRequest(new { error = "TechStack and CompanyType are required for accurate team sizing." });
        }
        if (request.ProjectDescription.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 8)
        {
            return BadRequest(new
            {
                error = "The project description is too vague to plan a team reliably.",
                clarifyingQuestions = new[]
                {
                    "What product or deliverable must the team ship?",
                    "Which users, integrations, or core features are in scope?",
                    "What constraints or technology preferences should the team follow?"
                }
            });
        }
        if (string.IsNullOrWhiteSpace(request.ProjectName) || request.ProjectName.Length > 160 ||
            request.TechStack.Length > 1500 || request.TechStack.Split(',',StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Length is 0 or > 50 ||
            JsonSerializer.Serialize(request).Length > 18000)
            return BadRequest(new { error = "Provide a project name, concise scope and up to 50 technologies." });
        request.ProjectDeadline = DateTime.SpecifyKind(request.ProjectDeadline, DateTimeKind.Utc);
        request.RequiredSkills ??= [];
        if (request.ProjectDeadline <= DateTime.UtcNow)
        {
            return BadRequest(new { error = "ProjectDeadline must be a future date." });
        }

        var company = await _dbContext.Recruiters.Where(r => r.Id == recruiterId).Select(r => r.CompanyName).SingleAsync();
        if (!string.Equals(request.CompanyName.Trim(),company,StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Use the company on your recruiter profile." });
        var jobContext = $"Project: {request.ProjectDescription}. Tech stack: {request.TechStack}. Company type: {request.CompanyType}. Role: {request.Role}. Required skills: {string.Join(", ", request.RequiredSkills)}.";
        var companyDescription = await _companyDescriptionService.GenerateCompanyDescriptionAsync(request.CompanyName, jobContext);
        var brief = JsonSerializer.Serialize(new { request.ProjectName, request.ProjectDescription,
            request.Budget, request.ExistingTeam, request.Scale, request.Deliverables, request.Compliance,
            request.RequiredSkills, request.Role }, JsonSerializerOptions.Web);
        var teamBreakdown = await _teamPlannerService.GenerateTeamBreakdownAsync(brief, request.TechStack, request.ProjectDeadline, request.CompanyName, request.CompanyType);

        var projectRequest = new ProjectHiringRequest
        {
            RecruiterId = recruiterId.Value,
            ProjectName = request.ProjectName.Trim(), BriefJson = brief,
            ProjectDescription = request.ProjectDescription.Trim(),
            TechStack = request.TechStack.Trim(),
            Role = request.Role?.Trim() ?? "",
            RequiredSkills = string.Join(",", request.RequiredSkills ?? new()),
            YearsOfExperience = request.YearsOfExperience?.Trim() ?? "",
            SalaryRange = request.SalaryRange?.Trim(),
            WorkModes = string.Join(",", request.WorkModes ?? new()),
            Locations = string.Join(",", request.Locations ?? new()),
            CompanyName = company,
            ProjectDeadline = request.ProjectDeadline,
            CompanyDescription = companyDescription,
            TeamBreakdownJson = teamBreakdown,
            TeamBreakdownApproved = false,
            CreatedAt = DateTime.UtcNow
        };

        _dbContext.PlanVersions.Add(new ProjectPlanVersion { Project = projectRequest, Revision = 1, Content = teamBreakdown });
        await _dbContext.SaveChangesAsync();

        return Ok(new ProjectHiringRequestResponseDto
        {
            Id = projectRequest.Id,
            CompanyName = projectRequest.CompanyName,
            CompanyDescription = projectRequest.CompanyDescription ?? "",
            TeamBreakdown = projectRequest.TeamBreakdownJson ?? "",
            TechStack = projectRequest.TechStack,
            TeamBreakdownApproved = projectRequest.TeamBreakdownApproved,
            ProjectDeadline = projectRequest.ProjectDeadline,
            CreatedAt = projectRequest.CreatedAt
        });
    }

    [Authorize(Policy = "Verified")]
    [HttpGet("{id:int}/talent-gaps")]
    public async Task<IActionResult> GetTalentGap(int id)
    {
        var recruiterId = GetRecruiterId();
        if (recruiterId == null) return Unauthorized(new { error = "Invalid recruiter session." });

        var projectRequest = await _dbContext.ProjectHiringRequests
            .FirstOrDefaultAsync(p => p.Id == id && p.RecruiterId == recruiterId.Value && p.CompanyName == p.Recruiter!.CompanyName);
        if (projectRequest == null) return NotFound(new { error = "Project request not found." });

        var requiredSkills = projectRequest.RequiredSkills
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var criteria = new CandidateMatchCriteria
        {
            RoleTitle = projectRequest.Role,
            RequiredSkills = requiredSkills,
            YearsOfExperience = projectRequest.YearsOfExperience,
            Locations = projectRequest.Locations.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
            WorkModes = projectRequest.WorkModes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()
        };

        var qualifiedCount = (await _candidateMatchingService.MatchCandidatesAsync(criteria, topN: int.MaxValue)).Count(x => x.MissingSkills.Count == 0);
        return Ok(new ProjectTalentGapResponseDto
        {
            ProjectId = projectRequest.Id,
            Role = projectRequest.Role,
            RequiredSkills = requiredSkills,
            QualifiedCandidateCount = qualifiedCount,
            TalentGap = qualifiedCount == 0,
            Message = qualifiedCount == 0
                ? "No candidates in the database have every required primary skill. Consider adjacent skills or external sourcing."
                : $"{qualifiedCount} candidate(s) match every required primary skill."
        });
    }

    [HttpGet]
    public async Task<IActionResult> Projects()
    {
        var owner = GetRecruiterId();
        return Ok(await _dbContext.ProjectHiringRequests.AsNoTracking()
            .Where(p => p.RecruiterId == owner && p.Recruiter!.CompanyName == p.CompanyName)
            .OrderByDescending(p => p.Id)
            .Select(p => new {p.Id,p.ProjectName,p.ProjectDeadline,p.TeamBreakdownApproved}).ToListAsync());
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var owner = GetRecruiterId();
        var p = await _dbContext.ProjectHiringRequests.AsNoTracking().SingleOrDefaultAsync(p =>
            p.Id == id && p.RecruiterId == owner && p.Recruiter!.CompanyName == p.CompanyName);
        if (p == null) return NotFound();
        var versions = await _dbContext.PlanVersions.AsNoTracking().Where(v => v.ProjectId == id)
            .OrderByDescending(v => v.Revision).Select(v => new {v.Id,v.Revision,v.Content,v.CreatedAt,v.ApprovedAt}).ToListAsync();
        var jobs = await _dbContext.CompanyJobRequests.Where(j => j.ProjectId == id && j.RecruiterId == owner)
            .OrderBy(j => j.Id).Select(j => new {
                j.Id,j.RoleTitle,j.Vacancies,j.PlanVersionId,j.NeedsReview,
                state = (j.State == "Published" || j.State == "Paused") && j.Deadline <= DateTime.UtcNow ? "Expired" : j.State,
                applicants = _dbContext.Applications.Count(a => a.JobId == j.Id && a.Status != "Withdrawn"),
                shortlisted = _dbContext.Applications.Count(a => a.JobId == j.Id && (a.Status == "Shortlisted" || a.Status == "Interview Scheduled")),
                selected = _dbContext.Applications.Count(a => a.JobId == j.Id && a.Status == "Selected")
            }).ToListAsync();
        return Ok(new {p.Id,p.ProjectName,p.ProjectDeadline,p.ProjectDescription,p.TechStack,p.BriefJson,
            p.TeamBreakdownApproved,versions,jobs});
    }

    [HttpPost("{id:int}/versions")]
    public Task<IActionResult> SaveVersion(int id, ApproveTeamBreakdownDto request) => SavePlan(id,request,false);

    [HttpPost("{id:int}/approve-team")]
    public Task<IActionResult> ApproveTeamBreakdown(int id, ApproveTeamBreakdownDto request) => SavePlan(id,request,true);

    private async Task<IActionResult> SavePlan(int id, ApproveTeamBreakdownDto request, bool approve)
    {
        var owner = GetRecruiterId();
        await using var tx = await _dbContext.Database.BeginTransactionAsync();
        await _dbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(503,{id})");
        var p = await _dbContext.ProjectHiringRequests.SingleOrDefaultAsync(p =>
            p.Id == id && p.RecruiterId == owner && p.Recruiter!.CompanyName == p.CompanyName);
        if (p == null) return NotFound();
        var current = await _dbContext.PlanVersions.Where(v => v.ProjectId == id).OrderByDescending(v => v.Revision).FirstAsync();
        if (current.Revision != request.Revision || p.TeamBreakdownApproved || p.ProjectDeadline <= DateTime.UtcNow)
            return Conflict(new {error="The plan changed, was approved or has expired. Reload the project."});
        var original = StaffingPlan.Read(current.Content,"Saved");
        var changed = StaffingPlan.Read(request.AdjustedTeamBreakdown ?? current.Content,"Edited");
        if (original == null || changed == null)
            return BadRequest(new {error="Use distinct role names, positive whole headcounts, valid experience and at least one skill per role. Older plans need a new analysis."});
        if (JsonSerializer.Serialize(changed.Team) != JsonSerializer.Serialize(original.Team))
        {
            var content = original.Resize(changed.Team,p.ProjectDeadline).Encode();
            current = new ProjectPlanVersion {ProjectId=id,Revision=current.Revision+1,Content=content};
            _dbContext.PlanVersions.Add(current);
            p.TeamBreakdownJson = content;
            await _dbContext.SaveChangesAsync();
        }
        else if (!approve) return BadRequest(new {error="Edit the team before saving another revision."});
        if (approve)
        {
            current.ApprovedAt = DateTime.UtcNow;
            p.TeamBreakdownApproved = true;
            foreach (var r in changed.Team)
                _dbContext.CompanyJobRequests.Add(new CompanyJobRequest {
                    ProjectId=id,PlanVersionId=current.Id,PlannedRole=r.Role,NeedsReview=true,
                    RecruiterId=p.RecruiterId,CompanyName=p.CompanyName,RoleTitle=r.Role.Trim(),
                    JobDescription=r.Responsibility,RequiredSkills=string.Join(", ",r.RequiredSkills),
                    PreferredSkills=string.Join(", ",r.NiceToHaveSkills),TechnologyStack=p.TechStack,
                    HiringType=r.MinimumYearsExperience==0 ? "Fresher" : "Experienced",
                    MinYears=r.MinimumYearsExperience,MaxYears=r.PreferredYearsExperience,
                    YearsOfExperience=$"{r.MinimumYearsExperience}+ years",Vacancies=r.Headcount,
                    Locations=p.Locations,WorkModes=p.WorkModes,SalaryRange=p.SalaryRange,State="Draft"
                });
            await _dbContext.SaveChangesAsync();
        }
        await tx.CommitAsync();
        return Ok(new {current.Revision,teamBreakdown=current.Content,approved=approve,
            draftCount=approve ? changed.Team.Length : 0});
    }

    // Step 2 (continued): AI candidate matching, only unlocked once the team breakdown is approved.
    [Authorize(Policy = "Verified")]
    [HttpGet("{id:int}/candidates")]
    public async Task<IActionResult> GetRankedCandidates(int id)
    {
        var recruiterId = GetRecruiterId();
        if (recruiterId == null) return Unauthorized(new { error = "Invalid recruiter session." });

        var projectRequest = await _dbContext.ProjectHiringRequests
            .FirstOrDefaultAsync(p => p.Id == id && p.RecruiterId == recruiterId.Value && p.CompanyName == p.Recruiter!.CompanyName);
        if (projectRequest == null) return NotFound(new { error = "Project request not found." });

        if (!projectRequest.TeamBreakdownApproved)
        {
            return BadRequest(new { error = "Approve the AI team/skill breakdown before matching candidates." });
        }

        TeamPlanDocument plan;
        try
        {
            plan = JsonSerializer.Deserialize<TeamPlanDocument>(projectRequest.TeamBreakdownJson ?? "{}",
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new TeamPlanDocument();
        }
        catch (JsonException)
        {
            return BadRequest(new { error = "The approved team plan is invalid. Please analyze and approve it again." });
        }

        var roleGroups = new System.Collections.Generic.List<ProjectRoleCandidatesDto>();
        foreach (var role in plan.Team.Where(role => !string.IsNullOrWhiteSpace(role.Role)))
        {
            var criteria = new CandidateMatchCriteria
            {
                PreferredSkills = role.PreferredSkills,
                SalaryRange = projectRequest.SalaryRange,
                RoleTitle = role.Role,
                RequiredSkills = role.RequiredSkills,
                YearsOfExperience = role.MinimumYearsExperience >= 0
                    ? role.MinimumYearsExperience.ToString()
                    : MinimumYearsForSeniority(role.Seniority).ToString(),
                Locations = projectRequest.Locations.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
                WorkModes = projectRequest.WorkModes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()
            };

            var matches = await _candidateMatchingService.MatchCandidatesAsync(criteria, topN: 10);
            var ranked = new System.Collections.Generic.List<RankedCandidateDto>();
            foreach (var match in matches)
            {
                var candidate = await _dbContext.Candidates.FindAsync(match.CandidateId);
                if (candidate == null || !candidate.Discoverable) continue;

                var shortlist = await _dbContext.CandidateShortlists.FirstOrDefaultAsync(s =>
                    s.WorkflowType == HiringWorkflowType.Project
                    && s.ProjectHiringRequestId == id
                    && s.CandidateId == match.CandidateId
                    && s.TeamRole == role.Role);

                if (shortlist == null)
                {
                    shortlist = new CandidateShortlist
                    {
                        WorkflowType = HiringWorkflowType.Project,
                        ProjectHiringRequestId = id,
                        CandidateId = match.CandidateId,
                        TeamRole = role.Role,
                        MatchScore = match.MatchScore,
                        MatchExplanation = match.Explanation,
                        CreatedAt = DateTime.UtcNow
                    };
                    _dbContext.CandidateShortlists.Add(shortlist);
                }
                else
                {
                    shortlist.MatchScore = match.MatchScore;
                    shortlist.MatchExplanation = match.Explanation;
                }

                ranked.Add(new RankedCandidateDto
                {
                    ShortlistId = shortlist.Id,
                    ResumeVersionId = match.ResumeVersionId, Source = match.Source,
                    CandidateId = candidate.CandidateId,
                    TeamRole = role.Role,
                    Name = candidate.Name,
                    HighestQualification = candidate.HighestQualification,
                    YearsOfExperience = candidate.YearsOfExperience,
                    Location = candidate.Location,
                    WorkMode = candidate.PreferredWorkMode,
                    Availability = candidate.Availability,
                    Seniority = candidate.Seniority,
                    MatchScore = match.MatchScore,
                    MatchedSkills = match.MatchedSkills,
                    MissingSkills = match.MissingSkills,
                    Explanation = $"{match.Explanation} Profile fit: {candidate.YearsOfExperience} experience, {candidate.Location}, {candidate.PreferredWorkMode}, availability {candidate.Availability}."
                });
            }

            roleGroups.Add(new ProjectRoleCandidatesDto
            {
                TeamRole = role.Role,
                Headcount = role.Headcount,
                Seniority = role.Seniority,
                RequiredSkills = role.RequiredSkills,
                Responsibility = role.Responsibility,
                Candidates = ranked.OrderByDescending(candidate => candidate.MatchScore).ToList()
            });
        }

        await _dbContext.SaveChangesAsync();
        foreach (var group in roleGroups)
        {
            foreach (var candidate in group.Candidates)
            {
                candidate.ShortlistId = await _dbContext.CandidateShortlists
                    .Where(shortlist => shortlist.WorkflowType == HiringWorkflowType.Project
                        && shortlist.ProjectHiringRequestId == id
                        && shortlist.CandidateId == candidate.CandidateId
                        && shortlist.TeamRole == group.TeamRole)
                    .Select(shortlist => shortlist.Id)
                    .FirstOrDefaultAsync();
            }
        }
        return Ok(roleGroups);
    }

    // Step 2 finale: manual selection reveals contact info and fires the shortlisting email.
    [Authorize(Policy = "Verified")]
    [HttpPost("{id:int}/candidates/{candidateId:int}/select")]
    public async Task<IActionResult> SelectCandidate(int id, int candidateId, [FromBody] SelectProjectCandidateDto request)
    {
        var recruiterId = GetRecruiterId();
        if (recruiterId == null) return Unauthorized(new { error = "Invalid recruiter session." });

        var projectRequest = await _dbContext.ProjectHiringRequests
            .FirstOrDefaultAsync(p => p.Id == id && p.RecruiterId == recruiterId.Value && p.CompanyName == p.Recruiter!.CompanyName);
        if (projectRequest == null) return NotFound(new { error = "Project request not found." });

        var candidate = await _dbContext.Candidates.FindAsync(candidateId);
        if (candidate == null || !candidate.Discoverable) return NotFound(new { error = "Candidate not found." });

        var shortlist = await _dbContext.CandidateShortlists.FirstOrDefaultAsync(s =>
            s.WorkflowType == HiringWorkflowType.Project
            && s.ProjectHiringRequestId == id
            && s.CandidateId == candidateId
            && s.TeamRole == request.TeamRole);
        if (shortlist == null) return BadRequest(new { error = "Run candidate matching before selecting a candidate." });

        shortlist.IsSelected = true;
        shortlist.ContactRevealed = true;

        var recruiter = await _dbContext.Recruiters.FindAsync(recruiterId.Value);
        var emailSent = await _emailService.SendShortlistEmailAsync(new ShortlistEmailModel
        {
            CandidateEmail = candidate.Email,
            CandidateName = candidate.Name,
            RoleTitle = shortlist.TeamRole,
            CompanyName = projectRequest.CompanyName,
            ProjectDescription = projectRequest.ProjectDescription,
            ProjectDeadline = projectRequest.ProjectDeadline,
            TechStack = projectRequest.TechStack,
            WorkModes = projectRequest.WorkModes,
            Locations = projectRequest.Locations,
            Compensation = projectRequest.SalaryRange,
            RecruiterName = recruiter?.FullName ?? "The hiring team"
        });

        if (emailSent) shortlist.EmailSentAt = DateTime.UtcNow;
        _dbContext.EmailAuditLogs.Add(new EmailAuditLog
        {
            RecruiterId = recruiter?.Id ?? recruiterId.Value,
            CandidateId = candidateId,
            ProjectHiringRequestId = projectRequest.Id,
            WorkflowType = HiringWorkflowType.Project,
            RecipientEmail = candidate.Email,
            RecipientName = candidate.FullName,
            CompanyName = projectRequest.CompanyName,
            Position = shortlist.TeamRole,
            Subject = $"Project opportunity: {shortlist.TeamRole} at {projectRequest.CompanyName}",
            SendSuccessful = emailSent,
            SentAt = DateTime.UtcNow,
            ErrorMessage = emailSent ? null : "Email delivery was not available or failed."
        });
        await _dbContext.SaveChangesAsync();

        return Ok(new CandidateSelectionResponseDto
        {
            CandidateId = candidate.CandidateId,
            Name = candidate.Name,
            Email = candidate.Email,
            Phone = candidate.Phone,
            EmailSent = emailSent
        });
    }

    private static int MinimumYearsForSeniority(string? seniority)
    {
        return seniority?.ToLowerInvariant() switch
        {
            "lead" => 8,
            "senior" => 5,
            "mid" => 2,
            _ => 0
        };
    }

    private sealed class TeamPlanDocument
    {
        [JsonPropertyName("team")]
        public System.Collections.Generic.List<TeamRoleDocument> Team { get; set; } = new();
    }

    private sealed class TeamRoleDocument
    {
        public string Role { get; set; } = "";
        public int Headcount { get; set; }
        public string Seniority { get; set; } = "";
        [JsonPropertyName("minimum_years_experience")]
        public int MinimumYearsExperience { get; set; }
        [JsonPropertyName("required_skills")]
        public System.Collections.Generic.List<string> RequiredSkills { get; set; } = new();
        [JsonPropertyName("nice_to_have_skills")]
        public string[] PreferredSkills { get; set; } = [];
        public string Responsibility { get; set; } = "";
    }
}
