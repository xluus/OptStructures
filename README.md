# CreateStructures

Writeable C# / WPF ESAPI binary plug-in (`CreateStructures.esapi.dll`, `v1.2.0.0`) for **Varian ARIA v18.1 / Eclipse ESAPI v18.0** (.NET Framework 4.8, `x64`). Generates and modifies structures from multi-line clinical formulas and built-in commands via a minimal popup UI.

## Building on Windows (Visual Studio Community)

1. Open `CreateStructures.sln` in **Visual Studio Community** (do not use *Open a local folder*).
2. Select `Debug | x64` or `Release | x64` (configured in `CreateStructures.csproj` with ESAPI references pointing to `C:\Program Files\Varian\RTM\18.1\esapi\API\`).
3. Build (`Ctrl+Shift+B`) to produce `bin\x64\Debug\CreateStructures.esapi.dll` or `bin\x64\Release\CreateStructures.esapi.dll`.

## Quick Reference

### Formula Syntax
```text
NewStructureID = Expression [Code=..., Type=..., Color=..., High_Resolution=...]
```
- **Defaults:** `Code=Control Region`, `Type=CONTROL`, `Color=random`, `High_Resolution=true` when all inputs are PTVs (`DicomType == "PTV"` and ID starting with `"PTV"`), otherwise `false`.
- **Operators:** `+` (union), `-` (subtraction, requires spaces around `-`), `&` / `&&` (intersection).
- **Margins & Shells:** `Margin(CTV, 5mm)`, postfix `CTV + 5 mm` / `CTV - 5 mm` (binds tightly before `&`, `+`, `-`), orientation-aware `AsymMargin(CTV, Outer/Inner, L=..., R=..., A=..., P=..., S=..., I=...)`, and `Ring(PTV, inner=0.5cm, outer=2cm)`.
- **Wildcards:** `PTV*`, `CTV*`, `GTV*`, `ITV*` (unions all matching non-empty structures).

### Built-in Commands
- **`srs_wire`** — Extracts high-HU skin wires (`900–30000 HU`) on `Brain` slices (`NS_Wires`), creates `Body_Identify = BODY + NS_Wires`, and updates `BODY = BODY - NS_Wires` at standard resolution.
- **`autocropptv(dose_gradient = 2)`** — Discrete `dose_gradient` levels: `0` (4%), `1` (6%), `2` (8%, default). Unions same-dose PTVs (`PTVXXXX_Site` / `PTV_XXXX`) and crops each lower dose level from all higher levels into `zPTV<dose>_opt` (`Type=CONTROL`, `High_Resolution=true`), leaving the highest dose uncropped.
- **`CI(PTV, Dose)`** — Creates synchronized `DXXXXcGyn`, `NS_HDSpilln`, and `NS_CSn` from the active plan's calculated dose.

See [SPEC.md](SPEC.md) for the complete specification.

Writeable C# / WPF ESAPI binary plug-in (`CreateStructures.esapi.dll`, `v1.2.0.0`) for **Varian ARIA v18.1 / Eclipse ESAPI v18.0** (.NET Framework 4.8, `x64`). Generates and modifies structures from multi-line clinical formulas and built-in commands via a minimal popup UI.

## Building on Windows (Visual Studio Community)

1. Open `CreateStructures.sln` in **Visual Studio Community** (do not use *Open a local folder*).
2. Select `Debug | x64` or `Release | x64` (configured in `CreateStructures.csproj` with ESAPI references pointing to `C:\Program Files\Varian\RTM\18.1\esapi\API\`).
3. Build (`Ctrl+Shift+B`) to produce `bin\x64\Debug\CreateStructures.esapi.dll` or `bin\x64\Release\CreateStructures.esapi.dll`.

## Quick Reference

### Formula Syntax
```text
NewStructureID = Expression [Code=..., Type=..., Color=..., High_Resolution=...]
```
- **Defaults:** `Code=Control Region`, `Type=CONTROL`, `Color=random`, `High_Resolution=true` when all inputs are PTVs (`DicomType == "PTV"` and ID starting with `"PTV"`), otherwise `false`.
- **Operators:** `+` (union), `-` (subtraction, requires spaces around `-`), `&` / `&&` (intersection).
- **Margins & Shells:** `Margin(CTV, 5mm)`, postfix `CTV + 5 mm` / `CTV - 5 mm` (binds tightly before `&`, `+`, `-`), orientation-aware `AsymMargin(CTV, Outer/Inner, L=..., R=..., A=..., P=..., S=..., I=...)`, and `Ring(PTV, inner=0.5cm, outer=2cm)`.
- **Wildcards:** `PTV*`, `CTV*`, `GTV*`, `ITV*` (unions all matching non-empty structures).

### Built-in Commands
- **`srs_wire`** — Extracts high-HU skin wires (`900–30000 HU`) on `Brain` slices (`NS_Wires`), creates `Body_Identify = BODY + NS_Wires`, and updates `BODY = BODY - NS_Wires` at standard resolution.
- **`autocropptv(dose_gradient = 2)`** — Discrete `dose_gradient` levels: `0` (4%), `1` (6%), `2` (8%, default). Unions same-dose PTVs (`PTVXXXX_Site` / `PTV_XXXX`) and crops each lower dose level from all higher levels into `zPTV<dose>_opt` (`Type=CONTROL`, `High_Resolution=true`), leaving the highest dose uncropped.
- **`CI(PTV, Dose)`** — Creates synchronized `DXXXXcGyn`, `NS_HDSpilln`, and `NS_CSn` from the active plan's calculated dose.

See [SPEC.md](SPEC.md) for the complete specification.
