using System;
using System.Net;
using System.Net.Mail;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace SkillForge.API.Services;

public class ShortlistEmailModel
{
    public string CandidateEmail { get; set; } = "";
    public string CandidateName { get; set; } = "";
    public string RoleTitle { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string? CompanyLogoUrl { get; set; }
    public string? ProjectDescription { get; set; }
    public DateTime? ProjectDeadline { get; set; }
    public string? TechStack { get; set; }
    public string? WorkModes { get; set; }
    public string? Locations { get; set; }
    public string? Compensation { get; set; }
    public string? RecruiterName { get; set; }
}

/// <summary>Sends the branded "you've been shortlisted" email once a recruiter selects a candidate.</summary>
public interface IEmailNotificationService
{
    Task<bool> Deliver(string address,string title,string html,CancellationToken ct,byte[]? logo=null);
    Task<bool> SendShortlistEmailAsync(ShortlistEmailModel model);
}

/// <summary>
/// SMTP-backed email sender. If SMTP is not configured (no host in appsettings), sending is
/// skipped defensively (logged, not thrown) so the candidate-selection workflow never fails
/// purely because outbound mail credentials are missing in a local/dev environment.
/// </summary>
public class EmailNotificationService : IEmailNotificationService
{
    private readonly IConfiguration _config;
    private readonly ILogger<EmailNotificationService> _logger;

    public EmailNotificationService(IConfiguration config, ILogger<EmailNotificationService> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async Task<bool> SendShortlistEmailAsync(ShortlistEmailModel model)
    {
        if (string.IsNullOrWhiteSpace(model.CandidateEmail))
        {
            _logger.LogWarning("Cannot send shortlist email - candidate has no email on file.");
            return false;
        }

        return await Deliver(model.CandidateEmail,"Shortlisted",BuildHtmlBody(model),CancellationToken.None);
    }

    public async Task<bool> Deliver(string address,string title,string html,CancellationToken ct,byte[]? logo=null)
    {
        if (_config.GetValue<bool>("Demo:Enabled") || Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Testing") return false;
        var host = (_config["Smtp:Host"] ?? _config["Email:SmtpHost"]);
        var fromAddress = (_config["Smtp:From"] ?? _config["Email:SenderEmail"]);

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(fromAddress))
        {
            return false;
        }

        try
        {
            var port = int.TryParse((_config["Smtp:Port"] ?? _config["Email:SmtpPort"]), out var parsedPort) ? parsedPort : 587;
            var enableSsl = !bool.TryParse(_config["Smtp:EnableSsl"], out var ssl) || ssl;
            var username = (_config["Smtp:Username"] ?? _config["Email:SenderEmail"]);
            var password = (_config["Smtp:Password"] ?? _config["Email:SenderPassword"]);

            using var client = new SmtpClient(host, port) { EnableSsl = enableSsl };
            if (!string.IsNullOrWhiteSpace(username))
            {
                client.Credentials = new NetworkCredential(username, password);
            }

            using var message = new MailMessage
            {
                From = new MailAddress(fromAddress, "SkillForge"),
                Subject = "SkillForge - " + title,
                Body = html,
                IsBodyHtml = true
            };
            if (logo != null)
            {
                var view=AlternateView.CreateAlternateViewFromString("<img width='96' alt='Company logo' src='cid:companyLogo'>"+html,
                    System.Text.Encoding.UTF8,"text/html");
                view.LinkedResources.Add(new LinkedResource(new MemoryStream(logo),"image/png"){ContentId="companyLogo"});
                message.AlternateViews.Add(view);
            }
            message.To.Add(new MailAddress(address));
            await client.SendMailAsync(message,ct);
            return true;
        }
        catch (Exception)
        {
            _logger.LogWarning("Notification delivery failed.");
            return false;
        }
    }

    private static string BuildHtmlBody(ShortlistEmailModel model)
    {
        var company = WebUtility.HtmlEncode(model.CompanyName);
        var role = WebUtility.HtmlEncode(model.RoleTitle);
        var candidateName = WebUtility.HtmlEncode(model.CandidateName);
        var logoHtml = string.IsNullOrWhiteSpace(model.CompanyLogoUrl)
    ? ""
                : $"<img src=\"{WebUtility.HtmlEncode(model.CompanyLogoUrl)}\" alt=\"{company} logo\" style=\"max-height:56px;margin-bottom:16px;\" />";
        var projectSection = string.IsNullOrWhiteSpace(model.ProjectDescription) ? "" : $"<p><strong>Project:</strong> {WebUtility.HtmlEncode(model.ProjectDescription)}</p>";
        var timelineSection = model.ProjectDeadline.HasValue ? $"<p><strong>Target timeline:</strong> Delivery by {model.ProjectDeadline:MMMM d, yyyy}</p>" : "";
        var stackSection = string.IsNullOrWhiteSpace(model.TechStack) ? "" : $"<p><strong>Technology stack:</strong> {WebUtility.HtmlEncode(model.TechStack)}</p>";
        var locationSection = string.IsNullOrWhiteSpace(model.Locations) ? "" : $"<p><strong>Location:</strong> {WebUtility.HtmlEncode(model.Locations)}</p>";
        var modeSection = string.IsNullOrWhiteSpace(model.WorkModes) ? "" : $"<p><strong>Work mode:</strong> {WebUtility.HtmlEncode(model.WorkModes)}</p>";
        var compensationSection = string.IsNullOrWhiteSpace(model.Compensation) ? "" : $"<p><strong>Compensation:</strong> {WebUtility.HtmlEncode(model.Compensation)}</p>";
        var recruiter = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(model.RecruiterName) ? "The hiring team" : model.RecruiterName);

        return $@"
<div style=""font-family:Segoe UI, Arial, sans-serif; max-width:600px; margin:0 auto; border:1px solid #e5e7eb; border-radius:8px; overflow:hidden;"">
  <div style=""background:#0f172a; padding:24px; text-align:center;"">
    {logoHtml}
        <h1 style=""color:#ffffff; font-size:20px; margin:0;"">{company}</h1>
  </div>
  <div style=""padding:32px; color:#1f2937;"">
        <p style=""font-size:16px;"">Dear {candidateName},</p>
    <p style=""font-size:16px; line-height:1.6;"">
            We would like to invite you to discuss a project-based opportunity for the role of
            <strong>{role}</strong> with <strong>{company}</strong>. Your experience appears relevant to the work described below.
    </p>
        <div style=""background:#f8fafc; padding:16px 20px; border:1px solid #e5e7eb; border-radius:6px; line-height:1.6;"">
            {projectSection}{timelineSection}{stackSection}{locationSection}{modeSection}{compensationSection}
        </div>
    <p style=""font-size:16px; line-height:1.6;"">
            Please reply to this message if you are interested and available. The hiring team will share the next steps and answer any questions about the engagement.
    </p>
        <p style=""font-size:16px; margin-top:32px;"">Best regards,<br/>{recruiter}<br/>{company} Hiring Team</p>
  </div>
  <div style=""background:#f8fafc; padding:16px; text-align:center; font-size:12px; color:#94a3b8;"">
        Sent via SkillForge on behalf of {company}
  </div>
</div>";
    }
}
