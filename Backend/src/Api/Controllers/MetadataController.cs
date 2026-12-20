using Application.Constants;
using Application.DTOs;
using Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[AllowAnonymous]
[Route("api/proxy/metadata")]
[Route("api/metadata")]
public class MetadataController(MetadataService metadataService) : ControllerBase
{
    [HttpGet("kb-solver")]
    public async Task<IActionResult> GetMetadata()
    {
        var result = await metadataService.GetSolverMetadataAsync();
        if (result == null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                code = ErrorCodes.AiUnavailable,
                message = "AI metadata service is currently unavailable.",
                traceId = HttpContext.TraceIdentifier
            });
        }
        return Ok(result);
    }
}