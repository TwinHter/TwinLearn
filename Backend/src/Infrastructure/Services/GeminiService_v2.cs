using System.Net.Http.Json;
using System.Text.Json;
using Application.Interfaces;
using Core.Constants;
using Core.Models;
using Microsoft.Extensions.Configuration;

namespace Infrastructure.Services;

public class GeminiService_v2(HttpClient httpClient, IConfiguration configuration) : IGeminiService
{
    private readonly string _baseUrl = configuration["ExternalServices:AiUrl"]
                                      ?? throw new ArgumentNullException("ExternalServices:AiUrl is missing");

    public Task<GeminiServiceResult> CheckSyntaxAsync(string prompt, string? context = null) =>
        SendLlmRequestAsync(prompt, context, AiTaskType.SYNTAX_CHECK_LLM);

    public Task<GeminiServiceResult> TaskSolverAsync(string prompt, string? context = null) =>
        SendLlmRequestAsync(prompt, context, AiTaskType.TASK_SOLVER_LLM);

    private async Task<GeminiServiceResult> SendLlmRequestAsync(string prompt, string? context, string taskType)
    {
        var payload = new
        {
            content = prompt,
            context = context,
            task_type = taskType
        };

        try
        {
            using var response = await httpClient.PostAsJsonAsync($"{_baseUrl}/llm", payload);
            if (!response.IsSuccessStatusCode)
            {
                return new GeminiServiceResult
                {
                    IsSuccess = false,
                    ErrorMessage = $"Error: {response.StatusCode}",
                    ProcessingTimeMs = 0
                };
            }

            var aiResponse = await response.Content.ReadFromJsonAsync<Models.GeminiResponseDto>();
            if (aiResponse == null)
            {
                return new GeminiServiceResult
                {
                    IsSuccess = false,
                    ErrorMessage = "Failed to parse response from Gemini API.",
                    ProcessingTimeMs = 0
                };
            }

            var isSuccess = string.IsNullOrWhiteSpace(aiResponse.Error) && !string.IsNullOrWhiteSpace(aiResponse.Result);

            return new GeminiServiceResult
            {
                IsSuccess = isSuccess,
                ErrorMessage = isSuccess
                    ? null
                    : (!string.IsNullOrWhiteSpace(aiResponse.Error)
                        ? aiResponse.Error
                        : "AI service returned an empty response."),
                ResponseText = aiResponse.Result ?? string.Empty,
                ModelVersionUsed = aiResponse.AiModel,
                ProcessingTimeMs = aiResponse.ProcessingTimeMs
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new GeminiServiceResult
            {
                IsSuccess = false,
                ErrorMessage = $"AI upstream unavailable: {ex.Message}",
                ProcessingTimeMs = 0
            };
        }
    }
}
