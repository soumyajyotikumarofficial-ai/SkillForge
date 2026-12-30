using Microsoft.EntityFrameworkCore;
using SkillForge.Data;
using SkillForge.Models;
using System.Text.Json;

namespace SkillForge.API.Services;

public static class DemoData
{
    public static async Task Initialize(SkillForgeDbContext db, string password)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(504,1)");
        if (await db.AccountCredentials.AnyAsync(x => x.Email == "owner@example.invalid")) return;
        if (await db.AccountCredentials.AnyAsync(a => a.Id != 1 || a.Role != "Recruiter"))
            throw new InvalidOperationException("Initialize demo mode with an empty, dedicated database.");
        const string company = "Northstar Labs";
        var recruiter = new Recruiter { FullName="Demo Recruiter", CompanyName=company,
            Email="owner@example.invalid", CorporateEmail="talent@northstar.invalid",
            Website="https://northstar.invalid", Designation="Engineering Lead", Verification="Verified" };
        var applicant = new Candidate {Name="Demo Candidate",FullName="Demo Candidate",Email="applicant@example.invalid"};
        db.AccountCredentials.AddRange(
            new AccountCredential { Username="Demo Recruiter", Email=recruiter.Email, EmailVerified=true,
                Role="Recruiter", RecruiterProfile=recruiter, PasswordHash=BCrypt.Net.BCrypt.HashPassword(password) },
            new AccountCredential { Username="Demo Candidate", Email=applicant.Email, EmailVerified=true,
                Role="Candidate", CandidateProfile=applicant,
                RecruiterProfile=new Recruiter { FullName="Demo Candidate", Email=applicant.Email,
                    CompanyName="Cedar Systems", Designation="Hiring Lead", Verification="Verified" },
                PasswordHash=BCrypt.Net.BCrypt.HashPassword(password) });
        await db.SaveChangesAsync();
        var profiles = new[] {
            ("Alex Rivera","Backend Engineer","C#, .NET, ASP.NET Core, SQL, PostgreSQL, Azure"),
            ("Sam Taylor","Frontend Engineer","React, Angular, JavaScript, TypeScript, CSS"),
            ("Jordan Kim","Platform Engineer","Docker, Kubernetes, AWS, Azure, CI/CD"),
            ("Riley Chen","Mobile Engineer","Swift, Flutter, Android, Kotlin"),
            ("Morgan Lee","Data Engineer","Python, Spark, SQL, Kafka, Airflow"),
            ("Avery Bell","Machine Learning Engineer","Python, PyTorch, Gemini, Model evaluation")
        };
        foreach (var (name,role,skills) in profiles)
        {
            var person=new Candidate { Name=name,FullName=name,PrimaryRole=role,Email=name.Split(' ')[0]+"@example.invalid",
                Discoverable=true,SkillsList=skills,YearsOfExperience="6 years",YearsOfExperienceInt=6,
                PreferredWorkMode="Hybrid",Location="Bengaluru, India",Availability="Immediate" };
            var resume = new CandidateResume { Candidate=person,Slot=1,IsActive=true,FileName="demo.txt",FileExtension=".txt",
                ParsedResumeJson=JsonSerializer.Serialize(new ResumeAnalysisResult {Source="Synthetic demo",
                    Candidate=new CandidateDetails {Name=name,Role=role,YearsOfExperience="6 years"},Skills=person.GetSkillsAsList()}) };
            db.CandidateResumes.Add(resume);
            await db.SaveChangesAsync();
            person.ActiveResumeId=resume.CandidateResumeId;
            if (role is "Backend Engineer" or "Frontend Engineer")
                db.CompanyJobRequests.Add(new CompanyJobRequest {
                    RecruiterId=recruiter.Id, CompanyName=company, RoleTitle=role, State="Published",
                    HiringType="Experienced",MinYears=2,MaxYears=8,YearsOfExperience="2-8",Vacancies=2,
                    RequiredSkills=skills,TechnologyStack=skills,Locations="Bengaluru, Remote",WorkModes="Hybrid",
                    NoticeDays=45,EmploymentType="Full time",Deadline=DateTime.UtcNow.AddDays(45),
                    JobDescription="Synthetic demo vacancy. Build and test a customer reporting portal with the product team."
                });
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}
