using System;
using System.Net.Http.Json;
using System.Text.Json;
using Application.DTOs;
using Application.Interfaces;
using Infrastructure.Services.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Services;

public class MetadataRepository(HttpClient httpClient, IConfiguration configuration, ILogger<MetadataRepository> logger) : IMetadataRepository
{
    private readonly string _baseUrl = configuration["ExternalServices:AiUrl"]
                                      ?? throw new ArgumentNullException("ExternalServices:AiUrl is missing");
    public async Task<SolverMetadataDto?> GetKbSolverData()
    {
        try
        {
            using var httpResponse = await httpClient.GetAsync($"{_baseUrl}/kb/raw");
            if (!httpResponse.IsSuccessStatusCode)
            {
                logger.LogWarning("AI metadata upstream returned {StatusCode}", httpResponse.StatusCode);
                return null;
            }

            var response = await httpResponse.Content.ReadFromJsonAsync<PyRawResponse>();

            if (response?.States == null || response.Steps == null || response.Problems == null)
            {
                logger.LogWarning("AI metadata upstream returned an incomplete response");
                return null;
            }

            var result = new SolverMetadataDto();

            result.InputStates = response.States
                .Where(s => s.Type == "initial")
                .Select(s => new SolverItemDto
                {
                    Id = s.Id,
                    Label = !string.IsNullOrEmpty(s.Label) ? s.Label : s.Description
                })
                .ToList();

            result.OutputStates = response.States
                .Where(s => s.Type == "goal")
                .Select(s => new SolverItemDto
                {
                    Id = s.Id,
                    Label = !string.IsNullOrEmpty(s.Label) ? s.Label : s.Description
                })
                .ToList();

            result.Steps = response.Steps
                .Select(s => new SolverItemDto
                {
                    Id = s.Id,
                    Label = s.Description
                })
                .ToList();
            result.Problems = response.Problems.Select(p =>
            {
                return new SolverProblemDto
                {
                    Id = p.Id,
                    Title = p.Title,
                    InitialStates = p.InitialStates,
                    Goal = p.Goal
                };
            }).ToList();

            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning(ex, "AI metadata upstream request failed");
            return null;
        }
    }
}
