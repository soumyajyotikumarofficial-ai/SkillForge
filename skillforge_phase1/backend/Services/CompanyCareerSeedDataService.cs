using SkillForge.Data;
using SkillForge.Models;
using Microsoft.EntityFrameworkCore;

namespace SkillForge.API.Services;

/// <summary>
/// Seeds company career pages registry with 30+ major tech companies.
/// Idempotent - safe to run multiple times.
/// </summary>
public class CompanyCareerSeedDataService
{
    private readonly SkillForgeDbContext _context;
    private readonly ILogger<CompanyCareerSeedDataService> _logger;

    public CompanyCareerSeedDataService(SkillForgeDbContext context, ILogger<CompanyCareerSeedDataService> logger)
    {
        _context = context;
        _logger = logger;
    }

    /// <summary>
    /// Seeds the company careers registry with 30+ companies.
    /// Idempotent: Only inserts companies that don't already exist.
    /// </summary>
    public async Task SeedCompanyCareersAsync()
    {
        try
        {
            var existingCompanies = await _context.CompanyCareers.ToListAsync();
            var existingNames = existingCompanies.Select(company => company.CompanyName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var companiesToInsert = new List<CompanyCareer>();
            var careersUpdated = false;

            var officialCareersUrls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Google"] = "https://careers.google.com/",
                ["Microsoft"] = "https://careers.microsoft.com/",
                ["Amazon"] = "https://www.amazon.jobs/",
                ["Meta"] = "https://www.metacareers.com/",
                ["Apple"] = "https://jobs.apple.com/",
                ["Netflix"] = "https://jobs.netflix.com/",
                ["Razorpay"] = "https://razorpay.com/jobs/",
                ["Zepto"] = "https://www.zeptonow.com/careers",
                ["Swiggy"] = "https://careers.swiggy.com/",
                ["Zomato"] = "https://www.zomato.com/careers",
                ["Flipkart"] = "https://www.flipkartcareers.com/",
                ["PhonePe"] = "https://www.phonepe.com/careers/",
                ["CRED"] = "https://careers.cred.club/",
                ["Meesho"] = "https://www.meesho.io/jobs",
                ["Freshworks"] = "https://careers.freshworks.com/",
                ["Zoho"] = "https://www.zoho.com/careers/",
                ["Infosys"] = "https://career.infosys.com/",
                ["Wipro"] = "https://careers.wipro.com/",
                ["TCS"] = "https://www.tcs.com/careers",
                ["HCL"] = "https://www.hcltech.com/careers",
                ["Paytm"] = "https://jobs.paytm.com/",
                ["Groww"] = "https://groww.in/careers",
                ["Nykaa"] = "https://www.nykaa.com/careers",
                ["Byju's"] = "https://byjus.com/careers/",
                ["Ola"] = "https://www.olacabs.com/careers",
                ["Rapido"] = "https://www.rapido.bike/careers",
                ["Dunzo"] = "https://www.dunzo.com/careers",
                ["Postman"] = "https://www.postman.com/company/careers/",
                ["BrowserStack"] = "https://www.browserstack.com/careers",
                ["Chargebee"] = "https://www.chargebee.com/careers/",
                ["Stripe"] = "https://stripe.com/jobs",
                ["GitHub"] = "https://github.careers/",
                ["Figma"] = "https://www.figma.com/careers/"
            };

            var companies = new List<(string name, string domain, string industry, string hq, bool scrapeSupported)>
            {
                // Global Tech Giants
                ("Google", "google.com", "Technology", "Mountain View, USA", true),
                ("Microsoft", "microsoft.com", "Technology", "Redmond, USA", true),
                ("Amazon", "amazon.com", "E-commerce & Cloud", "Seattle, USA", true),
                ("Meta", "meta.com", "Technology", "Menlo Park, USA", true),
                ("Apple", "apple.com", "Technology", "Cupertino, USA", true),
                ("Netflix", "netflix.com", "Entertainment", "Los Gatos, USA", true),

                // Indian Tech Giants
                ("Razorpay", "razorpay.com", "Fintech", "Bangalore, India", true),
                ("Zepto", "zepto.com", "E-commerce", "Bangalore, India", true),
                ("Swiggy", "swiggy.com", "Food Delivery", "Bangalore, India", true),
                ("Zomato", "zomato.com", "Food Delivery", "Bangalore, India", true),
                ("Flipkart", "flipkart.com", "E-commerce", "Bangalore, India", true),
                ("PhonePe", "phonepe.com", "Fintech", "Bangalore, India", true),
                ("CRED", "cred.club", "Fintech", "Bangalore, India", true),
                ("Meesho", "meesho.com", "E-commerce", "Bangalore, India", false),
                ("Freshworks", "freshworks.com", "SaaS", "Chennai, India", true),
                ("Zoho", "zoho.com", "SaaS", "Chennai, India", true),

                // Enterprise Software
                ("Infosys", "infosys.com", "IT Services", "Bangalore, India", false),
                ("Wipro", "wipro.com", "IT Services", "Bangalore, India", false),
                ("TCS", "tcs.com", "IT Services", "Mumbai, India", false),
                ("HCL", "hcl.com", "IT Services", "Noida, India", false),

                // Fintech & Payments
                ("Paytm", "paytm.com", "Fintech", "Bangalore, India", true),
                ("Groww", "groww.in", "Fintech", "Bangalore, India", true),

                // E-commerce & Marketplace
                ("Nykaa", "nykaa.com", "E-commerce", "Mumbai, India", false),
                ("Byju's", "byjus.com", "EdTech", "Bangalore, India", false),

                // Transportation & Delivery
                ("Ola", "olacabs.com", "Transportation", "Bangalore, India", false),
                ("Rapido", "rapido.bike", "Transportation", "Bangalore, India", false),
                ("Dunzo", "dunzo.com", "Delivery", "Bangalore, India", false),

                // Developer Tools & APIs
                ("Postman", "postman.com", "Developer Tools", "San Francisco, USA", true),
                ("BrowserStack", "browserstack.com", "Testing", "Bangalore, India", true),
                ("Chargebee", "chargebee.com", "SaaS", "Bangalore, India", true),

                // Additional Global Tech
                ("Stripe", "stripe.com", "Fintech", "San Francisco, USA", true),
                ("GitHub", "github.com", "Developer Tools", "San Francisco, USA", true),
                ("Figma", "figma.com", "Design", "San Francisco, USA", true),
            };

            foreach (var (name, domain, industry, hq, scrapeSupported) in companies)
            {
                var careersUrl = officialCareersUrls.GetValueOrDefault(name, $"https://{domain}/careers");
                var existingCompany = existingCompanies.FirstOrDefault(company => company.CompanyName.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (existingCompany != null)
                {
                    if (!string.Equals(existingCompany.CareersUrl, careersUrl, StringComparison.OrdinalIgnoreCase))
                    {
                        existingCompany.CareersUrl = careersUrl;
                        existingCompany.UpdatedAt = DateTime.UtcNow;
                        careersUpdated = true;
                    }
                    continue;
                }

                var company = new CompanyCareer
                {
                    CompanyName = name,
                    Industry = industry,
                    Headquarters = hq,
                    CareersUrl = careersUrl,
                    LogoUrl = $"https://logo.clearbit.com/{domain}",
                    ScrapeSupported = scrapeSupported,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                companiesToInsert.Add(company);
            }

            if (companiesToInsert.Any() || careersUpdated)
            {
                if (companiesToInsert.Count > 0)
                {
                    await _context.CompanyCareers.AddRangeAsync(companiesToInsert);
                }
                await _context.SaveChangesAsync();
                _logger.LogInformation("Seeded {Count} new career pages and refreshed existing career URLs", companiesToInsert.Count);
            }
            else
            {
                _logger.LogInformation("All companies already exist. No new companies added.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError($"Error seeding company careers: {ex.Message}");
            throw;
        }
    }
}
