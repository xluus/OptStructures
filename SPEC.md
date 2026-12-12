# ESAPI Structure Formula Generator — Specification (v1.2.0.0)

## 1. Goal & Platform
A writeable C# / WPF binary plug-in (`CreateStructures.cs` -> `CreateStructures.esapi.dll`) for **Varian ARIA v18.1 / Eclipse ESAPI v18.0** that pops up a minimal multi-line input window for generating structures from formulas and built-in clinical commands.

- **Build / Project Files:** `CreateStructures.sln`, `CreateStructures.csproj` (`.NET Framework 4.8`, `x64`, ESAPI DLLs at `C:\Program Files\Varian\RTM\18.1\esapi\API\`).
- **References:** `VMS.TPS.Common.Model.API`, `VMS.TPS.Common.Model.Types`, `PresentationCore`, `PresentationFramework`, `WindowsBase`, `System.Xaml`.
- **Local API Docs (gitignored):** `docs/VMS.TPS.Common.Model.API.xml`, `docs/VMS.TPS.Common.Model.Types.xml`.

---

## 2. User Interface
1. **Formula Input Popup (`ShowFormulaInputWindow`):**
   - Minimal WPF window: blank multi-line `TextBox` + **Run** / **Cancel** buttons.
   - Supports `#` and `//` comments and `;` statement separators.
   - Syntax guide and examples are kept in C# comments (not pre-filled in the `TextBox`).
2. **Existing Structure Conflict Dialog (`AskExistingStructureConflict`):**
   - Triggered when a target structure already exists (for formulas, `srs_wire` outputs, and `autocropptv`).
   - 4 buttons: **Replace This**, **Replace All**, **Skip This**, **Skip All**.
   - If replacing an existing **high-res** structure with a **standard-res** result (or changing `DicomType`), delete and recreate it when editable.
3. **Summary Window (`ShowSummaryWindow`):**
   - Read-only scrollable report listing:
     - Successfully Created / Updated Structures (with type, resolution, color, volume/empty warning)
     - Notices
     - Skipped Structures
     - Failed / Could Not Be Created

---

## 3. Formula Syntax & Rules
```text
NewStructureID = Expression [Code=..., Type=..., Color=..., High_Resolution=...]
```

### Defaults
- `Code=Control Region`
- `Type=CONTROL`
- `Color=random` — randomly picked from: `Gray, Lime, Cyan, Magenta, Purple, Red, Gold, Yellow, Orange, DeepSkyBlue, Green`
- `High_Resolution`:
  - Defaults to `true` if **all** referenced input structures are PTVs (`DicomType == "PTV"` and `Id` starts with `"PTV"`, case-insensitive).
  - Otherwise defaults to `false`.
  - Input structures always keep their original resolution unchanged.

### Operators, Functions & Wildcards
| Feature | Syntax | Notes |
| --- | --- | --- |
| Union (OR) | `A + B` | |
| Subtraction (SUB) | `A - B` | Requires spaces around `-`; supports hyphenated IDs (`Lung-GTV` or `"Lung-GTV"`) |
| Intersection (AND) | `A & B` or `A && B` | Higher precedence than `+`/`-` |
| Symmetric Margin | `Margin(CTV, 5mm)` / `CTV + 5 mm` / `CTV - 5 mm` | Postfix `+`/`-` margin binds tightly to the preceding structure or parenthesized expression (higher precedence than `&`, `+`, `-`) |
| Asymmetric Margin | `AsymMargin(CTV, Outer/Inner, L=..., R=..., A=..., P=..., S=..., I=...)` | Unspecified directions default to `0 mm`; maps patient directions via image orientation |
| Ring / Shell | `Ring(PTV, inner=0.5cm, outer=2cm)` or `Ring(PTV, 0.5cm, 2cm)` | `Margin(outer) - Margin(inner)` |
| Wildcards | `PTV*`, `GTV*`, `CTV*`, `ITV*` | Union (`+`) of all non-empty structures with matching `DicomType` and name prefix (`ITV*` accepts `ITV`, `CTV`, or `IRRAD_VOLUME`) |

### Examples
```text
PTV5500_Liver = ((GTV5000_Liver + 0.5 cm) - (Bowel_PRV + Stomach_PRV)) - 1 cm [High_Resolution=true]
NS_Ring = Ring(PTV, 0.5cm, 2cm) & BODY [Code=Ring, Type=CONTROL, Color=Magenta]
optOAR = OAR - (PTV3000_Brainstem + 0.5cm) [Type=Avoidance]
BODY = BODY - NS_Wires [High_Resolution=false]
```

---

## 4. Built-in Commands

### 4.1 `srs_wire`
No inputs. Performs three actions:
1. **`NS_Wires`** `[Type=CONTROL, Color=DeepSkyBlue, High_Resolution=true]`:
   - Thresholds CT voxels in `900 <= HU <= 30000` inside skin shell `BODY.Margin(+5mm) - BODY.Margin(-3mm)`.
   - Searches **only** S/I slices containing exact `"Brain"` (case-insensitive) contours.
   - Filters isolated 1-pixel noise speckles (requires $\ge 2$ connected pixels, 8-connectivity).
2. **`Body_Identify`** `[Type=ORGAN, Color=Brown, High_Resolution=true]`:
   - `BODY + NS_Wires`, using a temporary upsampled copy of `BODY` (`BODY` must have ID `"BODY"` and `DicomType` `EXTERNAL`/`BODY`).
3. **`BODY` update:**
   - `BODY = BODY - NS_Wires` while keeping `BODY` at standard resolution (using a temporary standard-res wire copy).

### 4.2 `autocropptv(dose_gradient = 2)`
- Validates `dose_gradient` in `0` (4%), `1` (6%), or `2` (8%, default); otherwise logs error.
- Finds all non-empty `DicomType == "PTV"` structures; extracts dose in cGy from `PTVXXXX_Site` or `PTV_XXXX`.
- Ignores PTV-type structures without a dose number (e.g., `PTV_All`) and logs a notice.
- Errors if 0 or 1 distinct dose levels are found.
- Unions structures sharing the same dose level before cropping.
- Crops each lower dose level from **all** higher dose levels using:
  $$\text{margin (mm)} = \frac{D_{\text{high}} - D_{\text{low}}}{D_{\text{high}} \times \text{dose\_gradient}}$$
- Output naming (`Type=CONTROL`, `High_Resolution=true`, random color):
  - Uniformly `zPTV<dose>_opt` for each lower dose level $D_1 < \dots < D_{n-1}$ (e.g., `zPTV5660_opt`, `zPTV6000_opt`); the highest dose level $D_n$ stays uncropped.

### 4.3 `CI(PTV, Dose)`
- Requires an open plan with calculated dose (`context.PlanSetup != null && context.PlanSetup.Dose != null`); otherwise logs error.
- **PTV resolution:**
  - If omitted and exactly 1 non-empty PTV (`DicomType == "PTV"`, name starts with `"PTV"`) exists, uses it; otherwise requires exact (case-sensitive) PTV name.
- **Dose resolution:**
  - If omitted, extracts dose strictly from `PTVXXXX_Site` or `PTV_XXXX` (cGy). If format doesn't match, stops and asks user to input dose explicitly.
- **Outputs** (all three share the same synchronized index $n \ge 1$, incrementing $n$ if any of the three already exist):
  - `DXXXXcGyn` (`CONTROL`, random color, from `ConvertDoseLevelToStructure`)
  - `NS_HDSpilln = DXXXXcGyn - PTV` (`CONTROL`, `High_Resolution=true`, random color)
  - `NS_CSn = PTV - DXXXXcGyn` (`CONTROL`, `High_Resolution=true`, random color)

### 4.4 `HI(HS = 110%, CS = 95%)` *(Planned / Not Yet Implemented)*
- Currently recognized by the parser and logged as a notice (`not yet implemented`).
- Next feature to design and implement with Copilot Agent Mode.

---

## 5. Current Status & Suggested Next Steps
- **Completed:** `CreateStructures.cs` (`v1.2.0.0`) + `CreateStructures.csproj` / `CreateStructures.sln` implement and build the full formula engine, `srs_wire`, `autocropptv` (`dose_gradient` `0`/`1`/`2`, `zPTV<dose>_opt`), `CI`, orientation-aware `AsymMargin`, blank popup UI, 4-button conflict dialog, and summary window.
- **Next Tasks:**
  1. Test `CI`, `srs_wire`, `autocropptv`, `AsymMargin` across orientations, and `[High_Resolution=false]` on a test patient in Eclipse.
  2. Design and implement the `HI(HS = 110%, CS = 95%)` command (use `/plan` in Copilot Chat first).