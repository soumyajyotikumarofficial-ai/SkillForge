using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Net;
using System.Text;
using SkillForge.Data;
using SkillForge.API.Services;
using SkillForge.Services;

var builder = WebApplication.CreateBuilder(args);

// ===== ENFORCE SYSTEM NETWORK BINDING HUB =====
var port = int.Parse(Environment.GetEnvironmentVariable("PORT") ?? "10000");

builder.WebHost.ConfigureKestrel(options =>
{
    options.Listen(IPAddress.Any, port);
});

// ===== REGISTER MVC FRAMEWORK ENGINE BINDINGS =====
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var defaultConnectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(defaultConnectionString))
{
    throw new InvalidOperationException(
        "Database connection is not configured. Set ConnectionStrings__DefaultConnection before starting the API.");
}

builder.Services.AddDbContext<SkillForgeDbContext>(options =>
    options.UseNpgsql(defaultConnectionString)
        .ConfigureWarnings(warnings => warnings.Ignore(
            Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning))
);

builder.Services.AddHttpClient();
builder.Services.AddScoped<AIService>();
builder.Services.AddScoped<ApifyJobService>();
builder.Services.AddScoped<CandidateSeedDataService>();
builder.Services.AddScoped<CompanyCareerSeedDataService>();
builder.Services.AddScoped<ICandidateMatchingService, CandidateMatchingService>();
builder.Services.AddSingleton<LiveJobFetcherService>();
builder.Services.AddHostedService(serviceProvider => serviceProvider.GetRequiredService<LiveJobFetcherService>());

// Email and credential encryption services
builder.Services.AddScoped<IEmailService, GmailSmtpService>();
builder.Services.AddScoped<ICredentialEncryptionService, CredentialEncryptionService>();

// Logging configuration for email operations
builder.Services.AddLogging(config =>
{
    config.AddConsole();
    config.SetMinimumLevel(LogLevel.Information);
});
// ===== RECRUITER PORTAL AI & NOTIFICATION SERVICES (Feature 5) =====
builder.Services.AddScoped<RecruiterAIService>();
builder.Services.AddScoped<ICompanyDescriptionService>(sp => sp.GetRequiredService<RecruiterAIService>());
builder.Services.AddScoped<IProjectTeamPlannerService>(sp => sp.GetRequiredService<RecruiterAIService>());
builder.Services.AddScoped<IRecruiterCandidateMatchingService>(sp => sp.GetRequiredService<RecruiterAIService>());
builder.Services.AddScoped<IEmailNotificationService, EmailNotificationService>();

// ===== AUTHENTICATION MIDDLEWARE SCHEMAS =====
var jwtKey = builder.Configuration["Jwt:Key"];
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "SkillForge";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "SkillForgeUsers";
if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32)
{
    throw new InvalidOperationException(
        "Jwt:Key must contain at least 32 characters. Configure Jwt__Key or Jwt:Key using an environment variable or user secret.");
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero
        };
    });

// ===== CROSS ORIGIN COMPONENT POOL SETUP =====
builder.Services.AddAuthorization();
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins(
                "http://localhost:5173",
                "http://127.0.0.1:5173",
                "http://localhost:5174",
                "http://127.0.0.1:5174",
                "http://localhost:4200",
                "http://localhost:3000",
                "http://localhost:10000")
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

builder.Services.AddLogging(config =>
{
    config.AddConsole();
    config.AddDebug();
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// FIX: Disabled to prevent HTTP 307 redirects from breaking local CORS preflight OPTIONS handshakes
// app.UseHttpsRedirection();

// ===== APPLICATION MIDDLEWARE EXECUTION PIPELINE =====
// 1. Establish the endpoint routing map
app.UseRouting();

// 2. Apply CORS policy directly onto the routing endpoints
app.UseCors("AllowFrontend");

// 3. Authenticate and authorize the context
app.UseAuthentication();
app.UseAuthorization();

// 4. Map the API endpoints to their controllers
app.MapControllers();

// ===== DATABASE SEED & ASSURANCE INITIALIZATION WITH STARTUP SYNC =====
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var db = services.GetRequiredService<SkillForgeDbContext>();
    var logger = services.GetRequiredService<ILogger<Program>>();

    try
    {
        // Apply pending migrations instead of EnsureCreated so schema changes reach the existing db file.
        db.Database.Migrate();
        logger.LogInformation("✅ Database initialized successfully");

        // Seed candidates with rich data
        var seedService = services.GetRequiredService<CandidateSeedDataService>();
        seedService.SeedCandidatesAsync().Wait();
        logger.LogInformation("✅ Candidate seed data completed");

        // Seed company career pages
        var companySeedService = services.GetRequiredService<CompanyCareerSeedDataService>();
        companySeedService.SeedCompanyCareersAsync().Wait();
        logger.LogInformation("✅ Company career pages seeded");
    }
    catch (Exception ex)
    {
        logger.LogCritical(ex, "Database initialization failed. The API cannot start without a working database.");
        throw;
    }
}

app.Run();