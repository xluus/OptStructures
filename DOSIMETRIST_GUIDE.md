# OptStructures — Dosimetrist User Guide

Welcome! **OptStructures** is an Eclipse tool built for dosimetrists that lets you create, combine, crop, expand, shrink, and clean up planning & optimization structures by typing short, plain-text lines instead of clicking through multiple Eclipse menus.

Your original contoured structures (such as `BODY`, `GTV`, `CTV`, `PTV`, and organs at risk) are **never altered or overwritten** unless you specifically type a line telling the tool to update them (or run `srs_wire`, which updates `BODY`). When you do update an existing structure in place (where the same name appears on both sides of `=`, like `BODY = BODY - NS_Wires` or `Brainstem = Brainstem - PTV`), its existing **Color**, **Type**, and **High Resolution** setting are automatically preserved unless you override them in `[ ... ]`.

---

## 1. Getting Started in Eclipse (Step-by-Step)

1. **Open your patient and Structure Set** in Eclipse.
   - If you plan to use **`isodose`** or **`CI`**, also make sure a **Plan with calculated dose** is open.
2. **Launch the tool** from the Eclipse **Tools → Scripts** menu and select **`OptStructures`**.
3. **Type or paste your instructions** into the blank text box:
   - **Autocomplete:** pops up as you type — press `Tab` to insert a template like `Ring(structure, outer=0mm, inner=0mm) & BODY` and `Tab` again to jump between fields. Only contoured (non-empty) structures are listed, structures you create on earlier lines appear automatically as `(defined above)`, typing `[` suggests `[High_Resolution=...]`, `[Type=...]`, `[Color=...]`, `[Code=...]`, and pressing **`Ctrl+Space`** opens autocomplete anywhere on demand.
   - **Fast line navigation:** 5 lines are ready as soon as the window opens, so you can press `↓` immediately (and pressing `↓` on the last line automatically adds a new line below).
   - **Unidentified variable highlighting:** Any structure name on the right side of `=` (or inside `CI(...)`) that is missing or empty in the current patient is highlighted with a **bright yellow background** (especially useful right after loading a clinic template). Clicking inside any yellow name and pressing **`Ctrl+Space`** automatically selects the entire name and opens autocomplete so you can pick the real structure in one step. Highlighting is visual-only and never blocks **Run**.
   - **Clinic Templates (when `OptStructures_templates.txt` or `OptStructures.config.txt` is placed in `OptStructures\` next to `OptStructures.esapi.dll`):** type **`@`** (for example `@` or `@Brain`) to browse and insert site presets right from the keyboard, or press **`Alt+T`** (or click **Templates** in the bottom-left corner) to append a clinic preset onto a new line. Multiple template files listed in `OptStructures.config.txt` are loaded together in the background (any duplicate names are labeled by file name, e.g., `H&N SIB (Clinic)` and `H&N SIB (jsmith)`).
   - **Help & Reload:** click **Help** in the bottom-left corner for copyable examples, or **Load Last Input** to reload your previous instructions for the same patient.
   - Put **one instruction per line** (or separate multiple instructions on the same line with `;`).
   - Instructions run **from top to bottom**, so a structure you create on Line 1 can be used right away on Line 2.
   - To add a personal note or temporarily skip a line, start the line with `#` or `//`. Anything after `#` or `//` is ignored.
4. Click **Run** (or **Cancel** to close without changing anything).
5. **Existing structures:**
   - Formulas, **`autocrop`**, **`srs_wire`**, and assigned `NewName = isodose(...)` **replace existing structures directly** without a popup prompt.
   - Standalone **`isodose`** and **`CI`** never overwrite existing structures — they automatically append/increment a number (`D100%` → `D100%1`, `D3500cGy1` → `D3500cGy2`, etc.).
6. **Review the Summary Window** at the end:
   - **Successfully Created / Updated Structures:** lists every structure built, its Eclipse Volume Type, resolution, color, and volume in `cc` (plus a warning if a resulting volume is empty).
   - **Notices:** helpful heads-up messages (for example, if a PTV without a dose number in its name was skipped during `autocrop`).
   - **Failed / Could Not Be Created:** any line with a typo or missing structure, with a message explaining how to fix it.

---

## 2. Four Golden Rules Before You Type

Keeping these four simple rules in mind prevents almost all errors:

1. **Always put spaces around the minus sign (` - `):**
   - **Correct:** `Parotid_L - PTV7000_HN` and `CTV - 3mm`
   - **Incorrect:** `Parotid_L-PTV7000_HN` or `CTV-3mm`
   - *Why?* Many Eclipse structure names already contain a hyphen (like `Lung-GTV`). Without spaces, the tool thinks `CTV-3mm` is the name of one structure instead of "shrink `CTV` by 3 mm."
2. **Put quotes `" "` around structure names that have spaces:**
   - **Example:** `Cord_PRV = "Spinal Cord" + 5mm`
   - If a name has no spaces (like `PTV7000_HN` or `Lung-GTV`), quotes are optional.
3. **Keep new structure names to 64 characters or fewer:**
   - The script enforces a **64-character** maximum for new structure names (and Eclipse also validates its configured system limit when adding the structure). If a name is longer than 64 characters, the tool stops that line and tells you.
4. **Input structures must already have contours:**
   - If an input structure is empty (0 cc / no contours drawn), any line using it will fail.
   - Capital vs. lowercase letters normally **do not matter** (`body`, `BODY`, and `Body` all work the same—the only exception is when you type a PTV name inside `CI(...)`, which checks exact capitalization).

---

## 3. Writing Your Own Instructions (`NewName = ...`)

Every custom line follows the same pattern:

```text
New_Structure_Name = What_To_Build
```

### A. Combine / Add Structures Together (`+`)
Use `+` to merge two or more structures into one:

```text
Lungs = Lung_L + Lung_R
Bowel_All = "Small Bowel" + "Large Bowel"
PTVs_Combined = PTV5660_HN + PTV6000_HN + PTV7000_HN
```

### B. Subtract / Crop One Structure from Another (` - `)
Use ` - ` (with a space before and after `-`) to carve out one structure from another:

```text
optParotid_L = Parotid_L - PTV7000_HN
optBowel = "Small Bowel" - (PTV4500_Pelvis + 5mm)
```

### C. Keep Only the Overlap (`&`)
Use `&` to keep only the region where two structures overlap:

```text
PTV_Bowel_Ov = PTV4500 & Bowel
PTV_InBody = (CTV + 5mm) & BODY
```

### D. Expand or Shrink Evenly in All Directions (`+ 5mm`, ` - 3mm`, or `Margin`)
You can write margins in **`mm`** or **`cm`** (for example, `5mm` or `0.5cm`). If you forget the unit, `mm` is assumed. Large expansions over `5 cm` also work automatically.

```text
# Expand CTV by 5 mm
PTV = CTV + 5mm

# Shrink Brainstem by 3 mm
Brainstem_Core = Brainstem - 3mm

# Crop an OAR away from an expanded PTV
zParotid_L = Parotid_L - (PTV7000_HN + 3mm)
```

**Important tip about parentheses `( )`:**  
`+ 5mm` or ` - 3mm` attaches directly to the structure (or parentheses) right in front of it:
- `(CTV1 + CTV2) + 5mm` → combines `CTV1` and `CTV2` first, then expands **both** together by 5 mm.
- `CTV1 + CTV2 + 5mm` → expands **only `CTV2`** by 5 mm, then combines with `CTV1`.
- `PTV + 5mm & BODY` and `BODY & PTV + 5mm` → **both** expand `PTV` by 5 mm first, then keep only the part inside `BODY`.

You can also write `Margin(Structure, distance)` if you prefer:

```text
PTV = Margin(CTV, 5mm)
Brainstem_Core = Margin(Brainstem, -3mm)
```

### E. Expand or Shrink Unevenly by Patient Direction (`AsymMargin`)
Use `AsymMargin` when different directions need different margins:

```text
NewName = AsymMargin(Structure, Outer or Inner, L=..., R=..., A=..., P=..., S=..., I=...)
```

- **`Outer`** = expand outward; **`Inner`** = shrink inward.
- **Patient directions:** `L` (Left), `R` (Right), `A` (Anterior), `P` (Posterior), `S` (Superior), `I` (Inferior).
  - The tool reads the scan orientation automatically, so `L/R/A/P/S/I` always follow the **patient's anatomy**—even for Prone, Feet-First, or Decubitus scans.
- Any direction you leave out stays **`0mm`**.

**Examples:**
```text
# Prostate PTV: 3 mm posterior, 5 mm everywhere else
PTV_Pros = AsymMargin(CTV_Pros, Outer, L=5mm, R=5mm, A=5mm, P=3mm, S=5mm, I=5mm)

# Trim only the posterior edge of CTV inward by 3 mm
CTV_CropP = AsymMargin(CTV, Inner, P=3mm)
```

### F. Make a Ring / Wall (`Ring`)
`Ring` follows the **exact same outer/inner margin logic as Eclipse Contouring's "Extract Wall" tool**:
- **`outer`** (1st margin): positive moves **outward** from the contour.
- **`inner`** (2nd margin): positive moves **inward** into the contour (negative moves outward).

```text
# 3 mm skin shell inside BODY (same as Extract Wall: Outer = 0 cm, Inner = 0.3 cm)
Skin = Ring(BODY, outer=0cm, inner=0.3cm)
Skin = Ring(BODY, 0cm, 0.3cm)

# Ring touching the outside of PTV (0 mm to 15 mm outside PTV), trimmed inside BODY
NS_Ring_Touch = Ring(PTV, outer=15mm, inner=0mm) & BODY

# Ring from 5 mm to 20 mm outside PTV (outer = 2 cm outward, inner = -0.5 cm outward)
NS_Ring = Ring(PTV, outer=2cm, inner=-0.5cm) & BODY
NS_Ring = Ring(PTV, 2cm, -0.5cm) & BODY
```

*(The outer boundary must lie outside the inner boundary, i.e., `outer + inner > 0`.)*

### G. Combine All Targets at Once (`PTV*`, `CTV*`, `GTV*`, `ITV*`)
Instead of typing out every target name one by one, use a `*` shortcut to automatically combine **all contoured targets** of that group:

| Shortcut | What it automatically includes |
| --- | --- |
| **`PTV*`** | All non-empty structures with Volume Type `PTV` whose name starts with `PTV` |
| **`CTV*`** | All non-empty structures with Volume Type `CTV` whose name starts with `CTV` |
| **`GTV*`** | All non-empty structures with Volume Type `GTV` whose name starts with `GTV` |
| **`ITV*`** | All non-empty structures starting with `ITV` (works whether their Volume Type is `ITV`, `CTV`, or `IRRAD_VOLUME`) |

> **Good to know:** Optimization structures created by `autocrop` are named `zPTV..._opt` (starting with `z`, Volume Type `CONTROL`), so `PTV*` will **never** accidentally pull them in.

**Examples:**
```text
PTV_All = PTV*
zRing_All = Ring(PTV*, outer=15mm, inner=-3mm) & BODY
zBowel_opt = Bowel - (PTV* + 3mm)
```

### H. Optional Structure Settings (`[ ... ]`)
If you don't add anything in `[ ... ]` at the end of a line, the tool automatically sets:
- **Volume Type:** `CONTROL`
- **Structure Code:** `Control Region`
- **Color:** picked randomly from a bright, easy-to-see palette *(unless you are updating an existing structure whose name starts with `PTV`, such as `PTV3000_Liver` or `PTV_5400`, which automatically keeps its existing color and resolution!)*
- **Resolution:**
  - **Preserved** automatically if you overwrite an existing structure whose name starts with `PTV`.
  - **High Resolution** automatically if *every* input structure in your instruction is a `PTV` (e.g., `PTV_All = PTV1 + PTV2`).
  - **Standard Resolution** otherwise (e.g., when combining or cropping OARs or `BODY`).

To override any of these, add `[ ... ]` at the very end of the line:

```text
PTV5500_Liver = ((GTV5000_Liver + 5mm) - (Bowel_PRV + Stomach_PRV)) [Type=PTV, Color=Red, High_Resolution=true]
optOAR = OAR - (PTV3000_Brainstem + 5mm) [Type=Avoidance, Color=Cyan]
NS_Ring = Ring(PTV*, outer=2cm, inner=-0.5cm) & BODY [Code=Ring, Type=CONTROL, Color=Magenta]
BODY = BODY - NS_Wires [High_Resolution=false]
```

- **Common `Type` values:** `CONTROL`, `PTV`, `CTV`, `GTV`, `ORGAN`, `AVOIDANCE`, `SUPPORT`, `BODY`
- **Built-in `Color` names:** random pool uses 16 bright CT-visible non-target colors (`Cyan`, `DeepSkyBlue`, `LightSkyBlue`, `DodgerBlue`, `RoyalBlue`, `Turquoise`, `Lime`, `SpringGreen`, `Chartreuse`, `MediumSeaGreen`, `Yellow`, `Gold`, `Magenta`, `HotPink`, `MediumOrchid`, `Violet`, dealt without repeats per run — avoiding gray/black/white and reserving `Red`/`Orange` for targets). You can still explicitly set `[Color=Red]`, `[Color=Orange]`, `[Color=LightBlue]`, `[Color=DarkBlue]`, `[Color=Purple]`, `[Color=Green]`, `[Color=Brown]`, `[Color=Gray]`, or `random`.

---

## 4. Built-In One-Word Shortcuts

### 4.1 `autocrop` — Automatic Multi-Dose PTV Cropping (SIB Plans)

Automatically crops lower-dose PTVs away from higher-dose PTVs with a falloff buffer so your optimizer doesn't fight overlapping targets.

#### Before You Run It
- Your target structures must have Eclipse Volume Type **`PTV`**.
- Their names must include the dose in **cGy** in one of these two formats:
  - **`PTVXXXX_Site`** — for example: `PTV7000_HN`, `PTV6000_ENT`, `PTV5660_HN`
  - **`PTV_XXXX`** — for example: `PTV_7000`, `PTV_5660`
- Any `PTV`-type structure without a dose number in its name (like `PTV_All`) is safely ignored (and listed under Notices).

#### Choosing the Crop Setting (`0`, `1`, or `2`)
Type `au` to pick directly from the 3 choices in the autocomplete list (percentages `4%`, `6%`, `8%` also work):

| What to type | Dose Gradient | Crop Behavior |
| --- | --- | --- |
| **`autocrop`** or **`autocrop(0)`** (or `autocrop(4%)`) | **4% per mm** *(Default)* | **Wide** crop (larger gap between PTVs) |
| **`autocrop(1)`** (or `autocrop(6%)`) | **6% per mm** | **Medium** crop |
| **`autocrop(2)`** (or `autocrop(8%)`) | **8% per mm** | **Tight** crop (smaller gap between PTVs) |

#### How It Works (Example)
Suppose your patient has four targets: `PTV5660_HN`, `PTV6000_HN`, `PTV6000_ENT`, and `PTV7000_HN`, and you type `autocrop(2)`:

1. **Combines same-dose PTVs:** `PTV6000_HN` and `PTV6000_ENT` both have `6000 cGy`, so they are merged together into one `6000 cGy` target level.
2. **Calculates the buffer margin** from each higher dose level (`HighDose`) to each lower dose level (`LowDose`):
   - At `8%` per mm:
     - From `7000` to `6000`: `(7000 − 6000) ÷ (7000 × 0.08) = 1.79 mm`
     - From `7000` to `5660`: `(7000 − 5660) ÷ (7000 × 0.08) = 2.39 mm`
     - From `6000` to `5660`: `(6000 − 5660) ÷ (6000 × 0.08) = 0.71 mm`
3. **Creates clean optimization structures** (Volume Type `CONTROL`, High Resolution, random color):
   - **`zPTV6000_opt`** = `(PTV6000_HN + PTV6000_ENT)` cropped from `PTV7000_HN + 1.79 mm`
   - **`zPTV5660_opt`** = `PTV5660_HN` cropped from `6000 cGy + 0.71 mm` **and** `7000 cGy + 2.39 mm`
   - The highest dose (`7000 cGy`) is **not** cropped—optimize directly on `PTV7000_HN`.

---

### 4.2 `CI` — Conformity Index Check Structures

Creates three helper structures from your open plan's calculated dose to inspect high-dose spill and target coverage (cold spots).

> **Requirement:** A **Plan with calculated dose** must be open in Eclipse.

#### What It Creates (Automatically Numbered `1`, `2`, `3`...)
1. **`DXXXXcGy1`** — the prescription isodose volume from your plan (e.g., `D3500cGy1`).
2. **`NS_HDSpill1`** — high-dose spill outside the PTV (`DXXXXcGy1 - PTV`, High Resolution).
3. **`NS_CS1`** — cold spot inside the PTV (`PTV - DXXXXcGy1`, High Resolution).

If `1` already exists, all three automatically move up together to `2`, `3`, etc.

#### How to Type It
- **`CI`** — Use this when the Structure Set has only **one** PTV and its name has the dose (`PTV3500_ENT` or `PTV_3500`).
- **`CI(3500cGy)`** (or `CI(35Gy)`) — Use this when there is only one PTV, and you want to specify a different dose (or if the PTV name doesn't contain a dose).
- **`CI(PTV7000_HN)`** — Use this when there are multiple PTVs; picks `PTV7000_HN` and reads `7000 cGy` from its name.
- **`CI(PTV=PTV3500_ENT, Dose=3500cGy)`** (or `CI(PTV3500_ENT, 3500cGy)`) — Specifies both the exact PTV name and the dose explicitly.

> **Reminder:** When typing a PTV name inside `CI(...)`, match the **exact capital and lowercase letters** shown in Eclipse's structure list.

---

### 4.3 `isodose` — Convert a Plan Isodose Level to a Structure

Creates an isodose structure directly from your open plan's calculated dose (one dose level per line). When you type `iso`, autocomplete offers 4 quick choices: `107%`, `100%`, `95%`, and your active plan's 100% absolute dose (e.g., `5000cGy`).

> **Requirement:** A **Plan with calculated dose** must be open in Eclipse.

- **Relative dose (`%`):** uses Eclipse's relative plan dose (e.g., `100%`, `105%`, `50%`).
- **Absolute dose (`cGy` or `Gy`):** uses absolute plan dose (e.g., `3200cGy`, `25.45Gy`).
- **Default naming (standalone):** `D100%`, `D3200cGy`, `D2500cGy` (`Gy` is normalized to `cGy`). If that name already exists, it automatically adds a number (`D100%1`, `D2500cGy1`, etc.).
- **Custom naming or inline formulas:** put `NewName =` in front to choose your own name (replaces directly if it exists), or combine `isodose(...)` inside formulas.

```text
# Default 100% isodose -> D100% (or D100%1 if it exists)
isodose
isodose(100%)

# Put multiple isodose levels on separate lines
isodose(50%)
isodose(95%)
isodose(3200cGy)
isodose(25.45Gy) [Color=Red, High_Resolution=true]

# Assign a custom name or use inside a formula
dose_100%abc = isodose
Hotspot = isodose(105%) & PTV
```

---

### 4.4 `srs_wire` — SRS Mask / Skin Wire Removal

Finds high-density fiducial wires near the skin on Brain SRS CT scans, builds a combined body contour for planning, and removes the wires from `BODY`.

> **Requirements:** Your Structure Set must have a CT scan and a non-empty `BODY` structure (`Brain` is used automatically as the seed region when present; if `Brain` is not contoured yet, the top 26 cm of `BODY` is scanned).

Just type **`srs_wire`**. It automatically does three things:
1. **`NS_Wires`** (`CONTROL`, DeepSkyBlue, High Resolution) — detects bright wire pixels (`900–30,000 HU`) within `5 mm` outside to `3 mm` inside `BODY` and uses **3D Seed-and-Grow connected-component tracking** (seeded on `Brain` slices and followed continuously down past the nose/mouth/chin regardless of head flexion/extension) to keep the continuous open-face wire loop while excluding disconnected skull clips, BBs, and baseplate hardware.
2. **`Body_Identify`** (`ORGAN`, Brown, High Resolution) — creates `BODY + NS_Wires`.
3. **`BODY` update** — removes `NS_Wires` from `BODY` while keeping `BODY` at Standard Resolution.

---

## 5. Ready-to-Copy Clinical Templates

### Head & Neck SIB Setup
```text
# Auto-crop PTV5660 and PTV6000 away from higher doses (0 = wide 4%/mm default)
autocrop(0)

# Build optimization OARs cropped 3 mm from all PTVs
zParotid_L_opt = Parotid_L - (PTV* + 3mm)
zParotid_R_opt = Parotid_R - (PTV* + 3mm)
zCord_PRV = "Spinal Cord" + 5mm
zBrainstem_PRV = Brainstem + 3mm

# Conformity control rings inside BODY (Extract Wall convention)
zRing_Near = Ring(PTV*, outer=5mm, inner=0mm) & BODY
zRing_Mid = Ring(PTV*, outer=20mm, inner=-5mm) & BODY
```

### Prostate / Pelvis Setup
```text
# Asymmetric PTV expansion: 3 mm posterior, 5 mm all other sides
PTV_Pros = AsymMargin(CTV_Pros, Outer, L=5mm, R=5mm, A=5mm, P=3mm, S=5mm, I=5mm) [Type=PTV]

# Crop rectum and bladder 3 mm from PTV
zRectum_opt = Rectum - (PTV_Pros + 3mm)
zBladder_opt = Bladder - (PTV_Pros + 3mm)
zRing = Ring(PTV_Pros, outer=20mm, inner=-3mm) & BODY
```

### Brain SRS Setup
```text
srs_wire
zRing_5mm = Ring(PTV*, outer=5mm, inner=0mm) & BODY
zRing_15mm = Ring(PTV*, outer=15mm, inner=-5mm) & BODY
CI(PTV=PTV_SRS, Dose=20Gy)
```

---

## 6. Quick Troubleshooting

| Message you see | What it means & how to fix it |
| --- | --- |
| `Ambiguous hyphen... Put spaces around '-'` | You wrote `A-B` or `A-3mm` without spaces. Change it to `A - B` or `A - 3mm`. |
| `Structure '...' was not found` | Check spelling, or put quotes around names with spaces (e.g., `"Spinal Cord"`). |
| `Structure '...' is empty` | That structure has no contours drawn yet in Eclipse. |
| `exceeds Eclipse's 64-character limit` | Shorten the new structure name on the left side of `=` to 64 characters or fewer. |
| `gradient (...) must be 4% (0), 6% (1), or 8% (2)` | Use `autocrop(0)` (wide: 4%/mm, default), `autocrop(1)` (medium: 6%/mm), or `autocrop(2)` (tight: 8%/mm) — percentages `4%`/`6%`/`8%` also work. |
| `Only one PTV dose level ... was found` | `autocrop` needs at least two different PTV dose levels named like `PTV7000_HN` and `PTV5660_HN`. |
| `No open plan with a calculated dose` | `isodose` and `CI` need an open plan that already has calculated 3D dose. |
| `[Warning: resulting volume is empty]` | The calculation worked, but nothing was left after cropping/intersecting (for example, `PTV` completely covered that OAR). |

---

> **Disclaimer:** This tool is provided **"AS IS"** under the MIT License without warranty of any kind. It is not a medical device. Users are solely responsible for reviewing and verifying all generated structures and contours prior to any clinical use.
