# Copilot Instructions — ESAPI Structure Formula Generator

## Project Overview
- **What this is:** Writeable C# / WPF binary plug-in (`CreateStructures.cs` -> `CreateStructures.esapi.dll`, `v1.2.0.0`) for **Varian Eclipse / ESAPI v18.0** and **ARIA v18.1** (.NET Framework 4.8).
- **Purpose:** Lets clinical users generate and modify structures via a minimal formula/command popup (Boolean ops, margins, rings, wildcards, `srs_wire`, `autocrop`, `CI`, `isodose`, and planned `HI`).
- **Development environment:** Edited in VS Code (macOS or Windows) and compiled via `CreateStructures.sln` / `CreateStructures.csproj` (`x64`, ESAPI DLLs at `C:\Program Files\Varian\RTM\18.1\esapi\API\`) into `CreateStructures.esapi.dll` in **Visual Studio Community on Windows**. Do **not** run `dotnet build` on macOS, and ignore missing `VMS.TPS.*` / `System.Windows` diagnostics on macOS.
- **Full specification:** Refer to `SPEC.md` for complete syntax, command formulas, edge cases, and planned features. Refer to local ESAPI XML docs in `docs/` (`VMS.TPS.Common.Model.API.xml`, `VMS.TPS.Common.Model.Types.xml`) when verifying API signatures.

## Strict ESAPI & C# Rules
- **Writeable script:** Always keep `[assembly: ESAPIScript(IsWriteable = true)]` and call `context.Patient.BeginModifications()` before modifying structures.
- **API compliance:** Use **ONLY** verified ESAPI v18.0/18.1 classes, properties, and methods from the two ESAPI XML files. Never guess or invent ESAPI members.
- **16-character ID limit:** Eclipse enforces a hard 16-character limit on `Structure.Id`. Validate or safely cap all generated IDs.
- **50 mm margin limit:** ESAPI `Margin()` and `AsymmetricMargin()` enforce a 50 mm per-call limit; always chain steps $\le 50\text{ mm}$.
- **Non-destructive resolution handling:** Never alter the resolution of existing input structures (e.g., keep `BODY` standard-resolution). Guard `ConvertToHighResolution()` with `CanConvertToHighResolution()` (for `<= 256x256` images), and keep temporary `_TMP_*` structures alive until *after* `target.SegmentVolume` is assigned before cleaning them up in a `finally` block.
  - For `High_Resolution=true`: upsample standard-res operands via temporary `CONTROL` structures (`ConvertToHighResolution()`), evaluate, and remove temps in a `finally` block.
  - For `High_Resolution=false`: downsample high-res operands via temporary standard-res `CONTROL` structures (copying outer contours and interior holes slice-by-slice), evaluate, and remove temps in a `finally` block.
- **Isodose conversion safety:** Before `ConvertDoseLevelToStructure()`, temporarily set `plan.DoseValuePresentation = DoseValuePresentation.Absolute`, match `plan.Dose.DoseMax3D.Unit` (`Gy` vs. `cGy`), and restore the original presentation in `finally`.
- **Numeric safety:** Always parse and format numbers with `CultureInfo.InvariantCulture`.
- **PTV definition:** Unless explicitly stated otherwise, a "PTV structure" means `DicomType == "PTV"` AND `Id` starting with `"PTV"` (case-insensitive).

## Coding & Workflow Conventions
- Keep all code in `namespace VMS.TPS` (`public class Script`) with 4-space indentation and clear section comments.
- Keep the popup input text box **blank** on launch; keep syntax guides and examples in C# header comments and `SPEC.md`.
- Always clean up temporary `_TMP_*` structures in `finally` blocks.
- Keep `using Image = VMS.TPS.Common.Model.API.Image;` at the top of `CreateStructures.cs` to avoid `CS0104` ambiguity with `System.Windows.Controls.Image`.
- If a requirement or ESAPI method signature is ambiguous, ask clarifying questions before editing code.