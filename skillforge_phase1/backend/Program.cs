using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Net;
using System.Text;
using SkillForge.Data;
using SkillForge.API.Services;
using SkillForge.Services;

var builder = WebApplication.CreateBuilder(args);

// Neon supplies PostgreSQL URLs. Preserve explicit Npgsql settings for local and test runs.
var configuredDb = builder.Configuration.GetConnectionString("DefaultConnection");
var dbUrl = builder.Configuration["DATABASE_URL"] ?? configuredDb;
if (Uri.TryCreate(dbUrl, UriKind.Absolute, out var uri) && uri.Scheme is "postgres" or "postgresql")
{
    var credentials = uri.UserInfo.Split(':', 2);
    if (credentials.Length != 2 || uri.AbsolutePath.Length < 2 || string.IsNullOrEmpty(uri.Host))
        throw new InvalidOperationException("Incomplete PostgreSQL URL.");
    var dbOptions = new Npgsql.NpgsqlConnectionStringBuilder
    {
        Host = uri.Host, Port = uri.Port > 0 ? uri.Port : 5432,
        Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
        Username = Uri.UnescapeDataString(credentials[0]),
        Password = Uri.UnescapeDataString(credentials[1]),
        SslMode = Npgsql.SslMode.VerifyFull
    };
    if (Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query)["channel_binding"] == "require")
        dbOptions["Channel Binding"] = "Require";
    builder.Configuration["ConnectionStrings:DefaultConnection"] = dbOptions.ConnectionString;
}


// Accept the root .env names used by run-backend.ps1 as well as ASP.NET nested keys.
foreach (var (key, alias) in new (string, string)[] {
    ("Jwt:Key","JWT_KEY"), ("Gemini:ApiKey","GEMINI_API_KEY"), ("Gemini:Endpoint","GEMINI_ENDPOINT"),
    ("Apify:ApiToken","APIFY_API_TOKEN"), ("Google:ClientId","GOOGLE_CLIENT_ID"),
    ("Email:SenderEmail","EMAIL_SENDER"), ("Email:SenderPassword","EMAIL_PASSWORD"),
    ("Smtp:Host","SMTP_HOST"), ("Smtp:From","SMTP_FROM"), ("Smtp:Username","SMTP_USERNAME"),
    ("Smtp:Password","SMTP_PASSWORD"), ("Smtp:Port","SMTP_PORT")
})
{
    if (string.IsNullOrWhiteSpace(builder.Configuration[key]) && !string.IsNullOrWhiteSpace(builder.Configuration[alias]))
        builder.Configuration[key] = builder.Configuration[alias];
}
var demo = builder.Configuration.GetValue<bool>("Demo:Enabled");
var providerCheck = builder.Environment.IsEnvironment("ProviderCheck");
var isolated = providerCheck || builder.Environment.IsEnvironment("Testing");
if (providerCheck)
{
    var db = new Npgsql.NpgsqlConnectionStringBuilder(builder.Configuration.GetConnectionString("DefaultConnection"));
    if (db.Host != "127.0.0.1" || db.Database?.StartsWith("sf_test_", StringComparison.Ordinal) != true)
        throw new InvalidOperationException("Provider checks require an isolated local test database.");
}
if (demo)
{
    var connection = new Npgsql.NpgsqlConnectionStringBuilder(builder.Configuration.GetConnectionString("DefaultConnection"));
    if (!builder.Environment.IsDevelopment() || connection.Database != "skillforge_demo" ||
        connection.Host is not ("localhost" or "127.0.0.1") || builder.Configuration["Demo:Password"] is not { Length: >= 12 })
        throw new InvalidOperationException("Demo requires Development, a local skillforge_demo database and a private Demo__Password of 12 or more characters.");
}

// ===== ENFORCE SYSTEM NETWORK BINDING HUB =====
var port = int.Parse(Environment.GetEnvironmentVariable("PORT") ?? "10000");

builder.WebHost.ConfigureKestrel(options =>
{
    options.Listen(demo || isolated ? IPAddress.Loopback : IPAddress.Any, port);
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
);

builder.Services.AddHttpClient();
builder.Services.AddScoped<AIService>();
builder.Services.AddScoped<ApifyJobService>();
builder.Services.AddScoped<CandidateSeedDataService>();
builder.Services.AddScoped<CompanyCareerSeedDataService>();
builder.Services.AddScoped<ICandidateMatchingService, CandidateMatchingService>();
builder.Services.AddSingleton<LiveJobFetcherService>();
if (!demo && !isolated) builder.Services.AddHostedService(serviceProvider => serviceProvider.GetRequiredService<LiveJobFetcherService>());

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
builder.Services.AddHostedService<NoticeDelivery>();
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
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async ctx =>
            {
                var user = ctx.Principal!;
                var db = ctx.HttpContext.RequestServices.GetRequiredService<SkillForgeDbContext>();
                var candidate=user.IsInRole("Candidate");
                var recruiter=user.IsInRole("Recruiter");
                int.TryParse(user.FindFirst("recruiterId")?.Value,out var profileId);
                if (!int.TryParse(user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ||
                    !int.TryParse(user.FindFirst("sv")?.Value, out var version) ||
                    !await db.AccountCredentials.AnyAsync(a => a.Id == id && a.SessionVersion == version &&
                        ((candidate && a.CandidateProfile != null) ||
                         (recruiter && a.RecruiterProfile != null && a.RecruiterProfile.Id==profileId))))
                    ctx.Fail("Session expired.");
            }
        };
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
builder.Services.AddAuthorization(options => options.AddPolicy("Verified", policy =>
    policy.RequireRole("Recruiter").RequireAssertion(async ctx =>
    {
        if (ctx.Resource is not HttpContext http ||
            !int.TryParse(ctx.User.FindFirst("recruiterId")?.Value, out var recruiter) ||
            !int.TryParse(ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id))
            return false;
        return await http.RequestServices.GetRequiredService<SkillForgeDbContext>().Recruiters
            .AnyAsync(r => r.Id == recruiter && r.CredentialId == id &&
                r.Verification == "Verified" && r.Credential!.EmailVerified);
    })));
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins(
                "https://skillforge-frontend-vwom.onrender.com",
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

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("identity", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 40, Window = TimeSpan.FromMinutes(1)
            }));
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
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// 4. Map the API endpoints to their controllers
app.MapControllers();
app.MapGet("/api/mode", () => new { demo, liveResumeAnalysis = demo && app.Configuration.GetValue<bool>("Demo:LiveResumeAnalysis") });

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

        if (!isolated)
        {
            if (demo) await DemoData.Initialize(db,app.Configuration["Demo:Password"]!);
            var companySeedService = services.GetRequiredService<CompanyCareerSeedDataService>();
            await companySeedService.SeedCompanyCareersAsync();
        }
    }
    catch (Exception ex)
    {
        logger.LogCritical(ex, "Database initialization failed. The API cannot start without a working database.");
        throw;
    }
}

app.MapGet("/api/health/ready", async (SkillForgeDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok() : Results.StatusCode(503));

app.Run();