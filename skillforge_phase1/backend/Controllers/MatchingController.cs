using Microsoft.AspNetCore.Mvc;

namespace SkillForge.API.Controllers;

[Microsoft.AspNetCore.Authorization.Authorize(Roles = "Recruiter")]
[ApiController]
[Route("api/[controller]")]
public class MatchingController : ControllerBase
{
    [HttpGet]
    public IActionResult GetMatches() => StatusCode(410);
}
