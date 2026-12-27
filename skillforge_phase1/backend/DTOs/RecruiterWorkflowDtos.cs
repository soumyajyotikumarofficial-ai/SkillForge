using System;
using System.Collections.Generic;

namespace SkillForge.DTOs;

// ===================== Workflow A: Recruitment for Company =====================

public class CreateCompanyJobRequestDto
{
    public string RoleTitle { get; set; } = "";
    public string JobDescription { get; set; } = "";
    public List<string> RequiredSkills { get; set; } = new();
    public string YearsOfExperience { get; set; } = "";
    public string? SalaryRange { get; set; }
    public List<string> WorkModes { get; set; } = new(); // WFH / Hybrid / WFO (multi-select)
    public List<string> Locations { get; set; } = new(); // multi-select
    public string CompanyName { get; set; } = "";
}

public class CompanyJobRequestResponseDto
{
    public int Id { get; set; }
    public string RoleTitle { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string CompanyDescription { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class CompanyDescriptionPreviewRequestDto
{
    public string CompanyName { get; set; } = "";
}

public class CompanyDescriptionPreviewResponseDto
{
    public string CompanyDescription { get; set; } = "";
}

// ===================== Workflow B: Recruitment for Project =====================

public class CreateProjectHiringRequestDto
{
    public string ProjectName { get; set; } = "";
    public string? Budget { get; set; }
    public string? ExistingTeam { get; set; }
    public string? Scale { get; set; }
    public string? Deliverables { get; set; }
    public string? Compliance { get; set; }
    public string ProjectDescription { get; set; } = "";
    public string TechStack { get; set; } = "";
    public string CompanyType { get; set; } = "";
    public string Role { get; set; } = "";
    public List<string> RequiredSkills { get; set; } = new();
    public string YearsOfExperience { get; set; } = "";
    public string? SalaryRange { get; set; }
    public List<string> WorkModes { get; set; } = new();
    public List<string> Locations { get; set; } = new();
    public string CompanyName { get; set; } = "";
    public DateTime ProjectDeadline { get; set; }
}

public class ProjectHiringRequestResponseDto
{
    public int Id { get; set; }
    public string CompanyName { get; set; } = "";
    public string CompanyDescription { get; set; } = "";
    public string TeamBreakdown { get; set; } = "";
    public string TechStack { get; set; } = "";
    public bool TeamBreakdownApproved { get; set; }
    public DateTime ProjectDeadline { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class ProjectTalentGapResponseDto
{
    public int ProjectId { get; set; }
    public string Role { get; set; } = "";
    public List<string> RequiredSkills { get; set; } = new();
    public int QualifiedCandidateCount { get; set; }
    public bool TalentGap { get; set; }
    public string Message { get; set; } = "";
}

public class ApproveTeamBreakdownDto
{
    public int Revision { get; set; }
    /// <summary>Optional recruiter-adjusted team breakdown text. When omitted, the AI suggestion is approved as-is.</summary>
    public string? AdjustedTeamBreakdown { get; set; }
}

// ===================== Shared: Candidate matching & selection =====================

/// <summary>Ranked candidate result surfaced to the recruiter BEFORE manual selection. Contact details are withheld.</summary>
public class RankedCandidateDto
{
    public int ResumeVersionId { get; set; }
    public string Source { get; set; } = "";
    public int ShortlistId { get; set; }
    public int CandidateId { get; set; }
    public string TeamRole { get; set; } = "";
    public string Name { get; set; } = "";
    public string HighestQualification { get; set; } = "";
    public string YearsOfExperience { get; set; } = "";
    public string Location { get; set; } = "";
    public string WorkMode { get; set; } = "";
    public string Availability { get; set; } = "";
    public string Seniority { get; set; } = "";
    public int MatchScore { get; set; }
    public List<string> MatchedSkills { get; set; } = new();
    public List<string> MissingSkills { get; set; } = new();
    public string Explanation { get; set; } = "";
}

public class ProjectRoleCandidatesDto
{
    public string TeamRole { get; set; } = "";
    public int Headcount { get; set; }
    public string Seniority { get; set; } = "";
    public List<string> RequiredSkills { get; set; } = new();
    public string Responsibility { get; set; } = "";
    public List<RankedCandidateDto> Candidates { get; set; } = new();
}

public class SelectProjectCandidateDto
{
    public string TeamRole { get; set; } = "";
}

/// <summary>Returned only after the recruiter manually selects a candidate - reveals contact info.</summary>
public class CandidateSelectionResponseDto
{
    public int CandidateId { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public bool EmailSent { get; set; }
}
