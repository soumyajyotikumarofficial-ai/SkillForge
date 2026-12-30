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
        if (!System.Net.Mail.MailAddress.TryCreate(normalizedEmail,out var address) ||
            address.Address!=normalizedEmail || !address.Host.Contains('.')) return BadRequest(new {error="Enter a valid email."});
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
        var account = _dbContext.AccountCredentials.Include(a => a.RecruiterProfile)
            .Include(a => a.CandidateProfile).FirstOrDefault(a => normalizedIdentifier.Contains("@")
                ? a.Email.ToLower() == normalizedIdentifier : a.Username.ToLower() == normalizedIdentifier);
        if (account == null || !account.PasswordHash.StartsWith("$2") ||
            !BCrypt.Net.BCrypt.Verify(request.Password, account.PasswordHash))
            return Unauthorized(new { error = "Invalid credentials." });
        return AccountController.Issue(account, "Candidate", _configuration);
    }
}
