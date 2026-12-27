using System.Text.Json;
using System.Text.RegularExpressions;

namespace SkillForge.API.Services;

public sealed record StaffingRole(string Role, int Headcount, string Seniority, int MinimumYearsExperience,
    int PreferredYearsExperience, string[] RequiredSkills, string[] NiceToHaveSkills,
    string Responsibility, string ReasonForHeadcount, string Priority);
public sealed record StackOption(string CurrentTechnology, string SuggestedAlternative, string Reason, string TradeOff);
public sealed record DeliveryEstimate(string ComplexityLevel, decimal EstimatedEffortPersonMonths,
    string Feasibility, string FeasibilityReason);

public sealed record StaffingPlan(DeliveryEstimate ProjectSummary, StaffingRole[] Team, int TotalHeadcount,
    string[] Warnings, string[] Recommendations, StackOption[] StackAlternatives,
    string[] Milestones, string[] Assumptions, string Source = "Gemini")
{
    static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    public string Encode() => JsonSerializer.Serialize(this, Options);
    static bool Text(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 1500;
    static bool Lines(string[]? values) => values is { Length: > 0 and <= 50 } && values.All(Text);

    public static StaffingPlan? Read(string? json, string source)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 120000) return null;
        try
        {
            var p = JsonSerializer.Deserialize<StaffingPlan>(json, Options);
            if (p?.Team is not { Length: >= 1 and <= 40 } || p.ProjectSummary is not { } summary ||
                !Text(summary.ComplexityLevel) || !Text(summary.Feasibility) || !Text(summary.FeasibilityReason) ||
                summary.EstimatedEffortPersonMonths is <= 0 or > 100000 ||
                !Lines(p.Warnings) || !Lines(p.Recommendations) || !Lines(p.Milestones) || !Lines(p.Assumptions) ||
                p.StackAlternatives == null || p.StackAlternatives.Any(a => a == null || !Text(a.CurrentTechnology) ||
                   !Text(a.SuggestedAlternative) || !Text(a.Reason) || !Text(a.TradeOff))) return null;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in p.Team)
            {
                if (r == null || !Text(r.Role) || r.Role.Length > 100 || !names.Add(r.Role.Trim()) ||
                    r.Headcount is < 1 or > 100 || r.MinimumYearsExperience is < 0 or > 50 ||
                    r.PreferredYearsExperience < r.MinimumYearsExperience || r.PreferredYearsExperience > 60 ||
                    !Lines(r.RequiredSkills) || r.NiceToHaveSkills == null || !r.NiceToHaveSkills.All(Text) ||
                    !Text(r.Priority) || !Text(r.Seniority) || !Text(r.Responsibility) || !Text(r.ReasonForHeadcount)) return null;
            }
            if (p.TotalHeadcount != p.Team.Sum(r => r.Headcount) || p.TotalHeadcount > 500) return null;
            return p with { Source = source };
        }
        catch (JsonException) { return null; }
    }

    public StaffingPlan Resize(StaffingRole[] roles, DateTime deadline)
    {
        var seats = roles.Sum(r => r.Headcount);
        var capacity = Math.Round(seats * (decimal)(deadline - DateTime.UtcNow).TotalDays / 30m,1);
        var effort = ProjectSummary.EstimatedEffortPersonMonths;
        var estimate = ProjectSummary with {
            Feasibility = capacity < effort ? "At risk" : capacity < effort * 1.2m ? "Tight" : "Feasible",
            FeasibilityReason = $"Up to {capacity} person-months remain against {effort} estimated. Allow time for recruiting and onboarding."
        };
        return this with { Team = roles, TotalHeadcount = seats, ProjectSummary = estimate, Source = "Recruiter revision" };
    }

    public static StaffingPlan Estimate(string scope, string technologies, DateTime deadline, string sector)
    {
        var stack = technologies.Split([',',';','|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var text = (scope + " " + sector).ToLowerInvariant();
        var months = Math.Max(0.5, (deadline - DateTime.UtcNow).TotalDays / 30);
        var streams = new List<(string Role, string[] Skills, string Work)>();
        var remaining = stack.ToList();
        void Stream(string role, string pattern, string signal, string baseline, string work)
        {
            var skills = remaining.Where(s => Regex.IsMatch(s,pattern,RegexOptions.IgnoreCase)).ToArray();
            if (skills.Length == 0 && !Regex.IsMatch(text,signal)) return;
            remaining.RemoveAll(s => skills.Contains(s));
            streams.Add((role, skills.Length > 0 ? skills : [baseline],work));
        }
        Stream("Mobile Engineer","android|swift|kotlin|flutter|react native|ios","mobile|android|ios app","Mobile development","Ship device workflows and verify offline and release behavior.");
        Stream("Frontend Engineer","react|angular|vue|svelte|typescript|html|css|next.js","dashboard|web app|user interface","Web development","Implement accessible screens and integrate the user flows.");
        Stream("Machine Learning Engineer","pytorch|tensorflow|gemini|openai|scikit|hugging","\\b(ai|ml|llm|rag)\\b|prediction|machine learning","Model evaluation","Build inference and evaluation pipelines with input safeguards.");
        Stream("Data Engineer","spark|kafka|snowflake|airflow|dbt","data pipeline|warehouse|streaming|analytics","Data modeling","Implement ingestion and data quality checks.");
        Stream("Platform Engineer","azure|aws|gcp|kubernetes|docker|terraform","cloud|deployment|high availability","CI/CD","Automate environments, observability and release recovery.");
        Stream("Security Engineer","oauth|oidc|iam","hipaa|pci|gdpr|security audit|compliance review","Threat modeling","Map access controls to requirements and collect audit evidence.");
        Stream("Test Automation Engineer","playwright|selenium|cypress","regression|test automation|quality assurance","Test automation","Automate acceptance tests and validate release criteria.");
        if (remaining.Count > 0 || streams.Count == 0 || Regex.IsMatch(text,@"\bapi\b|backend|integration"))
            streams.Insert(0,("Backend Engineer",remaining.Count > 0 ? remaining.ToArray() : ["API design"],
                "Build service contracts, data persistence and integration tests."));
        var complex = Regex.IsMatch(text,"enterprise|multi.region|million|regulated|high.volume|real.time");
        var factor = complex ? 1.7m : Regex.IsMatch(text,"prototype|proof of concept|mvp") ? 0.65m : 1m;
        decimal effort = 0;
        var roles = streams.Select((s,i) =>
        {
            var work = Math.Round((2m + s.Skills.Length * 0.8m + Math.Min(3m,scope.Length / 500m)) * factor,1);
            effort += work;
            var count = Math.Clamp((int)Math.Ceiling((double)work / months),1,10);
            var senior = complex || months < 3 || s.Role.Contains("Security");
            return new StaffingRole(s.Role,count,senior ? "Senior" : "Mid",senior ? 5 : 2,senior ? 7 : 4,
                s.Skills,[],s.Work,$"{work} person-months of estimated work across {months:F1} months.",
                i == 0 || senior ? "Start first" : "After scope review");
        }).ToArray();
        var alternatives = new List<StackOption>();
        foreach (var tech in stack)
        {
            if (Regex.IsMatch(tech,"kubernetes|k8s",RegexOptions.IgnoreCase))
                alternatives.Add(new(tech,"Managed container service","Reduce cluster maintenance for small teams.","Less control over networking and scheduling."));
            if (Regex.IsMatch(tech,"mongo|mysql|sqlite",RegexOptions.IgnoreCase))
                alternatives.Add(new(tech,"PostgreSQL","Support relational reporting and transactional workflows.","Migration and schema validation add work."));
            if (Regex.IsMatch(tech,"react|angular|vue",RegexOptions.IgnoreCase))
                alternatives.Add(new(tech,"Server-rendered pages for public content","Reduce browser startup work and improve indexing.","Adds server rendering and cache management."));
        }
        if (alternatives.Count == 0)
            alternatives.Add(new(stack.FirstOrDefault() ?? "Current stack","Managed hosting for the selected runtime",
                "Reduce patching and deployment effort.","Check runtime support, cost and provider portability."));
        var plan = new StaffingPlan(new(complex ? "High" : "Medium",effort,"Pending","Pending"),roles,roles.Sum(r=>r.Headcount),
            ["Hiring lead time and external dependencies can delay delivery."],
            ["Validate workload and existing team coverage before opening vacancies."],alternatives.ToArray(),
            ["First 20%: confirm scope and architecture.","By 70%: integrate core deliverables.","Final 30%: acceptance, hardening and rollout."],
            ["People are available full time. Existing team capacity and budget require manual reconciliation."]);
        return plan.Resize(roles,deadline) with {Source = "Local estimate"};
    }
}
