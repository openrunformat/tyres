using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OrfTyres;

/// <summary>A model file that parsed as a JSON object.</summary>
public sealed record ModelFile(string RelativePath, JsonObject Json);

public static class RegistryLoader
{
    public const string ModelsFolder = "models";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Reads every <c>models/&lt;make&gt;/*.json</c> file under <paramref name="root"/>. Files that are not valid UTF-8
    /// JSON objects (without BOM) produce a "json" finding; this method never throws because of file content.
    /// </summary>
    public static IReadOnlyList<ModelFile> LoadModels(string root, List<Finding> findings)
    {
        var result = new List<ModelFile>();
        var dir = Path.Combine(root, ModelsFolder);
        if (!Directory.Exists(dir))
            return result;
        foreach (var makeDir in Directory.GetDirectories(dir).Order(StringComparer.Ordinal))
        foreach (var file in Directory.GetFiles(makeDir, "*.json").Order(StringComparer.Ordinal))
            if (ReadObject(root, file, findings) is { } obj)
                result.Add(new ModelFile(Relative(root, file), obj));
        return result;
    }

    private static JsonObject? ReadObject(string root, string file, List<Finding> findings)
    {
        var rel = Relative(root, file);
        var bytes = File.ReadAllBytes(file);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            findings.Add(new Finding(rel, "", "json", "File starts with a UTF-8 byte order mark; save it as UTF-8 without BOM."));
            return null;
        }
        try
        {
            var text = StrictUtf8.GetString(bytes);
            var node = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                AllowDuplicateProperties = false,
            });
            if (node is JsonObject obj)
                return obj;
            findings.Add(new Finding(rel, "", "json", "The file must contain a JSON object."));
        }
        catch (Exception ex) when (ex is JsonException or DecoderFallbackException)
        {
            findings.Add(new Finding(rel, "", "json", $"Not valid JSON: {ex.Message}"));
        }
        return null;
    }

    internal static string Relative(string root, string path) =>
        Path.GetRelativePath(root, path).Replace('\\', '/');
}
