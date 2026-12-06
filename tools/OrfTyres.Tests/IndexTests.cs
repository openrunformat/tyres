using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;

namespace OrfTyres.Tests;

public class IndexTests
{
    private static readonly DateTimeOffset GeneratedAt = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    // The schema registers its $id globally: build it once.
    private static readonly Lazy<JsonSchema> IndexSchema = new(() =>
        JsonSchema.FromText(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "schema", "index.schema.json"))));

    private static string Golden => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "expected-index.json"));

    private static void AssertSchema(string index)
    {
        using var doc = JsonDocument.Parse(index);
        Assert.True(IndexSchema.Value.Evaluate(doc.RootElement).IsValid);
    }

    [Fact]
    public void Indice_coincide_con_el_esperado()
    {
        var index = IndexBuilder.Build(TestRegistry.Create(), GeneratedAt);
        Assert.Equal(Golden, index);
        AssertSchema(index);
    }

    [Fact]
    public void Modelo_sin_anos_categoria_ni_nombres_da_null_y_listas_vacias()
    {
        var model = TestRegistry.With(TestRegistry.Model, j =>
        {
            j.Remove("years");
            j.Remove("category");
            j.Remove("names");
            j.Remove("external");
            j["make"]!.AsObject().Remove("names");
            j["make"]!.AsObject().Remove("external");
        });
        var text = IndexBuilder.Build(TestRegistry.Create((TestRegistry.Model, model)), GeneratedAt);
        var m = JsonNode.Parse(text)!["models"]![0]!;
        Assert.Null(m["years"]);
        Assert.True(m.AsObject().ContainsKey("category"));
        Assert.Null(m["category"]);
        Assert.Empty(m["names"]!.AsObject());
        Assert.Empty(m["external"]!.AsArray());
        Assert.Empty(m["make"]!["names"]!.AsObject());
        AssertSchema(text);
    }

    [Theory]
    [InlineData("official", "published", "official")]
    [InlineData("retailer", "published", "retailer")]
    [InlineData("retailer", "retailer", "retailer")]
    public void Calidad_de_las_fuentes(string first, string second, string expected)
    {
        var model = TestRegistry.With(TestRegistry.Model, j =>
        {
            j["provenance"]![0]!["method"] = first;
            j["provenance"]![1]!["method"] = second;
            if (second == "retailer")
            {
                j["provenance"]![1]!.AsObject().Remove("licence");
                j["provenance"]![1]!.AsObject().Remove("attribution");
                j["provenance"]![1]!["url"] = "https://example.com/shop";
            }
        });
        var text = IndexBuilder.Build(TestRegistry.Create((TestRegistry.Model, model)), GeneratedAt);
        Assert.Equal(expected, JsonNode.Parse(text)!["models"]![0]!["sourceQuality"]!.GetValue<string>());
        AssertSchema(text);
    }

    [Fact]
    public void Indice_de_version_3() =>
        Assert.Equal(3, JsonNode.Parse(IndexBuilder.Build(TestRegistry.Create(), GeneratedAt))!["version"]!.GetValue<int>());

    [Fact]
    public void Generar_dos_veces_da_los_mismos_bytes()
    {
        var root = TestRegistry.Create();
        Assert.Equal(IndexBuilder.Build(root, GeneratedAt), IndexBuilder.Build(root, GeneratedAt));
    }

    [Fact]
    public void Ficheros_con_crlf_dan_el_mismo_indice()
    {
        var root = TestRegistry.Create();
        foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            File.WriteAllText(file, File.ReadAllText(file).Replace("\r\n", "\n").Replace("\n", "\r\n"));
        Assert.Equal(Golden, IndexBuilder.Build(root, GeneratedAt));
    }

    [Fact]
    public void Indice_con_lf_y_salto_final()
    {
        var index = IndexBuilder.Build(TestRegistry.Create(), GeneratedAt);
        Assert.DoesNotContain("\r", index);
        Assert.EndsWith("}\n", index);
    }

    [Fact]
    public void Indice_sin_detalles_de_procedencia()
    {
        var index = IndexBuilder.Build(TestRegistry.Create(), GeneratedAt);
        Assert.DoesNotContain("contributor", index);
        Assert.DoesNotContain("provenance", index);
        Assert.Contains("Synthetic attribution", index);
    }

    [Fact]
    public void Fecha_de_generacion_en_utc_sin_fraccion()
    {
        var index = IndexBuilder.Build(TestRegistry.Create(), new DateTimeOffset(2026, 12, 7, 11, 0, 0, 123, TimeSpan.FromHours(1)));
        Assert.Contains("\"generatedAt\": \"2026-12-07T10:00:00Z\"", index);
    }

    [Fact]
    public void Registro_invalido_no_se_indexa()
    {
        var root = TestRegistry.Create((TestRegistry.Model, TestRegistry.With(TestRegistry.Model, j => j["uid"] = "nope")));
        Assert.Throws<InvalidOperationException>(() => IndexBuilder.Build(root, GeneratedAt));
    }

    [Fact]
    public void Registro_vacio_da_lista_vacia() =>
        Assert.Empty(JsonNode.Parse(IndexBuilder.Build(TestRegistry.CreateEmpty(), GeneratedAt))!["models"]!.AsArray());
}
