// @implements workspace-storage
using System.Text.Json.Serialization;
using Xcmd.Core.Lifecycle;
using Xcmd.Core.Reader;

namespace Xcmd.Infrastructure.SessionInspection.Json;

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(WorkspaceState))]
[JsonSerializable(typeof(ViewerHandoff[]))]
[JsonSerializable(typeof(InspectorHandoff[]))]
internal sealed partial class SessionJsonContext : JsonSerializerContext;
