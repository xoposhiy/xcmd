// @implements benchmark-file-action-recognition
using System.Text.Json.Nodes;

namespace Sminer.Review;

internal sealed record ReviewRun(string Id, string Dataset, string PredictionsFile, DateTimeOffset? StartedUtc, JsonObject? Summary);
