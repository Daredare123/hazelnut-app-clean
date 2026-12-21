using HazelnutVeb.Models;
using HazelnutVeb.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HazelnutVeb.Controllers;

[Authorize]
[Route("Assistant")]
public class AssistantController : Controller
{
    private readonly AssistantService _assistantService;

    public AssistantController(AssistantService assistantService)
    {
        _assistantService = assistantService;
    }

    [HttpPost("Ask")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(16_000)]
    public async Task<IActionResult> Ask([FromBody] AssistantRequest request, CancellationToken cancellationToken)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Message))
        {
            return BadRequest(new { error = "Напиши прашање." });
        }

        var response = await _assistantService.AskAsync(request.Message, User, cancellationToken);
        return Json(response);
    }
}
