using System;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using BCrypt.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using SkillForge.API.Models;
using SkillForge.Data;
using SkillForge.Models;
using SkillForge.Services;
using User = SkillForge.Models.User;

namespace SkillForge.Controllers;

[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("identity")]
[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly SkillForgeDbContext _dbContext;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthController> _logger;

    public AuthController(SkillForgeDbContext dbContext, IConfiguration configuration, ILogger<AuthController> logger)
    {
        _dbContext = dbContext;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<IActionResult> Register([FromBody] RegisterDto request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new { error = "Name, email, and password are required." });
        }

        if (request.Name.Trim().Length < 3 || request.Password.Length < 10 || Encoding.UTF8.GetByteCount(request.Password) > 72)
        {
            return BadRequest(new { error = "Name must be at least 3 characters and password must be at least 10 characters and at most 72 UTF-8 bytes." });
        }

        if (!string.Equals(request.Role, "Candidate", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { error = "Candidate registration is only allowed through the candidate flow." });
        }

        var normalizedEmail = AccountValidationService.NormalizeEmail(request.Email).ToLowerInvariant();
        var username = AccountValidationService.NormalizeUsername(request.Name);
        var resolvedUsername = string.IsNullOrWhiteSpace(username) ? normalizedEmail.Split('@')[0] : username;

        if (AccountValidationService.IsEmailTaken(_dbContext, normalizedEmail))
        {
            return Conflict(new { error = "An account with this email already exists." });
        }

        if (AccountValidationService.IsUsernameTaken(_dbContext, resolvedUsername))
        {
            return Conflict(new { error = "This username is already taken." });
        }

        var role = "Candidate";
        var finalUsername = string.IsNullOrWhiteSpace(resolvedUsername) ? normalizedEmail.Split('@')[0] : resolvedUsername;

        var candidate = new Candidate
        {
            Name = finalUsername,
            FullName = finalUsername,
            Email = normalizedEmail,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        var credential = new AccountCredential
        {
            Username = finalUsername,
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Role = role,
            CreatedAt = DateTime.UtcNow,
            CandidateProfile = candidate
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

        _logger.LogInformation("Registered new user {Email} with role {Role}", normalizedEmail, role);
        return Ok(new { success = true, userId = credential.Id, username = credential.Username, role = "Candidate", candidateId = candidate.CandidateId });
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public IActionResult Login([FromBody] LoginDto request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new { error = "Email and password are required." });
        }

        // Accept either the account email or the chosen username in the same "Email" field,
        // since the login form only presents a single identifier input.
        var normalizedIdentifier = request.Email.Trim().ToLowerInvariant();
        var credential = _dbContext.AccountCredentials.FirstOrDefault(c =>
            (c.Email.ToLower() == normalizedIdentifier || c.Username.ToLower() == normalizedIdentifier)
            && c.CandidateProfile != null);

        if (credential == null || !BCrypt.Net.BCrypt.Verify(request.Password, credential.PasswordHash))
        {
            return Unauthorized(new { error = "Invalid email/username or password." });
        }

        var token = GenerateJwtToken(credential);
        return Ok(new { success = true, token, userId = credential.Id, username = credential.Username, role = "Candidate" });
    }

    private string GenerateJwtToken(AccountCredential credential)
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
            new Claim(ClaimTypes.NameIdentifier, credential.Id.ToString()),
            new Claim(ClaimTypes.Name, credential.Username),
            new Claim(ClaimTypes.Email, credential.Email),
            new Claim(ClaimTypes.Role, "Candidate")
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
