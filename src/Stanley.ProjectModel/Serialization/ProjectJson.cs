using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Stanley.ProjectModel.Serialization;

/// <summary>
/// Reads/writes one entity's JSON file using <see cref="ProjectJsonOptions"/>, always
/// through a <see cref="JsonTypeInfo{T}"/> (never the reflection-based
/// <c>Serialize&lt;T&gt;(value, options)</c> overload) so this stays trim/AOT safe.
/// </summary>
public static class ProjectJson
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static void Write<T>(string path, T value)
    {
        var json = JsonSerializer.Serialize(value, TypeInfo<T>());
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        File.WriteAllText(path, json + "\n", Utf8NoBom);
    }

    /// <summary>The value as the project format writes it (sorted keys, no trailing newline) - for embedded files and cache keys.</summary>
    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, TypeInfo<T>());

    public static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize(json, TypeInfo<T>()) ?? throw new JsonException($"JSON deserialized to null; expected a {typeof(T).Name}.");

    public static T Read<T>(string path)
    {
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize(stream, TypeInfo<T>()) ??
               throw new JsonException($"'{path}' deserialized to null; expected a {typeof(T).Name}.");
    }

    // Nulls have to be "written" to be noticed: ones that are left out aren't looked at.
    private static readonly JsonSerializerOptions NothingMissing = new(ProjectJsonOptions.Value) { RespectNullableAnnotations = true, DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    /// <summary>
    /// Throws a <see cref="JsonException"/> if anything in <paramref name="value"/> that should
    /// always be there is null, because the file it was read from left it out. Reading alone lets
    /// that through; it's for files from someone else, where it would only come up later, in a
    /// place that doesn't expect it.
    /// </summary>
    public static void ThrowIfAnythingIsMissing<T>(T value) =>
        JsonSerializer.Serialize(value, (JsonTypeInfo<T>)NothingMissing.GetTypeInfo(typeof(T)));

    private static JsonTypeInfo<T> TypeInfo<T>() => (JsonTypeInfo<T>)ProjectJsonOptions.Value.GetTypeInfo(typeof(T));
}
