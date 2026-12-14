// @implements benchmark-file-action-recognition
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Sminer.Benchmark;
using Sminer.Dataset;

namespace Sminer.Review;

/// <summary>The <c>sminer review</c> command: a local web app that compares the dataset labels with recognizer predictions.</summary>
public static class ReviewCommand
{
    public static int Run(string datasetDirectory, string runsDirectory, int port, string? predictionsFile)
    {
        var runs = new ReviewRuns(runsDirectory, datasetDirectory, predictionsFile);

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
        var app = builder.Build();

        app.MapGet("/", () => Results.Content(ReviewPage.Html, "text/html; charset=utf-8"));
        app.MapGet("/api/runs", () => Json(new JsonArray([.. runs.List().Select(run => (JsonNode)new JsonObject
        {
            ["id"] = run.Id,
            ["startedUtc"] = run.StartedUtc,
        })])));
        app.MapGet("/api/comparison", (HttpRequest request) =>
            runs.Open(request.Query["run"].FirstOrDefault()) is { } data ? Json(data.Comparison()) : Results.NotFound());
        app.MapGet("/api/call", (HttpRequest request) =>
            CallKey.Create(request.Query["agent"], request.Query["sessionId"], request.Query["callId"]) is { } key &&
            runs.Open(request.Query["run"].FirstOrDefault()) is { } data &&
            data.Details(key) is { } call ? Json(call) : Results.NotFound());
        app.MapPost("/api/reload", (HttpRequest request) =>
            runs.Open(request.Query["run"].FirstOrDefault(), reload: true) is { } data ? Json(new JsonObject { ["calls"] = data.Count }) : Results.NotFound());

        Console.WriteLine($"Open http://127.0.0.1:{port}/");
        app.Run();
        return 0;
    }

    private static IResult Json(JsonNode node) =>
        Results.Content(node.ToJsonString(DatasetStore.Json), "application/json; charset=utf-8");
}
