using System;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using SkillForge.Data;
using SkillForge.DTOs;
using SkillForge.Models;
using SkillForge.Services;

namespace SkillForge.Controllers;

/// <summary>
/// Feature 4: recruiter authentication, fully separated from the candidate Auth routes/table.
/// </summary>
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("identity")]
[ApiController]
[Route("api/recruiter/auth")]
public class RecruiterAuthController : ControllerBase
{
    private readonly SkillForgeDbContext _dbContext;
    private readonly IConfiguration _configuration;
    private readonly ILogger<RecruiterAuthController> _logger;

    public RecruiterAuthController(SkillForgeDbContext dbContext, IConfiguration configuration, ILogger<RecruiterAuthController> logger)
    {
        _dbContext = dbContext;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<IActionResult> Register([FromBody] RecruiterRegisterDto request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new { error = "Email and password are required." });
        }
        if (string.IsNullOrWhiteSpace(request.FullName) || string.IsNullOrWhiteSpace(request.CompanyName))
        {
            return BadRequest(new { error = "Full name and company name are required." });
        }
        if (request.Password.Length < 10 || Encoding.UTF8.GetByteCount(request.Password) > 72)
        {
            return BadRequest(new { error = "Password must be at least 10 characters and at most 72 UTF-8 bytes." });
        }

        var normalizedEmail = AccountValidationService.NormalizeEmail(request.Email).ToLowerInvariant();
        var username = AccountValidationService.NormalizeUsername(request.FullName);

        if (AccountValidationService.IsEmailTaken(_dbContext, normalizedEmail))
        {
            return Conflict(new { error = "An account with this email already exists." });
        }

        if (AccountValidationService.IsUsernameTaken(_dbContext, username))
        {
            return Conflict(new { error = "This username is already taken." });
        }

        var recruiter = new Recruiter
        {
            FullName = request.FullName.Trim(),
            Email = normalizedEmail,
            CompanyName = request.CompanyName.Trim(),
            Designation = request.Designation?.Trim() ?? "",
            PhoneNumber = request.PhoneNumber?.Trim() ?? "",
            CreatedAt = DateTime.UtcNow
        };

        var credential = new AccountCredential
        {
            Username = username,
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Role = "Recruiter",
            CreatedAt = DateTime.UtcNow,
            RecruiterProfile = recruiter
        };

        _dbContext.AccountCredentials.Add(credential);
        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict(new { error = "An account with this email or username already exists." });
        }

        _logger.LogInformation("Registered new recruiter {Email} for company {Company}", normalizedEmail, recruiter.CompanyName);
        return Ok(new { success = true, recruiterId = recruiter.Id, credentialId = credential.Id, username = credential.Username, role = "Recruiter" });
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public IActionResult Login([FromBody] RecruiterLoginDto request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new { error = "Email and password are required." });
        }

        var normalizedIdentifier = request.Email.Trim().ToLowerInvariant();
        var credential = _dbContext.AccountCredentials.FirstOrDefault(c =>
            (c.Email.ToLower() == normalizedIdentifier || c.Username.ToLower() == normalizedIdentifier)
            && c.RecruiterProfile != null);

        if (credential == null || !BCrypt.Net.BCrypt.Verify(request.Password, credential.PasswordHash))
        {
            return Unauthorized(new { error = "Invalid email or password." });
        }

        var recruiter = _dbContext.Recruiters.FirstOrDefault(r => r.CredentialId == credential.Id);

        if (recruiter == null)
        {
            return Unauthorized(new { error = "Recruiter profile not found. Please sign up again." });
        }

        var token = GenerateJwtToken(recruiter, credential);
        return Ok(new
        {
            success = true,
            token,
            recruiterId = recruiter.Id,
            fullName = recruiter.FullName,
            username = credential.Username,
            role = "Recruiter",
            companyName = recruiter.CompanyName
        });
    }

    private string GenerateJwtToken(Recruiter recruiter, AccountCredential? credential = null)
    {
        var jwtKey = _configuration["Jwt:Key"]
            ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var jwtIssuer = _configuration["Jwt:Issuer"] ?? "SkillForge";
        var jwtAudience = _configuration["Jwt:Audience"] ?? "SkillForgeUsers";

        var securityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim("sv", credential!.SessionVersion.ToString()),
            new Claim(ClaimTypes.NameIdentifier, (credential?.Id ?? recruiter.CredentialId ?? 0).ToString()),
            new Claim(ClaimTypes.Name, recruiter.FullName),
            new Claim(ClaimTypes.Email, recruiter.Email),
            new Claim(ClaimTypes.Role, "Recruiter"),
            new Claim("companyName", recruiter.CompanyName),
            new Claim("credentialId", (credential?.Id ?? recruiter.CredentialId ?? 0).ToString()),
            new Claim("recruiterId", recruiter.Id.ToString())
        };

        var token = new JwtSecurityToken(
            issuer: jwtIssuer,
            audience: jwtAudience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(24),
            signingCredentials: credentials
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
