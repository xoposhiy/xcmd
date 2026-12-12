// @implements recognize-file-types
using System.Text.Json.Serialization;
using Xcmd.Core.Browsing;

namespace Xcmd.Infrastructure.LocalFiles;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(FileTypeConfiguration))]
internal sealed partial class FileTypesJsonContext : JsonSerializerContext;
