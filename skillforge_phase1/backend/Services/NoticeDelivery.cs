using Microsoft.EntityFrameworkCore;
using SkillForge.Data;
using SkillForge.Models;
using static System.Net.WebUtility;

namespace SkillForge.API.Services;

public class NoticeDelivery(IServiceScopeFactory scopes, IConfiguration config, IWebHostEnvironment env,
    ILogger<NoticeDelivery> log) : BackgroundService
{
    public static RecruitmentNotice ForJob(string key,int recipient,CompanyJobRequest job,string status) => new() {
        Id=key, RecipientId=recipient, RecruiterId=job.RecruiterId, Title=status,
        Details=$"{job.RoleTitle} - Job {job.Id}\n{job.JobDescription}\nSkills: {job.RequiredSkills}\nExperience: {job.YearsOfExperience} years\n{job.Locations} - {job.EmploymentType}"
    };

    string Render(RecruitmentNotice n)
    {
        var owner=n.Id.StartsWith("apply/");
        var link=Uri.TryCreate(config["PublicOrigin"],UriKind.Absolute,out var origin) && origin.Scheme=="https"
            ? $"<a href='{HtmlEncode(origin.GetLeftPart(UriPartial.Authority))}/{(owner?"recruiter":"candidate")}-dashboard.html#hiring'>Open SkillForge</a>" : "";
        var r=n.Recruiter;
        var next=owner?"Review the application in your pipeline.":
            $"Recruiter: {HtmlEncode(r.FullName)} - {HtmlEncode(r.Credential!.Email)}<br>Reply directly to the recruiter to discuss next steps. This is not an employment offer.<br>This communication is sent by SkillForge on behalf of the recruiter.";
        return $"""
            <main style="font:16px/1.6 Arial;color:#163D35;max-width:620px;margin:auto">
            <strong>SkillForge</strong><h2>{HtmlEncode(n.Title)} - {HtmlEncode(r.CompanyName)}</h2>
            <p>{HtmlEncode(n.Details).Replace("\n","<br>")}</p><p>{next}</p>{link}</main>
            """;
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var testing=env.IsEnvironment("Testing");
        var simulate=testing || env.IsEnvironment("ProviderCheck") || config.GetValue<bool>("Demo:Enabled");
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var scope=scopes.CreateScope();
                var db=scope.ServiceProvider.GetRequiredService<SkillForgeDbContext>();
                await using var tx=await db.Database.BeginTransactionAsync(stop);
                var rows=await db.Notices.FromSqlRaw("""
                    SELECT * FROM "Notices" WHERE "State"='Pending' AND "Due"<=now()
                    ORDER BY "Due" LIMIT 1 FOR UPDATE SKIP LOCKED
                    """).ToListAsync(stop);
                if (rows.FirstOrDefault() is {} n)
                {
                    await db.Entry(n).Reference(x=>x.Recipient).LoadAsync(stop);
                    await db.Entry(n).Reference(x=>x.Recruiter).Query().Include(r=>r.Credential).LoadAsync(stop);
                    n.Attempts++;
                    if (!n.Recipient.EmailVerified || n.Recruiter.Verification!="Verified" || n.Recruiter.Credential?.EmailVerified!=true)
                        n.State="Blocked";
                    else
                    {
                        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop);
                        timeout.CancelAfter(TimeSpan.FromSeconds(25));
                        var html=Render(n);
                        var ok=simulate ? !testing || n.Attempts>1 :
                            await scope.ServiceProvider.GetRequiredService<IEmailNotificationService>()
                                .Deliver(n.Recipient.Email,n.Title,html,timeout.Token,n.Recruiter.ApprovedLogo);
                        n.State=ok?(simulate?"Simulated":"Sent"):n.Attempts>=6?"Failed":"Pending";
                        n.Due=DateTime.UtcNow.AddSeconds(testing?1:30*Math.Pow(3,n.Attempts-1));
                    }
                    await db.SaveChangesAsync(stop);
                    await tx.CommitAsync(stop);
                    continue;
                }
            }
            catch(Exception) when (!stop.IsCancellationRequested) { log.LogWarning("Notification queue unavailable."); }
            await Task.Delay(testing?500:5000,stop);
        }
    }
}
