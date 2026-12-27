# Icons: Microsoft Fluent UI System Icons

The app's icons (`controls:Icon`, docs/design-system.md 4.2) are Microsoft's Fluent UI System Icons, the icon family of Windows 11. They are
vector path data compiled into `Lifestream.exe` (`src/Lifestream.Desktop/Controls/IconData.cs`), not a font.

## Source and licence

| | |
|---|---|
| Icons | Fluent UI System Icons, npm package `@fluentui/svg-icons` version `1.1.348` (published 2026-12-09) |
| Source | `https://cdn.jsdelivr.net/npm/@fluentui/svg-icons@1.1.348/icons/<name>_<16/20/24>_<regular/filled>.svg`; upstream https://github.com/microsoft/fluentui-system-icons |
| Licence | MIT License, copyright (c) 2020 Microsoft Corporation, in `tools/icons/fluent/LICENSE` (the package ships no licence file; copied from the repository's `LICENSE` at commit `06f559c29c761ca979894d07a14b3a44c94a24d1`, SHA-256 `69BC45DC42B9ACB96A69823ADBC6AE538374E3C0BDE169B855B32C48EAAEF52F` with the upstream LF line endings) |

The MIT licence allows this use on condition that the copyright notice and the permission notice are included in all copies or substantial
portions. The notice is in `LICENSE` beside the SVGs and in the header of the generated `IconData.cs`.

## Files

- `fluent-map.json`: the package version and, for every `IconKind`, the Fluent icon name (without size and variant).
- `fluent/`: the SVGs the app uses, as downloaded (each kind on every grid the set draws it on, 16, 20 and 24 px, `_regular` and `_filled`), and `LICENSE`.
- `generate-icon-data.py`: writes `src/Lifestream.Desktop/Controls/IconData.cs` from the two above. No network.

## Add or change an icon

1. Find the icon on https://github.com/microsoft/fluentui-system-icons (or in the package listing). Prefer meaning over shape.
2. Download its `_regular` and `_filled` SVGs for 24 px (required) and for 16 and 20 px where the set has them, from the pinned version, into `fluent/`:
   `curl -sfS -o tools/icons/fluent/<name>_24_regular.svg https://cdn.jsdelivr.net/npm/@fluentui/svg-icons@1.1.348/icons/<name>_24_regular.svg`.
   When moving to a newer version, pick one published at least two weeks earlier, download every file in the map again and update the version in
   `fluent-map.json` and in this file.
3. Add `"<Kind>": "<name>"` to `fluent-map.json` (a new kind goes at the end, so the existing enum values keep their numbers).
4. Run `python -I tools/icons/generate-icon-data.py` (needs fontTools 4.x) from the repo root, and commit the SVGs, the map and `IconData.cs`.
   `tests/Lifestream.Desktop.Tests/IconTests.cs` checks that every kind has both variants on the 24 grid, inside the box, and that the files are saved.
