# CreateStructures

Writeable C# / WPF ESAPI binary plug-in (`CreateStructures.esapi.dll`, `v1.2.0.0`) for **Varian ARIA v18.1 / Eclipse ESAPI v18.0** (.NET Framework 4.8, `x64`). Generates and modifies structures from multi-line clinical formulas and built-in commands via a minimal popup UI.

> **For Dosimetrists & Clinical Users:** See the plain-language step-by-step [Dosimetrist User Guide](DOSIMETRIST_GUIDE.md) (no coding background needed).

## Building & Testing on Windows (Visual Studio Community)

1. Open `CreateStructures.sln` in **Visual Studio Community** (do not use *Open a local folder*).
2. Select `Debug | x64` or `Release | x64` (configured in `CreateStructures.csproj` with ESAPI references pointing to `C:\Program Files\Varian\RTM\18.1\esapi\API\`).
3. Build (`Ctrl+Shift+B`) to produce `bin\x64\Debug\CreateStructures.esapi.dll` or `bin\x64\Release\CreateStructures.esapi.dll`.
4. To run unit tests (`CreateStructures.Tests`), set **Test → Processor Architecture for AnyCPU Projects → x64** and click **Run All** in **Test Explorer** (`Ctrl+E, T`).

## Quick Reference

### Formula Syntax
```text
NewStructureID = Expression [Code=..., Type=..., Color=..., High_Resolution=...]
```
- **Defaults:** `Code=Control Region`, `Type=CONTROL`, `Color=random`, `High_Resolution=true` when all inputs are PTVs (`DicomType == "PTV"` and ID starting with `"PTV"`), otherwise `false`.
- **Existing structures:** Formulas, `srs_wire`, and `autocrop` replace existing structures directly without prompting. Standalone `isodose` and `CI` auto-increment their index suffix.
- **Operators:** `+` (union), `-` (subtraction, requires spaces around `-`), `&` / `&&` (intersection).
- **Margins & Shells:** `Margin(CTV, 5mm)`, postfix `CTV + 5 mm` / `CTV - 5 mm` (binds tightly before `&`, `+`, `-`), orientation-aware `AsymMargin(CTV, Outer/Inner, L=..., R=..., A=..., P=..., S=..., I=...)`, and `Ring(PTV, inner=0.5cm, outer=2cm)`.
- **Wildcards:** `PTV*`, `CTV*`, `GTV*`, `ITV*` (unions all matching non-empty structures).

### Built-in Commands
- **`isodose`** — Converts plan isodose levels (relative `%` via `DoseValuePresentation.Relative`, or absolute `cGy`/`Gy` via `DoseValuePresentation.Absolute`) into structures (`D100%`, `D3200cGy`, `D2500cGy`, auto-incrementing on collision). Supports defaults (`isodose` → `100%`), multi-level lists (`isodose(50%, 95%, 100%, 105%)`), explicit assignment (`dose_100%abc = isodose`), and inline use in formulas (`Hotspot = isodose(105%) & PTV`).
- **`autocrop(dose_gradient = 2)`** — Discrete `dose_gradient` levels: `0` (4%), `1` (6%), `2` (8%, default). Unions same-dose PTVs (`PTVXXXX_Site` / `PTV_XXXX`) and crops each lower dose level from all higher levels into `zPTV<dose>_opt` (`Type=CONTROL`, `High_Resolution=true`), leaving the highest dose uncropped.
- **`CI(PTV, Dose)`** — Creates synchronized `DXXXXcGyn`, `NS_HDSpilln`, and `NS_CSn` from the active plan's calculated dose.
- **`srs_wire`** — Extracts high-HU skin wires (`900–30000 HU`) on `Brain` slices (`NS_Wires`), creates `Body_Identify = BODY + NS_Wires`, and updates `BODY = BODY - NS_Wires` at standard resolution.

See [SPEC.md](SPEC.md) for the complete specification.

## Disclaimer & License

> **Disclaimer:** This software is provided **"AS IS"**, without warranty of any kind, express or implied. It is **not** a cleared or certified medical device. Anyone who uses, modifies, or deploys this script assumes full responsibility for verifying and validating all generated structures, contours, and outputs before any clinical use. The author assumes no responsibility or liability for any errors, omissions, data loss, or clinical consequences arising from the use of this code.

Copyright © 2026 Xueyan Lu — Licensed under the [MIT License](LICENSE).
