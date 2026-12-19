# AGENTS.md — OptStructures (ESAPI v18.0 / ARIA v18.1)

## Project Overview
- **What this is:** Writeable C# / WPF binary plug-in (`OptStructures.cs` → `OptStructures.esapi.dll`, `v1.2.0.0`, `.NET Framework 4.8`, `x64`) for **Varian Eclipse / ESAPI v18.0** and **ARIA v18.1**.
- **Audience:** Dosimetrists creating and modifying planning/optimization structures via a keyboard-first multi-line popup UI.
- **Build & Test (Windows):**
  - Solution / projects: `OptStructures.sln`, `OptStructures.csproj`, `OptStructures.Tests\OptStructures.Tests.csproj` (ESAPI DLLs at `C:\Program Files\Varian\RTM\18.1\esapi\API\`).
  - Build: `MSBuild.exe OptStructures.sln /p:Configuration=Debug /p:Platform=x64 /p:UseSharedCompilation=false` (and `Release|x64`).
  - Test: `vstest.console.exe OptStructures.Tests\bin\x64\Debug\OptStructures.Tests.dll /Platform:x64`.
  - Do **not** run `dotnet build` on macOS; ignore missing `VMS.TPS.*` / `System.Windows` diagnostics on macOS.
- **Local ESAPI API Docs:** `C:\Program Files\Varian\RTM\18.1\esapi\API\VMS.TPS.Common.Model.API.xml` and `VMS.TPS.Common.Model.Types.xml` (or gitignored `docs/`). Always verify ESAPI signatures there — never invent ESAPI members.

---

## Strict ESAPI & Coding Rules
1. **Writeable script:** Keep `[assembly: ESAPIScript(IsWriteable = true)]` and call `context.Patient.BeginModifications()` before modifying structures.
2. **Namespace & imports:** Keep all script code in `namespace VMS.TPS` (`public class Script`), 4-space indentation, and keep `using Image = VMS.TPS.Common.Model.API.Image;` at top of `OptStructures.cs` to avoid `CS0104` ambiguity with `System.Windows.Controls.Image`.
3. **16-character ID limit:** Eclipse enforces a hard 16-character limit on `Structure.Id`. Validate or cap all generated IDs.
4. **50 mm margin limit:** ESAPI `Margin()` and `AsymmetricMargin()` enforce a 50 mm per-call limit; always chain steps ≤ 50 mm.
5. **Non-destructive resolution handling:**
   - Never alter the resolution of existing input structures (e.g., keep `BODY` standard-resolution).
   - Guard `ConvertToHighResolution()` with `CanConvertToHighResolution()` (for `<= 256x256` images).
   - Share temporary `_TMP_*` resolution copies across statements via `RunCache` (invalidating a structure's cached copy immediately if it is modified or removed) and clean up all temps in a `finally` block at the end of `Execute()`.
   - For `High_Resolution=false`, downsample high-res inputs via slice contour copy (fast-path single-contour slices; use even/odd nesting depth for holes).
6. **Isodose conversion & EBP refresh safety:**
   - Always convert isodose into a temporary structure (`tmpDose`) using `DoseValuePresentation.Relative` (for `%`) or `DoseValuePresentation.Absolute` matching `plan.Dose.DoseMax3D.Unit` (for `cGy`/`Gy`), restoring `plan.DoseValuePresentation` in `finally`.
   - Assign the final target via **`target.SegmentVolume = tmpDose.SegmentVolume;`** so Eclipse External Beam Planning immediately recognizes the non-empty structure (avoiding the EBP quirk where `ConvertDoseLevelToStructure` appears empty until switching to Contouring).
7. **Numeric & privacy safety:**
   - Always parse/format numbers with `CultureInfo.InvariantCulture`.
   - Never commit hospital/clinic UNC paths (`OptStructures.config.txt`, `OptStructures_templates.txt` are gitignored) and never write plain-text `Patient.Id` / PHI to disk (`Load Last Input` keys by SHA-256 hash of `Patient.Id`).
8. **PTV definitions:**
   - Input PTV check (`IsPtvStructure`): `DicomType == "PTV"` AND `Id` starts with `"PTV"` (case-insensitive).
   - Existing LHS PTV preservation (`IsPtvNamedId`): if the LHS target starts with `"PTV"` (case-insensitive) and already exists, preserve its existing `Color`, `IsHighResolution`, and `DicomType` unless explicitly overridden in `[ ... ]`.

---

## Functional Specification

### 1. User Interface (`ShowFormulaInputWindow`)
- **Editor:** Multi-line `TextBox` pre-seeded with 5 active lines (caret on Line 1); pressing `↓` on the last line automatically adds a new line. Supports `#` / `//` comments and `;` separators. Explicit light-theme WPF templates override Eclipse's dark styling.
- **VS Code–Style Snippet Autocomplete (`ListBox`):**
  - Structures from active `StructureSet` (uses `HasSegment` on startup for speed; auto-quotes names with spaces/leading digits; ranks contoured structures ahead of `(empty)`) + LHS structures defined on earlier lines (`(defined above)`) + built-in functions/commands/wildcards.
  - Context-aware `[ ... ]` options autocomplete: typing `[` lists `High_Resolution=true/false`, `Type=`, `Color=`, `Code=`; selecting `Type=`/`Color=`/`Code=` auto-retriggers valid values.
  - `Ctrl+Space` manually triggers autocomplete anywhere (including empty tokens or selected snippet placeholders).
  - Snippet Tab-stops (`Tab` / `Shift+Tab` / `Esc`) for multi-field templates:
    - Single self-explanatory parameter → positional: `Margin(structure, 0mm)`, `isodose` (4 choices: `107%`, `100%` [editable], `95%`, active plan's 100% absolute dose e.g. `5000cGy` [editable]), `autocrop` (3 direct choices: `autocrop(0)` [wide: 4%/mm, default], `autocrop(1)` [medium: 6%/mm], `autocrop(2)` [tight: 8%/mm]).
    - 2+ order-sensitive parameters → named: `Ring(structure, outer=0mm, inner=0mm) & BODY`, `AsymMargin` (2 direct choices: `Outer` `[expand]` and `Inner` `[shrink]`), `CI(PTV=..., Dose=...)` (smart pre-fill from single PTV name & PTV/plan 100% dose).
- **Clinic Site Templates:** Loaded asynchronously on a background thread from `OptStructures_templates.txt` next to `OptStructures.esapi.dll` (or custom path in gitignored `OptStructures.config.txt`). Triggered keyboard-first via `@` in the editor or `Alt+T` / bottom-left **Templates** dropdown (appends on a new line).
- **Bottom-left buttons:** **Help** (modeless copyable examples window), **Templates (`Alt+T`)** (hidden if none loaded), **Load Last Input** (hidden unless saved SHA-256 `Patient.Id` matches).

### 2. Formula Engine & Defaults
- Syntax: `NewStructureID = Expression [Code=..., Type=..., Color=..., High_Resolution=...]`
- Defaults: `Code=Control Region`, `Type=CONTROL`, `Color=random` (Fisher–Yates shuffled without repeat per run from 16 CT-visible non-target colors, excluding Gray/Black/White and reserving Red/Orange for targets), `High_Resolution=true` when all inputs are PTVs (otherwise `false`; preserved for existing `PTV*` LHS).
- Operators & functions: `+` (union), ` - ` (subtraction, requires spaces), `&`/`&&` (intersection), postfix `CTV + 5mm` / `CTV - 3mm`, `Margin(...)`, orientation-aware `AsymMargin(CTV, Outer/Inner, L/R/A/P/S/I=...)`, Extract Wall–aligned `Ring(structure, outer, inner)` (`outer > 0` outward, `inner > 0` inward, `Margin(+outer) - Margin(-inner)`, valid when `outer + inner > 0`), wildcards `PTV*`/`CTV*`/`GTV*`/`ITV*`.
- Replacement policy: Formulas, `srs_wire`, `autocrop`, and assigned `NewID = isodose(...)` replace existing structures directly; standalone `isodose` and `CI` preserve existing structures by auto-incrementing their index suffix.

### 3. Built-in Commands
- **`srs_wire`:** Extracts `900–30000 HU` skin wires (≥ 2 connected pixels, scanline-rasterized inside `BODY+5mm - BODY-3mm` on `Brain` slices) into `NS_Wires` (`CONTROL`, DeepSkyBlue, guaranteed `High_Resolution=true`), creates `Body_Identify = BODY + NS_Wires` (`ORGAN`, Brown, `High_Resolution=true`), and updates `BODY = BODY - NS_Wires` at standard resolution.
- **`autocrop`:** Default `0` (`4%/mm`); accepts `0`/`1`/`2` or `4%`/`6%`/`8%` (and `gradient = ...`). Reads dose from `PTVXXXX_Site` / `PTV_XXXX` (`DicomType == "PTV"`), unions same-dose PTVs, crops each lower level from all higher levels using `(HighDose - LowDose) / (HighDose * gradient)`, outputs `zPTV<dose>_opt` (`CONTROL`, `High_Resolution=true`).
- **`CI`:** Requires calculated plan dose. Creates synchronized `DXXXXcGyn`, `NS_HDSpilln = DXXXXcGyn - PTV` (`HighRes`), and `NS_CSn = PTV - DXXXXcGyn` (`HighRes`).
- **`isodose`:** Requires calculated plan dose. Strictly at most 1 dose level per call (`isodose` defaults to `100%`; accepts `%`, `cGy`, `Gy`; positional or `dose=`/`level=`; standalone `D100%`/`D3200cGy` auto-incrementing, explicit `NewID = isodose(...)`, or inline operand).
- **`HI(HS = 110%, CS = 95%)`:** Planned (currently logs a notice).

