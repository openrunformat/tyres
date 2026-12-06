using System.Text.Json.Nodes;

namespace OrfTyres.Tests;

public class ValidatorTests
{
    private static IReadOnlyList<Finding> Validate(params (string Path, string? Content)[] changes) =>
        RegistryValidator.Validate(TestRegistry.Create(changes));

    private static string ModelWith(Action<JsonObject> mutate) => TestRegistry.With(TestRegistry.Model, mutate);

    private static string OtherModel(Action<JsonObject>? mutate = null) => ModelWith(j =>
    {
        j["id"] = "example-make/other-tyre";
        j["uid"] = "01a19c89-ee4a-7000-8000-000000000201";
        j.Remove("external");
        mutate?.Invoke(j);
    });

    private const string Other = "models/example-make/other-tyre.json";

    [Fact]
    public void Registro_sintetico_valida_sin_hallazgos() =>
        Assert.Empty(RegistryValidator.Validate(TestRegistry.Create()));

    [Fact]
    public void Registro_vacio_es_valido() =>
        Assert.Empty(RegistryValidator.Validate(TestRegistry.CreateEmpty()));

    [Fact]
    public void Segundo_modelo_de_la_misma_marca_es_valido() =>
        Assert.Empty(Validate((Other, OtherModel())));

    [Theory]
    [InlineData("colour", "\"red\"")]
    [InlineData("category", "\"semi-slick\"")]
    [InlineData("sizes", "[]")]
    [InlineData("uid", "\"nope\"")]
    [InlineData("years", "{ \"to\": 2020 }")]
    public void Campos_que_no_cumplen_el_esquema(string field, string value)
    {
        var findings = Validate((TestRegistry.Model, ModelWith(j => j[field] = JsonNode.Parse(value))));
        Assert.Contains(findings, f => f.Code == "schema" && f.File == TestRegistry.Model);
    }

    [Theory]
    [InlineData("sizes")]
    [InlineData("provenance")]
    public void Falta_un_campo_obligatorio(string field) =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j.Remove(field)))), f => f.Code == "schema");

    [Theory]
    [InlineData("m")]
    [InlineData("Pilot-Sport")]
    [InlineData("pilot--sport")]
    public void Id_de_modelo_mal_formado(string model) =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["id"] = $"example-make/{model}"))), f => f.Code == "schema");

    private static JsonObject Size(string size, params string[] service)
    {
        var o = new JsonObject { ["size"] = size };
        if (service.Length > 0) o["service"] = new JsonArray(service.Select(s => (JsonNode)s).ToArray());
        return o;
    }

    [Theory]
    [InlineData("265/35ZR20")]
    [InlineData("265/35 ZR20")]
    [InlineData("265/35 R20 99Y")]
    [InlineData("27/68-18")]
    [InlineData("20.0x8.0-13")]
    [InlineData("P225/45 R17")]
    public void Tamano_no_normalizado_es_hallazgo_de_esquema(string size) =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["sizes"]!.AsArray().Add(Size(size))))),
            f => f.Code == "schema" && f.Path.StartsWith("/sizes/7", StringComparison.Ordinal));

    [Theory]
    [InlineData("(95Y)")]
    [InlineData("95Y XL")]
    public void Servicio_mal_escrito_es_hallazgo_de_esquema(string service) =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["sizes"]!.AsArray().Add(Size("235/40 R18", service))))),
            f => f.Code == "schema");

    [Fact]
    public void Zr_false_es_hallazgo_de_esquema() =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["sizes"]![0]!["zr"] = false))), f => f.Code == "schema");

    [Theory]
    [InlineData("155/80 D13")]
    [InlineData("165 R15")]
    [InlineData("27/70 R18")]
    [InlineData("22.0x8.0 R13")]
    public void Zr_solo_en_tamanos_radiales(string size)
    {
        var f = Assert.Single(Validate((TestRegistry.Model, ModelWith(j =>
        {
            var e = Size(size);
            e["zr"] = true;
            j["sizes"]!.AsArray().Add(e);
        }))));
        Assert.Equal(("tyre-size", "/sizes/7/zr"), (f.Code, f.Path));
    }

    [Fact]
    public void Llanta_fuera_de_rango()
    {
        var f = Assert.Single(Validate((TestRegistry.Model, ModelWith(j => j["sizes"]!.AsArray().Add(Size("265/35 R31"))))));
        Assert.Equal(("tyre-size", "/sizes/7/size"), (f.Code, f.Path));
    }

    [Fact]
    public void Tamano_repetido()
    {
        var f = Assert.Single(Validate((TestRegistry.Model, ModelWith(j => j["sizes"]!.AsArray().Add(Size("245/40 R18", "97Y"))))));
        Assert.Equal(("duplicate-size", "/sizes/7/size"), (f.Code, f.Path));
    }

    [Theory]
    [InlineData("27/68 R18", "270/680 R18")]
    [InlineData("22.0x8.0 D13", "22x8 D13")]
    [InlineData("6.00 D13", "6.00 D13")]
    public void Mismo_tamano_en_otra_notacion_es_repetido(string existing, string added)
    {
        _ = existing;
        var f = Assert.Single(Validate((TestRegistry.Model, ModelWith(j => j["sizes"]!.AsArray().Add(Size(added))))));
        Assert.Equal(("duplicate-size", "/sizes/7/size"), (f.Code, f.Path));
    }

    [Theory]
    [InlineData("14.0x4.0 D13")]
    [InlineData("27/48 R18")]
    public void Tamano_con_cifras_incoherentes(string size)
    {
        var f = Assert.Single(Validate((TestRegistry.Model, ModelWith(j => j["sizes"]!.AsArray().Add(Size(size))))));
        Assert.Equal(("tyre-size", "/sizes/7/size"), (f.Code, f.Path));
    }

    [Fact]
    public void Above300_sin_zr()
    {
        var f = Assert.Single(Validate((TestRegistry.Model, ModelWith(j => j["sizes"]![2]!.AsObject().Remove("zr")))));
        Assert.Equal(("tyre-size", "/sizes/2/above300"), (f.Code, f.Path));
    }

    [Fact]
    public void Above300_con_servicio_que_no_es_y()
    {
        var f = Assert.Single(Validate((TestRegistry.Model, ModelWith(j => j["sizes"]![2]!["service"]!.AsArray().Add("97W")))));
        Assert.Equal(("tyre-size", "/sizes/2/above300"), (f.Code, f.Path));
    }

    [Fact]
    public void Above300_false_es_hallazgo_de_esquema() =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["sizes"]![2]!["above300"] = false))), f => f.Code == "schema");

    [Fact]
    public void Diametro_medido_menor_que_la_llanta()
    {
        var f = Assert.Single(Validate((TestRegistry.Model, ModelWith(j =>
            j["sizes"]![4]!["measured"]!["overallDiameterMm"] = 400))));
        Assert.Equal(("tyre-size", "/sizes/4/measured/overallDiameterMm"), (f.Code, f.Path));
    }

    [Fact]
    public void Medidas_vacias_es_hallazgo_de_esquema() =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["sizes"]![4]!["measured"] = new JsonObject()))),
            f => f.Code == "schema");

    [Fact]
    public void Diagonal_con_las_mismas_cifras_es_otro_tamano() =>
        Assert.Empty(Validate((TestRegistry.Model, ModelWith(j => j["sizes"]!.AsArray().Add(Size("245/40 D18"))))));

    [Fact]
    public void Servicio_repetido()
    {
        var f = Assert.Single(Validate((TestRegistry.Model, ModelWith(j => j["sizes"]![2]!["service"]!.AsArray().Add("99Y")))));
        Assert.Equal(("duplicate-size", "/sizes/2/service/2"), (f.Code, f.Path));
    }

    [Fact]
    public void Mismo_tamano_con_otro_indice_de_carga_va_en_la_misma_entrada() =>
        Assert.Empty(Validate((TestRegistry.Model, ModelWith(j => j["sizes"]![1]!["service"]!.AsArray().Add("97W")))));

    [Fact]
    public void Modelo_guardado_con_otro_nombre_de_fichero()
    {
        var findings = Validate((TestRegistry.Model, null), ("models/example-make/other.json", File.ReadAllText(Path.Combine(TestRegistry.FixtureRoot, TestRegistry.Model))));
        Assert.Contains(findings, f => f.Code == "file-name" && f.File == "models/example-make/other.json");
    }

    [Fact]
    public void Marca_distinta_del_prefijo_del_id() =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["make"]!["id"] = "other-make"))),
            f => f.Code == "make-mismatch" && f.Path == "/make/id");

    [Fact]
    public void Misma_marca_descrita_de_otra_forma() =>
        Assert.Contains(Validate((Other, OtherModel(j => j["make"]!["names"]!["ja"] = "例"))),
            f => f.Code == "make-mismatch" && f.File == Other && f.Path == "/make");

    [Fact]
    public void Id_repetido()
    {
        var findings = Validate((Other, OtherModel(j => j["id"] = "example-make/example-tyre")));
        Assert.Contains(findings, f => f.Code == "duplicate-id" && f.Path == "/id");
    }

    [Fact]
    public void Uid_repetido() =>
        Assert.Contains(Validate((Other, OtherModel(j => j["uid"] = "01a19c89-ee4a-7000-8000-000000000001"))),
            f => f.Code == "duplicate-uid" && f.File == Other);

    [Fact]
    public void Uid_que_no_es_version_7() =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["uid"] = "01a19c89-ee4a-4000-8000-000000000001"))),
            f => f.Code == "uid-not-v7" && f.Path == "/uid");

    [Fact]
    public void Anos_invertidos() =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["years"] = new JsonObject { ["from"] = 2022, ["to"] = 2018 }))),
            f => f.Code == "years" && f.Path == "/years/to");

    [Fact]
    public void Sistema_externo_desconocido() =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["external"]![0]!["system"] = "elsewhere"))),
            f => f.Code == "system-unknown" && f.Path == "/external/0/system");

    [Fact]
    public void Id_externo_con_formato_incorrecto() =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["make"]!["external"]![0]!["id"] = "Q0"))),
            f => f.Code == "external-pattern" && f.Path == "/make/external/0/id");

    [Fact]
    public void Id_externo_repetido_entre_modelos()
    {
        var findings = Validate((Other, OtherModel(j => j["external"] = new JsonArray(
            new JsonObject { ["system"] = "wikidata", ["id"] = "Q999999999", ["scope"] = "model" }))));
        Assert.Contains(findings, f => f.Code == "duplicate-external" && f.File == Other && f.Path == "/external/0");
        Assert.DoesNotContain(findings, f => f.Path.StartsWith("/make", StringComparison.Ordinal));
    }

    [Fact]
    public void Procedencia_sin_fuente()
    {
        var findings = Validate((TestRegistry.Model, ModelWith(j =>
        {
            var p = j["provenance"]![0]!.AsObject();
            p.Remove("source");
            p.Remove("url");
        })));
        Assert.Contains(findings, f => f.Code == "provenance" && f.Path == "/provenance/0");
    }

    [Theory]
    [InlineData("CC-BY-SA-4.0")]
    [InlineData("CC-BY-NC-4.0")]
    public void Procedencia_con_licencia_incompatible(string licence) =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["provenance"]![1]!["licence"] = licence))),
            f => f.Code == "provenance" && f.Path == "/provenance/1/licence");

    [Fact]
    public void Cc_by_sin_atribucion() =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["provenance"]![1]!.AsObject().Remove("attribution")))),
            f => f.Code == "provenance" && f.Path == "/provenance/1");

    [Fact]
    public void Modelo_sin_categoria_es_valido() =>
        Assert.Empty(Validate((TestRegistry.Model, ModelWith(j => j.Remove("category")))));

    [Fact]
    public void Categoria_null_en_el_fichero_es_hallazgo_de_esquema() =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["category"] = null))),
            f => f.Code == "schema" && f.Path == "/category");

    [Fact]
    public void Procedencia_de_distribuidor_con_url_es_valida() =>
        Assert.Empty(Validate((TestRegistry.Model, ModelWith(j => j["provenance"]![0]!["method"] = "retailer"))));

    [Fact]
    public void Procedencia_de_distribuidor_sin_url()
    {
        var findings = Validate((TestRegistry.Model, ModelWith(j =>
        {
            var p = j["provenance"]![0]!.AsObject();
            p["method"] = "retailer";
            p.Remove("url");
        })));
        var f = Assert.Single(findings);
        Assert.Equal(("provenance", "/provenance/0"), (f.Code, f.Path));
    }

    [Fact]
    public void Procedencia_de_distribuidor_sin_fuente_ni_url() =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j =>
        {
            var p = j["provenance"]![0]!.AsObject();
            p["method"] = "retailer";
            p.Remove("source");
            p.Remove("url");
        }))), f => f.Code == "provenance" && f.Path == "/provenance/0");

    [Fact]
    public void Procedencia_medida_no_se_admite() =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["provenance"]![0]!["method"] = "measured"))),
            f => f.Code == "schema");

    [Theory]
    [InlineData("models/stray.txt")]
    [InlineData("models/example-make/notes.txt")]
    [InlineData("models/example-make/nested/x.json")]
    public void Fichero_fuera_de_sitio_es_hallazgo(string path) =>
        Assert.Contains(Validate((path, "x")), f => f.Code == "stray-file");

    [Fact]
    public void Readme_en_models_se_admite() =>
        Assert.Empty(Validate(("models/README.md", "Readme.\n")));

    [Fact]
    public void Json_roto_es_hallazgo_json() =>
        Assert.Contains(Validate((TestRegistry.Model, "{ \"uid\": ")), f => f.Code == "json" && f.File == TestRegistry.Model);

    [Fact]
    public void Propiedad_repetida_es_hallazgo_json() =>
        Assert.Contains(Validate((TestRegistry.Model, "{ \"uid\": \"a\", \"uid\": \"b\" }")), f => f.Code == "json");

    [Fact]
    public void Texto_con_caracteres_de_control_es_hallazgo_de_esquema() =>
        Assert.Contains(Validate((TestRegistry.Model, ModelWith(j => j["name"] = "Example\nTyre"))),
            f => f.Code == "schema" && f.Path == "/name");

    [Fact]
    public void Bom_utf8_es_hallazgo_json()
    {
        var text = File.ReadAllText(Path.Combine(TestRegistry.FixtureRoot, TestRegistry.Model));
        var root = TestRegistry.Create();
        File.WriteAllText(Path.Combine(root, TestRegistry.Model), text, new System.Text.UTF8Encoding(true));
        Assert.Contains(RegistryValidator.Validate(root), f => f.Code == "json" && f.File == TestRegistry.Model);
    }

    [Fact]
    public void Lista_de_sistemas_rota()
    {
        var findings = Validate(("schema/systems.json", "{ \"systems\": 1 }"));
        Assert.Contains(findings, f => f.Code == "systems" && f.File == "schema/systems.json");
    }
}
