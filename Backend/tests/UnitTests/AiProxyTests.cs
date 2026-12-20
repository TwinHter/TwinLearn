using System.Security.Claims;
using System.Text.Json;
using Application.Constants;
using Application.DTOs;
using Application.Interfaces;
using Application.Mappings;
using Application.Services;
using AutoMapper;
using Core.Constants;
using Core.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace UnitTests;

public class AiProxyTests
{
    private readonly Mock<IGeminiService> _gemini = new();
    private readonly Mock<IKbService> _kb = new();
    private readonly Mock<ISearchHistoryRepository> _history = new();
    private readonly AiController _controller;

    public AiProxyTests()
    {
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.SetupGet(uow => uow.SearchHistories).Returns(_history.Object);
        unitOfWork.Setup(uow => uow.SaveChangesAsync()).ReturnsAsync(1);
        _history.Setup(repository => repository.AddAsync(It.IsAny<SearchHistory>())).Returns(Task.CompletedTask);
        _history.Setup(repository => repository.GetByIdAsync(It.IsAny<int>())).ReturnsAsync((SearchHistory?)null);

        var mapper = new MapperConfiguration(config => config.AddProfile<MappingProfiles>()).CreateMapper();
        _controller = new AiController(new AiService(_gemini.Object, _kb.Object),
            new HistoryService(unitOfWork.Object, mapper), NullLogger<AiController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "1")], "test"))
                }
            }
        };
    }

    [Fact]
    public async Task GeminiUpstreamError_Returns503WithoutInternalDetails()
    {
        const string internalError = "Connection refused at internal-ai:8000";
        _gemini.Setup(service => service.TaskSolverAsync("prompt", "context"))
            .ReturnsAsync(new GeminiServiceResult { IsSuccess = false, ErrorMessage = internalError });

        var result = await _controller.GenerateGemini(new GeminiRequestDto
        {
            Prompt = "prompt", Context = "context", TaskType = AiTaskType.TASK_SOLVER_LLM
        });

        VerifyUnavailable(result, internalError);
    }

    [Fact]
    public async Task KbSolverUpstreamError_Returns503WithoutInternalDetails()
    {
        const string internalError = "Internal KB service is offline";
        _kb.Setup(service => service.KbTaskSolver(It.IsAny<string>()))
            .ReturnsAsync(new KbSolver { Status = AiStatusType.SYSTEM_FAILED, Error = internalError });

        var result = await _controller.KbSolveProblem(new KbSolverRequestDto { Type = 1 });

        VerifyUnavailable(result, internalError);
    }

    [Fact]
    public async Task KbSolverLogicError_RemainsSuccessfulHttpResponse()
    {
        _kb.Setup(service => service.KbTaskSolver(It.IsAny<string>()))
            .ReturnsAsync(new KbSolver { Status = AiStatusType.ERROR, Error = "Missing preconditions" });

        var result = await _controller.KbSolveProblem(new KbSolverRequestDto { Type = 2 });

        var response = Assert.IsType<KbSolverResponseDto>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal(AiStatusType.ERROR, response.Status);
        Assert.Equal("Missing preconditions", response.Error);
    }

    [Fact]
    public async Task InvalidSolverType_Returns400WithoutCallingUpstream()
    {
        var result = await _controller.KbSolveProblem(new KbSolverRequestDto { Type = 3 });

        Assert.IsType<BadRequestObjectResult>(result);
        _kb.Verify(service => service.KbTaskSolver(It.IsAny<string>()), Times.Never);
        _history.Verify(repository => repository.AddAsync(It.IsAny<SearchHistory>()), Times.Never);
    }

    private void VerifyUnavailable(IActionResult result, string internalError)
    {
        var response = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, response.StatusCode);
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(response.Value));
        Assert.Equal(ErrorCodes.AiUnavailable, json.RootElement.GetProperty("code").GetString());
        Assert.False(json.RootElement.TryGetProperty("detail", out _));
        Assert.DoesNotContain(internalError, json.RootElement.GetRawText());
        _history.Verify(repository => repository.AddAsync(It.Is<SearchHistory>(entry =>
            entry.Response != null && !entry.Response.Contains(internalError))), Times.Once);
    }
}
