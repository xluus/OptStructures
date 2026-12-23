# OptStructures

Writeable C# / WPF ESAPI binary plug-in (`OptStructures.esapi.dll`, `v1.2.*`) for **Varian ARIA v18.1 / Eclipse ESAPI v18.0** (.NET Framework 4.8, `x64`), built specifically for dosimetrists to generate and modify planning/optimization structures from multi-line clinical formulas and built-in commands via a keyboard-first popup UI.

> **For Dosimetrists & Clinical Users:** See the plain-language step-by-step [Dosimetrist User Guide](DOSIMETRIST_GUIDE.md) (no coding background needed).

## Building & Testing on Windows (Visual Studio Community)

1. Open `OptStructures.sln` in **Visual Studio Community** (do not use *Open a local folder*).
2. Select `Debug | x64` or `Release | x64` (configured in `OptStructures.csproj` with ESAPI references pointing to `C:\Program Files\Varian\RTM\18.1\esapi\API\`).
3. Build (`Ctrl+Shift+B`) to produce `bin\x64\Debug\OptStructures.esapi.dll` or `bin\x64\Release\OptStructures.esapi.dll`.
4. To run unit tests (`OptStructures.Tests`), set **Test → Processor Architecture for AnyCPU Projects → x64** and click **Run All** in **Test Explorer** (`Ctrl+E, T`).

## Quick Reference

### Formula Syntax
```text
NewStructureID = Expression [Code=..., Type=..., Color=..., High_Resolution=...]
```
- **Editor UX:** Starts with 5 active lines (press `↓` anytime to move down or add a new line at the bottom), bright-yellow background highlighting on unidentified/empty RHS variables (especially handy right after inserting a template; press `Ctrl+Space` inside any yellow name to auto-select & replace it from autocomplete, non-blocking on **Run**), VS Code–style snippet autocomplete (`Tab`/`Shift+Tab`, `Ctrl+Space` manual trigger, `[...]` option key/value autocomplete, earlier-line `(defined above)` suggestions, empty structures hidden), **Templates (`Alt+T` / `@`)**, **Load Last Input** (patient-matched via SHA-256 hash), and **Help**.
- **Defaults:** `Code=Control Region`, `Type=CONTROL`, `Color=random` (shuffled without repeat per run from 16 CT-visible non-target colors — avoids Gray/Black/White and reserves Red/Orange for targets), `High_Resolution=true` when all inputs are PTVs (`DicomType == "PTV"` and ID starting with `"PTV"`), otherwise `false`. If an existing structure on the LHS **also appears on the RHS** (e.g., `BODY = BODY - NS_Wires`, `Brainstem = Brainstem - PTV`) or starts with `PTV`, its current `Color`, `Type`, and `High_Resolution` are preserved unless explicitly overridden in `[ ... ]`.
- **Existing structures:** Formulas, `srs_wire`, and `autocrop` replace existing structures directly without prompting. Standalone `isodose` and `CI` auto-increment their index suffix.
- **Operators:** `+` (union), `-` (subtraction, requires spaces around `-`), `&` / `&&` (intersection).
- **Margins & Shells:** `Margin(CTV, 5mm)`, postfix `CTV + 5 mm` / `CTV - 5 mm` (binds tightly before `&`, `+`, `-`), orientation-aware `AsymMargin(CTV, Outer/Inner, L=..., R=..., A=..., P=..., S=..., I=...)`, and Eclipse Extract Wall–compatible `Ring(BODY, outer=0cm, inner=0.3cm)` / `Ring(PTV, outer=2cm, inner=-0.5cm)` (positional order: `outer, inner`; positive `inner` moves inward).
- **Wildcards:** `PTV*`, `CTV*`, `GTV*`, `ITV*` (unions all matching non-empty structures).

### Built-in Commands
- **`isodose(100%)`** — Converts a plan isodose level (1 dose per call; relative `%` via `DoseValuePresentation.Relative`, or absolute `cGy`/`Gy` via `DoseValuePresentation.Absolute`) into a structure (`D100%`, `D3200cGy`, `D2500cGy`, auto-incrementing on collision). Autocomplete lists 4 compact choices: `107%`, `100%`, `95%`, and the active plan's 100% absolute dose (e.g., `5000cGy`). Supports defaults (`isodose` → `100%`), explicit assignment (`dose_100%abc = isodose`), and inline use in formulas (`Hotspot = isodose(105%) & PTV`).
- **`autocrop(0)`** — Autocomplete offers 3 direct choices: `autocrop(0)` (wide: `4%/mm`, default), `autocrop(1)` (medium: `6%/mm`), and `autocrop(2)` (tight: `8%/mm`); also accepts `4%`/`6%`/`8%` and `gradient = ...`. Unions same-dose PTVs (`PTVXXXX_Site` / `PTV_XXXX`) and crops each lower dose level from all higher levels into `zPTV<dose>_opt` (`Type=CONTROL`, `High_Resolution=true`), leaving the highest dose uncropped.
- **`CI(PTV=..., Dose=...)`** — Creates synchronized `DXXXXcGyn`, `NS_HDSpilln`, and `NS_CSn` from the active plan's calculated dose.
- **`srs_wire`** — Extracts the single continuous open-face SRS mask wire (`900–30000 HU`) using **3D Seed-and-Grow connected-component tracking** (seeded on `Brain` slices and tracked continuously down past the nose/mouth/chin without clipping; automatically excludes disconnected skull clips and baseplate hardware) into `NS_Wires` (always `High_Resolution=true`), creates `Body_Identify = BODY + NS_Wires`, and updates `BODY = BODY - NS_Wires` at standard resolution.

### Clinic Templates (Optional Shared Presets)
- **Cleanest setup (recommended on a shared script server):** Create an `OptStructures\` subfolder next to `OptStructures.esapi.dll` and copy [OptStructures_templates.example.txt](OptStructures_templates.example.txt) there as `OptStructures\OptStructures_templates.txt` (gitignored). *(Files placed directly next to the DLL also continue to work as a fallback.)*
- **Custom / multiple template files (optional):** To point to one or more shared/personal files (e.g., clinic + personal presets), place a gitignored `OptStructures\OptStructures.config.txt` with one path per line (see [OptStructures.config.example.txt](OptStructures.config.example.txt)). Files load in parallel in the background; all presets are kept and duplicate names are automatically labeled by file name (e.g., `H&N SIB (Clinic)`, `H&N SIB (jsmith)`).
- Templates load asynchronously in the background (zero UI delay if offline) and can be inserted keyboard-first by typing **`@`** in the editor (e.g., `@` or `@Brain`) or via **`Alt+T`** / the **Templates** dropdown (appends safely on a new line).

See [DOSIMETRIST_GUIDE.md](DOSIMETRIST_GUIDE.md) for clinical examples and [AGENTS.md](AGENTS.md) for developer/ESAPI technical rules.

## Disclaimer & License

> **Disclaimer:** This software is provided **"AS IS"**, without warranty of any kind, express or implied. It is **not** a cleared or certified medical device. Anyone who uses, modifies, or deploys this script assumes full responsibility for verifying and validating all generated structures, contours, and outputs before any clinical use. The author assumes no responsibility or liability for any errors, omissions, data loss, or clinical consequences arising from the use of this code.

Copyright © 2026 Xueyan Lu — Licensed under the [MIT License](LICENSE).
