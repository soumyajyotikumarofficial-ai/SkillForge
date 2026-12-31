using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using SkillForge.Data;
using SkillForge.Models;

namespace SkillForge.Controllers;

[ApiController, Authorize, Route("api/account")]
public class AccountController(SkillForgeDbContext db, IConfiguration config, IWebHostEnvironment environment) : ControllerBase
{
    int Id => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    IQueryable<AccountCredential> Accounts => db.AccountCredentials.Include(a => a.RecruiterProfile).Include(a => a.CandidateProfile);
    static string Digest(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    static bool Email(string address) => MailAddress.TryCreate(address, out var m) && m.Address == address && m.Host.Contains('.');
    bool Reviewer(AccountCredential a) => a.EmailVerified && config.GetSection("Reviewers").Get<int[]>()?.Contains(a.Id) == true;

    [HttpGet("notifications")]
    public async Task<IActionResult> Notifications() => Ok(await db.Notices.Where(n=>n.RecipientId==Id)
        .OrderByDescending(n=>n.Created).Take(20).Select(n=>new {n.Title,n.State,n.Created}).ToListAsync());

    [HttpGet]
    public async Task<IActionResult> Me()
    {
        var a = await Accounts.SingleAsync(x => x.Id == Id);
        var r = a.RecruiterProfile;
        return Ok(new { a.Email, a.EmailVerified, linked = a.GoogleSubject != null, reviewer = Reviewer(a),
            candidateId = a.CandidateProfile?.CandidateId, recruiterId = r?.Id, fullName = r?.FullName,
            company = r?.CompanyName, designation = r?.Designation, website = r?.Website,
            contact=r?.Contact,hiringPreferences=r?.HiringPreferences,corporateEmail = r?.CorporateEmail, verification = r?.Verification,
            discoverable = a.CandidateProfile?.Discoverable, onboarded = a.CandidateProfile?.ActiveResumeId != null });
    }

    [Authorize(Roles = "Candidate"), HttpPut("discovery")]
    public async Task<IActionResult> Discover([FromQuery] bool enabled)
    {
        var a = await Accounts.SingleAsync(x => x.Id == Id);
        if (a.CandidateProfile == null || (enabled && (!a.EmailVerified || a.CandidateProfile.ActiveResumeId == null))) return BadRequest();
        if (enabled) a.CandidateProfile.Email = a.Email;
        a.CandidateProfile.Discoverable = enabled;
        await db.SaveChangesAsync();
        return Ok();
    }

    public record Profile(string FullName, string Company, string Designation, string? Website, string? CorporateEmail, string? Contact, string? HiringPreferences);
    [HttpPut("recruiter")]
    public async Task<IActionResult> ProfileUpdate(Profile input)
    {
        var a = await Accounts.SingleAsync(x => x.Id == Id);
        var mail = (input.CorporateEmail ?? "").Trim().ToLowerInvariant();
        var site = input.Website?.Trim() ?? "";
        if (site.Length > 0) {
            if (!Uri.TryCreate(site, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.UserInfo.Length != 0)
                return BadRequest(new {error="Use an HTTPS company website."});
            site = uri.GetLeftPart(UriPartial.Authority);
        }
        if (!a.EmailVerified || mail.Length > 0 && !Email(mail) ||
            new[]{input.FullName,input.Company,input.Designation}.Any(string.IsNullOrWhiteSpace) ||
            new[]{input.FullName,input.Company,input.Designation,mail,site,input.Contact,input.HiringPreferences}.Any(x=>x?.Length>500))
            return BadRequest(new {error="Verify account email and check your profile details."});
        if (a.RecruiterProfile is { } prior && await db.CompanyJobRequests.AnyAsync(j => j.RecruiterId == prior.Id && j.State != "Draft") &&
            (prior.CompanyName != input.Company.Trim() || prior.Website != site))
            return BadRequest(new {error="An employer with published job history cannot switch organizations."});
        var r = a.RecruiterProfile ??= new Recruiter { Email = a.Email };
        if (r.CompanyName != input.Company.Trim()) r.ApprovedLogo = null;
        r.FullName = input.FullName.Trim();
        r.CompanyName = input.Company.Trim();
        r.Designation = input.Designation.Trim();
        r.Website = site;
        r.CorporateEmail = mail;
        r.Contact = input.Contact?.Trim();
        r.HiringPreferences = input.HiringPreferences?.Trim();
        r.Verification = "Review:" + Guid.NewGuid().ToString("N");
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Challenges.Where(c => c.CredentialId == Id && c.Purpose == "corporate").ExecuteDeleteAsync();
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok();
    }

    [HttpPut("logo"), Authorize(Policy="Verified"), RequestSizeLimit(150000)]
    public async Task<IActionResult> Logo(IFormFile file)
    {
        if (file.Length is < 57 or > 131072 || file.ContentType!="image/png") return BadRequest();
        using var stream=new MemoryStream();
        await file.CopyToAsync(stream);
        var png=stream.ToArray();
        if (!ValidLogo(png)) return BadRequest(new {error="Choose a PNG up to 512 x 512 and 128 KB."});
        var changed=await db.Recruiters.Where(r=>r.CredentialId==Id && r.Verification=="Verified")
            .ExecuteUpdateAsync(u=>u.SetProperty(r=>r.ApprovedLogo,png));
        return changed==1 ? Ok() : Forbid();
    }

    static bool ValidLogo(ReadOnlySpan<byte> png)
    {
        if (!png.StartsWith(new byte[]{137,80,78,71,13,10,26,10}) || !png[12..16].SequenceEqual("IHDR"u8)) return false;
        static int Number(ReadOnlySpan<byte> value) => System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(value);
        if (Number(png[8..])!=13 || Number(png[16..]) is <1 or >512 || Number(png[20..]) is <1 or >512) return false;
        var data=false;
        for (var offset=8; offset<=png.Length-12;)
        {
            var size=Number(png[offset..]);
            if (size<0 || size>png.Length-offset-12) return false;
            var kind=png.Slice(offset+4,4);
            offset+=size+12;
            if (kind.SequenceEqual("IDAT"u8) && size>0) data=true;
            if (kind.SequenceEqual("IEND"u8)) return data && size==0 && offset==png.Length;
        }
        return false;
    }

    [HttpGet("reviews")]
    public async Task<IActionResult> Reviews()
    {
        if (!Reviewer(await db.AccountCredentials.SingleAsync(a => a.Id == Id))) return Forbid();
        return Ok(await db.Recruiters.Where(r => r.CredentialId != Id && r.Verification.StartsWith("Review:"))
            .Select(r => new {r.Id,r.FullName,r.CorporateEmail,r.CompanyName,r.Designation,r.Website,r.Verification}).ToListAsync());
    }

    public record Decision(string Verification, bool Approve);
    [HttpPost("reviews/{id:int}")]
    public async Task<IActionResult> Review(int id, Decision decision)
    {
        if (!Reviewer(await db.AccountCredentials.SingleAsync(a => a.Id == Id))) return Forbid();
        var r = await db.Recruiters.SingleOrDefaultAsync(r => r.Id == id && r.CredentialId != Id);
        if (r == null || !r.Verification.StartsWith("Review:") || r.Verification != decision.Verification) return Conflict();
        r.Verification = decision.Approve ? "Verified" : "Rejected";
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { return Conflict(new { error = "Review changed or work address already verified." }); }
        return Ok();
    }

    [HttpPost("switch/{role}")]
    public async Task<IActionResult> Switch(string role)
    {
        var a = await Accounts.SingleAsync(x => x.Id == Id);
        if (role == "Candidate" && a.CandidateProfile == null)
        {
            if (!a.EmailVerified) return Forbid();
            a.CandidateProfile = new Candidate { Name = a.Username, FullName = a.Username, Email = a.Email };
            await db.SaveChangesAsync();
        }
        return Session(a, role);
    }

    IActionResult Session(AccountCredential a, string role) => Issue(a, role, config);

    internal static IActionResult Issue(AccountCredential a, string role, IConfiguration config)
    {
        if (role is not ("Candidate" or "Recruiter")) return new BadRequestResult();
        var requested = role;
        if (role == "Candidate" && a.CandidateProfile == null) role = "Recruiter";
        if (role == "Recruiter" && a.RecruiterProfile == null) role = "Candidate";
        if (role == "Candidate" && a.CandidateProfile == null) return new ForbidResult();
        var r = role == "Recruiter" ? a.RecruiterProfile : null;
        var claims = new List<Claim> {
            new(ClaimTypes.NameIdentifier,a.Id.ToString()), new(ClaimTypes.Name,a.Username),
            new(ClaimTypes.Email,a.Email), new(ClaimTypes.Role,role), new("sv",a.SessionVersion.ToString())
        };
        if (r != null) claims.Add(new("recruiterId",r.Id.ToString()));
        var jwt = new JwtSecurityToken(config["Jwt:Issuer"] ?? "SkillForge",config["Jwt:Audience"] ?? "SkillForgeUsers",
            claims, expires:DateTime.UtcNow.AddHours(2), signingCredentials:new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Key"]!)),SecurityAlgorithms.HmacSha256));
        return new OkObjectResult(new {success=true,userId=a.Id,recruiterId=r?.Id,fullName=r?.FullName,onboarding=requested!=role?requested:null,token = new JwtSecurityTokenHandler().WriteToken(jwt),role,a.Username,companyName=r?.CompanyName});
    }

    public record RequestMail(string? Email);
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("identity")]
    [AllowAnonymous, HttpPost("send/{purpose}")]
    public async Task<IActionResult> Send(string purpose, RequestMail request)
    {
        if (config.GetValue<bool>("Demo:Enabled")) return StatusCode(503, new {error="Email is disabled in the local demo."});
        if (purpose is not ("personal" or "corporate" or "reset")) return BadRequest();
        AccountCredential? a;
        if (purpose == "reset")
        {
            var address = request.Email?.Trim().ToLowerInvariant();
            a = await Accounts.SingleOrDefaultAsync(x => x.Email.ToLower() == address);
        }
        else
        {
            if (User.Identity?.IsAuthenticated != true) return Unauthorized();
            a = await Accounts.SingleAsync(x => x.Id == Id);
        }
        if (a == null) return Accepted();
        if (purpose == "personal" && a.EmailVerified) return Accepted();
        var recipient = purpose == "corporate" ? a.RecruiterProfile?.CorporateEmail : a.Email;
        if (recipient == null || !Email(recipient) || (purpose == "corporate" && (!a.EmailVerified ||
            a.RecruiterProfile!.Verification == "Verified"))) return BadRequest();
        var now = DateTime.UtcNow;
        var old = db.Challenges.Where(c => c.CredentialId == a.Id && c.Purpose == purpose);
        if (await old.AnyAsync(c => c.Expires > now.AddMinutes(14))) return Accepted();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var entry = new MailChallenge { CredentialId = a.Id, Purpose = purpose, Address = recipient,
            Expires = now.AddMinutes(15), Digest = Digest(token) };
        await using var tx = await db.Database.BeginTransactionAsync();
        await old.ExecuteDeleteAsync();
        db.Challenges.Add(entry);
        await db.SaveChangesAsync();
        if (environment.IsEnvironment("Testing"))
        {
            await tx.CommitAsync();
            await System.IO.File.WriteAllTextAsync(Path.Combine(config["TestOutbox"]!, $"{a.Id}-{purpose}"),token);
            return Accepted();
        }
        var host = config["Smtp:Host"] ?? config["Email:SmtpHost"];
        var from = config["Smtp:From"] ?? config["Email:SenderEmail"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from)) return StatusCode(503);
        using var smtp = new SmtpClient(host,int.Parse(config["Smtp:Port"] ?? config["Email:SmtpPort"] ?? "587")) {
            EnableSsl = true, Credentials = new NetworkCredential(config["Smtp:Username"] ?? from,
                config["Smtp:Password"] ?? config["Email:SenderPassword"]) };
        try { await smtp.SendMailAsync(from,recipient,"SkillForge account verification",
            $"Your {purpose} code expires in 15 minutes. Enter it only in SkillForge.\n{token}"); }
        catch (SmtpException) { return StatusCode(503); }
        await tx.CommitAsync();
        return Accepted();
    }

    public record Confirmation(string Token, string? Password);
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("identity")]
    [AllowAnonymous, HttpPost("confirm/{purpose}")]
    public async Task<IActionResult> Confirm(string purpose, Confirmation input)
    {
        if (purpose != "reset" && User.Identity?.IsAuthenticated != true) return Unauthorized();
        var digest = Digest(input.Token.Trim());
        await using var tx = await db.Database.BeginTransactionAsync();
        var query = db.Challenges.Where(c => c.Digest == digest && c.Purpose == purpose && c.Expires > DateTime.UtcNow);
        var c = await query.SingleOrDefaultAsync();
        if (c == null || (purpose != "reset" && c.CredentialId != Id) || await query.ExecuteDeleteAsync() != 1)
            return BadRequest(new { error = "Invalid or expired code." });
        var a = await Accounts.SingleAsync(x => x.Id == c.CredentialId);
        if (purpose == "corporate" && a.RecruiterProfile?.CorporateEmail == c.Address)
            a.RecruiterProfile!.Verification = "Review:" + Guid.NewGuid().ToString("N");
        else if (purpose == "personal" && a.Email == c.Address) a.EmailVerified = true;
        else if (purpose == "reset" && a.Email == c.Address && input.Password is { Length: >= 10 } &&
                 Encoding.UTF8.GetByteCount(input.Password) <= 72)
        {
            a.PasswordHash = BCrypt.Net.BCrypt.HashPassword(input.Password);
            a.SessionVersion++;
            a.EmailVerified = true;
        }
        else return BadRequest();
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok();
    }

    static readonly ConfigurationManager<OpenIdConnectConfiguration> Google =
        new("https://accounts.google.com/.well-known/openid-configuration",new OpenIdConnectConfigurationRetriever());

    [AllowAnonymous, HttpGet("google")]
    public IActionResult GoogleConfig() => Ok(new { clientId = config.GetValue<bool>("Demo:Enabled") ? null : config["Google:ClientId"] });

    public record GoogleLogin(string Credential, string Role, bool Link);
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("identity")]
    [AllowAnonymous, HttpPost("google")]
    public async Task<IActionResult> GoogleSignIn(GoogleLogin input)
    {
        if (config.GetValue<bool>("Demo:Enabled") || string.IsNullOrWhiteSpace(config["Google:ClientId"])) return StatusCode(503);
        var meta = await Google.GetConfigurationAsync(HttpContext.RequestAborted);
        ClaimsPrincipal principal;
        try
        {
            principal = new JwtSecurityTokenHandler { MapInboundClaims = false }.ValidateToken(input.Credential,
                new TokenValidationParameters { ValidIssuer = "https://accounts.google.com", ValidAudience = config["Google:ClientId"],
                    IssuerSigningKeys = meta.SigningKeys, ValidateIssuerSigningKey = true, ValidateLifetime = true,
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256] }, out _);
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException) { return Unauthorized(); }
        var sub = principal.FindFirstValue("sub");
        var email = principal.FindFirstValue("email")?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(sub) || email == null || !Email(email) ||
            !bool.TryParse(principal.FindFirstValue("email_verified"),out var verified) || !verified) return Unauthorized();
        var a = await Accounts.SingleOrDefaultAsync(x => x.GoogleSubject == sub);
        if (input.Link)
        {
            if (User.Identity?.IsAuthenticated != true || a != null) return Forbid();
            a = await Accounts.SingleAsync(x => x.Id == Id);
            if (a.Email.ToLowerInvariant() != email || a.GoogleSubject != null) return Forbid();
            // Google is authoritative for Gmail. Other addresses still need separate verification.
            if (!a.EmailVerified && !email.EndsWith("@gmail.com", StringComparison.Ordinal)) return Forbid();
            a.EmailVerified = true;
            a.GoogleSubject = sub;
            await db.SaveChangesAsync();
            return Ok();
        }
        if (a == null)
        {
            if (await db.AccountCredentials.AnyAsync(x => x.Email.ToLower() == email))
                return Conflict(new { error = "Sign in with your password and link Google in Account." });
            var name = principal.FindFirstValue("name") ?? email.Split('@')[0];
            a = new AccountCredential { GoogleSubject = sub, Email = email, EmailVerified = true,
                Username = "sf_" + Guid.NewGuid().ToString("N")[..12], PasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N")),
                CandidateProfile = new Candidate { Email=email, Name=name, FullName=name } };
            db.AccountCredentials.Add(a);
            await db.SaveChangesAsync();
        }
        return Session(a,input.Role);
    }
}
