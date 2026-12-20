using Api.Configuration;
using Api.Extensions;
using Application.Constants;
using Application.DTOs;
using Application.Services;
using Core.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

[ApiController]
[Authorize]
[Route("api/proxy/ai")]
[Route("api/ai")]
public class AiController(AiService aiService, HistoryService historyService, ILogger<AiController> logger) : ControllerBase
{
    private const string AiUnavailableMessage = "AI service is currently unavailable. Please try again later.";

    // POST /api/proxy/ai/gemini (alias: /api/ai/gemini)
    [HttpPost("gemini")]
    [EnableRateLimiting(RateLimitingOptions.LlmPolicy)]
    public async Task<IActionResult> GenerateGemini([FromBody] GeminiRequestDto requestDto)
    {
        if (requestDto.TaskType is not (AiTaskType.SYNTAX_CHECK_LLM or AiTaskType.TASK_SOLVER_LLM))
        {
            return InvalidAiRequest("Invalid task type.");
        }

        var userId = User.GetUserId();
        var responseDto = await aiService.GetGeminiResponseAsync(requestDto);
        var failed = responseDto.Status != AiStatusType.SUCCESS || string.IsNullOrWhiteSpace(responseDto.Response);
        await historyService.CreateSearchHistoryAsync(userId, new CreateSearchHistoryDto
        {
            UserInput = requestDto.Prompt,
            EngineResponse = failed ? AiUnavailableMessage : responseDto.Response,
            EngineUsed = Core.Enums.EngineType.Gemini,
            SearchDate = responseDto.Timestamp,
            ProcessingTimeMs = responseDto.ProcessingTimeMs
        });

        if (failed)
        {
            return AiUnavailable(responseDto.ErrorMessage);
        }

        return Ok(responseDto);
    }

    // POST /api/proxy/ai/kb-fix-bug (alias: /api/ai/kb-fix-bug)
    [HttpPost("kb-fix-bug")]
    public async Task<IActionResult> KbFixBugInCode([FromBody] KbFixBugRequestDto requestDto)
    {
        var userId = User.GetUserId();
        var responseDto = await aiService.KbFixBugInCodeAsync(requestDto);
        var failed = responseDto.Status == AiStatusType.SYSTEM_FAILED;
        await historyService.CreateSearchHistoryAsync(userId, new CreateSearchHistoryDto
        {
            UserInput = requestDto.SourceCode,
            EngineResponse = failed ? AiUnavailableMessage : responseDto.AnalysisResult ?? responseDto.Error ?? string.Empty,
            EngineUsed = Core.Enums.EngineType.KnowledgeBase,
            SearchDate = responseDto.CreatedAt,
            ProcessingTimeMs = responseDto.ProcessingTimeMs
        });

        if (failed)
        {
            return AiUnavailable(responseDto.Error);
        }

        return Ok(responseDto);
    }


    // POST /api/proxy/ai/kb-solver (alias: /api/ai/kb-solver)
    [HttpPost("kb-solver")]
    public async Task<IActionResult> KbSolveProblem([FromBody] KbSolverRequestDto requestDto)
    {
        if (requestDto.Type is not (1 or 2))
        {
            return InvalidAiRequest("Invalid solver request type.");
        }

        var userId = User.GetUserId();
        var responseDto = await aiService.KbSolveProblemAsync(requestDto);
        var failed = responseDto.Status == AiStatusType.SYSTEM_FAILED;
        await historyService.CreateSearchHistoryAsync(userId, new CreateSearchHistoryDto
        {
            UserInput = System.Text.Json.JsonSerializer.Serialize(requestDto),
            EngineResponse = failed ? AiUnavailableMessage : responseDto.AnalysisResult ?? responseDto.Error ?? string.Empty,
            EngineUsed = Core.Enums.EngineType.KnowledgeBase,
            SearchDate = responseDto.CreatedAt,
            ProcessingTimeMs = responseDto.ProcessingTimeMs
        });

        if (failed)
        {
            return AiUnavailable(responseDto.Error);
        }

        return Ok(responseDto);
    }

    private IActionResult InvalidAiRequest(string message) => BadRequest(new
    {
        code = ErrorCodes.AiInvalidRequest,
        message,
        traceId = HttpContext.TraceIdentifier
    });

    private IActionResult AiUnavailable(string? error)
    {
        logger.LogWarning("AI upstream request failed. TraceId: {TraceId}, Error: {Error}", HttpContext.TraceIdentifier, error);
        return StatusCode(StatusCodes.Status503ServiceUnavailable, new
        {
            code = ErrorCodes.AiUnavailable,
            message = AiUnavailableMessage,
            traceId = HttpContext.TraceIdentifier
        });
    }
}
