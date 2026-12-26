using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SkillForge.Data;

namespace SkillForge.API.Services;

/// <summary>
/// Shared Gemini-backed intelligence for the recruiter portal: company descriptions,
/// project team/skill planning, and candidate-to-requirement matching with explanations.
/// All methods are defensive - AI/network failures degrade to deterministic fallbacks
/// rather than breaking the recruiter workflow.
/// </summary>
public class RecruiterAIService : ICompanyDescriptionService, IProjectTeamPlannerService, IRecruiterCandidateMatchingService
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly IConfiguration _config;
    private readonly ILogger<RecruiterAIService> _logger;
    private readonly SkillForgeDbContext _dbContext;

    public RecruiterAIService(IHttpClientFactory httpFactory, IConfiguration config, ILogger<RecruiterAIService> logger, SkillForgeDbContext dbContext)
    {
        _httpFactory = httpFactory;
        _config = config;
        _logger = logger;
        _dbContext = dbContext;
    }

    public async Task<string> GenerateCompanyDescriptionAsync(string companyName, string jobContext)
    {
        var safeCompanyName = string.IsNullOrWhiteSpace(companyName) ? "The Company" : companyName.Trim();

        var prompt = $@"Write a concise, professional company description for a company named '{safeCompanyName}'.
Context about the role/project being hired for: {jobContext}

Strict rules:
- Strictly under 200 words.
- Professional, corporate tone suitable for a job posting shown to candidates.
- Do not invent specific financial figures, founding dates, or legal claims you cannot verify.
- Return plain text only, no markdown, no headings, no bullet points.";

        var text = await CallGeminiTextAsync(prompt);
        if (string.IsNullOrWhiteSpace(text))
        {
            return TrimToWordLimit(
                $"{safeCompanyName} is a growing organization focused on delivering high-quality solutions for its customers. " +
                "The team values collaboration, technical excellence, and continuous learning, offering professionals a supportive " +
                "environment to grow their careers while contributing to meaningful, impactful work.", 200);
        }

        return TrimToWordLimit(text, 200);
    }

    public async Task<string> GenerateTeamBreakdownAsync(string projectDescription, string techStack, DateTime deadline, string companyName, string companyType)
    {
        var prompt = $@"You are an expert technical hiring strategist and engineering team architect with 15+ years of experience building teams for top-tier technology companies.
Scientifically calculate the optimal delivery team for the inputs below. Internally score scope complexity, technical difficulty, timeline pressure, and scale/performance from 1-10. Use those scores to calibrate headcount, but do not output the scores.

INPUTS
Project description: {projectDescription}
Tech stack: {techStack}
Project deadline: {deadline:yyyy-MM-dd}
Company name: {companyName}
Company type: {companyType}

HEADCOUNT RULES
- Base team size on the project complexity, technical difficulty, deadline pressure, and scale.
- Never understaff critical backend, ML/AI, QA, DevOps, or security work when the project requires it.
- For every 3 developers, include at least 1 QA engineer.
- Above 8 total people, include a Project Manager. Above 12, include a Tech Lead or Engineering Manager.
- Keep mobile separate from web frontend. Keep ML/AI separate from backend. DevOps/Infrastructure is mandatory for cloud, containers, or queues.
- Do not assign all implementation skills to a manager. Every role must own a clear delivery area.

SENIORITY AND STACK RULES
- High complexity with a tight deadline requires more Senior/Lead engineers.
- Startups prefer a lean Mid + Senior mix; enterprises can use more Juniors with senior oversight.
- Map every technology in the supplied stack to at least one role's required_skills. Do not leave any technology unassigned.
- Flag conflicting technologies, unrealistic deadlines, skill gaps, contractor opportunities, and phased hiring recommendations.
- Evaluate whether the supplied stack is a good fit for the project. Suggest specific alternatives only when they offer a meaningful improvement, and explain migration cost and trade-offs.

Return only valid JSON using this exact shape, with no markdown or commentary:
{{
  ""project_summary"": {{ ""company"": """", ""complexity_level"": ""Low | Medium | High | Very High"", ""estimated_effort_person_months"": 0, ""feasibility"": ""Feasible | Tight | At Risk | Not Feasible"", ""feasibility_reason"": """" }},
    ""team"": [{{ ""role"": """", ""headcount"": 1, ""seniority"": ""Junior | Mid | Senior | Lead"", ""minimum_years_experience"": 0, ""required_skills"": [], ""nice_to_have_skills"": [], ""responsibility"": """", ""reason_for_headcount"": """" }}],
  ""total_headcount"": 0,
  ""warnings"": [""at least one useful observation""],
    ""recommendations"": [""at least one actionable suggestion""],
    ""stack_alternatives"": [{{ ""current_technology"": """", ""suggested_alternative"": """", ""reason"": """", ""trade_off"": """" }}]
}}

Use positive whole-number headcounts, specific responsibilities and headcount reasons, and never make a Senior Manager the only role for an engineering project. Every technology in the stack must appear in required_skills. Return an empty stack_alternatives array when the supplied stack is appropriate.";

        var text = await CallGeminiTextAsync(prompt);
        var normalized = TryNormalizeTeamBreakdown(text);
        if (normalized != null) return normalized;

        _logger.LogWarning("Team planner returned an invalid JSON response. Using the deterministic fallback team plan.");
        return BuildFallbackTeamBreakdown(projectDescription, techStack, deadline, companyName, companyType);
    }

    public async Task<List<RecruiterCandidateMatchResult>> MatchCandidatesAsync(CandidateMatchCriteria criteria, int topN = 5)
    {
        var resumes = await _dbContext.CandidateResumes
            .Include(r => r.Candidate)
            .Where(r => r.IsActive && r.Candidate != null)
            .ToListAsync();

        var requiredNormalized = criteria.RequiredSkills
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim().ToLowerInvariant())
            .Distinct()
            .ToList();

        var scored = new List<(SkillForge.Models.CandidateResume Resume, int Score, List<string> Matched, List<string> Missing)>();

        foreach (var resume in resumes)
        {
            var candidate = resume.Candidate!;
            if (candidate.Availability.Equals("Not Available", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var candidateExperience = candidate.YearsOfExperienceInt > 0
                ? candidate.YearsOfExperienceInt
                : ParseYearsOfExperience(candidate.YearsOfExperience);
            if (TryGetMinimumYears(criteria.YearsOfExperience, out var minimumYears) && candidateExperience < minimumYears)
            {
                continue;
            }

            if (criteria.Locations.Count > 0
                && !criteria.Locations.Any(location => IsRemoteLocation(location)
                    || candidate.Location.Contains(location, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (criteria.WorkModes.Count > 0
                && !criteria.WorkModes.Any(mode => candidate.PreferredWorkMode.Contains(mode, StringComparison.OrdinalIgnoreCase)
                    || (mode.Equals("WFH", StringComparison.OrdinalIgnoreCase)
                        && candidate.PreferredWorkMode.Contains("Remote", StringComparison.OrdinalIgnoreCase))))
            {
                continue;
            }

            var candidateSkills = ExtractSkillsFromJson(resume.ParsedResumeJson)
                .Select(s => s.ToLowerInvariant())
                .ToList();

            var matched = requiredNormalized
                .Where(req => candidateSkills.Any(cs => cs.Contains(req) || req.Contains(cs)))
                .ToList();
            var missing = requiredNormalized.Except(matched).ToList();

            var skillFit = requiredNormalized.Count > 0
                ? (int)Math.Round((double)matched.Count / requiredNormalized.Count * 60)
                : 45;
            var experienceFit = candidateExperience == 0 ? 5 : Math.Min(15, 8 + candidateExperience);
            var locationFit = criteria.Locations.Count == 0
                ? 10
                : criteria.Locations.Any(location => IsRemoteLocation(location)
                    || candidate.Location.Contains(location, StringComparison.OrdinalIgnoreCase)) ? 10 : 0;
            var workModeFit = criteria.WorkModes.Count == 0 ? 10 : 10;
            var availabilityFit = candidate.Availability.ToLowerInvariant() switch
            {
                "immediate" => 5,
                "2 weeks" => 4,
                "1 month" => 3,
                _ => 1
            };
            int score = Math.Min(100, skillFit + experienceFit + locationFit + workModeFit + availabilityFit);

            scored.Add((resume, score, matched, missing));
        }

        // Required skills are a hard gate. Partial matches belong in a talent-gap
        // report, not in the qualified shortlist returned to recruiters.
        var qualifiedCandidates = requiredNormalized.Count == 0
            ? scored
            : scored.Where(s => s.Matched.Count >= Math.Ceiling(requiredNormalized.Count * 0.6));

        var topCandidates = qualifiedCandidates
            .OrderByDescending(s => s.Score)
            .Take(topN)
            .Where(s => requiredNormalized.Count == 0 || s.Score == 100)
            .ToList();

        if (topCandidates.Count == 0)
        {
            return new List<RecruiterCandidateMatchResult>();
        }

        var explanations = await GenerateMatchExplanationsAsync(criteria, topCandidates);

        var results = new List<RecruiterCandidateMatchResult>();
        for (int i = 0; i < topCandidates.Count; i++)
        {
            var (resume, score, matched, missing) = topCandidates[i];
            results.Add(new RecruiterCandidateMatchResult
            {
                CandidateId = resume.CandidateId,
                CandidateName = resume.Candidate?.Name ?? "Candidate",
                MatchScore = score,
                MatchedSkills = matched,
                MissingSkills = missing,
                Explanation = explanations.ElementAtOrDefault(i) ?? BuildFallbackExplanation(score, matched)
            });
        }

        return results;
    }

    private static bool TryGetMinimumYears(string? experience, out int minimumYears)
    {
        var values = Regex.Matches(experience ?? string.Empty, @"\d+")
            .Select(match => int.TryParse(match.Value, out var value) ? value : -1)
            .Where(value => value >= 0)
            .ToList();
        minimumYears = values.Count == 0 ? 0 : values[0];
        return values.Count > 0;
    }

    private static int ParseYearsOfExperience(string? experience)
    {
        var values = Regex.Matches(experience ?? string.Empty, @"\d+")
            .Select(match => int.TryParse(match.Value, out var value) ? value : 0)
            .ToList();
        return values.Count == 0 ? 0 : values[0];
    }

    private static bool IsRemoteLocation(string location)
    {
        return location.Contains("remote", StringComparison.OrdinalIgnoreCase)
            || location.Contains("anywhere", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<List<string>> GenerateMatchExplanationsAsync(
        CandidateMatchCriteria criteria,
        List<(SkillForge.Models.CandidateResume Resume, int Score, List<string> Matched, List<string> Missing)> candidates)
    {
        try
        {
            var candidateSummaries = candidates.Select((c, idx) => new
            {
                index = idx,
                name = c.Resume.Candidate?.Name ?? "Candidate",
                matchScore = c.Score,
                matchedSkills = c.Matched,
                missingSkills = c.Missing
            });

            var prompt = $@"You are a recruiting assistant. For the role '{criteria.RoleTitle}' requiring skills [{string.Join(", ", criteria.RequiredSkills)}]
and {criteria.YearsOfExperience} years of experience, write a short 1-2 sentence explanation of why each candidate below is favored (or not) for the role,
referencing their matched/missing skills. Be specific and professional.

Candidates: {JsonSerializer.Serialize(candidateSummaries)}

Return a JSON array of strings, one explanation per candidate, in the same order as the input array. Return JSON only, no markdown.";

            var text = await CallGeminiTextAsync(prompt);
            if (string.IsNullOrWhiteSpace(text)) return new List<string>();

            var cleaned = StripMarkdownFences(text);
            using var doc = JsonDocument.Parse(cleaned);
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                return doc.RootElement.EnumerateArray()
                    .Select(e => e.GetString() ?? "")
                    .ToList();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Falling back to deterministic candidate match explanations - AI explanation generation failed.");
        }

        return new List<string>();
    }

    private static string BuildFallbackExplanation(int score, List<string> matched)
    {
        if (score >= 80)
        {
            return $"Strong match ({score}%) - covers the core required skills: {string.Join(", ", matched)}.";
        }
        if (score >= 40)
        {
            return $"Reasonable match ({score}%) - partially aligned on: {string.Join(", ", matched)}.";
        }
        return $"Limited overlap ({score}%) with the stated requirements.";
    }

    private static readonly JsonSerializerOptions CaseInsensitiveJsonOptions = new() { PropertyNameCaseInsensitive = true };

    // Case-insensitive so this reads both the current serialization and any legacy rows.
    private static List<string> ExtractSkillsFromJson(string parsedResumeJson)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize<ResumeAnalysisResult>(parsedResumeJson, CaseInsensitiveJsonOptions);
            return parsed?.Skills ?? new List<string>();
        }
        catch (JsonException)
        {
            // Malformed/legacy JSON payload - treat as no extractable skills rather than throwing.
            return new List<string>();
        }
    }

    /// <summary>Generic plain-text Gemini call shared by description, team-planning, and explanation prompts.</summary>
    private async Task<string?> CallGeminiTextAsync(string promptText)
    {
        try
        {
            var apiKey = _config["Gemini:ApiKey"];
            var endpoint = _config["Gemini:Endpoint"];

            if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(endpoint))
            {
                _logger.LogWarning("Gemini API credentials not configured - using deterministic fallback text.");
                return null;
            }

            var client = _httpFactory.CreateClient();
            var url = endpoint + "?key=" + Uri.EscapeDataString(apiKey);

            var payload = new
            {
                contents = new[]
                {
                    new { role = "user", parts = new[] { new { text = promptText } } }
                },
                generationConfig = new
                {
                    temperature = 0.2,
                    maxOutputTokens = 4096,
                    responseMimeType = "application/json"
                }
            };

            var json = JsonSerializer.Serialize(payload);
            var response = await client.PostAsync(url, new StringContent(json, Encoding.UTF8, "application/json"));
            var responseText = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Gemini API error: {StatusCode} {Body}", response.StatusCode, responseText);
                return null;
            }

            using var doc = JsonDocument.Parse(responseText);
            return doc.RootElement
                .GetProperty("candidates")[0]
                .GetProperty("content")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Gemini text generation call failed.");
            return null;
        }
    }

    private static string StripMarkdownFences(string text)
    {
        text = text.Trim();
        if (text.StartsWith("```"))
        {
            text = Regex.Replace(text, @"^```(?:json)?\s*", "", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"\s*```$", "");
        }
        return text.Trim();
    }

    private static string? TryNormalizeTeamBreakdown(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var cleaned = StripMarkdownFences(text);
        var start = cleaned.IndexOf('{');
        if (start < 0) return null;

        var depth = 0;
        var inString = false;
        var escaped = false;
        for (var index = start; index < cleaned.Length; index++)
        {
            var character = cleaned[index];
            if (inString)
            {
                if (escaped) escaped = false;
                else if (character == '\\') escaped = true;
                else if (character == '"') inString = false;
                continue;
            }

            if (character == '"') inString = true;
            else if (character == '{') depth++;
            else if (character == '}' && --depth == 0)
            {
                var candidate = cleaned[start..(index + 1)];
                try
                {
                    using var document = JsonDocument.Parse(candidate);
                    if (document.RootElement.TryGetProperty("team", out var team) && team.ValueKind == JsonValueKind.Array)
                    {
                        return candidate;
                    }
                }
                catch (JsonException)
                {
                    return null;
                }
                break;
            }
        }

        return null;
    }

    private static string BuildFallbackTeamBreakdown(string projectDescription, string techStack, DateTime deadline, string companyName, string companyType)
    {
        var stack = techStack.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var description = projectDescription.ToLowerInvariant();
        var daysRemaining = Math.Max(1, (deadline.Date - DateTime.UtcNow.Date).Days);
        var team = new List<object>();
        var frontendSkills = stack.Where(skill => new[] { "react", "angular", "vue", "html", "css", "frontend", "typescript" }.Any(key => skill.Contains(key, StringComparison.OrdinalIgnoreCase))).ToList();
        var backendSkills = stack.Except(frontendSkills, StringComparer.OrdinalIgnoreCase).ToList();
        if (frontendSkills.Count > 0 || description.Contains("web") || description.Contains("dashboard"))
            team.Add(new { role = "Frontend Engineer", headcount = 1, seniority = "Mid", minimum_years_experience = 2, required_skills = frontendSkills, nice_to_have_skills = Array.Empty<string>(), responsibility = "Build the user-facing web experience described in the project scope.", reason_for_headcount = "One frontend engineer is a lean starting point; add capacity if the interface scope expands." });
        team.Add(new { role = "Backend Engineer", headcount = 1, seniority = "Mid", minimum_years_experience = 2, required_skills = backendSkills, nice_to_have_skills = Array.Empty<string>(), responsibility = "Implement project services, data flows, and integrations using the supplied stack.", reason_for_headcount = "A dedicated backend owner is needed for core delivery and integration work." });
        team.Add(new { role = "QA Engineer", headcount = 1, seniority = "Mid", minimum_years_experience = 2, required_skills = new[] { "Test planning", "Automation testing" }, nice_to_have_skills = Array.Empty<string>(), responsibility = "Validate acceptance criteria and prevent regressions across the delivery timeline.", reason_for_headcount = "Early QA coverage reduces integration and release risk, especially with a fixed deadline." });
        if (stack.Any(skill => new[] { "aws", "azure", "gcp", "docker", "kubernetes", "cloud" }.Any(key => skill.Contains(key, StringComparison.OrdinalIgnoreCase))))
            team.Add(new { role = "DevOps Engineer", headcount = 1, seniority = "Mid", minimum_years_experience = 2, required_skills = stack.Where(skill => new[] { "aws", "azure", "gcp", "docker", "kubernetes", "cloud" }.Any(key => skill.Contains(key, StringComparison.OrdinalIgnoreCase))).ToArray(), nice_to_have_skills = new[] { "CI/CD", "Observability" }, responsibility = "Set up reliable environments, deployment automation, and operational visibility.", reason_for_headcount = "The cloud/container stack needs clear ownership for deployments and runtime reliability." });
        var totalHeadcount = team.Sum(role => (int)role.GetType().GetProperty("headcount")!.GetValue(role)!);

        var plan = new
        {
            project_summary = new
            {
                company = companyName,
                complexity_level = daysRemaining < 60 ? "High" : "Medium",
                estimated_effort_person_months = totalHeadcount * Math.Max(1, (int)Math.Ceiling(daysRemaining / 30.0)),
                feasibility = daysRemaining < 30 ? "At Risk" : daysRemaining < 90 ? "Tight" : "Feasible",
                feasibility_reason = $"This baseline is based on the submitted project description and a {daysRemaining}-day delivery window. Validate scope, dependencies, and milestones with the delivery team."
            },
            team,
            total_headcount = totalHeadcount,
            warnings = new[]
            {
                $"AI planning was unavailable; this conservative baseline uses the supplied {companyType} context and requested stack."
            },
            recommendations = new[]
            {
                "Confirm deliverables, dependencies, and milestone acceptance criteria before hiring.",
                "Review the supplied stack against the team's existing expertise and operational constraints before changing technologies."
            },
            stack_alternatives = Array.Empty<object>()
        };

        return JsonSerializer.Serialize(plan);
    }

    private static string TrimToWordLimit(string text, int maxWords)
    {
        var words = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length <= maxWords ? text.Trim() : string.Join(' ', words.Take(maxWords)) + "...";
    }
}
