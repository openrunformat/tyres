# Open Run Format tyre registry

An open registry of tyre makes, models and sizes for [Open Run Format](https://github.com/openrunformat/spec). Each
tyre model has a stable, human-readable id and a permanent `uid`, a category (street, track-day, slick, wet, winter) and
the sizes it is made in, each written in one notation. Applications use the registry to name the tyres of a setup or a
session the same way, whatever application wrote it, and the
[vehicle registry](https://github.com/openrunformat/vehicles) uses it to name the tyres a car is approved with.

## Identifiers

| Example | Meaning |
|---|---|
| `michelin` | Make id: 2 to 32 characters (`a-z`, `0-9`, single `-`) |
| `michelin/pilot-sport-cup-2` | Model id: make id, `/`, model name with the same rules (2 to 48 characters) |
| `265/35 R20` | A size in the registry's notation (see [CONTRIBUTING.md](CONTRIBUTING.md#sizes)): metric, racing (`27/65 R18`) or inch (`20.0x7.0 D13`, `6.00 D13`). ZR and a parenthesised `(99Y)` are flags of the size, and load index and speed symbol, such as `99Y`, are listed apart |
| `s265/694 R20` | The canonical key of a size, built from its values in millimetres; compare sizes by key |

Model ids and `uid` values (UUID version 7) never change once published: other registries and files link to the id.

## Layout of this repository

| Path | Content |
|---|---|
| `models/<make>/<model>.json` | One file per tyre model, described by `schema/model.schema.json` |
| `schema/` | JSON schemas of a model file and of the index; `systems.json` lists accepted external id systems |
| `dist/index.json` | Generated index of the whole registry (never edited by hand) |
| `tools/` | `orf-tyres`, the validator and index generator (.NET) |
| `.github/` | Continuous integration: validation of every pull request and regeneration of the index |
| `tests/fixtures/` | A synthetic registry used by the tests |

## Index

Applications download one file, `dist/index.json`:
`https://raw.githubusercontent.com/openrunformat/tyres/main/dist/index.json`.
Its shape is described by [`schema/index.schema.json`](schema/index.schema.json). It contains every model with its make,
category (or `null` when no source gives one), years (or `null`) and sizes. Each size keeps the text the maker prints
(in the registry's notation) and, in addition, its values in millimetres: `key`, `form` (`metric`, `racing` or
category (or `null` when no source gives one), years (or `null`) and sizes. Each size keeps the text the maker prints
(in the registry's notation) and, in addition, its values in millimetres: `key`, `form` (`metric`, `racing` or
`inch`), `construction` (`radial`, `bias` or `bias-belted`), `sectionWidthMm`, `treadWidthMm` or `nominalWidthMm`,
`diameterMm`, `aspect`, `rimIn`, `rimMm`, the `zr` and `above300` flags, the `measured` dimensions when a maker's
table gives them, and its service descriptions. Compare sizes by `key`, never by text. Contributor details stay in the
model files; the index keeps only the attribution texts of the sources, and `sourceQuality` says whether the facts
rest on a maker's document (`official`), another public source (`published`) or only a distributor's catalogue
(`retailer`). The index `version` changes whenever its shape changes.

## Commands

Requires the .NET SDK named in `global.json`.

```sh
dotnet run --project tools/OrfTyres -- validate .                       # check every file of the registry
dotnet run --project tools/OrfTyres -- index . --generated-at <ISO-8601>  # write dist/index.json
dotnet run --project tools/OrfTyres -- uid                              # print a new uid
dotnet test --solution tools/OrfTyres.sln                               # run the tool's tests
```

Besides the schema, `validate` checks that ids and uids are unique, that each file sits where its id says, that every
model of a make repeats the same `make` block, that every size follows the normalised form and that sources can be
checked and have a compatible licence.

Each problem is reported as `<file>:<JSON pointer>: <code>: <message>`. The codes are:

| Code | Problem |
|---|---|
| `json` | The file is not valid UTF-8 JSON, or a property appears twice |
| `schema` | A model file does not match `schema/model.schema.json`, or a text or property name holds control characters |
| `systems` | `schema/systems.json` cannot be used |
| `stray-file` | A file that does not belong where it is |
| `file-name` | A file is not stored under the name its id requires |
| `make-mismatch` | The `make` block does not match the id, or differs between files of the same make |
| `duplicate-id` | A model id appears more than once |
| `duplicate-uid` | A uid appears more than once |
| `uid-not-v7` | A uid is not a UUID version 7 |
| `years` | A model ends before it starts |
| `tyre-size` | A size the schema accepts but the rules do not (rim out of range, numbers that cannot belong to a tyre, a measured diameter smaller than the rim), or `zr` or `above300` where they do not apply |
| `duplicate-size` | The same size (same key, even in another notation) or the same service description is listed twice in a model |
| `provenance` | A source is repeated, cannot be checked, or has an incompatible licence or no attribution |
| `system-unknown` | An external id names a system not listed in `schema/systems.json` |
| `external-pattern` | An external id does not follow the pattern of its system |
| `duplicate-external` | The same external id is linked twice |

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md).

## Licences

- **Data** — `models/`, `schema/`, `dist/` and `tests/fixtures/` — and this documentation are dedicated to the public
  domain under CC0-1.0 (see [`LICENSE`](LICENSE)). By contributing data you dedicate it under CC0-1.0 too.
- **Code** — `tools/` and the continuous integration in `.github/` — is licensed under the Apache License 2.0 (see
  [`tools/LICENSE`](tools/LICENSE) and [`tools/NOTICE`](tools/NOTICE)).

The registry records facts (names, categories and sizes) read from public sources; it copies no text, pictures or
databases from them. Make and model names are used only to identify the tyres; they belong to their owners. The registry
is not affiliated with or endorsed by any tyre or vehicle manufacturer.
