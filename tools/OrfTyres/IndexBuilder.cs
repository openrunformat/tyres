using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OrfTyres;

/// <summary>Builds <c>dist/index.json</c>: every model without provenance details, in a stable byte-exact form.</summary>
public static class IndexBuilder
{
    public const string Source = "https://github.com/openrunformat/tyres";

    /// <summary>
    /// Returns the index as indented JSON (2 spaces), LF line ends and a final newline. Throws
    /// <see cref="InvalidOperationException"/> when the registry has findings.
    /// </summary>
    public static string Build(string root, DateTimeOffset generatedAt)
    {
        var findings = RegistryValidator.Validate(root);
        if (findings.Count > 0)
            throw new InvalidOperationException(
                $"The registry has {findings.Count} finding(s); run 'orf-tyres validate' first. First: {findings[0]}");

        var models = RegistryLoader.LoadModels(root, []).OrderBy(f => SemanticChecks.Str(f.Json, "id"), StringComparer.Ordinal);

        var buffer = new MemoryStream();
        var options = new JsonWriterOptions
        {
            Indented = true,
            IndentSize = 2,
            NewLine = "\n",
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        using (var w = new Utf8JsonWriter(buffer, options))
        {
            w.WriteStartObject();
            w.WriteNumber("version", 3);
            w.WriteString("generatedAt", generatedAt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            w.WriteString("source", Source);
            w.WriteString("licence", "CC0-1.0");
            w.WriteStartArray("models");
            foreach (var file in models)
                WriteModel(w, file.Json);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    private static void WriteModel(Utf8JsonWriter w, JsonObject j)
    {
        w.WriteStartObject();
        Copy(w, j, "id");
        Copy(w, j, "uid");
        var make = j["make"]!.AsObject();
        w.WritePropertyName("make");
        w.WriteStartObject();
        Copy(w, make, "id");
        Copy(w, make, "name");
        CopyOr(w, make, "names", () => w.WriteStartObject("names"), () => w.WriteEndObject());
        CopyOr(w, make, "external", () => w.WriteStartArray("external"), () => w.WriteEndArray());
        w.WriteEndObject();
        Copy(w, j, "name");
        CopyOr(w, j, "names", () => w.WriteStartObject("names"), () => w.WriteEndObject());
        CopyOr(w, j, "external", () => w.WriteStartArray("external"), () => w.WriteEndArray());
        if (j["category"] is null)
            w.WriteNull("category");
        else
            Copy(w, j, "category");
        if (j["years"] is JsonObject years)
        {
            w.WritePropertyName("years");
            w.WriteStartObject();
            Copy(w, years, "from");
            if (years["to"] is null)
                w.WriteNull("to");
            else
                Copy(w, years, "to");
            w.WriteEndObject();
        }
        else
            w.WriteNull("years");
        w.WriteStartArray("sizes");
        foreach (var node in SemanticChecks.Arr(j, "sizes"))
        {
            var entry = node!.AsObject();
            var size = TyreSize.TryParse(SemanticChecks.Str(entry, "size")!, out _)!;
            w.WriteStartObject();
            w.WriteString("size", size.Text);
            w.WriteString("key", size.Key);
            w.WriteString("form", size.Form.ToString().ToLowerInvariant());
            w.WriteString("construction", size.ConstructionKind);
            if (size.SectionWidthMm is { } section) w.WriteNumber("sectionWidthMm", section); else w.WriteNull("sectionWidthMm");
            if (size.TreadWidthMm is { } tread) w.WriteNumber("treadWidthMm", tread); else w.WriteNull("treadWidthMm");
            if (size.NominalWidthMm is { } nominal) w.WriteNumber("nominalWidthMm", nominal); else w.WriteNull("nominalWidthMm");
            if (size.DiameterMm is { } diameter) w.WriteNumber("diameterMm", diameter); else w.WriteNull("diameterMm");
            if (size.AspectPct is { } aspect) w.WriteNumber("aspect", aspect); else w.WriteNull("aspect");
            w.WriteNumber("rimIn", size.RimIn);
            if (size.RimMm == decimal.Truncate(size.RimMm)) w.WriteNumber("rimMm", (int)size.RimMm); else w.WriteNumber("rimMm", size.RimMm);
            w.WriteBoolean("zr", entry["zr"] is not null);
            w.WriteBoolean("above300", entry["above300"] is not null);
            if (entry["measured"] is JsonObject measured)
            {
                w.WritePropertyName("measured");
                measured.WriteTo(w);
            }
            else w.WriteNull("measured");
            w.WriteStartArray("service");
            foreach (var s in SemanticChecks.Arr(entry, "service"))
                w.WriteStringValue(s!.GetValue<string>());
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();

        var methods = SemanticChecks.Arr(j, "provenance").Select(p => SemanticChecks.Str(p!.AsObject(), "method")).ToHashSet();
        w.WriteString("sourceQuality", methods.Contains("official") ? "official" : methods.Contains("retailer") ? "retailer" : "published");

        w.WriteStartArray("attribution");
        var attributions = SemanticChecks.Arr(j, "provenance")
            .Select(p => SemanticChecks.Str(p!.AsObject(), "attribution"))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
        foreach (var a in attributions)
            w.WriteStringValue(a);
        w.WriteEndArray();

        w.WriteEndObject();
    }

    private static void Copy(Utf8JsonWriter w, JsonObject o, string name)
    {
        w.WritePropertyName(name);
        o[name]!.WriteTo(w);
    }

    private static void CopyOr(Utf8JsonWriter w, JsonObject o, string name, Action writeEmptyStart, Action writeEmptyEnd)
    {
        if (o[name] is not null)
        {
            Copy(w, o, name);
            return;
        }
        writeEmptyStart();
        writeEmptyEnd();
    }
}
