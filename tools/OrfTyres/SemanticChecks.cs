using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OrfTyres;

/// <summary>Checks that need more than the JSON schema (run only on files that passed the schema).</summary>
internal static class SemanticChecks
{
    private static readonly string[] AllowedLicences = ["CC0-1.0", "CC-BY-4.0"];

    public sealed record ExternalSystem(string Id, Regex Pattern);

    /// <summary>
    /// Reads schema/systems.json (the registry's own, or the tool's copy). Returns null and adds a "systems" finding
    /// when the file cannot be used; external system checks are then skipped.
    /// </summary>
    public static IReadOnlyDictionary<string, ExternalSystem>? LoadSystems(string root, List<Finding> findings)
    {
        var path = Path.Combine(root, "schema", "systems.json");
        if (!File.Exists(path))
            path = Path.Combine(AppContext.BaseDirectory, "schema", "systems.json");
        try
        {
            var json = JsonNode.Parse(File.ReadAllText(path), documentOptions: new System.Text.Json.JsonDocumentOptions { AllowDuplicateProperties = false })!;
            var result = new Dictionary<string, ExternalSystem>(StringComparer.Ordinal);
            foreach (var s in json["systems"]!.AsArray())
            {
                var id = s!["id"]!.GetValue<string>();
                var pattern = new Regex(s["pattern"]!.GetValue<string>(), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
                if (!result.TryAdd(id, new ExternalSystem(id, pattern)))
                    throw new FormatException($"System '{id}' is listed twice.");
            }
            return result;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException or ArgumentException
                                       or InvalidOperationException or NullReferenceException)
        {
            findings.Add(new Finding("schema/systems.json", "", "systems", $"Cannot read the list of external id systems: {ex.Message}"));
            return null;
        }
    }

    /// <summary>Checks inside one model file.</summary>
    public static void CheckModel(ModelFile file, IReadOnlyDictionary<string, ExternalSystem>? systems, List<Finding> findings)
    {
        var j = file.Json;
        void Add(string path, string code, string message) => findings.Add(new Finding(file.RelativePath, path, code, message));

        var id = Str(j, "id")!;
        var slash = id.IndexOf('/');
        var idMake = id[..slash];
        var idModel = id[(slash + 1)..];
        if (file.RelativePath != $"{RegistryLoader.ModelsFolder}/{idMake}/{idModel}.json")
            Add("/id", "file-name", $"Model '{id}' must be stored as models/{idMake}/{idModel}.json.");
        var make = j["make"]!.AsObject();
        if (Str(make, "id") != idMake)
            Add("/make/id", "make-mismatch", $"Make '{Str(make, "id")}' must match the id prefix '{idMake}'.");

        var uid = Guid.Parse(Str(j, "uid")!);
        if (uid.Version != 7)
            Add("/uid", "uid-not-v7", $"uid must be a UUID version 7 (found version {uid.Version}); generate one with 'orf-tyres uid'.");

        if (j["years"] is JsonObject years && years["to"] is { } to && to.GetValue<double>() < years["from"]!.GetValue<double>())
            Add("/years/to", "years", "'to' must not be before 'from'.");

        var sizes = Arr(j, "sizes");
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < sizes.Count; i++)
        {
            var entry = sizes[i]!.AsObject();
            var text = Str(entry, "size")!;
            if (TyreSize.TryParse(text, out var problem) is not { } size)
            {
                Add($"/sizes/{i}/size", "tyre-size", problem!);
                continue;
            }
            if (!seen.TryAdd(size.Key, text))
                Add($"/sizes/{i}/size", "duplicate-size",
                    $"'{text}' is the same size as '{seen[size.Key]}' (key {size.Key}); list it once, with all its service descriptions.");
            if (entry["measured"]?["overallDiameterMm"]?.GetValue<decimal>() is { } measuredDiameter && measuredDiameter <= size.RimMm)
                Add($"/sizes/{i}/measured/overallDiameterMm", "tyre-size",
                    $"The measured overall diameter of '{text}' must be larger than its rim ({size.RimMm} mm).");
            if (entry["zr"] is not null && !(size.Form == TyreSizeForm.Metric && size.Construction == "R" && size.Aspect is not null))
                Add($"/sizes/{i}/zr", "tyre-size", $"'zr' applies only to metric radial sizes with an aspect ratio, not to '{text}'.");
            if (entry["above300"] is not null
                && (entry["zr"] is null || Arr(entry, "service").Count == 0
                    || Arr(entry, "service").Any(s => TyreService.TryParse(s!.GetValue<string>(), size, out _)?.SpeedSymbol != "Y")))
                Add($"/sizes/{i}/above300", "tyre-size",
                    $"'above300' needs 'zr' and service descriptions with speed symbol Y, which '{text}' does not have.");
            var services = Arr(entry, "service");
            var serviceKeys = new HashSet<string>(StringComparer.Ordinal);
            for (int k = 0; k < services.Count; k++)
            {
                var st = services[k]!.GetValue<string>();
                if (TyreService.TryParse(st, size, out var sp) is not { } service)
                    Add($"/sizes/{i}/service/{k}", "tyre-size", sp!);
                else if (!serviceKeys.Add(service.Key))
                    Add($"/sizes/{i}/service/{k}", "duplicate-size", $"Service description '{st}' is listed more than once for '{text}'.");
            }
        }

        CheckExternal(Arr(make, "external"), "/make/external", systems, Add);
        CheckExternal(Arr(j, "external"), "/external", systems, Add);
        CheckProvenance(j, Add);
    }

    private static void CheckExternal(JsonArray list, string basePath, IReadOnlyDictionary<string, ExternalSystem>? systems,
        Action<string, string, string> add)
    {
        if (systems is null)
            return;   // The systems list is broken; that is reported once, on schema/systems.json.
        for (int i = 0; i < list.Count; i++)
        {
            var e = list[i]!.AsObject();
            var system = Str(e, "system")!;
            var eid = Str(e, "id")!;
            if (!systems.TryGetValue(system, out var s))
                add($"{basePath}/{i}/system", "system-unknown", $"System '{system}' is not listed in schema/systems.json.");
            else if (!s.Pattern.IsMatch(eid) || eid.Any(char.IsControl))
                add($"{basePath}/{i}/id", "external-pattern", $"'{eid}' is not a valid {system} id.");
        }
    }

    private static void CheckProvenance(JsonObject j, Action<string, string, string> add)
    {
        var list = Arr(j, "provenance");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i]!.AsObject();
            var pp = $"/provenance/{i}";
            if (!ids.Add(Str(p, "id")!))
                add($"{pp}/id", "provenance", $"Provenance '{Str(p, "id")}' appears more than once.");
            if (Str(p, "source") is null && Str(p, "url") is null)
                add(pp, "provenance", "Every source needs a 'source' or a 'url' that others can check.");
            else if (Str(p, "method") == "retailer" && Str(p, "url") is null)
                add(pp, "provenance", "A 'retailer' source needs the 'url' of the pages read.");
            var licence = Str(p, "licence");
            if (licence is not null && !AllowedLicences.Contains(licence, StringComparer.Ordinal))
                add($"{pp}/licence", "provenance", $"Licence '{licence}' is not compatible; use CC0-1.0 or CC-BY-4.0.");
            if (licence == "CC-BY-4.0" && Str(p, "attribution") is null)
                add(pp, "provenance", "CC-BY-4.0 sources need an 'attribution' text.");
        }
    }

    /// <summary>Checks across files: unique ids and uids, unique external ids and one make block per make.</summary>
    public static void CheckRegistry(IReadOnlyList<ModelFile> models, List<Finding> findings)
    {
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        var uids = new Dictionary<string, string>(StringComparer.Ordinal);
        var externals = new Dictionary<(string, string), string>();
        var makes = new Dictionary<string, (string File, JsonObject Make)>(StringComparer.Ordinal);
        var makeExternals = new Dictionary<(string, string), string>();

        foreach (var file in models)
        {
            var j = file.Json;
            void Add(string path, string code, string message) => findings.Add(new Finding(file.RelativePath, path, code, message));

            var id = Str(j, "id")!;
            if (!ids.TryAdd(id, file.RelativePath))
                Add("/id", "duplicate-id", $"'{id}' is already used by {ids[id]}.");
            var uid = Str(j, "uid")!;
            if (!uids.TryAdd(uid, file.RelativePath))
                Add("/uid", "duplicate-uid", $"uid {uid} is already used by {uids[uid]}.");

            var external = Arr(j, "external");
            for (int i = 0; i < external.Count; i++)
            {
                var e = external[i]!.AsObject();
                var key = (Str(e, "system")!, Str(e, "id")!);
                if (!externals.TryAdd(key, file.RelativePath))
                    Add($"/external/{i}", "duplicate-external", $"{key.Item1} {key.Item2} is already used by {externals[key]}.");
            }

            var make = j["make"]!.AsObject();
            var makeId = Str(make, "id")!;
            if (makes.TryGetValue(makeId, out var first))
            {
                if (!JsonNode.DeepEquals(first.Make, make))
                    Add("/make", "make-mismatch", $"Make '{makeId}' is described differently in {first.File}; every model of a make repeats the same 'make' block.");
            }
            else
            {
                makes[makeId] = (file.RelativePath, make);
                var makeExternal = Arr(make, "external");
                for (int i = 0; i < makeExternal.Count; i++)
                {
                    var e = makeExternal[i]!.AsObject();
                    var key = (Str(e, "system")!, Str(e, "id")!);
                    if (!makeExternals.TryAdd(key, makeId))
                        Add($"/make/external/{i}", "duplicate-external", $"{key.Item1} {key.Item2} is already used by make '{makeExternals[key]}'.");
                }
            }
        }
    }

    internal static string Pointer(string key) => key.Replace("~", "~0").Replace("/", "~1");

    internal static string? Str(JsonObject o, string name) => o[name]?.GetValue<string>();

    internal static JsonArray Arr(JsonObject o, string name) => o[name] as JsonArray ?? [];
}
