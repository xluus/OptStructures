using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using VMS.TPS.Common.Model.API;
using VMS.TPS.Common.Model.Types;
using Image = VMS.TPS.Common.Model.API.Image;

// ==============================================================================
// OptStructures — ESAPI Optimization Structure Generator (ARIA 18.1 / ESAPI 18.0)
// ==============================================================================
// <copyright file="OptStructures.cs">
//     Copyright © 2026 Xueyan Lu (MIT License)
// </copyright>
// <author>Xueyan Lu</author>
//
// DISCLAIMER:
//   This script is provided "AS IS", without warranty of any kind, express or implied.
//   It is not a cleared or certified medical device. Anyone who uses, modifies, or deploys
//   this code assumes full responsibility for verifying all generated structures, contours,
//   and outputs before any clinical use. The author assumes no responsibility or liability
//   for any errors, omissions, data loss, or clinical consequences resulting from the use
//   of this code.
// Syntax:
//   NewStructureID = Expression [Code=..., Type=..., Color=..., High_Resolution=...]
//
// Defaults:
//   [Code=Control Region, Type=CONTROL, Color=random, High_Resolution=false]
//   * If the LHS structure already exists AND either appears on the RHS (self-update, e.g.
//     BODY = BODY - NS_Wires, Brainstem = Brainstem - PTV) or starts with "PTV" (case-insensitive),
//     its existing Color, Type, and High_Resolution are preserved unless explicitly overridden in [ ... ].
//   * Otherwise, if all input structures in a formula are PTVs (DicomType == "PTV" and
//     name starting with "PTV", case-insensitive), High_Resolution defaults to true.
//   * Random color palette (16 CT-visible non-target colors — avoids Gray/Black/White
//     and reserves Red/Orange for targets; shuffled without repeat per run):
//     Cyan, DeepSkyBlue, LightSkyBlue, DodgerBlue, RoyalBlue, Turquoise,
//     Lime, SpringGreen, Chartreuse, MediumSeaGreen, Yellow, Gold,
//     Magenta, HotPink, MediumOrchid, Violet
//
// Operators & Functions:
//   Union (OR):          PTV_All = PTV_High + PTV_Low
//   Subtraction (SUB):   PTV_High = PTV3000_Brainstem - OAR_Test
//                        (Requires spaces around '-' for subtraction; supports quotes e.g. "Lung-GTV")
//   Intersection (AND):  PTV_Low = PTV3000_Brainstem & OAR_Test; PTV_Low = PTV3000_Brainstem && OAR_Test
//   Symmetric Margin:    PTV = Margin(CTV, 5mm);  PTV = CTV + 5 mm
//                        PTV = Margin(CTV, -5mm); PTV = CTV - 5 mm
//   Asymmetric Expand:   PTV = AsymMargin(CTV, Outer, L=5mm, R=5mm, A=7mm, P=3mm, S=5mm, I=5mm)
//                        (Unspecified directions default to 0 mm)
//   Asymmetric Shrink:   CTV_Crop = AsymMargin(CTV, Inner, P=3mm)
//   Ring / Wall:         Matches Eclipse Contouring "Extract Wall" (outer > 0 expands outward,
//                        inner > 0 expands inward; positional order: outer, inner):
//                        Skin = Ring(BODY, 0cm, 0.3cm)                  // 3 mm skin inside BODY
//                        NS_Ring = Ring(PTV, outer=2cm, inner=-0.5cm) & BODY
//                        NS_Ring = Ring(PTV, 2cm, -0.5cm) & BODY        // 5 mm to 20 mm outside PTV
//   Wildcards (*):       PTV*, GTV*, CTV*, ITV*
//                        (Union of all non-empty structures with matching DicomType & name prefix)
//
// Formula Examples:
//   PTV5500_Liver = ((GTV5000_Liver + 0.5 cm) - (Bowel_PRV + Stomach_PRV)) - 1 cm [High_Resolution=true]
//   NS_Ring = Ring(PTV, outer=2cm, inner=-0.5cm) & BODY [Code=Ring, Type=CONTROL, Color=Magenta]
//   Skin = Ring(BODY, outer=0cm, inner=0.3cm) [Color=Yellow]
//   optOAR = OAR - (PTV3000_Brainstem + 0.5cm) [Type=Avoidance]
//   BODY = BODY - NS_Wires [High_Resolution=false]
//
// Built-in Commands:
//   srs_wire
//     Uses 3D Seed-and-Grow connected-component tracking inside skin ring BODY+5mm - BODY-3mm
//     (900-30000 HU, >=2 px/slice; scans Brain +2.5cm sup / -12cm inf, or top 26cm of BODY if Brain is absent)
//     to extract the single continuous open-face SRS wire loop into NS_Wires
//     [Type=CONTROL, Color=DeepSkyBlue, High_Resolution=true], creates Body_Identify = BODY + NS_Wires
//     [Type=Organ, Color=Brown, High_Resolution=true], and updates BODY = BODY - NS_Wires [High_Resolution=false].
//
//   autocrop(4%)
//     gradient: 4% (or 0, default), 6% (or 1), 8% (or 2); also accepts autocrop(gradient = 4%).
//     Reads dose from PTVXXXX_Site or PTV_XXXX (DicomType == PTV),
//     unions same-dose PTVs, and crops each lower level from all higher levels:
//       margin = (HighDose - LowDose) / (HighDose * gradient)
//     Outputs [Type=CONTROL, High_Resolution=true, Color=random]:
//       zPTV<dose>_opt for each lower dose level (e.g., zPTV5660_opt, zPTV6000_opt; highest dose stays uncropped)
//
//   // HI(HS = 110%, CS = 95%)   (to be developed)
//
//   CI
//   CI(PTV=PTV3500_ENT, Dose=3500cGy)
//     Requires an open plan with calculated dose (context.PlanSetup with Dose != null).
//     Creates three structures sharing the same synchronized index n >= 1:
//       DXXXXcGyn
//       NS_HDSpilln = DXXXXcGyn - PTV [High_Resolution=true]
//       NS_CSn      = PTV - DXXXXcGyn [High_Resolution=true]
//     If only one PTV exists, PTV can be omitted; otherwise exact PTV name is required.
//     If Dose is omitted, extracts dose strictly from PTVXXXX_Site or PTV_XXXX (cGy).
//
//   isodose
//   isodose(100%)
//   isodose(3200cGy)
//   isodose(25.45Gy) [Type=CONTROL, Color=Red, High_Resolution=false]
//   dose_100%abc = isodose
//   MyHotspot = isodose(105%) [Color=Red, High_Resolution=true]
//   Hotspot = isodose(105%) & PTV
//     Requires an open plan with calculated dose (context.PlanSetup with Dose != null).
//     Accepts at most 1 dose value (defaults to 100% when called with no arguments).
//     Accepts relative dose (%) via Eclipse native relative presentation (DoseValuePresentation.Relative)
//     or absolute dose (cGy / Gy) via DoseValuePresentation.Absolute.
//     Supports positional values, optional 'dose=' or 'level=' keys,
//     and optional trailing [Code=..., Type=..., Color=..., High_Resolution=...] options.
//     Defaults: [Code=Control Region, Type=CONTROL, Color=random, High_Resolution=false].
//     When standalone, output IDs are D<pct>% for relative (e.g., D100%) and D<cGy>cGy for absolute
//     (e.g., D3200cGy, D2500cGy), auto-incrementing on collision (D100% -> D100%1 -> D100%2 ...).
//     When assigned to a target ID (e.g., dose_100%abc = isodose), creates/replaces that exact ID.
//     Can also be used inside compound formulas (e.g., Hotspot = isodose(105%) & PTV).
//
// Existing Structures Policy:
//   Formulas, srs_wire, and autocrop replace existing structures directly without prompting.
//   CI and standalone isodose preserve existing structures by auto-incrementing their index.
// ==============================================================================


[assembly: AssemblyTitle("OptStructures")]
[assembly: AssemblyDescription("ESAPI Optimization Structure Generator for Dosimetrists")]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyCompany("")]
[assembly: AssemblyProduct("OptStructures")]
[assembly: AssemblyCopyright("Copyright © 2026 Xueyan Lu (MIT License)")]
[assembly: AssemblyVersion("1.2.*")]
[assembly: AssemblyInformationalVersion("1.2")]
[assembly: ESAPIScript(IsWriteable = true)]
[assembly: InternalsVisibleTo("OptStructures.Tests")]

namespace VMS.TPS
{
    public class Script
    {
        private const int MaxStructureIdLength = 64;

        private const string CiHighDoseSpillBaseName = "NS_HDSpill";
        private const string CiColdspotBaseName = "NS_CS";

        // CT-friendly random color palette (16 distinct high-contrast colors):
        // Excludes Gray/Black/White (blends with CT) and Red/Orange (reserved for targets).
        internal static readonly string[] RandomColorNames = new[]
        {
            "Cyan", "DeepSkyBlue", "LightSkyBlue", "DodgerBlue", "RoyalBlue", "Turquoise",
            "Lime", "SpringGreen", "Chartreuse", "MediumSeaGreen",
            "Yellow", "Gold",
            "Magenta", "HotPink", "MediumOrchid", "Violet"
        };

        private static readonly Dictionary<string, Color> NamedColors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase)
        {
            { "Cyan",           Colors.Cyan },
            { "DeepSkyBlue",    Colors.DeepSkyBlue },
            { "LightSkyBlue",   Colors.LightSkyBlue },
            { "LightBlue",      Colors.LightSkyBlue },
            { "DodgerBlue",     Colors.DodgerBlue },
            { "RoyalBlue",      Colors.RoyalBlue },
            { "DarkBlue",       Colors.RoyalBlue },
            { "Blue",           Colors.DodgerBlue },
            { "Turquoise",      Colors.Turquoise },
            { "Lime",           Colors.Lime },
            { "SpringGreen",    Colors.SpringGreen },
            { "Chartreuse",     Colors.Chartreuse },
            { "MediumSeaGreen", Colors.MediumSeaGreen },
            { "Green",          Colors.Green },
            { "Yellow",         Colors.Yellow },
            { "Gold",           Colors.Gold },
            { "Magenta",        Colors.Magenta },
            { "HotPink",        Colors.HotPink },
            { "MediumOrchid",   Colors.MediumOrchid },
            { "Violet",         Colors.Violet },
            { "Purple",         Colors.Purple },
            { "Red",            Colors.Red },
            { "Orange",         Colors.Orange },
            { "Brown",          Colors.Brown },
            { "Gray",           Colors.Gray },
            { "Grey",           Colors.Gray }
        };

        private readonly Random _rng = new Random();
        private readonly List<string> _shuffledColorBag = new List<string>();
        private int _shuffledColorCursor = 0;

        // In-memory mirror for "Load Last Input" (also persisted per-user with SHA-256 hashed Patient.Id)
        private static string _lastInputPatientHash;
        private static string _lastInputText;

        public void Execute(ScriptContext context)
        {
            if (context.Patient == null || context.StructureSet == null)
            {
                MessageBox.Show(
                    "Please open a patient with an active Structure Set before running this script.",
                    "OptStructures",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            // 1. Show minimal blank WPF popup (multi-line text box + VS Code-style snippet autocomplete + yellow highlight + Help/Templates/Load Last Input/Run/Cancel)
            List<AutocompleteItem> autocompleteItems = BuildAutocompleteItems(context.StructureSet, context.PlanSetup, out EditorValidationContext validationContext);
            string lastInputForPatient = LoadLastInput(context.Patient.Id);
            string inputText = ShowFormulaInputWindow(autocompleteItems, lastInputForPatient, validationContext);
            if (inputText == null)
            {
                return; // User clicked Cancel or closed window
            }

            // Save submitted input immediately (trimmed of trailing blank lines) so users can reload & fix mistakes even if execution fails
            if (!string.IsNullOrWhiteSpace(inputText))
            {
                SaveLastInput(context.Patient.Id, inputText.TrimEnd('\r', '\n'));
            }

            List<string> statements = ExtractStatements(inputText);
            if (statements.Count == 0)
            {
                MessageBox.Show(
                    "No executable formulas or commands were entered.",
                    "OptStructures",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            // 2. Enable modifications and execute statements top-to-bottom with run-scoped cache
            context.Patient.BeginModifications();

            ExecutionReport report = new ExecutionReport();
            RunCache cache = new RunCache(context);

            try
            {
                foreach (string rawStatement in statements)
                {
                    string stmt = rawStatement.Trim();
                    if (string.IsNullOrEmpty(stmt)) continue;

                    try
                    {
                        if (IsSrsWireCommand(stmt))
                        {
                            ExecuteSrsWire(context, report, cache);
                        }
                        else if (IsAutoCropCommand(stmt))
                        {
                            ExecuteAutoCrop(context, stmt, report, cache);
                        }
                        else if (IsIsodoseCommand(stmt))
                        {
                            ExecuteIsodoseCommand(context, stmt, report, cache);
                        }
                        else if (IsCiCommand(stmt))
                        {
                            ExecuteCiCommand(context, stmt, report, cache);
                        }
                        else if (IsHiCommand(stmt))
                        {
                            report.Notices.Add($"'{stmt}': HI command is not yet implemented (planned for future development).");
                        }
                        else
                        {
                            ExecuteFormulaStatement(context, stmt, report, cache);
                        }
                    }
                    catch (Exception ex)
                    {
                        report.Failed.Add($"[{stmt}] -> {ex.Message}");
                    }
                }
            }
            finally
            {
                cache.CleanupAllTempStructures();
            }

            // 3. Display summary window
            ShowSummaryWindow(report);
        }

        // =========================================================================
        // 0. Last Input Persistence (Patient-Scoped via SHA-256 Hash; No PHI Stored)
        // =========================================================================
        private static string GetDefaultLastInputFilePath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(appData, "OptStructures", "last_input.txt");
        }

        internal static string ComputePatientHash(string patientId)
        {
            if (string.IsNullOrWhiteSpace(patientId)) return string.Empty;
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(patientId.Trim());
                byte[] hash = sha.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                }
                return sb.ToString();
            }
        }

        internal static void SaveLastInput(string patientId, string inputText, string filePathOverride = null)
        {
            string patientHash = ComputePatientHash(patientId);
            if (string.IsNullOrEmpty(patientHash) || string.IsNullOrEmpty(inputText)) return;

            if (filePathOverride == null)
            {
                _lastInputPatientHash = patientHash;
                _lastInputText = inputText;
            }

            try
            {
                string path = filePathOverride ?? GetDefaultLastInputFilePath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(path, patientHash + "\n" + inputText, Encoding.UTF8);
            }
            catch
            {
                // Ignore disk write errors (e.g., restricted workstations); in-memory mirror still works
            }
        }

        internal static string LoadLastInput(string patientId, string filePathOverride = null)
        {
            string patientHash = ComputePatientHash(patientId);
            if (string.IsNullOrEmpty(patientHash)) return null;

            if (filePathOverride == null &&
                string.Equals(_lastInputPatientHash, patientHash, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(_lastInputText))
            {
                return _lastInputText;
            }

            try
            {
                string path = filePathOverride ?? GetDefaultLastInputFilePath();
                if (!File.Exists(path)) return null;

                string raw = File.ReadAllText(path, Encoding.UTF8);
                int nl = raw.IndexOf('\n');
                if (nl <= 0 || nl + 1 >= raw.Length) return null;

                string storedHash = raw.Substring(0, nl).Trim();
                if (!string.Equals(storedHash, patientHash, StringComparison.OrdinalIgnoreCase))
                    return null;

                string text = raw.Substring(nl + 1);
                if (string.IsNullOrWhiteSpace(text)) return null;

                if (filePathOverride == null)
                {
                    _lastInputPatientHash = patientHash;
                    _lastInputText = text;
                }
                return text;
            }
            catch
            {
                return null;
            }
        }

        // =========================================================================
        // 0b. Shared Clinic Templates Loader (Config File + Async Background Load)
        // =========================================================================
        internal const string SupportSubfolderName = "OptStructures";
        internal const string TemplatesConfigFileName = "OptStructures.config.txt";
        internal const string DefaultTemplatesFileName = "OptStructures_templates.txt";

        internal static List<string> ResolveTemplatesFilePaths(string baseDirectory)
        {
            List<string> results = new List<string>();
            if (string.IsNullOrWhiteSpace(baseDirectory)) return results;

            string supportDir = Path.Combine(baseDirectory, SupportSubfolderName);
            string[] configCandidates = new[]
            {
                Path.Combine(supportDir, TemplatesConfigFileName),
                Path.Combine(baseDirectory, TemplatesConfigFileName)
            };

            foreach (string configPath in configCandidates)
            {
                try
                {
                    if (!File.Exists(configPath)) continue;

                    string configDir = Path.GetDirectoryName(configPath) ?? baseDirectory;
                    HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    foreach (string rawLine in File.ReadAllLines(configPath, Encoding.UTF8))
                    {
                        string line = rawLine.Trim();
                        if (string.IsNullOrEmpty(line) || line.StartsWith("#") || line.StartsWith("//"))
                            continue;

                        string pathValue = line;
                        int eqIdx = line.IndexOf('=');
                        if (eqIdx > 0)
                        {
                            string key = line.Substring(0, eqIdx).Trim();
                            if (key.Equals("TemplatesPath", StringComparison.OrdinalIgnoreCase) ||
                                key.Equals("TemplatesFile", StringComparison.OrdinalIgnoreCase) ||
                                key.Equals("Templates", StringComparison.OrdinalIgnoreCase))
                            {
                                pathValue = line.Substring(eqIdx + 1).Trim();
                            }
                        }

                        if (pathValue.Length >= 2 && pathValue.StartsWith("\"") && pathValue.EndsWith("\""))
                        {
                            pathValue = pathValue.Substring(1, pathValue.Length - 2).Trim();
                        }

                        if (!string.IsNullOrWhiteSpace(pathValue))
                        {
                            string resolved = Path.IsPathRooted(pathValue)
                                ? pathValue
                                : Path.GetFullPath(Path.Combine(configDir, pathValue));
                            if (seen.Add(resolved))
                            {
                                results.Add(resolved);
                            }
                        }
                    }

                    if (results.Count > 0)
                        return results;
                }
                catch
                {
                    // Fall back to next candidate if config cannot be read
                }
            }

            string subTemplates = Path.Combine(supportDir, DefaultTemplatesFileName);
            if (File.Exists(subTemplates))
            {
                results.Add(subTemplates);
                return results;
            }

            string rootTemplates = Path.Combine(baseDirectory, DefaultTemplatesFileName);
            if (File.Exists(rootTemplates))
            {
                results.Add(rootTemplates);
                return results;
            }

            results.Add(subTemplates);
            return results;
        }

        internal static string ResolveTemplatesFilePath(string baseDirectory)
        {
            List<string> paths = ResolveTemplatesFilePaths(baseDirectory);
            return paths.Count > 0 ? paths[0] : null;
        }

        internal static string FormatTemplateSourceLabel(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return "file";
            string name = Path.GetFileNameWithoutExtension(filePath) ?? string.Empty;
            string stripped = Regex.Replace(name, @"(?:[_\-\s]+templates?)$", string.Empty, RegexOptions.IgnoreCase).Trim();
            return !string.IsNullOrWhiteSpace(stripped) ? stripped : name.Trim();
        }

        internal static List<TemplatePreset> MergeTemplatePresetSources(List<Tuple<string, List<TemplatePreset>>> sources)
        {
            List<TemplatePreset> merged = new List<TemplatePreset>();
            if (sources == null || sources.Count == 0) return merged;

            // Count occurrences of each template name across all files (case-insensitive)
            Dictionary<string, int> nameCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var src in sources)
            {
                if (src == null || src.Item2 == null) continue;
                foreach (TemplatePreset preset in src.Item2)
                {
                    if (preset == null || string.IsNullOrWhiteSpace(preset.Name)) continue;
                    nameCounts.TryGetValue(preset.Name, out int c);
                    nameCounts[preset.Name] = c + 1;
                }
            }

            // Keep all templates in order; disambiguate duplicate names with their source file label
            Dictionary<string, int> finalNameCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var src in sources)
            {
                if (src == null || src.Item2 == null) continue;
                string sourceLabel = FormatTemplateSourceLabel(src.Item1);

                foreach (TemplatePreset preset in src.Item2)
                {
                    if (preset == null || string.IsNullOrWhiteSpace(preset.Name)) continue;
                    bool isDuplicate = nameCounts.TryGetValue(preset.Name, out int count) && count > 1;
                    string candidateName = isDuplicate && !string.IsNullOrWhiteSpace(sourceLabel)
                        ? $"{preset.Name} ({sourceLabel})"
                        : preset.Name;

                    finalNameCounts.TryGetValue(candidateName, out int seenCount);
                    finalNameCounts[candidateName] = seenCount + 1;
                    string finalName = seenCount == 0 ? candidateName : $"{candidateName} #{seenCount + 1}";

                    merged.Add(new TemplatePreset { Name = finalName, Body = preset.Body });
                }
            }

            return merged;
        }

        internal static List<TemplatePreset> ParseTemplatesText(string content)
        {
            List<TemplatePreset> templates = new List<TemplatePreset>();
            if (string.IsNullOrWhiteSpace(content)) return templates;

            string[] lines = content.Replace("\r\n", "\n").Split('\n');
            string currentName = null;
            List<string> currentLines = new List<string>();

            Action flushCurrent = () =>
            {
                if (string.IsNullOrWhiteSpace(currentName)) return;

                // Trim leading and trailing blank lines inside each template section
                int start = 0;
                while (start < currentLines.Count && string.IsNullOrWhiteSpace(currentLines[start])) start++;
                int end = currentLines.Count - 1;
                while (end >= start && string.IsNullOrWhiteSpace(currentLines[end])) end--;

                if (start <= end)
                {
                    string body = string.Join(Environment.NewLine, currentLines.Skip(start).Take(end - start + 1));
                    templates.Add(new TemplatePreset { Name = currentName, Body = body });
                }

                currentName = null;
                currentLines.Clear();
            };

            foreach (string rawLine in lines)
            {
                string trimmed = rawLine.Trim();
                Match header = Regex.Match(trimmed, @"^\[([^\[\]=]+)\]$");
                if (header.Success)
                {
                    flushCurrent();
                    currentName = header.Groups[1].Value.Trim();
                    continue;
                }

                if (currentName != null)
                {
                    currentLines.Add(rawLine);
                }
            }

            flushCurrent();
            return templates;
        }

        internal static List<TemplatePreset> LoadClinicTemplates(string baseDirectoryOverride = null)
        {
            try
            {
                string baseDir = baseDirectoryOverride;
                if (string.IsNullOrWhiteSpace(baseDir))
                {
                    string asmLocation = Assembly.GetExecutingAssembly().Location;
                    baseDir = !string.IsNullOrWhiteSpace(asmLocation) ? Path.GetDirectoryName(asmLocation) : null;
                }

                List<string> templatePaths = ResolveTemplatesFilePaths(baseDir);
                if (templatePaths == null || templatePaths.Count == 0)
                    return new List<TemplatePreset>();

                if (templatePaths.Count == 1)
                {
                    string singlePath = templatePaths[0];
                    if (string.IsNullOrWhiteSpace(singlePath) || !File.Exists(singlePath))
                        return new List<TemplatePreset>();

                    string content = File.ReadAllText(singlePath, Encoding.UTF8);
                    List<TemplatePreset> parsed = ParseTemplatesText(content);
                    return MergeTemplatePresetSources(new List<Tuple<string, List<TemplatePreset>>>
                    {
                        Tuple.Create(singlePath, parsed)
                    });
                }

                // Read multiple template files in parallel off the UI thread while preserving config order
                var slots = new Tuple<string, List<TemplatePreset>>[templatePaths.Count];
                Parallel.For(0, templatePaths.Count, idx =>
                {
                    string path = templatePaths[idx];
                    try
                    {
                        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                        {
                            string content = File.ReadAllText(path, Encoding.UTF8);
                            slots[idx] = Tuple.Create(path, ParseTemplatesText(content));
                        }
                    }
                    catch
                    {
                        // Skip unreachable/unreadable file without blocking remaining template files
                    }
                });

                List<Tuple<string, List<TemplatePreset>>> loadedSources = slots.Where(s => s != null && s.Item2 != null && s.Item2.Count > 0).ToList();
                return MergeTemplatePresetSources(loadedSources);
            }
            catch
            {
                return new List<TemplatePreset>();
            }
        }

        internal static string BuildAppendedTemplateText(string existingText, string templateBody)
        {
            if (string.IsNullOrWhiteSpace(existingText))
                return templateBody ?? string.Empty;

            if (existingText.EndsWith("\r\n\r\n") || existingText.EndsWith("\n\n"))
                return existingText + templateBody;

            if (existingText.EndsWith("\r\n") || existingText.EndsWith("\n"))
                return existingText + Environment.NewLine + templateBody;

            return existingText + Environment.NewLine + Environment.NewLine + templateBody;
        }

        // =========================================================================
        // 1. UI Windows (Blank Minimal Input Popup, Help Window, Summary Window)
        // =========================================================================
        internal static ControlTemplate CreateLightTextBoxTemplate()
        {
            const string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TextBox'>" +
                "<Border Background='{TemplateBinding Background}' " +
                "BorderBrush='{TemplateBinding BorderBrush}' " +
                "BorderThickness='{TemplateBinding BorderThickness}' SnapsToDevicePixels='True'>" +
                "<ScrollViewer x:Name='PART_ContentHost' Focusable='False' />" +
                "</Border>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        internal static ControlTemplate CreateLightButtonTemplate()
        {
            const string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                "<Border x:Name='border' Background='{TemplateBinding Background}' " +
                "BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='3' SnapsToDevicePixels='True'>" +
                "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='True' />" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='border' Property='Background' Value='#FFEAEAEA' />" +
                "</Trigger>" +
                "<Trigger Property='IsPressed' Value='True'>" +
                "<Setter TargetName='border' Property='Background' Value='#FFD6D6D6' />" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        private static TextBox CreateStyledTextBox(string text, double fontSize, bool readOnly, double padding)
        {
            TextBox tb = new TextBox
            {
                Text = text,
                IsReadOnly = readOnly,
                IsReadOnlyCaretVisible = readOnly,
                AcceptsReturn = !readOnly,
                AcceptsTab = !readOnly,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = new FontFamily("Consolas"),
                FontSize = fontSize,
                Padding = new Thickness(padding),
                Background = Brushes.White,
                Foreground = Brushes.Black,
                CaretBrush = Brushes.Black,
                SelectionBrush = Brushes.DodgerBlue,
                SelectionOpacity = 0.45,
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(1),
                OverridesDefaultStyle = true,
                Style = new Style(typeof(TextBox)),
                Template = CreateLightTextBoxTemplate()
            };
            tb.Resources[SystemColors.HighlightBrushKey] = Brushes.DodgerBlue;
            tb.Resources[SystemColors.InactiveSelectionHighlightBrushKey] = Brushes.LightSteelBlue;
            return tb;
        }

        private static Button CreateStyledButton(string content, double width, double height, Thickness? margin = null)
        {
            Button btn = new Button
            {
                Content = content,
                Width = width,
                Height = height,
                Foreground = Brushes.Black,
                Background = Brushes.White,
                BorderBrush = Brushes.Gray,
                OverridesDefaultStyle = true,
                Style = new Style(typeof(Button)),
                Template = CreateLightButtonTemplate()
            };
            if (margin.HasValue) btn.Margin = margin.Value;
            return btn;
        }

        internal static ControlTemplate CreateLightListBoxTemplate()
        {
            const string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ListBox'>" +
                "<Border Background='White' BorderBrush='Gray' BorderThickness='1' SnapsToDevicePixels='True'>" +
                "<ScrollViewer Focusable='False' Padding='1'>" +
                "<ItemsPresenter SnapsToDevicePixels='True' />" +
                "</ScrollViewer>" +
                "</Border>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        internal static Style CreateLightListBoxItemStyle()
        {
            const string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ListBoxItem'>" +
                "<Setter Property='Focusable' Value='False' />" +
                "<Setter Property='Foreground' Value='Black' />" +
                "<Setter Property='Background' Value='White' />" +
                "<Setter Property='Padding' Value='6,3' />" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='ListBoxItem'>" +
                "<Border x:Name='bd' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>" +
                "<ContentPresenter />" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='bd' Property='Background' Value='#FFEBF5FF' />" +
                "</Trigger>" +
                "<Trigger Property='IsSelected' Value='True'>" +
                "<Setter TargetName='bd' Property='Background' Value='#FFB8DCFF' />" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>";
            return (Style)XamlReader.Parse(xaml);
        }

        internal static DataTemplate CreateLightAutocompleteItemTemplate()
        {
            const string xaml =
                "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>" +
                "<TextBlock Text='{Binding DisplayText}' Foreground='Black' FontFamily='Consolas' FontSize='12.5' />" +
                "</DataTemplate>";
            return (DataTemplate)XamlReader.Parse(xaml);
        }

        internal static ControlTemplate CreateLightComboBoxTemplate()
        {
            const string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBox'>" +
                "<Grid>" +
                "<ToggleButton x:Name='ToggleButton' Focusable='False' ClickMode='Press' " +
                "IsChecked='{Binding Path=IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>" +
                "<ToggleButton.Template>" +
                "<ControlTemplate TargetType='ToggleButton'>" +
                "<Border x:Name='border' Background='White' BorderBrush='Gray' BorderThickness='1' CornerRadius='3' SnapsToDevicePixels='True'>" +
                "<Grid>" +
                "<Grid.ColumnDefinitions>" +
                "<ColumnDefinition Width='*' />" +
                "<ColumnDefinition Width='20' />" +
                "</Grid.ColumnDefinitions>" +
                "<Path Grid.Column='1' HorizontalAlignment='Center' VerticalAlignment='Center' Fill='Black' Data='M 0 0 L 4 4 L 8 0 Z' />" +
                "</Grid>" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='border' Property='Background' Value='#FFEAEAEA' />" +
                "</Trigger>" +
                "<Trigger Property='IsPressed' Value='True'>" +
                "<Setter TargetName='border' Property='Background' Value='#FFD6D6D6' />" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</ToggleButton.Template>" +
                "</ToggleButton>" +
                "<ContentPresenter x:Name='ContentSite' IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' " +
                "ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' Margin='8,3,22,3' VerticalAlignment='Center' HorizontalAlignment='Left' />" +
                "<Popup x:Name='Popup' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='False' Focusable='False' PopupAnimation='None'>" +
                "<Border Background='White' BorderBrush='Gray' BorderThickness='1' MinWidth='{TemplateBinding ActualWidth}' MaxHeight='{TemplateBinding MaxDropDownHeight}' SnapsToDevicePixels='True'>" +
                "<ScrollViewer Margin='1' SnapsToDevicePixels='True'>" +
                "<StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Contained' />" +
                "</ScrollViewer>" +
                "</Border>" +
                "</Popup>" +
                "</Grid>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        internal static Style CreateLightComboBoxItemStyle()
        {
            const string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBoxItem'>" +
                "<Setter Property='Foreground' Value='Black' />" +
                "<Setter Property='Background' Value='White' />" +
                "<Setter Property='Padding' Value='8,4' />" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='ComboBoxItem'>" +
                "<Border x:Name='bd' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>" +
                "<ContentPresenter />" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsHighlighted' Value='True'>" +
                "<Setter TargetName='bd' Property='Background' Value='#FFB8DCFF' />" +
                "</Trigger>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='bd' Property='Background' Value='#FFEBF5FF' />" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>";
            return (Style)XamlReader.Parse(xaml);
        }

        private List<AutocompleteItem> BuildAutocompleteItems(StructureSet ss, PlanSetup plan, out EditorValidationContext validationContext)
        {
            List<AutocompleteItem> items = new List<AutocompleteItem>();
            List<string> ptvCandidateIds = new List<string>();
            validationContext = new EditorValidationContext();
            HashSet<int> autoCropDoses = new HashSet<int>();

            if (ss != null && ss.Structures != null)
            {
                List<Tuple<string, bool>> entries = new List<Tuple<string, bool>>();
                foreach (Structure s in ss.Structures)
                {
                    if (s == null) continue;
                    string id = s.Id;
                    if (string.IsNullOrWhiteSpace(id) || id.StartsWith("_TMP_", StringComparison.OrdinalIgnoreCase))
                        continue;
                    // Use HasSegment instead of IsEmpty at startup to avoid loading every 3D segment volume before the popup opens
                    bool hasSegment = s.HasSegment;
                    entries.Add(Tuple.Create(id, hasSegment));
                    if (hasSegment)
                    {
                        validationContext.ContouredIds.Add(id);
                        validationContext.ExactContouredIds.Add(id);

                        string dtype = s.DicomType ?? string.Empty;
                        if (id.StartsWith("PTV", StringComparison.OrdinalIgnoreCase) && dtype.Equals("PTV", StringComparison.OrdinalIgnoreCase))
                            validationContext.ValidWildcards.Add("PTV");
                        else if (id.StartsWith("CTV", StringComparison.OrdinalIgnoreCase) && dtype.Equals("CTV", StringComparison.OrdinalIgnoreCase))
                            validationContext.ValidWildcards.Add("CTV");
                        else if (id.StartsWith("GTV", StringComparison.OrdinalIgnoreCase) && dtype.Equals("GTV", StringComparison.OrdinalIgnoreCase))
                            validationContext.ValidWildcards.Add("GTV");
                        if (id.StartsWith("ITV", StringComparison.OrdinalIgnoreCase) &&
                            (dtype.Equals("ITV", StringComparison.OrdinalIgnoreCase) ||
                             dtype.Equals("CTV", StringComparison.OrdinalIgnoreCase) ||
                             dtype.Equals("IRRAD_VOLUME", StringComparison.OrdinalIgnoreCase)))
                        {
                            validationContext.ValidWildcards.Add("ITV");
                        }

                        if (dtype.Equals("PTV", StringComparison.OrdinalIgnoreCase) &&
                            TryExtractDoseFromPtvNameStatic(id, out double ptvDose))
                        {
                            autoCropDoses.Add((int)Math.Round(ptvDose));
                        }

                        if (IsPtvStructure(s))
                        {
                            ptvCandidateIds.Add(id);
                        }
                    }
                }

                if (autoCropDoses.Count >= 2)
                {
                    List<int> sortedDoses = autoCropDoses.OrderBy(d => d).ToList();
                    for (int i = 0; i < sortedDoses.Count - 1; i++)
                    {
                        validationContext.AutoCropOutputs.Add($"zPTV{sortedDoses[i].ToString(CultureInfo.InvariantCulture)}_opt");
                    }
                }

                AddStructureAutocompleteItems(items, entries);
            }

            double? plan100PercentCgy = null;
            try
            {
                if (plan != null && !double.IsNaN(plan.TotalDose.Dose) && plan.TotalDose.Dose > 0)
                {
                    double totalCgy = plan.TotalDose.Unit == DoseValue.DoseUnit.Gy
                        ? plan.TotalDose.Dose * 100.0
                        : (plan.TotalDose.Unit == DoseValue.DoseUnit.cGy ? plan.TotalDose.Dose : 0.0);

                    if (totalCgy > 0)
                    {
                        double pct = (!double.IsNaN(plan.TreatmentPercentage) && plan.TreatmentPercentage > 0.01 && plan.TreatmentPercentage <= 1.5)
                            ? plan.TreatmentPercentage
                            : 1.0;
                        plan100PercentCgy = totalCgy / pct;
                    }
                }
            }
            catch
            {
                plan100PercentCgy = null;
            }

            string singlePtvId = (ptvCandidateIds.Count == 1) ? ptvCandidateIds[0] : null;
            AddBuiltInAutocompleteItems(items, plan100PercentCgy, singlePtvId);
            return items;
        }

        internal static void AddStructureAutocompleteItems(List<AutocompleteItem> items, IEnumerable<Tuple<string, bool>> structureEntries)
        {
            if (items == null || structureEntries == null) return;

            List<string> contouredIds = structureEntries
                .Where(e => e != null && e.Item2 && !string.IsNullOrWhiteSpace(e.Item1))
                .Select(e => e.Item1)
                .ToList();

            contouredIds.Sort((a, b) => string.Compare(a, b, StringComparison.OrdinalIgnoreCase));

            foreach (string id in contouredIds)
            {
                bool needsQuotes = id.Any(char.IsWhiteSpace) || char.IsDigit(id[0]) || id[0] == '.';
                string insertText = needsQuotes ? $"\"{id}\"" : id;
                items.Add(new AutocompleteItem
                {
                    MatchText = id,
                    InsertText = insertText,
                    DisplayText = id,
                    HideOnExactMatch = true
                });
            }
        }

        internal static AutocompleteItem CreateSnippetAutocompleteItem(
            string matchText,
            string snippetTemplate,
            string displayText,
            bool hideOnExactMatch)
        {
            ParseSnippetTemplate(snippetTemplate, out string expanded, out List<SnippetPlaceholder> placeholders);
            return new AutocompleteItem
            {
                MatchText = matchText,
                InsertText = expanded,
                DisplayText = displayText,
                Placeholders = placeholders,
                HideOnExactMatch = hideOnExactMatch
            };
        }

        internal static void ParseSnippetTemplate(
            string template,
            out string expandedText,
            out List<SnippetPlaceholder> placeholders)
        {
            StringBuilder sb = new StringBuilder(template.Length);
            List<Tuple<int, SnippetPlaceholder>> indexed = new List<Tuple<int, SnippetPlaceholder>>();

            int i = 0;
            while (i < template.Length)
            {
                if (template[i] == '$' && i + 1 < template.Length && template[i + 1] == '{')
                {
                    int colonIdx = template.IndexOf(':', i + 2);
                    int closeIdx = template.IndexOf('}', i + 2);
                    if (colonIdx > i + 2 && closeIdx > colonIdx &&
                        int.TryParse(template.Substring(i + 2, colonIdx - i - 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out int order))
                    {
                        string defaultVal = template.Substring(colonIdx + 1, closeIdx - colonIdx - 1);
                        int startOffset = sb.Length;
                        sb.Append(defaultVal);
                        indexed.Add(Tuple.Create(order, new SnippetPlaceholder { Start = startOffset, Length = defaultVal.Length }));
                        i = closeIdx + 1;
                        continue;
                    }
                }

                sb.Append(template[i]);
                i++;
            }

            indexed.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            placeholders = indexed.Select(t => t.Item2).ToList();
            expandedText = sb.ToString();
        }

        private static string FormatCgyLabel(double doseCgy)
        {
            return Math.Abs(doseCgy - Math.Round(doseCgy)) < 1e-4
                ? ((long)Math.Round(doseCgy)).ToString(CultureInfo.InvariantCulture) + "cGy"
                : doseCgy.ToString("0.##", CultureInfo.InvariantCulture) + "cGy";
        }

        internal static void AddBuiltInAutocompleteItems(List<AutocompleteItem> items, double? plan100PercentCgy = null, string singlePtvId = null)
        {
            items.Add(CreateSnippetAutocompleteItem(
                "Margin",
                "Margin(${1:structure}, ${2:0mm})",
                "Margin(structure, 0mm)  [fn]",
                hideOnExactMatch: false));

            AutocompleteItem asymOuter = CreateSnippetAutocompleteItem(
                "AsymMargin(Outer)",
                "AsymMargin(${1:structure}, Outer, L=${2:0mm}, R=${3:0mm}, A=${4:0mm}, P=${5:0mm}, S=${6:0mm}, I=${7:0mm})",
                "AsymMargin(structure, Outer, L=0mm, R=0mm, A=0mm, P=0mm, S=0mm, I=0mm)  [expand]",
                hideOnExactMatch: false);
            asymOuter.SortGroup = "AsymMargin";
            asymOuter.GroupSortOrder = 0;
            items.Add(asymOuter);

            AutocompleteItem asymInner = CreateSnippetAutocompleteItem(
                "AsymMargin(Inner)",
                "AsymMargin(${1:structure}, Inner, L=${2:0mm}, R=${3:0mm}, A=${4:0mm}, P=${5:0mm}, S=${6:0mm}, I=${7:0mm})",
                "AsymMargin(structure, Inner, L=0mm, R=0mm, A=0mm, P=0mm, S=0mm, I=0mm)  [shrink]",
                hideOnExactMatch: false);
            asymInner.SortGroup = "AsymMargin";
            asymInner.GroupSortOrder = 1;
            items.Add(asymInner);

            items.Add(CreateSnippetAutocompleteItem(
                "Ring",
                "Ring(${1:structure}, outer=${2:0mm}, inner=${3:0mm}) & BODY",
                "Ring(structure, outer=0mm, inner=0mm) & BODY  [fn]",
                hideOnExactMatch: false));

            AddIsodoseAutocompleteItems(items, plan100PercentCgy);

            items.Add(new AutocompleteItem { MatchText = "autocrop(0)", InsertText = "autocrop(0)", DisplayText = "autocrop(0)  [wide: 4%/mm, default]", HideOnExactMatch = true, SortGroup = "autocrop", GroupSortOrder = 0 });
            items.Add(new AutocompleteItem { MatchText = "autocrop(1)", InsertText = "autocrop(1)", DisplayText = "autocrop(1)  [medium: 6%/mm]",        HideOnExactMatch = true, SortGroup = "autocrop", GroupSortOrder = 1 });
            items.Add(new AutocompleteItem { MatchText = "autocrop(2)", InsertText = "autocrop(2)", DisplayText = "autocrop(2)  [tight: 8%/mm]",         HideOnExactMatch = true, SortGroup = "autocrop", GroupSortOrder = 2 });

            // Smart CI defaults: pre-fill exact PTV name (when single PTV exists) and PTV/plan 100% dose
            string ciPtvDefault = !string.IsNullOrWhiteSpace(singlePtvId) ? singlePtvId : "PTV";
            string ciDoseDefault = "0cGy";
            if (!string.IsNullOrWhiteSpace(singlePtvId) && TryExtractDoseFromPtvNameStatic(singlePtvId, out double ptvDoseCgy))
            {
                ciDoseDefault = FormatCgyLabel(ptvDoseCgy);
            }
            else if (plan100PercentCgy.HasValue && plan100PercentCgy.Value > 0)
            {
                ciDoseDefault = FormatCgyLabel(plan100PercentCgy.Value);
            }

            items.Add(CreateSnippetAutocompleteItem(
                "CI",
                $"CI(PTV=${{1:{ciPtvDefault}}}, Dose=${{2:{ciDoseDefault}}})",
                $"CI(PTV={ciPtvDefault}, Dose={ciDoseDefault})  [cmd]",
                hideOnExactMatch: true));

            items.Add(new AutocompleteItem { MatchText = "srs_wire", InsertText = "srs_wire", DisplayText = "srs_wire  [cmd]", HideOnExactMatch = true });
            items.Add(new AutocompleteItem { MatchText = "PTV*",     InsertText = "PTV*",     DisplayText = "PTV*  [wildcard]", HideOnExactMatch = true });
            items.Add(new AutocompleteItem { MatchText = "CTV*",     InsertText = "CTV*",     DisplayText = "CTV*  [wildcard]", HideOnExactMatch = true });
            items.Add(new AutocompleteItem { MatchText = "GTV*",     InsertText = "GTV*",     DisplayText = "GTV*  [wildcard]", HideOnExactMatch = true });
            items.Add(new AutocompleteItem { MatchText = "ITV*",     InsertText = "ITV*",     DisplayText = "ITV*  [wildcard]", HideOnExactMatch = true });
        }

        private static bool TryExtractDoseFromPtvNameStatic(string ptvId, out double doseCgy)
        {
            doseCgy = 0;
            if (string.IsNullOrWhiteSpace(ptvId)) return false;
            Match m = Regex.Match(ptvId.Trim(), @"^(?:PTV(\d+)_.+|PTV_(\d+))$", RegexOptions.IgnoreCase);
            if (!m.Success) return false;
            string digits = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            return double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out doseCgy) && doseCgy > 0;
        }

        internal static void AddIsodoseAutocompleteItems(List<AutocompleteItem> items, double? plan100PercentCgy)
        {
            items.Add(new AutocompleteItem
            {
                MatchText = "isodose(107%)",
                InsertText = "isodose(107%)",
                DisplayText = "isodose(107%)  [isodose]",
                HideOnExactMatch = true,
                SortGroup = "isodose",
                GroupSortOrder = 0
            });

            AutocompleteItem iso100 = CreateSnippetAutocompleteItem(
                "isodose(100%)",
                "isodose(${1:100%})",
                "isodose(100%)  [isodose: default / custom]",
                hideOnExactMatch: true);
            iso100.SortGroup = "isodose";
            iso100.GroupSortOrder = 1;
            items.Add(iso100);

            items.Add(new AutocompleteItem
            {
                MatchText = "isodose(95%)",
                InsertText = "isodose(95%)",
                DisplayText = "isodose(95%)  [isodose]",
                HideOnExactMatch = true,
                SortGroup = "isodose",
                GroupSortOrder = 2
            });

            string absLabel;
            string absTag;
            if (plan100PercentCgy.HasValue && plan100PercentCgy.Value > 0)
            {
                double val = plan100PercentCgy.Value;
                string numStr = Math.Abs(val - Math.Round(val)) < 1e-4
                    ? ((long)Math.Round(val)).ToString(CultureInfo.InvariantCulture)
                    : val.ToString("0.##", CultureInfo.InvariantCulture);
                absLabel = $"{numStr}cGy";
                absTag = "[plan 100% dose]";
            }
            else
            {
                absLabel = "0cGy";
                absTag = "[absolute dose]";
            }

            AutocompleteItem isoAbs = CreateSnippetAutocompleteItem(
                $"isodose({absLabel})",
                $"isodose(${{1:{absLabel}}})",
                $"isodose({absLabel})  {absTag}",
                hideOnExactMatch: true);
            isoAbs.SortGroup = "isodose";
            isoAbs.GroupSortOrder = 3;
            items.Add(isoAbs);
        }

        internal enum AutocompleteContext { Normal, Template, OptionKey, OptionValue }

        internal static bool TryGetAutocompleteToken(string text, int caretIndex, out int tokenStart, out string prefix, out bool startsWithQuote)
        {
            return TryGetAutocompleteContext(text, caretIndex, allowEmpty: false, out tokenStart, out prefix, out startsWithQuote, out _, out _);
        }

        internal static bool TryGetAutocompleteToken(string text, int caretIndex, out int tokenStart, out string prefix, out bool startsWithQuote, out bool isTemplateTrigger)
        {
            bool ok = TryGetAutocompleteContext(text, caretIndex, allowEmpty: false, out tokenStart, out prefix, out startsWithQuote, out AutocompleteContext ctx, out _);
            isTemplateTrigger = (ctx == AutocompleteContext.Template);
            return ok;
        }

        internal static bool TryGetAutocompleteContext(
            string text,
            int caretIndex,
            bool allowEmpty,
            out int tokenStart,
            out string prefix,
            out bool startsWithQuote,
            out AutocompleteContext context,
            out string optionKeyName)
        {
            tokenStart = caretIndex;
            prefix = string.Empty;
            startsWithQuote = false;
            context = AutocompleteContext.Normal;
            optionKeyName = string.Empty;

            if (text == null || caretIndex < 0 || caretIndex > text.Length)
                return false;

            if (caretIndex == 0)
            {
                return allowEmpty;
            }

            int lineStart = text.LastIndexOf('\n', caretIndex - 1) + 1;

            // Suppress autocomplete if caret is inside a comment (# or //) on the current line;
            // track quotes, '@' template trigger, and unclosed '[' options block.
            bool inQuotes = false;
            int lastOpenQuote = -1;
            int templateAtIndex = -1;
            int lastOpenBracket = -1;
            for (int k = lineStart; k < caretIndex; k++)
            {
                char ch = text[k];
                if (ch == '"')
                {
                    inQuotes = !inQuotes;
                    lastOpenQuote = inQuotes ? k : -1;
                }
                else if (!inQuotes)
                {
                    if (ch == '#') return false;
                    if (ch == '/' && k + 1 < caretIndex && text[k + 1] == '/') return false;
                    if (ch == '[') lastOpenBracket = k;
                    else if (ch == ']') lastOpenBracket = -1;
                    else if (ch == '@' && lastOpenBracket < 0 && (k == lineStart || char.IsWhiteSpace(text[k - 1])))
                    {
                        templateAtIndex = k;
                    }
                }
            }

            // Inside [ ... ] trailing options block -> offer option keys or values
            if (lastOpenBracket >= lineStart)
            {
                int segStart = lastOpenBracket + 1;
                bool q = false;
                for (int k = lastOpenBracket + 1; k < caretIndex; k++)
                {
                    char ch = text[k];
                    if (ch == '"') q = !q;
                    else if (!q && ch == ',') segStart = k + 1;
                }

                // Locate '=' inside the current comma-delimited option segment
                int eqPos = -1;
                q = false;
                for (int k = segStart; k < caretIndex; k++)
                {
                    char ch = text[k];
                    if (ch == '"') q = !q;
                    else if (!q && ch == '=') { eqPos = k; break; }
                }

                if (eqPos >= segStart)
                {
                    context = AutocompleteContext.OptionValue;
                    optionKeyName = text.Substring(segStart, eqPos - segStart).Trim();
                    int valStart = eqPos + 1;
                    while (valStart < caretIndex && char.IsWhiteSpace(text[valStart])) valStart++;
                    tokenStart = valStart;
                    prefix = text.Substring(valStart, caretIndex - valStart);
                    return !string.IsNullOrEmpty(optionKeyName);
                }
                else
                {
                    context = AutocompleteContext.OptionKey;
                    int keyStart = segStart;
                    while (keyStart < caretIndex && char.IsWhiteSpace(text[keyStart])) keyStart++;
                    tokenStart = keyStart;
                    prefix = text.Substring(keyStart, caretIndex - keyStart);
                    return true;
                }
            }

            if (inQuotes && lastOpenQuote >= lineStart)
            {
                startsWithQuote = true;
                tokenStart = lastOpenQuote;
                prefix = text.Substring(lastOpenQuote + 1, caretIndex - lastOpenQuote - 1);
                return allowEmpty || prefix.Length >= 1;
            }

            if (templateAtIndex >= lineStart)
            {
                context = AutocompleteContext.Template;
                tokenStart = templateAtIndex;
                prefix = text.Substring(templateAtIndex + 1, caretIndex - templateAtIndex - 1);
                return true;
            }

            int i = caretIndex - 1;
            while (i >= lineStart)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c) || c == '(' || c == ')' || c == '[' || c == ']' ||
                    c == ',' || c == '+' || c == '&' || c == '=' || c == ';' || c == '"')
                {
                    break;
                }
                if (c == '-' && (i == lineStart || char.IsWhiteSpace(text[i - 1])))
                {
                    break;
                }
                i--;
            }

            tokenStart = i + 1;
            if (tokenStart >= caretIndex)
            {
                return allowEmpty;
            }

            prefix = text.Substring(tokenStart, caretIndex - tokenStart);
            return allowEmpty || prefix.Length > 0;
        }

        internal static List<AutocompleteItem> FilterOptionKeyAutocompleteItems(string prefix)
        {
            List<AutocompleteItem> allKeys = new List<AutocompleteItem>
            {
                new AutocompleteItem { MatchText = "High_Resolution=true",  InsertText = "High_Resolution=true",  DisplayText = "High_Resolution=true  [option]",  HideOnExactMatch = true, SortGroup = "opt", GroupSortOrder = 0 },
                new AutocompleteItem { MatchText = "High_Resolution=false", InsertText = "High_Resolution=false", DisplayText = "High_Resolution=false  [option]", HideOnExactMatch = true, SortGroup = "opt", GroupSortOrder = 1 },
                new AutocompleteItem { MatchText = "Type=",                 InsertText = "Type=",                 DisplayText = "Type=...  [option]",              HideOnExactMatch = false, AutoRetriggerAfterAccept = true, SortGroup = "opt", GroupSortOrder = 2 },
                new AutocompleteItem { MatchText = "Color=",                InsertText = "Color=",                DisplayText = "Color=...  [option]",             HideOnExactMatch = false, AutoRetriggerAfterAccept = true, SortGroup = "opt", GroupSortOrder = 3 },
                new AutocompleteItem { MatchText = "Code=",                 InsertText = "Code=",                 DisplayText = "Code=...  [option]",              HideOnExactMatch = false, AutoRetriggerAfterAccept = true, SortGroup = "opt", GroupSortOrder = 4 }
            };

            string q = (prefix ?? string.Empty).Trim();
            if (q.Length == 0) return allKeys;

            return allKeys
                .Where(item => item.MatchText.StartsWith(q, StringComparison.OrdinalIgnoreCase) ||
                               item.MatchText.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                .ToList();
        }

        internal static List<AutocompleteItem> FilterOptionValueAutocompleteItems(string optionKey, string prefix)
        {
            List<AutocompleteItem> values = new List<AutocompleteItem>();
            if (string.IsNullOrWhiteSpace(optionKey)) return values;

            if (optionKey.Equals("Type", StringComparison.OrdinalIgnoreCase))
            {
                string[] types = { "CONTROL", "PTV", "CTV", "GTV", "ITV", "ORGAN", "AVOIDANCE", "SUPPORT", "BODY" };
                for (int idx = 0; idx < types.Length; idx++)
                {
                    values.Add(new AutocompleteItem { MatchText = types[idx], InsertText = types[idx], DisplayText = $"{types[idx]}  [Type]", HideOnExactMatch = true, SortGroup = "val", GroupSortOrder = idx });
                }
            }
            else if (optionKey.Equals("Color", StringComparison.OrdinalIgnoreCase))
            {
                List<string> colorChoices = new List<string> { "random", "Red", "Orange" };
                colorChoices.AddRange(RandomColorNames);
                colorChoices.AddRange(new[] { "LightBlue", "DarkBlue", "Purple", "Green", "Brown", "Gray" });
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int idx = 0;
                foreach (string c in colorChoices)
                {
                    if (!seen.Add(c)) continue;
                    values.Add(new AutocompleteItem { MatchText = c, InsertText = c, DisplayText = $"{c}  [Color]", HideOnExactMatch = true, SortGroup = "val", GroupSortOrder = idx++ });
                }
            }
            else if (optionKey.Equals("High_Resolution", StringComparison.OrdinalIgnoreCase) ||
                     optionKey.Equals("HighResolution", StringComparison.OrdinalIgnoreCase))
            {
                values.Add(new AutocompleteItem { MatchText = "true",  InsertText = "true",  DisplayText = "true  [High_Resolution]",  HideOnExactMatch = true, SortGroup = "val", GroupSortOrder = 0 });
                values.Add(new AutocompleteItem { MatchText = "false", InsertText = "false", DisplayText = "false  [High_Resolution]", HideOnExactMatch = true, SortGroup = "val", GroupSortOrder = 1 });
            }
            else if (optionKey.Equals("Code", StringComparison.OrdinalIgnoreCase))
            {
                string[] codes = { "Control Region", "Ring", "PTV", "CTV", "GTV", "Organ", "Avoidance" };
                for (int idx = 0; idx < codes.Length; idx++)
                {
                    values.Add(new AutocompleteItem { MatchText = codes[idx], InsertText = codes[idx], DisplayText = $"{codes[idx]}  [Code]", HideOnExactMatch = true, SortGroup = "val", GroupSortOrder = idx });
                }
            }

            string q = (prefix ?? string.Empty).Trim();
            if (q.Length == 0) return values;

            List<AutocompleteItem> matched = values
                .Where(item => item.MatchText.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                .Concat(values.Where(item => !item.MatchText.StartsWith(q, StringComparison.OrdinalIgnoreCase) &&
                                             item.MatchText.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))
                .ToList();

            if (matched.Count == 1 && matched[0].MatchText.Equals(q, StringComparison.OrdinalIgnoreCase))
                return new List<AutocompleteItem>();

            return matched;
        }

        internal static List<AutocompleteItem> ExtractDefinedStructureItems(string text, int caretIndex, HashSet<string> existingStructureIds)
        {
            List<AutocompleteItem> dynamicItems = new List<AutocompleteItem>();
            if (string.IsNullOrEmpty(text) || caretIndex <= 0) return dynamicItems;

            int lineStart = text.LastIndexOf('\n', Math.Min(caretIndex, text.Length) - 1) + 1;
            if (lineStart <= 0) return dynamicItems;

            string preceding = text.Substring(0, lineStart);
            HashSet<string> added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string[] lines = preceding.Replace("\r\n", "\n").Split('\n');
            foreach (string rawLine in lines)
            {
                // Strip # or // comments outside quotes
                string clean = rawLine;
                bool inQuotes = false;
                for (int k = 0; k < rawLine.Length; k++)
                {
                    if (rawLine[k] == '"') inQuotes = !inQuotes;
                    else if (!inQuotes)
                    {
                        if (rawLine[k] == '#' || (rawLine[k] == '/' && k + 1 < rawLine.Length && rawLine[k + 1] == '/'))
                        {
                            clean = rawLine.Substring(0, k);
                            break;
                        }
                    }
                }

                // Split top-level ';' statements and inspect LHS before top-level '='
                inQuotes = false;
                int parenDepth = 0, bracketDepth = 0;
                int stmtStart = 0;
                for (int k = 0; k <= clean.Length; k++)
                {
                    bool atEnd = (k == clean.Length);
                    if (!atEnd)
                    {
                        char ch = clean[k];
                        if (ch == '"') inQuotes = !inQuotes;
                        else if (!inQuotes)
                        {
                            if (ch == '(') parenDepth++;
                            else if (ch == ')' && parenDepth > 0) parenDepth--;
                            else if (ch == '[') bracketDepth++;
                            else if (ch == ']' && bracketDepth > 0) bracketDepth--;
                        }
                    }

                    if (atEnd || (!inQuotes && parenDepth == 0 && bracketDepth == 0 && clean[k] == ';'))
                    {
                        string stmt = clean.Substring(stmtStart, k - stmtStart).Trim();
                        stmtStart = k + 1;
                        if (string.IsNullOrEmpty(stmt)) continue;

                        // Find top-level '='
                        bool q2 = false;
                        int p2 = 0, b2 = 0, eqIdx = -1;
                        for (int m = 0; m < stmt.Length; m++)
                        {
                            char c2 = stmt[m];
                            if (c2 == '"') q2 = !q2;
                            else if (!q2)
                            {
                                if (c2 == '(') p2++;
                                else if (c2 == ')' && p2 > 0) p2--;
                                else if (c2 == '[') b2++;
                                else if (c2 == ']' && b2 > 0) b2--;
                                else if (c2 == '=' && p2 == 0 && b2 == 0) { eqIdx = m; break; }
                            }
                        }

                        if (eqIdx > 0)
                        {
                            string lhs = stmt.Substring(0, eqIdx).Trim();
                            if (lhs.Length >= 2 && lhs.StartsWith("\"") && lhs.EndsWith("\""))
                                lhs = lhs.Substring(1, lhs.Length - 2);

                            if (!string.IsNullOrWhiteSpace(lhs) &&
                                lhs.Length <= MaxStructureIdLength &&
                                (existingStructureIds == null || !existingStructureIds.Contains(lhs)) &&
                                added.Add(lhs))
                            {
                                bool needsQuotes = lhs.Any(char.IsWhiteSpace) || char.IsDigit(lhs[0]) || lhs[0] == '.';
                                dynamicItems.Add(new AutocompleteItem
                                {
                                    MatchText = lhs,
                                    InsertText = needsQuotes ? $"\"{lhs}\"" : lhs,
                                    DisplayText = $"{lhs}  (defined above)",
                                    HideOnExactMatch = true
                                });
                            }
                        }
                    }
                }
            }

            return dynamicItems;
        }

        internal static List<AutocompleteItem> FilterTemplateAutocompleteItems(List<TemplatePreset> templates, string query)
        {
            List<AutocompleteItem> result = new List<AutocompleteItem>();
            if (templates == null || templates.Count == 0) return result;

            string trimmedQuery = (query ?? string.Empty).Trim();
            if (trimmedQuery.Length == 0)
            {
                foreach (TemplatePreset t in templates)
                {
                    result.Add(new AutocompleteItem
                    {
                        MatchText = t.Name,
                        InsertText = t.Body,
                        DisplayText = $"{t.Name}  [template]",
                        HideOnExactMatch = false
                    });
                }
                return result;
            }

            List<AutocompleteItem> prefixMatches = new List<AutocompleteItem>();
            List<AutocompleteItem> containsMatches = new List<AutocompleteItem>();

            foreach (TemplatePreset t in templates)
            {
                AutocompleteItem item = new AutocompleteItem
                {
                    MatchText = t.Name,
                    InsertText = t.Body,
                    DisplayText = $"{t.Name}  [template]",
                    HideOnExactMatch = false
                };

                if (t.Name.StartsWith(trimmedQuery, StringComparison.OrdinalIgnoreCase))
                    prefixMatches.Add(item);
                else if (t.Name.IndexOf(trimmedQuery, StringComparison.OrdinalIgnoreCase) >= 0)
                    containsMatches.Add(item);
            }

            result.AddRange(prefixMatches);
            result.AddRange(containsMatches);
            return result;
        }

        internal static List<AutocompleteItem> FilterAutocompleteItems(List<AutocompleteItem> allItems, string prefix, string rawToken, bool startsWithQuote = false, bool forceShow = false)
        {
            if (allItems == null)
                return new List<AutocompleteItem>();

            if (string.IsNullOrEmpty(prefix))
            {
                if (!forceShow) return new List<AutocompleteItem>();
                List<AutocompleteItem> allSorted = new List<AutocompleteItem>(allItems);
                allSorted.Sort(CompareAutocompleteItems);
                return allSorted;
            }

            // When typing a digit/dot prefix outside quotes (e.g., '1' or '5'), only match names starting with
            // that prefix so digit-prefixed structures like '1. GTV2000_R_Occipital' appear without popping up
            // on margins/doses like 'CTV + 5mm' or 'isodose(100%)'.
            bool prefixOnly = !startsWithQuote && (char.IsDigit(prefix[0]) || prefix[0] == '.');

            List<AutocompleteItem> prefixMatches = new List<AutocompleteItem>();
            List<AutocompleteItem> containsMatches = new List<AutocompleteItem>();

            foreach (AutocompleteItem item in allItems)
            {
                if (item.MatchText.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    prefixMatches.Add(item);
                }
                else if (!prefixOnly && item.MatchText.IndexOf(prefix, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    containsMatches.Add(item);
                }
            }

            prefixMatches.Sort(CompareAutocompleteItems);
            containsMatches.Sort(CompareAutocompleteItems);

            List<AutocompleteItem> combined = new List<AutocompleteItem>(prefixMatches.Count + containsMatches.Count);
            combined.AddRange(prefixMatches);
            combined.AddRange(containsMatches);

            // If the user already typed the only exact match, hide the popup so Enter inserts a newline naturally
            // (keep showing for required-argument function snippets like Ring/Margin/AsymMargin, or when Ctrl+Space forced)
            if (!forceShow && combined.Count == 1 &&
                (combined[0].InsertText.Equals(rawToken, StringComparison.OrdinalIgnoreCase) ||
                 (combined[0].HideOnExactMatch && combined[0].MatchText.Equals(prefix, StringComparison.OrdinalIgnoreCase))))
            {
                return new List<AutocompleteItem>();
            }

            return combined;
        }

        private static int CompareAutocompleteItems(AutocompleteItem a, AutocompleteItem b)
        {
            string keyA = !string.IsNullOrEmpty(a.SortGroup) ? a.SortGroup : a.MatchText;
            string keyB = !string.IsNullOrEmpty(b.SortGroup) ? b.SortGroup : b.MatchText;
            int cmp = string.Compare(keyA, keyB, StringComparison.OrdinalIgnoreCase);
            if (cmp != 0) return cmp;
            if (a.GroupSortOrder.HasValue && b.GroupSortOrder.HasValue)
                return a.GroupSortOrder.Value.CompareTo(b.GroupSortOrder.Value);
            return string.Compare(a.MatchText, b.MatchText, StringComparison.OrdinalIgnoreCase);
        }

        internal struct TextSpan
        {
            public int Start;
            public int Length;
        }

        internal sealed class EditorValidationContext
        {
            public HashSet<string> ContouredIds { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> ExactContouredIds { get; } = new HashSet<string>(StringComparer.Ordinal);
            public HashSet<string> ValidWildcards { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public List<string> AutoCropOutputs { get; } = new List<string>();
        }

        internal static List<TextSpan> FindUnidentifiedVariableSpans(
            string text,
            EditorValidationContext validationCtx,
            int? activeTypingCaret = null)
        {
            List<TextSpan> spans = new List<TextSpan>();
            if (string.IsNullOrEmpty(text) || validationCtx == null)
                return spans;

            HashSet<string> definedAbove = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> definedAboveExact = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> definedWildcards = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            int pos = 0;
            int len = text.Length;

            while (pos < len)
            {
                int lineStart = pos;
                int nlIdx = text.IndexOf('\n', lineStart);
                int lineEnd = nlIdx >= 0 ? nlIdx : len;
                pos = nlIdx >= 0 ? nlIdx + 1 : len;

                int effectiveEnd = lineEnd;
                if (effectiveEnd > lineStart && text[effectiveEnd - 1] == '\r')
                    effectiveEnd--;

                // Strip # or // comments outside double quotes
                bool inQuotes = false;
                int codeEnd = effectiveEnd;
                for (int k = lineStart; k < effectiveEnd; k++)
                {
                    char ch = text[k];
                    if (ch == '"') inQuotes = !inQuotes;
                    else if (!inQuotes)
                    {
                        if (ch == '#' || (ch == '/' && k + 1 < effectiveEnd && text[k + 1] == '/'))
                        {
                            codeEnd = k;
                            break;
                        }
                    }
                }

                // Split top-level ';' statements with exact character offsets
                inQuotes = false;
                int parenDepth = 0, bracketDepth = 0;
                int stmtStart = lineStart;
                for (int k = lineStart; k <= codeEnd; k++)
                {
                    bool atEnd = (k == codeEnd);
                    if (!atEnd)
                    {
                        char ch = text[k];
                        if (ch == '"') inQuotes = !inQuotes;
                        else if (!inQuotes)
                        {
                            if (ch == '(') parenDepth++;
                            else if (ch == ')' && parenDepth > 0) parenDepth--;
                            else if (ch == '[') bracketDepth++;
                            else if (ch == ']' && bracketDepth > 0) bracketDepth--;
                        }
                    }

                    if (atEnd || (!inQuotes && parenDepth == 0 && bracketDepth == 0 && text[k] == ';'))
                    {
                        int sStart = stmtStart;
                        int sEnd = k;
                        stmtStart = k + 1;

                        while (sStart < sEnd && char.IsWhiteSpace(text[sStart])) sStart++;
                        while (sEnd > sStart && char.IsWhiteSpace(text[sEnd - 1])) sEnd--;
                        if (sStart >= sEnd) continue;

                        string stmt = text.Substring(sStart, sEnd - sStart);

                        if (Regex.IsMatch(stmt, @"^srs_wire\s*(\(\s*\))?$", RegexOptions.IgnoreCase))
                        {
                            definedAbove.Add("NS_Wires");
                            definedAboveExact.Add("NS_Wires");
                            definedAbove.Add("Body_Identify");
                            definedAboveExact.Add("Body_Identify");
                            continue;
                        }

                        if (Regex.IsMatch(stmt, @"^autocrop(\s*\(.*\))?$", RegexOptions.IgnoreCase))
                        {
                            foreach (string outId in validationCtx.AutoCropOutputs)
                            {
                                definedAbove.Add(outId);
                                definedAboveExact.Add(outId);
                            }
                            continue;
                        }

                        if (Regex.IsMatch(stmt, @"^HI\s*(\(.*\))?$", RegexOptions.IgnoreCase))
                            continue;

                        int eqRel = FindTopLevelEqualsStatic(stmt);
                        if (eqRel < 0)
                        {
                            if (Regex.IsMatch(stmt, @"^CI\s*\((.*)\)$", RegexOptions.IgnoreCase))
                            {
                                ScanCiCommandUnidentifiedSpans(text, sStart, sEnd, validationCtx, definedAboveExact, spans);
                            }
                            continue;
                        }

                        if (eqRel == 0) continue;

                        string lhsRaw = stmt.Substring(0, eqRel).Trim();
                        string targetId = (lhsRaw.Length >= 2 && lhsRaw.StartsWith("\"") && lhsRaw.EndsWith("\""))
                            ? lhsRaw.Substring(1, lhsRaw.Length - 2)
                            : lhsRaw;

                        int rhsStart = sStart + eqRel + 1;
                        while (rhsStart < sEnd && char.IsWhiteSpace(text[rhsStart])) rhsStart++;

                        // Strip trailing [ ... ] options block from RHS while keeping exact character offsets
                        int rhsEnd = sEnd;
                        string trailingOptionsText = null;
                        if (rhsEnd > rhsStart && text[rhsEnd - 1] == ']')
                        {
                            bool q = false;
                            int bDepth = 0;
                            int openIdx = -1;
                            for (int i = rhsEnd - 1; i >= rhsStart; i--)
                            {
                                char c = text[i];
                                if (c == '"') q = !q;
                                else if (!q)
                                {
                                    if (c == ']') bDepth++;
                                    else if (c == '[')
                                    {
                                        bDepth--;
                                        if (bDepth == 0) { openIdx = i; break; }
                                    }
                                }
                            }
                            if (openIdx >= rhsStart)
                            {
                                trailingOptionsText = text.Substring(openIdx + 1, rhsEnd - openIdx - 2);
                                rhsEnd = openIdx;
                                while (rhsEnd > rhsStart && char.IsWhiteSpace(text[rhsEnd - 1])) rhsEnd--;
                            }
                        }

                        if (rhsStart < rhsEnd)
                        {
                            string rhsText = text.Substring(rhsStart, rhsEnd - rhsStart);
                            if (!Regex.IsMatch(rhsText, @"^isodose(?:\s*\([^)]*\))?$", RegexOptions.IgnoreCase))
                            {
                                ScanFormulaRhsUnidentifiedSpans(
                                    text,
                                    rhsStart,
                                    rhsEnd,
                                    validationCtx,
                                    definedAbove,
                                    definedWildcards,
                                    spans);
                            }
                        }

                        // Register LHS target as defined for subsequent statements
                        if (!string.IsNullOrWhiteSpace(targetId))
                        {
                            definedAbove.Add(targetId);
                            definedAboveExact.Add(targetId);

                            if (!string.IsNullOrWhiteSpace(trailingOptionsText))
                            {
                                Match typeMatch = Regex.Match(trailingOptionsText, @"\bType\s*=\s*""?(PTV|CTV|GTV|ITV)""?", RegexOptions.IgnoreCase);
                                if (typeMatch.Success)
                                {
                                    string tPrefix = typeMatch.Groups[1].Value.ToUpperInvariant();
                                    if (targetId.StartsWith(tPrefix, StringComparison.OrdinalIgnoreCase))
                                    {
                                        definedWildcards.Add(tPrefix);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            if (activeTypingCaret.HasValue)
            {
                int caret = activeTypingCaret.Value;
                spans.RemoveAll(sp => sp.Start + sp.Length == caret);
            }

            return spans;
        }

        private static int FindTopLevelEqualsStatic(string stmt)
        {
            bool inQuotes = false;
            int parenDepth = 0;
            int bracketDepth = 0;
            for (int i = 0; i < stmt.Length; i++)
            {
                char c = stmt[i];
                if (c == '"') inQuotes = !inQuotes;
                else if (!inQuotes)
                {
                    if (c == '(') parenDepth++;
                    else if (c == ')') parenDepth--;
                    else if (c == '[') bracketDepth++;
                    else if (c == ']') bracketDepth--;
                    else if (c == '=' && parenDepth == 0 && bracketDepth == 0)
                        return i;
                }
            }
            return -1;
        }

        private static void ScanCiCommandUnidentifiedSpans(
            string text,
            int stmtStart,
            int stmtEnd,
            EditorValidationContext ctx,
            HashSet<string> definedAboveExact,
            List<TextSpan> spans)
        {
            int openParen = text.IndexOf('(', stmtStart, stmtEnd - stmtStart);
            int closeParen = text.LastIndexOf(')', stmtEnd - 1, stmtEnd - stmtStart);
            if (openParen < 0 || closeParen <= openParen + 1) return;

            int argStart = openParen + 1;
            int argIndex = 0;
            bool inQuotes = false;
            int totalArgs = 0;

            // Collect top-level comma-delimited argument spans inside CI(...)
            List<TextSpan> argSpans = new List<TextSpan>();
            for (int i = openParen + 1; i <= closeParen; i++)
            {
                bool atEnd = (i == closeParen);
                if (!atEnd && text[i] == '"') inQuotes = !inQuotes;
                if (atEnd || (!inQuotes && text[i] == ','))
                {
                    int a = argStart;
                    int b = i;
                    argStart = i + 1;
                    while (a < b && char.IsWhiteSpace(text[a])) a++;
                    while (b > a && char.IsWhiteSpace(text[b - 1])) b--;
                    if (a < b) argSpans.Add(new TextSpan { Start = a, Length = b - a });
                }
            }

            totalArgs = argSpans.Count;
            if (totalArgs == 0 || totalArgs > 2) return;

            for (argIndex = 0; argIndex < totalArgs; argIndex++)
            {
                TextSpan sp = argSpans[argIndex];
                string rawArg = text.Substring(sp.Start, sp.Length);
                int eq = rawArg.IndexOf('=');

                int valStart;
                int valEnd;
                bool isPtvArg = false;

                if (eq > 0)
                {
                    string key = rawArg.Substring(0, eq).Trim();
                    if (!key.Equals("PTV", StringComparison.OrdinalIgnoreCase)) continue;
                    isPtvArg = true;
                    valStart = sp.Start + eq + 1;
                    valEnd = sp.Start + sp.Length;
                    while (valStart < valEnd && char.IsWhiteSpace(text[valStart])) valStart++;
                    while (valEnd > valStart && char.IsWhiteSpace(text[valEnd - 1])) valEnd--;
                }
                else
                {
                    valStart = sp.Start;
                    valEnd = sp.Start + sp.Length;
                    if (totalArgs == 1)
                    {
                        string unq = rawArg.Length >= 2 && rawArg.StartsWith("\"") && rawArg.EndsWith("\"")
                            ? rawArg.Substring(1, rawArg.Length - 2)
                            : rawArg;
                        if (!Regex.IsMatch(unq.Trim(), @"^[0-9]+(?:\.[0-9]+)?\s*(?:c?Gy)?$", RegexOptions.IgnoreCase))
                            isPtvArg = true;
                    }
                    else if (argIndex == 0)
                    {
                        isPtvArg = true;
                    }
                }

                if (!isPtvArg || valStart >= valEnd) continue;

                string valRaw = text.Substring(valStart, valEnd - valStart);
                string valUnquoted = (valRaw.Length >= 2 && valRaw.StartsWith("\"") && valRaw.EndsWith("\""))
                    ? valRaw.Substring(1, valRaw.Length - 2)
                    : valRaw;

                if (string.IsNullOrWhiteSpace(valUnquoted) || valUnquoted.Equals("None", StringComparison.OrdinalIgnoreCase))
                    continue;

                // CI requires an exact (case-sensitive) match to a contoured structure
                if (!ctx.ExactContouredIds.Contains(valUnquoted) && !definedAboveExact.Contains(valUnquoted))
                {
                    spans.Add(new TextSpan { Start = valStart, Length = valEnd - valStart });
                }
            }
        }

        private static void ScanFormulaRhsUnidentifiedSpans(
            string text,
            int rhsStart,
            int rhsEnd,
            EditorValidationContext ctx,
            HashSet<string> definedAbove,
            HashSet<string> definedWildcards,
            List<TextSpan> spans)
        {
            Stack<string> parenFuncStack = new Stack<string>();
            string pendingFuncName = null;
            bool prevWasNumber = false;
            int i = rhsStart;

            while (i < rhsEnd)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }

                if (c == '"')
                {
                    prevWasNumber = false;
                    int endQuote = text.IndexOf('"', i + 1);
                    if (endQuote < 0 || endQuote >= rhsEnd)
                    {
                        // Unterminated quote (user may still be typing) -> stop scanning this RHS
                        break;
                    }
                    string quotedId = text.Substring(i + 1, endQuote - i - 1);
                    if (!string.IsNullOrWhiteSpace(quotedId) &&
                        !ctx.ContouredIds.Contains(quotedId) &&
                        !definedAbove.Contains(quotedId))
                    {
                        spans.Add(new TextSpan { Start = i, Length = endQuote - i + 1 });
                    }
                    i = endQuote + 1;
                    continue;
                }

                if (c == '(')
                {
                    prevWasNumber = false;
                    string fn = pendingFuncName ?? string.Empty;
                    pendingFuncName = null;

                    if (fn.Equals("isodose", StringComparison.OrdinalIgnoreCase))
                    {
                        // Skip entire isodose(...) call since it contains only dose literals / dose= / level=
                        int depth = 1;
                        i++;
                        bool q = false;
                        while (i < rhsEnd && depth > 0)
                        {
                            if (text[i] == '"') q = !q;
                            else if (!q)
                            {
                                if (text[i] == '(') depth++;
                                else if (text[i] == ')') depth--;
                            }
                            i++;
                        }
                        continue;
                    }

                    parenFuncStack.Push(fn);
                    i++;
                    continue;
                }

                if (c == ')')
                {
                    prevWasNumber = false;
                    pendingFuncName = null;
                    if (parenFuncStack.Count > 0) parenFuncStack.Pop();
                    i++;
                    continue;
                }

                if (c == ',' || c == '=' || c == '+' || c == '|' || c == '&' || c == '-' || c == '%')
                {
                    prevWasNumber = false;
                    pendingFuncName = null;
                    i++;
                    continue;
                }

                if (char.IsDigit(c) || (c == '.' && i + 1 < rhsEnd && char.IsDigit(text[i + 1])))
                {
                    pendingFuncName = null;
                    bool hasDot = (c == '.');
                    i++;
                    while (i < rhsEnd && (char.IsDigit(text[i]) || (!hasDot && text[i] == '.')))
                    {
                        if (text[i] == '.') hasDot = true;
                        i++;
                    }
                    prevWasNumber = true;
                    continue;
                }

                if (char.IsLetter(c) || c == '_')
                {
                    int start = i;
                    i++;
                    while (i < rhsEnd)
                    {
                        char ch = text[i];
                        if (char.IsLetterOrDigit(ch) || ch == '_' || ch == '.' || ch == '*' || ch == '%')
                        {
                            i++;
                        }
                        else if (ch == '-' && i + 1 < rhsEnd && (char.IsLetterOrDigit(text[i + 1]) || text[i + 1] == '_'))
                        {
                            i++;
                        }
                        else
                        {
                            break;
                        }
                    }

                    string word = text.Substring(start, i - start);
                    bool wasAfterNum = prevWasNumber;
                    prevWasNumber = false;

                    // Skip distance/dose units directly following a number
                    if (wasAfterNum &&
                        (word.Equals("mm", StringComparison.OrdinalIgnoreCase) ||
                         word.Equals("cm", StringComparison.OrdinalIgnoreCase) ||
                         word.Equals("cGy", StringComparison.OrdinalIgnoreCase) ||
                         word.Equals("Gy", StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    int nextNonWs = i;
                    while (nextNonWs < rhsEnd && char.IsWhiteSpace(text[nextNonWs])) nextNonWs++;
                    char nextChar = nextNonWs < rhsEnd ? text[nextNonWs] : '\0';

                    // Skip built-in function names before '('
                    if (nextChar == '(' &&
                        (word.Equals("Margin", StringComparison.OrdinalIgnoreCase) ||
                         word.Equals("AsymMargin", StringComparison.OrdinalIgnoreCase) ||
                         word.Equals("Ring", StringComparison.OrdinalIgnoreCase) ||
                         word.Equals("isodose", StringComparison.OrdinalIgnoreCase)))
                    {
                        pendingFuncName = word;
                        continue;
                    }

                    string currentFunc = parenFuncStack.Count > 0 ? parenFuncStack.Peek() : string.Empty;

                    // Skip named argument keys before '=' inside Ring(...) / AsymMargin(...)
                    if (nextChar == '=' && !string.IsNullOrEmpty(currentFunc))
                    {
                        if (currentFunc.Equals("Ring", StringComparison.OrdinalIgnoreCase) &&
                            (word.Equals("outer", StringComparison.OrdinalIgnoreCase) ||
                             word.Equals("inner", StringComparison.OrdinalIgnoreCase)))
                        {
                            continue;
                        }
                        if (currentFunc.Equals("AsymMargin", StringComparison.OrdinalIgnoreCase) &&
                            word.Length == 1 && "LRAPSIlrapisi".IndexOf(word[0]) >= 0)
                        {
                            continue;
                        }
                    }

                    // Skip Outer / Inner geometry keyword inside AsymMargin(...)
                    if (currentFunc.Equals("AsymMargin", StringComparison.OrdinalIgnoreCase) &&
                        (word.Equals("Outer", StringComparison.OrdinalIgnoreCase) ||
                         word.Equals("Inner", StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    // Wildcard (e.g., PTV*, CTV*, GTV*, ITV*)
                    if (word.EndsWith("*"))
                    {
                        string prefix = word.Substring(0, word.Length - 1);
                        bool validWildcard = ctx.ValidWildcards.Contains(prefix) || definedWildcards.Contains(prefix);
                        if (!validWildcard)
                        {
                            spans.Add(new TextSpan { Start = start, Length = i - start });
                        }
                        continue;
                    }

                    // Structure variable reference
                    if (!ctx.ContouredIds.Contains(word) && !definedAbove.Contains(word))
                    {
                        spans.Add(new TextSpan { Start = start, Length = i - start });
                    }
                    continue;
                }

                prevWasNumber = false;
                pendingFuncName = null;
                i++;
            }
        }

        private sealed class VariableHighlightLayer : FrameworkElement
        {
            private static readonly Brush HighlightBrush;
            private readonly TextBox _textBox;
            private List<TextSpan> _spans = new List<TextSpan>();

            static VariableHighlightLayer()
            {
                SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(255, 245, 70));
                brush.Freeze();
                HighlightBrush = brush;
            }

            public VariableHighlightLayer(TextBox textBox)
            {
                _textBox = textBox;
                IsHitTestVisible = false;
                ClipToBounds = true;
            }

            public void SetSpans(List<TextSpan> spans)
            {
                _spans = spans ?? new List<TextSpan>();
                InvalidateVisual();
            }

            protected override void OnRender(DrawingContext dc)
            {
                if (_textBox == null || _spans == null || _spans.Count == 0) return;
                string text = _textBox.Text;
                if (string.IsNullOrEmpty(text)) return;

                ScrollViewer sv = _textBox.Template?.FindName("PART_ContentHost", _textBox) as ScrollViewer;
                bool pushedClip = false;
                if (sv != null && sv.ViewportWidth > 0 && sv.ViewportHeight > 0)
                {
                    Point origin = sv.TranslatePoint(new Point(0, 0), this);
                    dc.PushClip(new RectangleGeometry(new Rect(origin.X, origin.Y, sv.ViewportWidth, sv.ViewportHeight)));
                    pushedClip = true;
                }

                try
                {
                    int textLen = text.Length;
                    for (int i = 0; i < _spans.Count; i++)
                    {
                        TextSpan span = _spans[i];
                        if (span.Length <= 0 || span.Start < 0 || span.Start + span.Length > textLen) continue;

                        Rect rStart = _textBox.GetRectFromCharacterIndex(span.Start, false);
                        Rect rEnd = _textBox.GetRectFromCharacterIndex(span.Start + span.Length - 1, true);
                        if (rStart.IsEmpty || rEnd.IsEmpty ||
                            double.IsInfinity(rStart.Left) || double.IsInfinity(rEnd.Right) ||
                            double.IsNaN(rStart.Left) || double.IsNaN(rEnd.Right))
                        {
                            continue;
                        }

                        double left = Math.Min(rStart.Left, rEnd.Left);
                        double right = Math.Max(rStart.Right, rEnd.Right);
                        double top = Math.Min(rStart.Top, rEnd.Top);
                        double bottom = Math.Max(rStart.Bottom, rEnd.Bottom);
                        if (right <= left || bottom <= top) continue;

                        dc.DrawRoundedRectangle(
                            HighlightBrush,
                            null,
                            new Rect(left - 1.0, top, (right - left) + 2.0, bottom - top),
                            2.0,
                            2.0);
                    }
                }
                finally
                {
                    if (pushedClip) dc.Pop();
                }
            }
        }

        private string ShowFormulaInputWindow(List<AutocompleteItem> autocompleteItems, string lastInputForPatient, EditorValidationContext validationContext = null)
        {
            Window win = new Window
            {
                Title = "OptStructures (ARIA 18.1)",
                Width = 760,
                Height = 460,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.CanResize,
                Background = Brushes.White,
                Foreground = Brushes.Black
            };

            Grid grid = new Grid { Margin = new Thickness(12), Background = Brushes.White };
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Pre-seed 5 active lines so the user can move down immediately with the Down Arrow key
            string initialBlankLines = string.Concat(Enumerable.Repeat(Environment.NewLine, 4));
            TextBox tb = CreateStyledTextBox(initialBlankLines, fontSize: 13, readOnly: false, padding: 6);
            tb.Background = Brushes.Transparent;
            tb.BorderThickness = new Thickness(0);
            tb.CaretIndex = 0;

            VariableHighlightLayer highlightLayer = new VariableHighlightLayer(tb);
            Grid editorHost = new Grid { Background = Brushes.White };
            editorHost.Children.Add(highlightLayer);
            editorHost.Children.Add(tb);

            Border editorBorder = new Border
            {
                Background = Brushes.White,
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(1),
                SnapsToDevicePixels = true,
                Child = editorHost
            };
            Grid.SetRow(editorBorder, 0);
            grid.Children.Add(editorBorder);

            // IntelliSense-style autocomplete popup anchored to the caret
            ListBox acList = new ListBox
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12.5,
                Background = Brushes.White,
                Foreground = Brushes.Black,
                BorderThickness = new Thickness(0),
                MinWidth = 260,
                MaxWidth = 640,
                MaxHeight = 200,
                Focusable = false,
                OverridesDefaultStyle = true,
                Style = new Style(typeof(ListBox)),
                Template = CreateLightListBoxTemplate(),
                ItemContainerStyle = CreateLightListBoxItemStyle(),
                ItemTemplate = CreateLightAutocompleteItemTemplate()
            };

            Popup acPopup = new Popup
            {
                Child = acList,
                PlacementTarget = tb,
                Placement = PlacementMode.Relative,
                StaysOpen = true,
                AllowsTransparency = false,
                Focusable = false
            };

            bool suppressAutocomplete = false;
            bool ignoreSnippetTextChange = false;
            bool suppressTypingHighlightSkip = false;
            int activeTokenStart = 0;
            SnippetSession activeSnippet = null;
            List<TextSpan> currentUnidentifiedSpans = new List<TextSpan>();
            List<TemplatePreset> clinicTemplates = new List<TemplatePreset>();
            HashSet<string> existingStructureIds = new HashSet<string>(
                (autocompleteItems ?? new List<AutocompleteItem>()).Select(it => it.MatchText),
                StringComparer.OrdinalIgnoreCase);

            Action<bool> refreshHighlights = (skipActiveTypingToken) =>
            {
                if (validationContext == null) return;
                int? typingCaret = (skipActiveTypingToken && !suppressTypingHighlightSkip && tb.SelectionLength == 0)
                    ? tb.CaretIndex
                    : (int?)null;
                currentUnidentifiedSpans = FindUnidentifiedVariableSpans(tb.Text ?? string.Empty, validationContext, typingCaret);
                highlightLayer.SetSpans(currentUnidentifiedSpans);
            };

            Action hideAutocomplete = () => { acPopup.IsOpen = false; };

            Action<SnippetSession> selectActivePlaceholder = (session) =>
            {
                if (session == null || !session.HasActivePlaceholder) return;
                SnippetPlaceholder ph = session.CurrentPlaceholder;
                int textLen = (tb.Text ?? string.Empty).Length;
                int selStart = Math.Max(0, Math.Min(ph.Start, textLen));
                int selLen = Math.Max(0, Math.Min(ph.Length, textLen - selStart));
                tb.Select(selStart, selLen);
            };

            Action<bool> updateAutocomplete = null;

            Action acceptAutocomplete = () =>
            {
                if (!acPopup.IsOpen) return;
                AutocompleteItem chosen = acList.SelectedItem as AutocompleteItem;
                if (chosen == null)
                {
                    hideAutocomplete();
                    return;
                }

                int caret = tb.CaretIndex;
                int start = Math.Max(0, Math.Min(activeTokenStart, caret));
                int replaceEnd = Math.Max(caret, tb.SelectionStart + tb.SelectionLength);
                int replaceLen = Math.Max(0, replaceEnd - start);
                bool isSnippet = chosen.Placeholders != null && chosen.Placeholders.Count > 0;
                bool retrigger = chosen.AutoRetriggerAfterAccept;

                suppressAutocomplete = true;
                suppressTypingHighlightSkip = true;
                if (isSnippet)
                {
                    ignoreSnippetTextChange = true;
                }
                try
                {
                    tb.Select(start, replaceLen);
                    tb.SelectedText = chosen.InsertText;
                    acPopup.IsOpen = false;

                    if (isSnippet)
                    {
                        activeSnippet = new SnippetSession(start, chosen.InsertText.Length, chosen.Placeholders);
                        selectActivePlaceholder(activeSnippet);
                    }
                    else
                    {
                        tb.CaretIndex = start + chosen.InsertText.Length;
                    }
                }
                finally
                {
                    ignoreSnippetTextChange = false;
                    suppressTypingHighlightSkip = false;
                    suppressAutocomplete = false;
                }

                refreshHighlights(false);

                if (retrigger && updateAutocomplete != null)
                {
                    updateAutocomplete(true);
                }
            };

            updateAutocomplete = (forceShow) =>
            {
                if (suppressAutocomplete)
                {
                    hideAutocomplete();
                    return;
                }

                int caret = tb.CaretIndex;
                string text = tb.Text ?? string.Empty;
                if (!TryGetAutocompleteContext(text, caret, allowEmpty: forceShow, out int tokenStart, out string prefix, out bool startsWithQuote, out AutocompleteContext acContext, out string optionKeyName))
                {
                    hideAutocomplete();
                    return;
                }

                List<AutocompleteItem> matches;
                if (acContext == AutocompleteContext.Template)
                {
                    matches = FilterTemplateAutocompleteItems(clinicTemplates, prefix);
                }
                else if (acContext == AutocompleteContext.OptionKey)
                {
                    matches = FilterOptionKeyAutocompleteItems(prefix);
                }
                else if (acContext == AutocompleteContext.OptionValue)
                {
                    matches = FilterOptionValueAutocompleteItems(optionKeyName, prefix);
                }
                else
                {
                    List<AutocompleteItem> definedAbove = ExtractDefinedStructureItems(text, caret, existingStructureIds);
                    List<AutocompleteItem> pool = definedAbove.Count > 0
                        ? (autocompleteItems != null ? autocompleteItems.Concat(definedAbove).ToList() : definedAbove)
                        : autocompleteItems;

                    if (pool == null || pool.Count == 0)
                    {
                        hideAutocomplete();
                        return;
                    }

                    string rawToken = text.Substring(tokenStart, caret - tokenStart);
                    matches = FilterAutocompleteItems(pool, prefix, rawToken, startsWithQuote, forceShow);
                }

                if (matches.Count == 0)
                {
                    hideAutocomplete();
                    return;
                }

                activeTokenStart = tokenStart;
                acList.ItemsSource = matches;
                acList.SelectedIndex = 0;
                acList.ScrollIntoView(matches[0]);

                Rect caretRect = tb.GetRectFromCharacterIndex(caret, false);
                if (!caretRect.IsEmpty && !double.IsInfinity(caretRect.Left) && !double.IsInfinity(caretRect.Bottom))
                {
                    acPopup.HorizontalOffset = caretRect.Left;
                    acPopup.VerticalOffset = caretRect.Bottom + 2;
                }

                acPopup.IsOpen = true;
            };

            tb.TextChanged += (s, e) =>
            {
                if (activeSnippet != null && !ignoreSnippetTextChange)
                {
                    foreach (TextChange change in e.Changes)
                    {
                        if (!activeSnippet.ApplyTextChange(change.Offset, change.RemovedLength, change.AddedLength))
                        {
                            activeSnippet = null;
                            break;
                        }
                    }
                }

                refreshHighlights(!suppressTypingHighlightSkip);
                updateAutocomplete(false);
            };

            tb.SelectionChanged += (s, e) =>
            {
                if (!suppressTypingHighlightSkip && validationContext != null)
                {
                    refreshHighlights(tb.SelectionLength == 0);
                }
            };
            tb.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) => highlightLayer.InvalidateVisual()));
            tb.SizeChanged += (s, e) => highlightLayer.InvalidateVisual();

            tb.PreviewKeyDown += (s, e) =>
            {
                // VS Code-style Ctrl+Space manual autocomplete trigger (fast-fix: auto-selects yellow unidentified variable)
                if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    if (validationContext != null && currentUnidentifiedSpans.Count > 0)
                    {
                        int selStart = tb.SelectionStart;
                        int selEnd = tb.SelectionStart + tb.SelectionLength;
                        for (int idx = 0; idx < currentUnidentifiedSpans.Count; idx++)
                        {
                            TextSpan sp = currentUnidentifiedSpans[idx];
                            if (selStart >= sp.Start && selEnd <= sp.Start + sp.Length)
                            {
                                tb.Select(sp.Start, sp.Length);
                                break;
                            }
                        }
                    }
                    updateAutocomplete(true);
                    e.Handled = true;
                    return;
                }
                if (acPopup.IsOpen)
                {
                    if (e.Key == Key.Down)
                    {
                        if (acList.Items.Count > 0)
                        {
                            acList.SelectedIndex = (acList.SelectedIndex + 1) % acList.Items.Count;
                            acList.ScrollIntoView(acList.SelectedItem);
                        }
                        e.Handled = true;
                    }
                    else if (e.Key == Key.Up)
                    {
                        if (acList.Items.Count > 0)
                        {
                            acList.SelectedIndex = (acList.SelectedIndex - 1 + acList.Items.Count) % acList.Items.Count;
                            acList.ScrollIntoView(acList.SelectedItem);
                        }
                        e.Handled = true;
                    }
                    else if (e.Key == Key.Tab || e.Key == Key.Enter)
                    {
                        acceptAutocomplete();
                        e.Handled = true;
                    }
                    else if (e.Key == Key.Escape)
                    {
                        hideAutocomplete();
                        e.Handled = true;
                    }
                    else if (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Home || e.Key == Key.End)
                    {
                        hideAutocomplete();
                    }
                    return;
                }

                // VS Code-style snippet placeholder navigation with Tab / Shift+Tab / Escape
                if (activeSnippet != null)
                {
                    if (e.Key == Key.Tab)
                    {
                        int selStart = tb.SelectionStart;
                        int selEnd = tb.SelectionStart + tb.SelectionLength;
                        if (!activeSnippet.IsSelectionInActivePlaceholder(selStart, selEnd))
                        {
                            activeSnippet = null;
                            return;
                        }

                        bool backwards = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                        if (backwards)
                        {
                            if (activeSnippet.MovePrevious())
                            {
                                selectActivePlaceholder(activeSnippet);
                            }
                            e.Handled = true;
                        }
                        else
                        {
                            if (activeSnippet.MoveNext())
                            {
                                selectActivePlaceholder(activeSnippet);
                            }
                            else
                            {
                                int exitPos = Math.Max(0, Math.Min(activeSnippet.ExitOffset, (tb.Text ?? string.Empty).Length));
                                activeSnippet = null;
                                tb.CaretIndex = exitPos;
                            }
                            e.Handled = true;
                        }
                    }
                    else if (e.Key == Key.Escape)
                    {
                        activeSnippet = null;
                        e.Handled = true;
                    }
                    else if (e.Key == Key.Enter || e.Key == Key.Down || e.Key == Key.Up)
                    {
                        activeSnippet = null;
                    }
                }

                // Pressing Down Arrow on the last line automatically activates a new line below
                if (e.Key == Key.Down && Keyboard.Modifiers == ModifierKeys.None)
                {
                    int currentLine = tb.GetLineIndexFromCharacterIndex(tb.CaretIndex);
                    if (currentLine >= tb.LineCount - 1)
                    {
                        suppressAutocomplete = true;
                        try
                        {
                            string currentText = tb.Text ?? string.Empty;
                            tb.Select(currentText.Length, 0);
                            tb.SelectedText = Environment.NewLine;
                            tb.CaretIndex = tb.Text.Length;
                        }
                        finally
                        {
                            suppressAutocomplete = false;
                        }
                        e.Handled = true;
                    }
                }
            };

            acList.PreviewMouseLeftButtonDown += (s, e) =>
            {
                DependencyObject dep = e.OriginalSource as DependencyObject;
                while (dep != null && !(dep is ListBoxItem))
                {
                    dep = VisualTreeHelper.GetParent(dep);
                }

                ListBoxItem clickedItem = dep as ListBoxItem;
                if (clickedItem != null && clickedItem.DataContext is AutocompleteItem)
                {
                    acList.SelectedItem = clickedItem.DataContext;
                    acceptAutocomplete();
                    e.Handled = true;
                }
            };

            tb.LostFocus += (s, e) => hideAutocomplete();
            win.Deactivated += (s, e) => hideAutocomplete();
            win.LocationChanged += (s, e) => hideAutocomplete();
            win.SizeChanged += (s, e) => hideAutocomplete();

            Grid bottomBar = new Grid { Margin = new Thickness(0, 10, 0, 0), Background = Brushes.White };
            bottomBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bottomBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(bottomBar, 1);

            StackPanel leftBtnPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = Brushes.White
            };
            Grid.SetColumn(leftBtnPanel, 0);

            Button btnHelp = CreateStyledButton("Help", 80, 30);
            leftBtnPanel.Children.Add(btnHelp);

            // Site-specific clinic templates dropdown (loaded asynchronously from config/shared UNC file; hidden if unavailable)
            const string templatesHeader = "Templates (Alt+T)";
            ComboBox cbTemplates = new ComboBox
            {
                Width = 155,
                Height = 30,
                Margin = new Thickness(8, 0, 0, 0),
                Foreground = Brushes.Black,
                Background = Brushes.White,
                BorderBrush = Brushes.Gray,
                MaxDropDownHeight = 260,
                Visibility = Visibility.Collapsed,
                OverridesDefaultStyle = true,
                Style = new Style(typeof(ComboBox)),
                Template = CreateLightComboBoxTemplate(),
                ItemContainerStyle = CreateLightComboBoxItemStyle()
            };

            bool templateCanceledWithEsc = false;
            cbTemplates.DropDownOpened += (s, e) => { templateCanceledWithEsc = false; };
            cbTemplates.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    templateCanceledWithEsc = true;
                }
            };
            cbTemplates.DropDownClosed += (s, e) =>
            {
                if (!templateCanceledWithEsc && cbTemplates.SelectedItem is TemplatePreset chosenPreset)
                {
                    hideAutocomplete();
                    activeSnippet = null;
                    suppressAutocomplete = true;
                    suppressTypingHighlightSkip = true;
                    ignoreSnippetTextChange = true;
                    try
                    {
                        string current = tb.Text ?? string.Empty;
                        string updated = BuildAppendedTemplateText(current, chosenPreset.Body);
                        tb.Select(0, current.Length);
                        tb.SelectedText = updated;
                        tb.CaretIndex = tb.Text.Length;
                    }
                    finally
                    {
                        ignoreSnippetTextChange = false;
                        suppressTypingHighlightSkip = false;
                        suppressAutocomplete = false;
                    }
                    refreshHighlights(false);
                }
                cbTemplates.SelectedIndex = 0;
                tb.Focus();
            };
            leftBtnPanel.Children.Add(cbTemplates);

            // Alt+T keyboard shortcut opens Templates dropdown without touching the mouse
            win.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.System && e.SystemKey == Key.T && cbTemplates.Visibility == Visibility.Visible)
                {
                    hideAutocomplete();
                    cbTemplates.Focus();
                    cbTemplates.IsDropDownOpen = true;
                    e.Handled = true;
                }
            };

            // Load clinic templates asynchronously off the UI thread so UNC share latency never slows window startup
            bool windowClosed = false;
            win.Closed += (s, e) => { windowClosed = true; };
            Task.Run(() => LoadClinicTemplates()).ContinueWith(t =>
            {
                if (t.IsFaulted || t.IsCanceled) return;
                List<TemplatePreset> loaded = t.Result;
                if (loaded == null || loaded.Count == 0) return;

                win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (windowClosed) return;
                    clinicTemplates = loaded;
                    List<object> comboItems = new List<object>(loaded.Count + 1) { templatesHeader };
                    foreach (TemplatePreset preset in loaded)
                    {
                        comboItems.Add(preset);
                    }
                    cbTemplates.ItemsSource = comboItems;
                    cbTemplates.SelectedIndex = 0;
                    cbTemplates.Visibility = Visibility.Visible;
                }));
            });

            Button btnLoadLast = CreateStyledButton("Load Last Input", 125, 30, new Thickness(8, 0, 0, 0));
            btnLoadLast.Visibility = !string.IsNullOrEmpty(lastInputForPatient) ? Visibility.Visible : Visibility.Collapsed;
            btnLoadLast.Click += (s, e) =>
            {
                hideAutocomplete();
                activeSnippet = null;
                suppressAutocomplete = true;
                suppressTypingHighlightSkip = true;
                ignoreSnippetTextChange = true;
                try
                {
                    tb.Text = lastInputForPatient ?? string.Empty;
                    tb.CaretIndex = tb.Text.Length;
                }
                finally
                {
                    ignoreSnippetTextChange = false;
                    suppressTypingHighlightSkip = false;
                    suppressAutocomplete = false;
                }
                refreshHighlights(false);
                tb.Focus();
            };
            leftBtnPanel.Children.Add(btnLoadLast);
            bottomBar.Children.Add(leftBtnPanel);

            StackPanel btnPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Background = Brushes.White
            };
            Grid.SetColumn(btnPanel, 1);

            Button btnRun = CreateStyledButton("Run", 95, 30, new Thickness(0, 0, 8, 0));
            btnRun.IsDefault = false;
            Button btnCancel = CreateStyledButton("Cancel", 95, 30);
            btnCancel.IsCancel = true;

            Window helpWindow = null;
            Action closeHelpIfOpen = () =>
            {
                if (helpWindow != null)
                {
                    Window hw = helpWindow;
                    helpWindow = null;
                    try { hw.Close(); } catch { }
                }
            };

            btnHelp.Click += (s, e) =>
            {
                hideAutocomplete();
                if (helpWindow != null)
                {
                    if (helpWindow.WindowState == WindowState.Minimized)
                        helpWindow.WindowState = WindowState.Normal;
                    helpWindow.Activate();
                    return;
                }

                helpWindow = CreateHelpWindow(win);
                helpWindow.Closed += (hs, he) => { helpWindow = null; };
                helpWindow.Show();
            };

            bool accepted = false;
            btnRun.Click += (s, e) => { accepted = true; hideAutocomplete(); closeHelpIfOpen(); win.Close(); };
            btnCancel.Click += (s, e) => { accepted = false; hideAutocomplete(); closeHelpIfOpen(); win.Close(); };
            win.Closed += (s, e) => { hideAutocomplete(); closeHelpIfOpen(); };

            btnPanel.Children.Add(btnRun);
            btnPanel.Children.Add(btnCancel);
            bottomBar.Children.Add(btnPanel);
            grid.Children.Add(bottomBar);

            win.Content = grid;
            win.Loaded += (s, e) => { win.Activate(); tb.CaretIndex = 0; tb.Focus(); };

            win.ShowDialog();
            return accepted ? tb.Text : null;
        }

        private Window CreateHelpWindow(Window owner)
        {
            Window helpWin = new Window
            {
                Title = "Usage & Examples",
                Width = 720,
                Height = 520,
                Owner = owner,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.CanResize,
                Background = Brushes.White,
                Foreground = Brushes.Black
            };

            Grid grid = new Grid { Margin = new Thickness(12), Background = Brushes.White };
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBox tb = CreateStyledTextBox(GetHelpText(), fontSize: 12.5, readOnly: true, padding: 8);
            Grid.SetRow(tb, 0);
            grid.Children.Add(tb);

            Button btnClose = CreateStyledButton("Close", 90, 28, new Thickness(0, 10, 0, 0));
            btnClose.HorizontalAlignment = HorizontalAlignment.Right;
            btnClose.IsCancel = true;
            btnClose.Click += (s, e) => helpWin.Close();
            Grid.SetRow(btnClose, 1);
            grid.Children.Add(btnClose);

            helpWin.Content = grid;
            return helpWin;
        }

        private string GetHelpText()
        {
            return
@"Syntax:
  NewID = Expression [Code=..., Type=..., Color=..., High_Resolution=...]
  (Use # or // for comments; ; separates statements on one line)

Operators & Functions:
  Union:       PTV_All = PTV1 + PTV2
  Subtract:    optOAR = OAR - (PTV + 0.5cm)
  Intersect:   Hot = D105% & PTV
  Margin:      PTV = CTV + 5mm
               CTV_in = CTV - 3mm
               PTV = Margin(CTV, 5mm)
  Asymmetric:  PTV = AsymMargin(CTV, Outer, L=5mm, R=5mm, A=7mm, P=3mm, S=5mm, I=5mm)
               CTV_crop = AsymMargin(CTV, Inner, P=3mm)
  Ring / Wall: Matches Eclipse Extract Wall (outer > 0 outward, inner > 0 inward):
               Skin = Ring(BODY, outer=0cm, inner=0.3cm)
               NS_Ring = Ring(PTV, outer=2cm, inner=-0.5cm) & BODY
               NS_Ring_Touch = Ring(PTV, 15mm, 0mm) & BODY
  Wildcards:   PTV_All = PTV*     (also GTV*, CTV*, ITV*)

Options (defaults: Code=Control Region, Type=CONTROL, Color=random):
  NS_Ring = Ring(PTV, outer=2cm, inner=-0.5cm) & BODY [Code=Ring, Type=CONTROL, Color=Magenta, High_Resolution=false]
  optOAR = OAR - (PTV + 5mm) [Type=Avoidance]
  (If the LHS structure already exists and appears on the RHS — e.g. BODY = BODY - NS_Wires — or starts with 'PTV', its current Color, Type, and High_Resolution are preserved unless overridden.)

Built-in Commands:
  isodose       Convert a plan isodose level to a structure (default: 100%, 1 dose per line)
                isodose
                isodose(105%)
                D3200cGy = isodose(3200cGy)
                isodose(25.45Gy) [Color=Red, High_Resolution=true]
                Hotspot = isodose(105%) & PTV

  CI            Conformal index structures (DXXXXcGyn, NS_HDSpilln, NS_CSn)
                CI
                CI(PTV=PTV3500_ENT, Dose=3500cGy)

  autocrop      Crop lower-dose PTVs from higher-dose PTVs (0=4%/mm default, 1=6%/mm, 2=8%/mm)
                autocrop
                autocrop(0)   # wide: 4%/mm (default)
                autocrop(1)   # medium: 6%/mm
                autocrop(2)   # tight: 8%/mm

  srs_wire      Extract SRS open-face mask wire via 3D connected-component tracking (NS_Wires [HighRes], Body_Identify, update BODY)
                srs_wire

Clinic Templates (place OptStructures_templates.txt or OptStructures.config.txt in OptStructures\ next to OptStructures.esapi.dll):
  Type '@' (e.g., '@', '@Brain') to insert a template from the keyboard autocomplete list,
  or press Alt+T / click 'Templates' in the bottom-left bar to append a site preset.

Disclaimer:
  Provided ""AS IS"" under the MIT License without warranty. Not a medical device.
  Users are solely responsible for verifying all generated structures before clinical use.";
        }

        private void ShowSummaryWindow(ExecutionReport report)
        {
            StringBuilder sb = new StringBuilder();

            sb.AppendLine("=== Successfully Created / Updated Structures ===");
            if (report.Created.Count == 0)
                sb.AppendLine("  (None)");
            else
                foreach (string line in report.Created) sb.AppendLine("  + " + line);

            if (report.Notices.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("=== Notices ===");
                foreach (string line in report.Notices) sb.AppendLine("  * " + line);
            }

            if (report.Skipped.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("=== Skipped Structures ===");
                foreach (string line in report.Skipped) sb.AppendLine("  - " + line);
            }

            sb.AppendLine();
            sb.AppendLine("=== Failed / Could Not Be Created ===");
            if (report.Failed.Count == 0)
                sb.AppendLine("  (None)");
            else
                foreach (string line in report.Failed) sb.AppendLine("  ! " + line);

            Window win = new Window
            {
                Title = "OptStructures — Summary",
                Width = 740,
                Height = 460,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.CanResize,
                Background = Brushes.White,
                Foreground = Brushes.Black
            };

            Grid grid = new Grid { Margin = new Thickness(12), Background = Brushes.White };
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBox tb = CreateStyledTextBox(sb.ToString(), fontSize: 12, readOnly: true, padding: 6);
            Grid.SetRow(tb, 0);
            grid.Children.Add(tb);

            Button btnOk = CreateStyledButton("OK", 90, 28, new Thickness(0, 10, 0, 0));
            btnOk.HorizontalAlignment = HorizontalAlignment.Right;
            btnOk.IsDefault = true;
            btnOk.IsCancel = true;
            btnOk.Click += (s, e) => win.Close();
            Grid.SetRow(btnOk, 1);
            grid.Children.Add(btnOk);

            win.Content = grid;
            win.Loaded += (s, e) => { win.Activate(); btnOk.Focus(); };
            win.ShowDialog();
        }

        // =========================================================================
        // 2. Statement Splitting & Command Detection
        // =========================================================================
        internal List<string> ExtractStatements(string input)
        {
            List<string> results = new List<string>();
            string[] lines = input.Replace("\r\n", "\n").Split('\n');

            foreach (string rawLine in lines)
            {
                string line = StripLineComment(rawLine).Trim();
                if (string.IsNullOrEmpty(line)) continue;

                foreach (string part in SplitOutsideQuotesAndBrackets(line, ';'))
                {
                    string trimmed = part.Trim();
                    if (!string.IsNullOrEmpty(trimmed))
                    {
                        results.Add(trimmed);
                    }
                }
            }

            return results;
        }

        private string StripLineComment(string line)
        {
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '"') inQuotes = !inQuotes;
                if (!inQuotes)
                {
                    if (line[i] == '#') return line.Substring(0, i);
                    if (line[i] == '/' && i + 1 < line.Length && line[i + 1] == '/') return line.Substring(0, i);
                }
            }
            return line;
        }

        private List<string> SplitOutsideQuotesAndBrackets(string text, char delimiter)
        {
            List<string> parts = new List<string>();
            StringBuilder current = new StringBuilder();
            bool inQuotes = false;
            int bracketDepth = 0;
            int parenDepth = 0;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '"') inQuotes = !inQuotes;
                else if (!inQuotes)
                {
                    if (c == '[') bracketDepth++;
                    else if (c == ']' && bracketDepth > 0) bracketDepth--;
                    else if (c == '(') parenDepth++;
                    else if (c == ')' && parenDepth > 0) parenDepth--;
                    else if (c == delimiter && bracketDepth == 0 && parenDepth == 0)
                    {
                        parts.Add(current.ToString());
                        current.Clear();
                        continue;
                    }
                }
                current.Append(c);
            }

            if (current.Length > 0) parts.Add(current.ToString());
            return parts;
        }

        internal bool IsSrsWireCommand(string stmt)
        {
            return Regex.IsMatch(stmt, @"^srs_wire\s*(\(\s*\))?$", RegexOptions.IgnoreCase);
        }

        internal bool IsAutoCropCommand(string stmt)
        {
            return Regex.IsMatch(stmt, @"^autocrop(\s*\(.*\))?$", RegexOptions.IgnoreCase);
        }

        internal bool IsIsodoseCommand(string stmt)
        {
            if (FindTopLevelEquals(stmt) >= 0) return false;
            return Regex.IsMatch(stmt, @"^isodose(?:\s*\([^)]*\))?(?:\s*\[[^\]]*\])?$", RegexOptions.IgnoreCase);
        }

        internal bool IsCiCommand(string stmt)
        {
            return Regex.IsMatch(stmt, @"^CI(\s*\(.*\))?$", RegexOptions.IgnoreCase);
        }

        internal bool IsHiCommand(string stmt)
        {
            return Regex.IsMatch(stmt, @"^HI\s*(\(.*\))?$", RegexOptions.IgnoreCase);
        }

        // =========================================================================
        // 3. Formula Execution Engine (NewStructureID = Expression [Options])
        // =========================================================================
        private void ExecuteFormulaStatement(ScriptContext context, string stmt, ExecutionReport report, RunCache cache)
        {
            StructureSet ss = context.StructureSet;

            int eqIndex = FindTopLevelEquals(stmt);
            if (eqIndex <= 0)
            {
                throw new FormatException("Unrecognized formula syntax. Expected 'NewStructureID = Expression [options]' or a valid command.");
            }

            string targetId = Unquote(stmt.Substring(0, eqIndex).Trim());
            string rhsAndOptions = stmt.Substring(eqIndex + 1).Trim();

            if (string.IsNullOrWhiteSpace(targetId))
                throw new FormatException("Target structure ID cannot be empty.");
            if (targetId.Length > MaxStructureIdLength)
                throw new FormatException($"Target structure ID '{targetId}' exceeds Eclipse's {MaxStructureIdLength}-character limit.");

            StructureOptions options = new StructureOptions();
            string exprText = ExtractTrailingOptions(rhsAndOptions, options);

            if (string.IsNullOrWhiteSpace(exprText))
                throw new FormatException($"Formula for '{targetId}' has an empty expression.");

            // Direct isodose assignment (e.g., dose_100%abc = isodose, MyDose = isodose(30Gy) [Color=Red])
            if (IsIsodoseCommand(exprText))
            {
                ExecuteIsodoseCommand(context, stmt, report, cache, explicitTargetId: targetId, explicitCommandBody: exprText, explicitOptions: options);
                return;
            }

            List<Token> tokens = Tokenize(exprText);
            ExprParser parser = new ExprParser(tokens);
            ExprNode ast = parser.ParseExpression();

            List<Structure> referencedInputs = new List<Structure>();
            bool hasIsodoseInput = false;
            CollectReferencedStructures(ast, ss, cache, referencedInputs, ref hasIsodoseInput);

            if (referencedInputs.Count == 0 && !hasIsodoseInput)
                throw new InvalidOperationException($"No valid input structures found for '{targetId}'.");

            if (hasIsodoseInput && (context.PlanSetup == null || context.PlanSetup.Dose == null))
                throw new InvalidOperationException($"Formula for '{targetId}' uses isodose, which requires an open plan with a calculated dose.");

            Structure existing = FindStructureById(ss, targetId, cache);
            bool lhsAppearsOnRhs = existing != null &&
                referencedInputs.Any(s => ReferenceEquals(s, existing) || s.Id.Equals(existing.Id, StringComparison.OrdinalIgnoreCase));

            // Default High_Resolution / Color / Type preservation:
            //   1. Explicit [High_Resolution=...], [Color=...], [Type=...] always win.
            //   2. If LHS already exists and either appears on the RHS (self-update, e.g. BODY = BODY - NS_Wires)
            //      or starts with "PTV", preserve its existing High_Resolution, Color, and Type.
            //   3. Otherwise, High_Resolution defaults to true if all inputs are PTVs (and no isodose operand); else false.
            bool allInputsArePtv = !hasIsodoseInput && referencedInputs.All(IsPtvStructure);
            bool targetHighRes = ResolveTargetHighResolution(
                options.HighResolution,
                existing != null,
                existing != null && existing.IsHighResolution,
                targetId,
                allInputsArePtv,
                lhsAppearsOnRhs);
            bool preserveExistingColor = ShouldPreserveExistingColor(existing != null, targetId, options.ColorExplicit, lhsAppearsOnRhs);
            bool preserveExistingType = ShouldPreserveExistingType(existing != null, targetId, options.TypeExplicit, lhsAppearsOnRhs);

            List<Structure> tempExtraStructures = new List<Structure>();
            Structure selfOverwriteSnapshot = null;

            try
            {
                SegmentVolume resultVolume = EvaluateAst(ast, context, ss, targetHighRes, cache, tempExtraStructures);

                if (lhsAppearsOnRhs)
                {
                    string desiredType = options.TypeExplicit ? options.DicomType : (preserveExistingType ? existing.DicomType : "CONTROL");
                    bool willDeleteExisting =
                        (existing.IsHighResolution && !targetHighRes) ||
                        (options.TypeExplicit && !existing.DicomType.Equals(desiredType, StringComparison.OrdinalIgnoreCase));

                    if (willDeleteExisting)
                    {
                        selfOverwriteSnapshot = CreateTempStructure(ss, targetHighRes, cache);
                        selfOverwriteSnapshot.SegmentVolume = resultVolume;
                        resultVolume = selfOverwriteSnapshot.SegmentVolume;
                    }
                }

                Structure target = PrepareTargetStructure(
                    context,
                    targetId,
                    options,
                    targetHighRes,
                    cache,
                    out string prepError,
                    preserveExistingColor: preserveExistingColor,
                    preserveExistingType: preserveExistingType);
                if (target == null)
                {
                    report.Failed.Add($"'{targetId}': {prepError}");
                    return;
                }

                target.SegmentVolume = resultVolume;
                cache.InvalidateStructureVolume(target);

                string colorLabel = FormatAssignedColorLabel(options, preserveExistingColor);
                string emptyNote = target.IsEmpty ? " [Warning: resulting volume is empty]" : $" ({target.Volume:F2} cc)";
                report.Created.Add($"'{target.Id}' [Type={target.DicomType}, HighRes={target.IsHighResolution}, Color={colorLabel}]{emptyNote}");
            }
            finally
            {
                SafeRemoveStructure(ss, selfOverwriteSnapshot);
                CleanupTempStructures(ss, tempExtraStructures);
            }
        }

        internal static bool IsPtvNamedId(string structureId)
        {
            return !string.IsNullOrWhiteSpace(structureId) &&
                   structureId.Trim().StartsWith("PTV", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool ShouldPreserveExistingProperties(bool existingExists, string targetId, bool lhsAppearsOnRhs)
        {
            return existingExists && (lhsAppearsOnRhs || IsPtvNamedId(targetId));
        }

        internal static bool ResolveTargetHighResolution(
            bool? explicitHighRes,
            bool existingExists,
            bool existingIsHighRes,
            string targetId,
            bool defaultHighRes,
            bool lhsAppearsOnRhs = false)
        {
            if (explicitHighRes.HasValue)
                return explicitHighRes.Value;
            if (ShouldPreserveExistingProperties(existingExists, targetId, lhsAppearsOnRhs))
                return existingIsHighRes;
            return defaultHighRes;
        }

        internal static bool ShouldPreserveExistingColor(
            bool existingExists,
            string targetId,
            bool colorExplicit,
            bool lhsAppearsOnRhs = false)
        {
            return !colorExplicit && ShouldPreserveExistingProperties(existingExists, targetId, lhsAppearsOnRhs);
        }

        internal static bool ShouldPreserveExistingType(
            bool existingExists,
            string targetId,
            bool typeExplicit,
            bool lhsAppearsOnRhs = false)
        {
            return !typeExplicit && ShouldPreserveExistingProperties(existingExists, targetId, lhsAppearsOnRhs);
        }

        private static string FormatAssignedColorLabel(StructureOptions options, bool preservedExisting)
        {
            if (options.ColorExplicit) return options.ColorName;
            if (preservedExisting) return "kept";
            return $"{options.AssignedColorName} (random)";
        }

        private bool IsPtvStructure(Structure s)
        {
            return s != null &&
                   s.DicomType.Equals("PTV", StringComparison.OrdinalIgnoreCase) &&
                   s.Id.StartsWith("PTV", StringComparison.OrdinalIgnoreCase);
        }

        internal bool TryExtractDoseFromPtvName(string ptvId, out double doseCgy)
        {
            doseCgy = 0;
            if (string.IsNullOrWhiteSpace(ptvId)) return false;

            // Strict formats: PTVXXXX_Site  OR  PTV_XXXX  (XXXX = dose in cGy)
            Match m = Regex.Match(ptvId.Trim(), @"^(?:PTV(\d+)_.+|PTV_(\d+))$", RegexOptions.IgnoreCase);
            if (!m.Success) return false;

            string digits = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            return double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out doseCgy) && doseCgy > 0;
        }

        internal int FindTopLevelEquals(string stmt)
        {
            bool inQuotes = false;
            int parenDepth = 0;
            int bracketDepth = 0;
            for (int i = 0; i < stmt.Length; i++)
            {
                char c = stmt[i];
                if (c == '"') inQuotes = !inQuotes;
                else if (!inQuotes)
                {
                    if (c == '(') parenDepth++;
                    else if (c == ')') parenDepth--;
                    else if (c == '[') bracketDepth++;
                    else if (c == ']') bracketDepth--;
                    else if (c == '=' && parenDepth == 0 && bracketDepth == 0)
                        return i;
                }
            }
            return -1;
        }

        internal string ExtractTrailingOptions(string rhs, StructureOptions options)
        {
            string trimmed = rhs.Trim();
            if (!trimmed.EndsWith("]")) return trimmed;

            bool inQuotes = false;
            int depth = 0;
            int openIdx = -1;
            for (int i = trimmed.Length - 1; i >= 0; i--)
            {
                char c = trimmed[i];
                if (c == '"') inQuotes = !inQuotes;
                else if (!inQuotes)
                {
                    if (c == ']') depth++;
                    else if (c == '[')
                    {
                        depth--;
                        if (depth == 0)
                        {
                            openIdx = i;
                            break;
                        }
                    }
                }
            }

            if (openIdx < 0)
                throw new FormatException("Mismatched '[' and ']' in options block.");

            string optionBody = trimmed.Substring(openIdx + 1, trimmed.Length - openIdx - 2).Trim();
            ParseOptions(optionBody, options);
            return trimmed.Substring(0, openIdx).Trim();
        }

        private void ParseOptions(string optionBody, StructureOptions options)
        {
            if (string.IsNullOrWhiteSpace(optionBody)) return;

            foreach (string pair in SplitOutsideQuotesAndBrackets(optionBody, ','))
            {
                string item = pair.Trim();
                if (string.IsNullOrEmpty(item)) continue;

                int eq = item.IndexOf('=');
                if (eq <= 0)
                    throw new FormatException($"Invalid option '{item}'. Expected Key=Value.");

                string key = item.Substring(0, eq).Trim();
                string val = Unquote(item.Substring(eq + 1).Trim());

                if (key.Equals("Code", StringComparison.OrdinalIgnoreCase))
                {
                    options.Code = val;
                    options.CodeExplicit = true;
                }
                else if (key.Equals("Type", StringComparison.OrdinalIgnoreCase))
                {
                    options.DicomType = NormalizeDicomType(val);
                    options.TypeExplicit = true;
                }
                else if (key.Equals("Color", StringComparison.OrdinalIgnoreCase))
                {
                    if (val.Equals("random", StringComparison.OrdinalIgnoreCase))
                    {
                        options.ColorExplicit = false;
                    }
                    else
                    {
                        options.Color = ParseColor(val);
                        options.ColorName = val;
                        options.ColorExplicit = true;
                    }
                }
                else if (key.Equals("High_Resolution", StringComparison.OrdinalIgnoreCase) ||
                         key.Equals("HighResolution", StringComparison.OrdinalIgnoreCase))
                {
                    if (bool.TryParse(val, out bool hr))
                        options.HighResolution = hr;
                    else
                        throw new FormatException($"Invalid High_Resolution value '{val}'. Use true or false.");
                }
                else
                {
                    throw new FormatException($"Unrecognized option key '{key}'. Supported: Code, Type, Color, High_Resolution.");
                }
            }
        }

        private string NormalizeDicomType(string rawType)
        {
            string upper = rawType.Trim().ToUpperInvariant().Replace(" ", "_");
            if (upper == "BODY") return "EXTERNAL";
            return upper;
        }

        private Color ParseColor(string colorName)
        {
            if (NamedColors.TryGetValue(colorName.Trim(), out Color c))
                return c;

            try
            {
                object converted = ColorConverter.ConvertFromString(colorName.Trim());
                if (converted is Color parsed) return parsed;
            }
            catch { }

            throw new FormatException($"Unrecognized color '{colorName}'. Supported colors: {string.Join(", ", RandomColorNames)}.");
        }

        internal Color PickRandomColor(out string chosenName)
        {
            if (_shuffledColorBag.Count == 0 || _shuffledColorCursor >= _shuffledColorBag.Count)
            {
                _shuffledColorBag.Clear();
                _shuffledColorBag.AddRange(RandomColorNames);
                // Fisher-Yates shuffle so structures created in the same run get distinct colors without repeating
                for (int i = _shuffledColorBag.Count - 1; i > 0; i--)
                {
                    int j = _rng.Next(i + 1);
                    string tmp = _shuffledColorBag[i];
                    _shuffledColorBag[i] = _shuffledColorBag[j];
                    _shuffledColorBag[j] = tmp;
                }
                _shuffledColorCursor = 0;
            }

            chosenName = _shuffledColorBag[_shuffledColorCursor++];
            return NamedColors[chosenName];
        }

        private string Unquote(string s)
        {
            if (s.Length >= 2 && s.StartsWith("\"") && s.EndsWith("\""))
                return s.Substring(1, s.Length - 2);
            return s;
        }

        // =========================================================================
        // 4. Built-in Command: isodose
        // =========================================================================
        internal bool TryParseIsodoseCommandArgs(string commandBody, out IsodoseLevelSpec level, out string error)
        {
            level = null;
            error = string.Empty;

            Match cmdMatch = Regex.Match(commandBody.Trim(), @"^isodose(?:\s*\((.*)\))?$", RegexOptions.IgnoreCase);
            if (!cmdMatch.Success)
            {
                error = "Invalid isodose syntax. Examples: isodose, isodose(100%), isodose(3200cGy), isodose(25.45Gy).";
                return false;
            }

            if (cmdMatch.Groups[1].Success)
            {
                string inner = cmdMatch.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(inner))
                {
                    List<string> rawArgs = SplitOutsideQuotesAndBrackets(inner, ',')
                        .Select(a => a.Trim())
                        .Where(a => !string.IsNullOrEmpty(a))
                        .ToList();

                    if (rawArgs.Count > 1)
                    {
                        error = "The 'isodose' command accepts at most 1 dose value (e.g., isodose(100%) or isodose(30Gy)). To create multiple isodose structures, put each on its own line.";
                        return false;
                    }

                    if (rawArgs.Count == 1)
                    {
                        string valText = rawArgs[0];
                        int eq = valText.IndexOf('=');
                        if (eq > 0)
                        {
                            string key = valText.Substring(0, eq).Trim();
                            if (!key.Equals("dose", StringComparison.OrdinalIgnoreCase) &&
                                !key.Equals("level", StringComparison.OrdinalIgnoreCase))
                            {
                                error = $"Unknown parameter '{key}'. Supported parameters: dose, level (or pass the dose value directly, e.g., isodose(100%)).";
                                return false;
                            }
                            valText = valText.Substring(eq + 1).Trim();
                        }

                        if (!TryParseIsodoseLevel(Unquote(valText), out level, out error))
                        {
                            return false;
                        }
                        return true;
                    }
                }
            }

            // Default when called as 'isodose' or 'isodose()'
            level = new IsodoseLevelSpec
            {
                Value = 100.0,
                Unit = DoseValue.DoseUnit.Percent,
                DisplayLabel = "100%",
                BaseStructureId = "D100%"
            };
            return true;
        }

        private void ExecuteIsodoseCommand(
            ScriptContext context,
            string stmt,
            ExecutionReport report,
            RunCache cache,
            string explicitTargetId = null,
            string explicitCommandBody = null,
            StructureOptions explicitOptions = null)
        {
            PlanSetup plan = context.PlanSetup;
            if (plan == null)
            {
                report.Failed.Add($"[{stmt}] -> Error: No open plan was found. The 'isodose' command requires an open plan with a calculated dose.");
                return;
            }
            if (plan.Dose == null)
            {
                report.Failed.Add($"[{stmt}] -> Error: Active plan '{plan.Id}' has no calculated dose. The 'isodose' command requires a plan with a calculated dose.");
                return;
            }

            StructureOptions options = explicitOptions ?? new StructureOptions();
            string commandBody = explicitCommandBody ?? ExtractTrailingOptions(stmt, options);

            if (!TryParseIsodoseCommandArgs(commandBody, out IsodoseLevelSpec level, out string parseError))
            {
                report.Failed.Add($"[{stmt}] -> Error: {parseError}");
                return;
            }

            StructureSet ss = context.StructureSet;
            DoseValuePresentation originalPresentation = plan.DoseValuePresentation;

            try
            {
                string targetId = !string.IsNullOrWhiteSpace(explicitTargetId)
                    ? explicitTargetId
                    : ResolveNextIsodoseStructureId(ss, level.BaseStructureId, cache);

                if (targetId == null)
                {
                    report.Failed.Add($"[{stmt}] -> Error: Unable to find an available structure ID for base '{level.BaseStructureId}'.");
                    return;
                }

                Structure existingBefore = FindStructureById(ss, targetId, cache);
                bool preserveExistingPtv = !string.IsNullOrWhiteSpace(explicitTargetId) && existingBefore != null && IsPtvNamedId(targetId);
                bool targetHighRes = ResolveTargetHighResolution(
                    options.HighResolution,
                    preserveExistingPtv,
                    existingBefore != null && existingBefore.IsHighResolution,
                    targetId,
                    defaultHighRes: false);
                bool preserveExistingColor = preserveExistingPtv && !options.ColorExplicit;

                // Convert isodose into a temporary structure first, then assign via doseStruct.SegmentVolume setter.
                // Assigning through SegmentVolume fires Eclipse External Beam Planning's structure-updated notification
                // immediately (avoiding the EBP quirk where ConvertDoseLevelToStructure appears empty until switching to Contouring)
                // and allows updating existing high-res structures (e.g. PTV*) in place without deleting/recreating them.
                Structure tmpDose = CreateTempStructure(ss, requireHighRes: false, cache);
                Structure doseStruct = null;
                bool createdNew = false;

                try
                {
                    ConvertDoseLevelIntoStructure(plan, tmpDose, level);

                    if (targetHighRes && !tmpDose.IsHighResolution)
                    {
                        if (tmpDose.CanConvertToHighResolution())
                        {
                            tmpDose.ConvertToHighResolution();
                        }
                        else if (!(ss.Image != null && ss.Image.XSize <= 256 && ss.Image.YSize <= 256))
                        {
                            report.Failed.Add($"[{stmt}] -> Error: Structure '{targetId}' could not be converted to high-resolution.");
                            return;
                        }
                    }

                    bool effectiveHighRes = tmpDose.IsHighResolution;
                    doseStruct = PrepareTargetStructure(
                        context,
                        targetId,
                        options,
                        targetHighRes: effectiveHighRes,
                        cache: cache,
                        error: out string prepError,
                        preserveExistingColor: preserveExistingColor,
                        preserveExistingType: preserveExistingPtv);
                    if (doseStruct == null)
                    {
                        report.Failed.Add($"[{stmt}] -> Error creating '{targetId}': {prepError}");
                        return;
                    }

                    createdNew = (existingBefore == null || !ReferenceEquals(doseStruct, existingBefore));
                    doseStruct.SegmentVolume = tmpDose.SegmentVolume;
                    cache.InvalidateStructureVolume(doseStruct);

                    string colorLabel = FormatAssignedColorLabel(options, preserveExistingColor);
                    string emptyNote = doseStruct.IsEmpty ? " [Warning: isodose volume is empty]" : $" ({doseStruct.Volume:F2} cc)";
                    report.Created.Add($"'{doseStruct.Id}' ({level.DisplayLabel} isodose from plan '{plan.Id}') [Type={doseStruct.DicomType}, HighRes={doseStruct.IsHighResolution}, Color={colorLabel}]{emptyNote}");
                }
                catch (Exception ex)
                {
                    if (createdNew && doseStruct != null)
                    {
                        cache.UnregisterStructure(doseStruct);
                        SafeRemoveStructure(ss, doseStruct);
                    }
                    report.Failed.Add($"[{stmt}] -> Error converting {level.DisplayLabel} isodose to '{targetId}': {ex.Message}");
                }
                finally
                {
                    SafeRemoveStructure(ss, tmpDose);
                }
            }
            finally
            {
                try { plan.DoseValuePresentation = originalPresentation; } catch { }
            }
        }

        private void ConvertDoseLevelIntoStructure(PlanSetup plan, Structure targetStruct, IsodoseLevelSpec level)
        {
            DoseValue targetDoseValue;
            if (level.Unit == DoseValue.DoseUnit.Percent)
            {
                plan.DoseValuePresentation = DoseValuePresentation.Relative;
                targetDoseValue = new DoseValue(level.Value, DoseValue.DoseUnit.Percent);
            }
            else
            {
                plan.DoseValuePresentation = DoseValuePresentation.Absolute;
                DoseValue.DoseUnit planDoseUnit = plan.Dose.DoseMax3D.Unit;
                double doseCgy = (level.Unit == DoseValue.DoseUnit.Gy) ? level.Value * 100.0 : level.Value;
                targetDoseValue = (planDoseUnit == DoseValue.DoseUnit.Gy)
                    ? new DoseValue(doseCgy / 100.0, DoseValue.DoseUnit.Gy)
                    : new DoseValue(doseCgy, DoseValue.DoseUnit.cGy);
            }

            targetStruct.ConvertDoseLevelToStructure(plan.Dose, targetDoseValue);
        }

        internal bool TryParseIsodoseLevel(string rawValue, out IsodoseLevelSpec spec, out string error)
        {
            spec = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(rawValue))
            {
                error = "Dose value cannot be empty. Examples: 100%, 3000cGy, 25.45Gy.";
                return false;
            }

            string trimmed = rawValue.Trim();
            Match m = Regex.Match(trimmed, @"^([0-9]+(?:\.[0-9]+)?)\s*(%|cGy|Gy)$", RegexOptions.IgnoreCase);
            if (!m.Success)
            {
                error = $"Invalid dose '{rawValue}'. Specify a positive number with unit %, cGy, or Gy (e.g., 100%, 3000cGy, 25.45Gy).";
                return false;
            }

            if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) || val <= 0)
            {
                error = $"Dose value '{rawValue}' must be greater than 0.";
                return false;
            }

            string numLabel = val.ToString("0.####", CultureInfo.InvariantCulture);
            string unitRaw = m.Groups[2].Value;

            if (unitRaw == "%")
            {
                spec = new IsodoseLevelSpec
                {
                    Value = val,
                    Unit = DoseValue.DoseUnit.Percent,
                    DisplayLabel = $"{numLabel}%",
                    BaseStructureId = $"D{numLabel}%"
                };
            }
            else if (unitRaw.Equals("Gy", StringComparison.OrdinalIgnoreCase))
            {
                string cgyLabel = Math.Round(val * 100.0, 4).ToString("0.####", CultureInfo.InvariantCulture);
                spec = new IsodoseLevelSpec
                {
                    Value = val,
                    Unit = DoseValue.DoseUnit.Gy,
                    DisplayLabel = $"{numLabel} Gy",
                    BaseStructureId = $"D{cgyLabel}cGy"
                };
            }
            else
            {
                spec = new IsodoseLevelSpec
                {
                    Value = val,
                    Unit = DoseValue.DoseUnit.cGy,
                    DisplayLabel = $"{numLabel} cGy",
                    BaseStructureId = $"D{numLabel}cGy"
                };
            }

            return true;
        }

        private string ResolveNextIsodoseStructureId(StructureSet ss, string baseName, RunCache cache)
        {
            string baseCandidate = baseName.Length > MaxStructureIdLength
                ? baseName.Substring(0, MaxStructureIdLength)
                : baseName;

            if (FindStructureById(ss, baseCandidate, cache) == null)
                return baseCandidate;

            for (int n = 1; n <= 999; n++)
            {
                string indexed = BuildIndexedStructureId(baseName, n);
                if (FindStructureById(ss, indexed, cache) == null)
                    return indexed;
            }

            return null;
        }

        // =========================================================================
        // 4b. Built-in Command: CI(PTV, Dose)
        // =========================================================================
        private void ExecuteCiCommand(ScriptContext context, string stmt, ExecutionReport report, RunCache cache)
        {
            // 1. Verify an open plan with a calculated dose exists
            PlanSetup plan = context.PlanSetup;
            if (plan == null)
            {
                report.Failed.Add($"[{stmt}] -> Error: No open plan was found. The 'CI' command requires an open plan with a calculated dose.");
                return;
            }
            if (plan.Dose == null)
            {
                report.Failed.Add($"[{stmt}] -> Error: Active plan '{plan.Id}' has no calculated dose. The 'CI' command requires a plan with a calculated dose.");
                return;
            }

            StructureSet ss = context.StructureSet;

            // 2. Parse optional PTV and Dose arguments
            string ptvArg = null;
            string doseArg = null;

            Match parenMatch = Regex.Match(stmt, @"^CI\s*\((.*)\)$", RegexOptions.IgnoreCase);
            if (parenMatch.Success)
            {
                string inner = parenMatch.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(inner))
                {
                    List<string> rawArgs = SplitOutsideQuotesAndBrackets(inner, ',')
                        .Select(a => a.Trim())
                        .Where(a => !string.IsNullOrEmpty(a))
                        .ToList();

                    if (rawArgs.Count > 2)
                    {
                        report.Failed.Add($"[{stmt}] -> Error: CI accepts at most 2 arguments: CI(PTV, Dose).");
                        return;
                    }

                    for (int argIdx = 0; argIdx < rawArgs.Count; argIdx++)
                    {
                        string rawArg = rawArgs[argIdx];
                        int eq = rawArg.IndexOf('=');
                        if (eq > 0)
                        {
                            string key = rawArg.Substring(0, eq).Trim();
                            string val = Unquote(rawArg.Substring(eq + 1).Trim());
                            if (val.Equals("None", StringComparison.OrdinalIgnoreCase)) val = null;

                            if (key.Equals("PTV", StringComparison.OrdinalIgnoreCase))
                            {
                                ptvArg = val;
                            }
                            else if (key.Equals("Dose", StringComparison.OrdinalIgnoreCase))
                            {
                                doseArg = val;
                            }
                            else
                            {
                                report.Failed.Add($"[{stmt}] -> Error: Unknown parameter '{key}'. Supported parameters: PTV, Dose.");
                                return;
                            }
                        }
                        else
                        {
                            string val = Unquote(rawArg);
                            if (val.Equals("None", StringComparison.OrdinalIgnoreCase)) val = null;

                            if (rawArgs.Count == 1)
                            {
                                if (val != null && IsDoseLiteral(val))
                                    doseArg = val;
                                else
                                    ptvArg = val;
                            }
                            else
                            {
                                if (argIdx == 0) ptvArg = val;
                                else doseArg = val;
                            }
                        }
                    }
                }
            }

            // 3. Resolve PTV structure
            Structure ptv = null;
            if (string.IsNullOrWhiteSpace(ptvArg))
            {
                List<Structure> ptvCandidates = ss.Structures
                    .Where(s => IsPtvStructure(s) && s.HasSegment && !s.IsEmpty)
                    .ToList();

                if (ptvCandidates.Count == 0)
                {
                    report.Failed.Add($"[{stmt}] -> Error: No non-empty PTV structure (DicomType == 'PTV' and name starting with 'PTV') found in the Structure Set.");
                    return;
                }

                if (ptvCandidates.Count > 1)
                {
                    string names = string.Join(", ", ptvCandidates.Select(s => s.Id));
                    report.Failed.Add($"[{stmt}] -> Error: Multiple PTV structures found ({names}). Please specify the exact PTV name, e.g., CI(PTV3500_ENT, 3500cGy).");
                    return;
                }

                ptv = ptvCandidates[0];
            }
            else
            {
                // Exact name match (case-sensitive) via O(1) cache lookup
                Structure ciMatch = FindStructureById(ss, ptvArg, cache);
                ptv = (ciMatch != null && string.Equals(ciMatch.Id, ptvArg, StringComparison.Ordinal)) ? ciMatch : null;
                if (ptv == null)
                {
                    string hint = ciMatch != null ? $" (Did you mean '{ciMatch.Id}'? Exact name match is required.)" : string.Empty;
                    report.Failed.Add($"[{stmt}] -> Error: Structure '{ptvArg}' was not found in the active Structure Set.{hint}");
                    return;
                }

                if (!ptv.HasSegment || ptv.IsEmpty)
                {
                    report.Failed.Add($"[{stmt}] -> Error: Target PTV structure '{ptv.Id}' is empty.");
                    return;
                }
            }

            // 4. Resolve Dose in cGy (from explicit argument, or strictly from PTVXXXX_Site / PTV_XXXX)
            double doseCgy;
            if (!string.IsNullOrWhiteSpace(doseArg))
            {
                if (!TryParseDoseCgy(doseArg, out doseCgy) || doseCgy <= 0)
                {
                    report.Failed.Add($"[{stmt}] -> Error: Invalid dose '{doseArg}'. Example: 3500cGy or 35Gy.");
                    return;
                }
            }
            else
            {
                if (!TryExtractDoseFromPtvName(ptv.Id, out doseCgy))
                {
                    report.Failed.Add(
                        $"[{stmt}] -> Error: PTV '{ptv.Id}' does not match 'PTVXXXX_Site' or 'PTV_XXXX' format, so dose cannot be extracted from its name. " +
                        $"Please input the dose explicitly, e.g., CI({ptv.Id}, 3500cGy).");
                    return;
                }
            }

            string doseLabel = Math.Abs(doseCgy - Math.Round(doseCgy)) < 1e-6
                ? ((long)Math.Round(doseCgy)).ToString(CultureInfo.InvariantCulture)
                : doseCgy.ToString("0.##", CultureInfo.InvariantCulture);

            string doseBasePrefix = $"D{doseLabel}cGy";

            // 5. Synchronized index n >= 1 across DXXXXcGyn, NS_HDSpilln, and NS_CSn
            int n = 1;
            string doseStructId;
            string highSpillId;
            string coldspotId;

            while (true)
            {
                doseStructId = BuildIndexedStructureId(doseBasePrefix, n);
                highSpillId = BuildIndexedStructureId(CiHighDoseSpillBaseName, n);
                coldspotId = BuildIndexedStructureId(CiColdspotBaseName, n);

                bool anyExists = FindStructureById(ss, doseStructId, cache) != null ||
                                 FindStructureById(ss, highSpillId, cache) != null ||
                                 FindStructureById(ss, coldspotId, cache) != null;

                if (!anyExists) break;
                n++;

                if (n > 999)
                {
                    report.Failed.Add($"[{stmt}] -> Error: Unable to find an available synchronized index n for CI structures.");
                    return;
                }
            }

            // 6. Create DXXXXcGyn from plan isodose level via temporary structure + SegmentVolume assignment
            //    (ensures External Beam Planning recognizes the non-empty structure immediately without switching workspaces)
            if (!ss.CanAddStructure("CONTROL", doseStructId))
            {
                report.Failed.Add($"[{stmt}] -> Error: Cannot add structure '{doseStructId}'.");
                return;
            }

            Structure tmpDose = CreateTempStructure(ss, requireHighRes: false, cache);
            Structure doseStruct = null;
            string doseColorName = null;

            try
            {
                DoseValuePresentation originalPresentation = plan.DoseValuePresentation;
                try
                {
                    plan.DoseValuePresentation = DoseValuePresentation.Absolute;
                    DoseValue.DoseUnit doseUnit = plan.Dose.DoseMax3D.Unit;
                    DoseValue targetDoseValue = (doseUnit == DoseValue.DoseUnit.Gy)
                        ? new DoseValue(doseCgy / 100.0, DoseValue.DoseUnit.Gy)
                        : new DoseValue(doseCgy, DoseValue.DoseUnit.cGy);

                    tmpDose.ConvertDoseLevelToStructure(plan.Dose, targetDoseValue);
                }
                finally
                {
                    try { plan.DoseValuePresentation = originalPresentation; } catch { }
                }

                doseStruct = ss.AddStructure("CONTROL", doseStructId);
                cache.RegisterStructure(doseStruct);
                doseStruct.Color = PickRandomColor(out doseColorName);
                doseStruct.SegmentVolume = tmpDose.SegmentVolume;
                cache.InvalidateStructureVolume(doseStruct);

                string doseEmptyNote = doseStruct.IsEmpty ? " [Warning: isodose volume is empty]" : $" ({doseStruct.Volume:F2} cc)";
                report.Created.Add($"'{doseStruct.Id}' ({doseLabel} cGy isodose from plan '{plan.Id}') [Type=CONTROL, HighRes={doseStruct.IsHighResolution}, Color={doseColorName} (random)]{doseEmptyNote}");

                // 7. Create NS_HDSpilln = DXXXXcGyn - PTV [High_Resolution = true]
                //    and    NS_CSn      = PTV - DXXXXcGyn [High_Resolution = true]
                //    Reuse tmpDose by upsampling it in-place (avoids creating a second temporary structure)
                if (!tmpDose.IsHighResolution && tmpDose.CanConvertToHighResolution())
                {
                    tmpDose.ConvertToHighResolution();
                }
                SegmentVolume doseVolHiRes = tmpDose.SegmentVolume;
                SegmentVolume ptvVolHiRes = GetSegmentVolumeAtResolution(ss, ptv, requireHighRes: true, cache);

                // NS_HDSpilln
                if (!ss.CanAddStructure("CONTROL", highSpillId))
                {
                    report.Failed.Add($"[{stmt}] -> Error: Cannot add structure '{highSpillId}'.");
                }
                else
                {
                    Structure highSpill = ss.AddStructure("CONTROL", highSpillId);
                    cache.RegisterStructure(highSpill);
                    if (!highSpill.IsHighResolution && highSpill.CanConvertToHighResolution())
                    {
                        highSpill.ConvertToHighResolution();
                    }
                    highSpill.Color = PickRandomColor(out string spillColorName);
                    highSpill.SegmentVolume = doseVolHiRes.Sub(ptvVolHiRes);

                    string spillEmpty = highSpill.IsEmpty ? " [Warning: resulting volume is empty]" : $" ({highSpill.Volume:F2} cc)";
                    report.Created.Add($"'{highSpill.Id}' = {doseStruct.Id} - {ptv.Id} [Type=CONTROL, HighRes={highSpill.IsHighResolution}, Color={spillColorName} (random)]{spillEmpty}");
                }

                // NS_CSn
                if (!ss.CanAddStructure("CONTROL", coldspotId))
                {
                    report.Failed.Add($"[{stmt}] -> Error: Cannot add structure '{coldspotId}'.");
                }
                else
                {
                    Structure coldspot = ss.AddStructure("CONTROL", coldspotId);
                    cache.RegisterStructure(coldspot);
                    if (!coldspot.IsHighResolution && coldspot.CanConvertToHighResolution())
                    {
                        coldspot.ConvertToHighResolution();
                    }
                    coldspot.Color = PickRandomColor(out string coldColorName);
                    coldspot.SegmentVolume = ptvVolHiRes.Sub(doseVolHiRes);

                    string coldEmpty = coldspot.IsEmpty ? " [Note: no cold spot, volume is empty]" : $" ({coldspot.Volume:F2} cc)";
                    report.Created.Add($"'{coldspot.Id}' = {ptv.Id} - {doseStruct.Id} [Type=CONTROL, HighRes={coldspot.IsHighResolution}, Color={coldColorName} (random)]{coldEmpty}");
                }
            }
            catch (Exception ex)
            {
                if (doseStruct != null)
                {
                    cache.UnregisterStructure(doseStruct);
                    SafeRemoveStructure(ss, doseStruct);
                }
                report.Failed.Add($"[{stmt}] -> Error converting {doseLabel} cGy isodose to '{doseStructId}': {ex.Message}");
            }
            finally
            {
                SafeRemoveStructure(ss, tmpDose);
            }
        }

        internal bool IsDoseLiteral(string val)
        {
            return Regex.IsMatch(val.Trim(), @"^[0-9]+(?:\.[0-9]+)?\s*(?:c?Gy)?$", RegexOptions.IgnoreCase);
        }

        internal bool TryParseDoseCgy(string val, out double doseCgy)
        {
            doseCgy = 0;
            Match m = Regex.Match(val.Trim(), @"^([0-9]+(?:\.[0-9]+)?)\s*(cGy|Gy)?$", RegexOptions.IgnoreCase);
            if (!m.Success) return false;

            if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double num))
                return false;

            string unit = m.Groups[2].Value;
            if (unit.Equals("Gy", StringComparison.OrdinalIgnoreCase))
                doseCgy = num * 100.0;
            else
                doseCgy = num;

            return true;
        }

        internal string BuildIndexedStructureId(string baseName, int index)
        {
            string suffix = index.ToString(CultureInfo.InvariantCulture);
            int maxBaseLen = MaxStructureIdLength - suffix.Length;
            if (baseName.Length > maxBaseLen)
            {
                return baseName.Substring(0, maxBaseLen) + suffix;
            }
            return baseName + suffix;
        }

        // =========================================================================
        // 5. Built-in Command: srs_wire
        // =========================================================================
        private void ExecuteSrsWire(ScriptContext context, ExecutionReport report, RunCache cache)
        {
            StructureSet ss = context.StructureSet;
            Image image = ss.Image;
            if (image == null)
            {
                report.Failed.Add("[srs_wire] -> No CT Image associated with the active Structure Set.");
                return;
            }

            // Locate BODY: name == "BODY" and DicomType == EXTERNAL (or BODY)
            Structure body = FindStructureById(ss, "BODY", cache);
            if (body == null ||
                !(body.DicomType.Equals("EXTERNAL", StringComparison.OrdinalIgnoreCase) ||
                  body.DicomType.Equals("BODY", StringComparison.OrdinalIgnoreCase)) ||
                !body.HasSegment || body.IsEmpty)
            {
                report.Failed.Add("[srs_wire] -> Required non-empty structure 'BODY' (DicomType EXTERNAL/BODY) was not found.");
                return;
            }

            // Locate Brain (exact ID, case-insensitive) as the 3D seed zone for the open-face wire loop.
            // Uses coarse-to-fine slice probing (~35 calls instead of 300+) to find exact S/I bounds quickly.
            // If Brain is absent/empty, fall back gracefully to scanning the top 260 mm of BODY (head + chin).
            Structure brain = FindStructureById(ss, "Brain", cache);
            int brainMinZ = -1;
            int brainMaxZ = -1;
            bool hasBrainSeed = brain != null && brain.HasSegment && !brain.IsEmpty &&
                                TryFindContouredSliceRange(brain, image.ZSize, out brainMinZ, out brainMaxZ);

            int scanMinZ;
            int scanMaxZ;
            double zDirZ = !double.IsNaN(image.ZDirection.z) ? image.ZDirection.z : 1.0;

            if (hasBrainSeed)
            {
                // Extend generously superior (+25 mm) and inferior (-120 mm) of Brain so the wire is never
                // cut off across the nose/mouth/chin regardless of head flexion or extension.
                ComputeSrsWireScanRange(
                    image.ZSize,
                    image.ZRes,
                    zDirZ,
                    brainMinZ,
                    brainMaxZ,
                    superiorPadMm: 25.0,
                    inferiorPadMm: 120.0,
                    out scanMinZ,
                    out scanMaxZ);
            }
            else
            {
                if (!TryFindContouredSliceRange(body, image.ZSize, out int bodyMinZ, out int bodyMaxZ))
                {
                    report.Failed.Add("[srs_wire] -> Structure 'BODY' has no contours on any image slice.");
                    return;
                }

                double safeZRes = Math.Abs(image.ZRes) > 1e-6 ? Math.Abs(image.ZRes) : 1.0;
                int headHeightSlices = (int)Math.Ceiling(260.0 / safeZRes);
                if (zDirZ >= 0.0)
                {
                    scanMaxZ = bodyMaxZ;
                    scanMinZ = Math.Max(bodyMinZ, bodyMaxZ - headHeightSlices);
                }
                else
                {
                    scanMinZ = bodyMinZ;
                    scanMaxZ = Math.Min(bodyMaxZ, bodyMinZ + headHeightSlices);
                }
                report.Notices.Add("[srs_wire] Structure 'Brain' was not found; tracked the primary SRS wire loop across the superior 26 cm of BODY.");
            }

            // Fast 2D BODY skin-band extraction (+5 mm outside to -3 mm inside BODY per slice):
            // Avoids slow full-3D ESAPI BODY.Margin(+5mm) / BODY.Margin(-3mm) / Sub() operations.
            Dictionary<int, List<TracedPolygon>> wirePolygonsBySlice = new Dictionary<int, List<TracedPolygon>>();
            int totalCandidateBlobs = 0;
            int keptWireBlobs = 0;
            ImageGeometry geom = new ImageGeometry(image);
            const double SkinOuterMm = 5.0;
            const double SkinInnerMm = 3.0;

            {
                int xSize = image.XSize;
                int ySize = image.YSize;
                double safeXRes = Math.Abs(geom.XRes) > 1e-6 ? Math.Abs(geom.XRes) : 1.0;
                double safeYRes = Math.Abs(geom.YRes) > 1e-6 ? Math.Abs(geom.YRes) : 1.0;
                int padXPx = (int)Math.Ceiling(SkinOuterMm / safeXRes) + 1;
                int padYPx = (int)Math.Ceiling(SkinOuterMm / safeYRes) + 1;

                int[,] voxelBuffer = new int[xSize, ySize];
                bool[,] mask = new bool[xSize, ySize];
                bool[,] visited = new bool[xSize, ySize];
                bool[,] filtered = new bool[xSize, ySize];
                List<int> hitPixels = new List<int>(256);
                List<WireBlob2D> allBlobs = new List<WireBlob2D>(256);

                // Cache linear voxel -> HU mapping once (avoids millions of ESAPI interop calls inside pixel loop)
                double hu0 = image.VoxelToDisplayValue(0);
                double hu1000 = image.VoxelToDisplayValue(1000);
                double hu2000 = image.VoxelToDisplayValue(2000);
                double huSlope = (hu1000 - hu0) / 1000.0;
                bool isLinearHu = Math.Abs((hu2000 - hu1000) - (hu1000 - hu0)) < 1e-4 && Math.Abs(huSlope) > 1e-9;
                int rawMin = int.MinValue;
                int rawMax = int.MaxValue;
                if (isLinearHu)
                {
                    double r1 = (900.0 - hu0) / huSlope;
                    double r2 = (30000.0 - hu0) / huSlope;
                    rawMin = (int)Math.Ceiling(Math.Min(r1, r2) - 1e-6);
                    rawMax = (int)Math.Floor(Math.Max(r1, r2) + 1e-6);
                }
                Dictionary<int, double> huCache = isLinearHu ? null : new Dictionary<int, double>();

                for (int z = scanMinZ; z <= scanMaxZ; z++)
                {
                    VVector[][] bodyContours = body.GetContoursOnImagePlane(z);
                    if (bodyContours == null || bodyContours.Length == 0) continue;

                    List<Point[]> bodyPolys = new List<Point[]>(bodyContours.Length);
                    List<Rect> bodyBounds = new List<Rect>(bodyContours.Length);
                    double minPx = double.MaxValue, maxPx = double.MinValue;
                    double minPy = double.MaxValue, maxPy = double.MinValue;

                    foreach (VVector[] contour in bodyContours)
                    {
                        if (contour == null || contour.Length < 3) continue;
                        Point[] pts = new Point[contour.Length];
                        double pMinX = double.MaxValue, pMaxX = double.MinValue;
                        double pMinY = double.MaxValue, pMaxY = double.MinValue;
                        for (int i = 0; i < contour.Length; i++)
                        {
                            Point p = DicomToPixel(geom, contour[i]);
                            pts[i] = p;
                            if (p.X < pMinX) pMinX = p.X;
                            if (p.X > pMaxX) pMaxX = p.X;
                            if (p.Y < pMinY) pMinY = p.Y;
                            if (p.Y > pMaxY) pMaxY = p.Y;
                        }
                        if (pMinX < minPx) minPx = pMinX;
                        if (pMaxX > maxPx) maxPx = pMaxX;
                        if (pMinY < minPy) minPy = pMinY;
                        if (pMaxY > maxPy) maxPy = pMaxY;
                        bodyPolys.Add(pts);
                        bodyBounds.Add(new Rect(pMinX, pMinY, Math.Max(0, pMaxX - pMinX), Math.Max(0, pMaxY - pMinY)));
                    }

                    if (bodyPolys.Count == 0) continue;

                    BodyEdge2D[] bodyEdges = BuildBodyEdges(bodyPolys, safeXRes, safeYRes);
                    if (bodyEdges.Length == 0) continue;

                    int xMin = Math.Max(0, (int)Math.Floor(minPx) - padXPx);
                    int xMax = Math.Min(xSize - 1, (int)Math.Ceiling(maxPx) + padXPx);
                    int yMin = Math.Max(0, (int)Math.Floor(minPy) - padYPx);
                    int yMax = Math.Min(ySize - 1, (int)Math.Ceiling(maxPy) + padYPx);

                    image.GetVoxels(z, voxelBuffer);
                    hitPixels.Clear();

                    // Scan padded BODY bounding box for high-HU voxels, then test exact 2D skin band ONLY on bright hits
                    for (int x = xMin; x <= xMax; x++)
                    {
                        for (int y = yMin; y <= yMax; y++)
                        {
                            int raw = voxelBuffer[x, y];
                            bool inHuRange;
                            if (isLinearHu)
                            {
                                inHuRange = (raw >= rawMin && raw <= rawMax);
                            }
                            else
                            {
                                if (!huCache.TryGetValue(raw, out double hu))
                                {
                                    hu = image.VoxelToDisplayValue(raw);
                                    huCache[raw] = hu;
                                }
                                inHuRange = (hu >= 900.0 && hu <= 30000.0);
                            }

                            if (!inHuRange) continue;

                            if (IsPixelInSkinBand(x, y, bodyPolys, bodyBounds, bodyEdges, safeXRes, safeYRes, SkinOuterMm, SkinInnerMm))
                            {
                                mask[x, y] = true;
                                hitPixels.Add((x << 16) | y);
                            }
                        }
                    }

                    if (hitPixels.Count == 0) continue;

                    // Extract 2D 8-connected components (>= 2 pixels) on this slice for 3D loop tracking
                    bool isSeedSlice = !hasBrainSeed || (z >= brainMinZ && z <= brainMaxZ);
                    Extract2DWireBlobsSparse(mask, visited, hitPixels, xMin, xMax, yMin, yMax, z, isSeedSlice, minPixels: 2, allBlobs);

                    // Reset only the sparse touched pixels in reusable buffers (O(hits) instead of O(512x512))
                    for (int i = 0; i < hitPixels.Count; i++)
                    {
                        int px = hitPixels[i] >> 16;
                        int py = hitPixels[i] & 0xFFFF;
                        mask[px, py] = false;
                        visited[px, py] = false;
                    }
                }

                // 3D Seed-and-Grow connected-component tracking:
                // Follows the single continuous open-face wire loop across slices (even far below Brain)
                // and discards disconnected artifacts (skull clips/BBs, baseplate/shoulder hardware).
                totalCandidateBlobs = allBlobs.Count;
                List<WireBlob2D> wireBlobs = SelectPrimaryWireLoopBlobs(
                    allBlobs,
                    geom.XRes,
                    geom.YRes,
                    geom.ZRes,
                    requireSeedOverlap: hasBrainSeed);
                keptWireBlobs = wireBlobs.Count;

                if (wireBlobs.Count > 0)
                {
                    Dictionary<int, List<int>> keptPixelsBySlice = new Dictionary<int, List<int>>();
                    foreach (WireBlob2D blob in wireBlobs)
                    {
                        if (!keptPixelsBySlice.TryGetValue(blob.SliceZ, out List<int> slicePixels))
                        {
                            slicePixels = new List<int>(blob.Pixels.Count);
                            keptPixelsBySlice[blob.SliceZ] = slicePixels;
                        }
                        slicePixels.AddRange(blob.Pixels);
                    }

                    foreach (var kv in keptPixelsBySlice)
                    {
                        int z = kv.Key;
                        List<int> slicePixels = kv.Value;
                        for (int i = 0; i < slicePixels.Count; i++)
                        {
                            int pt = slicePixels[i];
                            filtered[pt >> 16, pt & 0xFFFF] = true;
                        }

                        List<TracedPolygon> slicePolys = TraceMaskPolygonsFromPixels(geom, filtered, slicePixels, z);
                        if (slicePolys.Count > 0)
                        {
                            wirePolygonsBySlice[z] = slicePolys;
                        }

                        for (int i = 0; i < slicePixels.Count; i++)
                        {
                            int pt = slicePixels[i];
                            filtered[pt >> 16, pt & 0xFFFF] = false;
                        }
                    }
                }
            }

            // 1. Create / Replace NS_Wires [Type=CONTROL, Color=DeepSkyBlue, High_Resolution=true]
            //    Convert to high-resolution BEFORE applying traced polygons so contours are rasterized ONCE on the high-res grid.
            StructureOptions wireOpts = new StructureOptions
            {
                DicomType = "CONTROL",
                TypeExplicit = true,
                Color = Colors.DeepSkyBlue,
                ColorName = "DeepSkyBlue",
                ColorExplicit = true,
                HighResolution = true
            };

            bool supportsHighRes = !(image.XSize <= 256 && image.YSize <= 256);
            Structure nsWires = PrepareTargetStructure(context, "NS_Wires", wireOpts, targetHighRes: false, cache: cache, error: out string wireErr, deferHighResConversion: true);
            if (nsWires == null)
            {
                report.Failed.Add($"[srs_wire] 'NS_Wires': {wireErr}");
                return;
            }

            if (!nsWires.IsEmpty)
            {
                nsWires.SegmentVolume = nsWires.SegmentVolume.Sub(nsWires.SegmentVolume);
            }

            if (!nsWires.IsHighResolution && supportsHighRes)
            {
                if (nsWires.CanConvertToHighResolution())
                {
                    nsWires.ConvertToHighResolution();
                }
                else
                {
                    // Empty structure requires a single tiny seed contour before ConvertToHighResolution() succeeds;
                    // doing this up front avoids applying hundreds of wire polygons twice.
                    int seedZ = hasBrainSeed ? brainMinZ : (scanMinZ + scanMaxZ) / 2;
                    VVector[] seedPoly = new[]
                    {
                        PixelToDicom(geom, 1.0, 1.0, seedZ),
                        PixelToDicom(geom, 3.0, 1.0, seedZ),
                        PixelToDicom(geom, 3.0, 3.0, seedZ),
                        PixelToDicom(geom, 1.0, 3.0, seedZ)
                    };
                    nsWires.AddContourOnImagePlane(seedPoly, seedZ);
                    if (nsWires.CanConvertToHighResolution())
                    {
                        nsWires.ConvertToHighResolution();
                    }
                    nsWires.SegmentVolume = nsWires.SegmentVolume.Sub(nsWires.SegmentVolume);
                }
            }

            ApplyTracedPolygons(nsWires, wirePolygonsBySlice);

            if (!nsWires.IsHighResolution && supportsHighRes)
            {
                if (nsWires.CanConvertToHighResolution())
                {
                    nsWires.ConvertToHighResolution();
                }
                if (!nsWires.IsHighResolution)
                {
                    report.Failed.Add("[srs_wire] 'NS_Wires' could not be converted to high-resolution.");
                    return;
                }
            }

            cache.InvalidateStructureVolume(nsWires);

            int discardedBlobs = Math.Max(0, totalCandidateBlobs - keptWireBlobs);
            string filterNote = discardedBlobs > 0 ? $", {discardedBlobs} disconnected artifact blob(s) excluded" : string.Empty;
            string wireEmptyNote = nsWires.IsEmpty
                ? " [Warning: no continuous SRS wire loop (900-30000 HU) found inside head skin ring]"
                : $" ({nsWires.Volume:F3} cc across {wirePolygonsBySlice.Count} slice(s){filterNote})";
            report.Created.Add($"'NS_Wires' [Type={nsWires.DicomType}, HighRes={nsWires.IsHighResolution}, Color=DeepSkyBlue]{wireEmptyNote}");

            // 2. Create / Replace Body_Identify = BODY + NS_Wires [Type=Organ, Color=Brown, High_Resolution=true]
            //    When BODY is standard-res and Body_Identify starts standard-res, copy BODY directly into Body_Identify
            //    and convert in-place to avoid allocating & upsampling an extra temporary copy of the entire 3D BODY.
            StructureOptions bodyIdOpts = new StructureOptions
            {
                DicomType = "ORGAN",
                TypeExplicit = true,
                Color = Colors.Brown,
                ColorName = "Brown",
                ColorExplicit = true,
                HighResolution = true
            };

            Structure bodyIdentify = PrepareTargetStructure(context, "Body_Identify", bodyIdOpts, targetHighRes: false, cache: cache, error: out string bodyIdErr, deferHighResConversion: true);
            if (bodyIdentify == null)
            {
                report.Failed.Add($"[srs_wire] 'Body_Identify': {bodyIdErr}");
            }
            else
            {
                if (!body.IsHighResolution && !bodyIdentify.IsHighResolution && nsWires.IsHighResolution)
                {
                    bodyIdentify.SegmentVolume = body.SegmentVolume;
                    if (bodyIdentify.CanConvertToHighResolution())
                    {
                        bodyIdentify.ConvertToHighResolution();
                    }
                    if (wirePolygonsBySlice.Count > 0 && bodyIdentify.IsHighResolution)
                    {
                        bodyIdentify.SegmentVolume = bodyIdentify.SegmentVolume.Or(nsWires.SegmentVolume);
                    }
                }
                else
                {
                    SegmentVolume bodyVol = GetSegmentVolumeAtResolution(ss, body, requireHighRes: nsWires.IsHighResolution, cache);
                    if (nsWires.IsHighResolution && !bodyIdentify.IsHighResolution && bodyIdentify.CanConvertToHighResolution())
                    {
                        bodyIdentify.ConvertToHighResolution();
                    }
                    bodyIdentify.SegmentVolume = wirePolygonsBySlice.Count > 0 ? bodyVol.Or(nsWires.SegmentVolume) : bodyVol;
                }

                cache.InvalidateStructureVolume(bodyIdentify);
                report.Created.Add($"'Body_Identify' = BODY + NS_Wires [Type={bodyIdentify.DicomType}, HighRes={bodyIdentify.IsHighResolution}, Color=Brown] ({bodyIdentify.Volume:F2} cc)");
            }

            // 3. BODY = BODY - NS_Wires [High_Resolution=false] (keep BODY at standard resolution)
            if (!body.CanEditSegmentVolume(out string bodyEditErr))
            {
                report.Failed.Add($"[srs_wire] Could not update 'BODY = BODY - NS_Wires': {bodyEditErr}");
                return;
            }

            if (wirePolygonsBySlice.Count == 0)
            {
                report.Notices.Add("[srs_wire] 'BODY' was left unchanged because no wire contours were detected.");
                return;
            }

            if (body.IsHighResolution)
            {
                body.SegmentVolume = body.SegmentVolume.Sub(nsWires.SegmentVolume);
            }
            else
            {
                bool anyHoles = wirePolygonsBySlice.Values.Any(list => list.Any(p => p.IsHole));
                if (!anyHoles)
                {
                    // Fast path: subtract wire contours directly on affected slices of BODY without creating a temp structure or rebuilding all slices
                    foreach (var kv in wirePolygonsBySlice)
                    {
                        int z = kv.Key;
                        foreach (TracedPolygon poly in kv.Value)
                        {
                            body.SubtractContourOnImagePlane(poly.Points, z);
                        }
                    }
                }
                else
                {
                    Structure tempWireStd = CreateTempStructure(ss, requireHighRes: false, cache);
                    try
                    {
                        ApplyTracedPolygons(tempWireStd, wirePolygonsBySlice);

                        if (!tempWireStd.IsEmpty)
                        {
                            body.SegmentVolume = body.SegmentVolume.Sub(tempWireStd.SegmentVolume);
                        }
                    }
                    finally
                    {
                        SafeRemoveStructure(ss, tempWireStd);
                    }
                }
            }

            cache.InvalidateStructureVolume(body);
            report.Created.Add($"'BODY' updated (BODY = BODY - NS_Wires) [HighRes={body.IsHighResolution}] ({body.Volume:F2} cc)");
        }

        private static bool TryFindContouredSliceRange(Structure s, int zSize, out int minZ, out int maxZ)
        {
            minZ = -1;
            maxZ = -1;
            if (s == null || zSize <= 0) return false;

            const int step = 8;
            int firstHit = -1;
            int lastHit = -1;

            for (int z = 0; z < zSize; z += step)
            {
                VVector[][] c = s.GetContoursOnImagePlane(z);
                if (c != null && c.Length > 0)
                {
                    if (firstHit < 0) firstHit = z;
                    lastHit = z;
                }
            }

            if (firstHit < 0)
            {
                // Fallback linear scan in case a tiny structure sits strictly between stride steps
                for (int z = 0; z < zSize; z++)
                {
                    if (z % step == 0) continue;
                    VVector[][] c = s.GetContoursOnImagePlane(z);
                    if (c != null && c.Length > 0)
                    {
                        if (minZ < 0) minZ = z;
                        maxZ = z;
                    }
                }
                return minZ >= 0;
            }

            // Binary-search exact lower boundary in [max(0, firstHit - step + 1), firstHit]
            int lo = Math.Max(0, firstHit - step + 1);
            int hi = firstHit;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                VVector[][] c = s.GetContoursOnImagePlane(mid);
                if (c != null && c.Length > 0) hi = mid;
                else lo = mid + 1;
            }
            minZ = lo;

            // Binary-search exact upper boundary in [lastHit, min(zSize - 1, lastHit + step - 1)]
            lo = lastHit;
            hi = Math.Min(zSize - 1, lastHit + step - 1);
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                VVector[][] c = s.GetContoursOnImagePlane(mid);
                if (c != null && c.Length > 0) lo = mid;
                else hi = mid - 1;
            }
            maxZ = lo;
            return true;
        }

        // =========================================================================
        // 6. Built-in Command: autocrop(4%)  [gradient: 4%/0 (default), 6%/1, 8%/2]
        // =========================================================================
        internal bool TryParseAutoCropGradient(string stmt, out double gradientPercent, out int gradientLevel, out string error)
        {
            // Default: 4% (level 0)
            gradientPercent = 4.0;
            gradientLevel = 0;
            error = string.Empty;

            Match argMatch = Regex.Match(stmt.Trim(), @"^autocrop(?:\s*\((.*)\))?$", RegexOptions.IgnoreCase);
            if (!argMatch.Success)
            {
                error = "Invalid autocrop syntax. Expected autocrop, autocrop(4%), or autocrop(gradient = 4%).";
                return false;
            }

            if (!argMatch.Groups[1].Success)
                return true;

            string inner = argMatch.Groups[1].Value.Trim();
            if (string.IsNullOrEmpty(inner))
                return true;

            Match gMatch = Regex.Match(inner, @"^(?:(?:dose_)?gradient\s*=\s*)?([+-]?\d+(?:\.\d+)?)\s*(%?)$", RegexOptions.IgnoreCase);
            if (!gMatch.Success || !double.TryParse(gMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double rawVal))
            {
                error = "Invalid gradient parameter. Expected 4% (0), 6% (1), or 8% (2). Example: autocrop(4%) or autocrop(gradient = 4%)";
                return false;
            }

            bool hasPercent = gMatch.Groups[2].Value == "%";
            if (hasPercent)
            {
                if (Math.Abs(rawVal - 4.0) < 1e-6) { gradientPercent = 4.0; gradientLevel = 0; return true; }
                if (Math.Abs(rawVal - 6.0) < 1e-6) { gradientPercent = 6.0; gradientLevel = 1; return true; }
                if (Math.Abs(rawVal - 8.0) < 1e-6) { gradientPercent = 8.0; gradientLevel = 2; return true; }

                error = $"gradient ({rawVal:0.##}%) must be 4% (0), 6% (1), or 8% (2).";
                return false;
            }
            else
            {
                if (Math.Abs(rawVal - 0.0) < 1e-6) { gradientPercent = 4.0; gradientLevel = 0; return true; }
                if (Math.Abs(rawVal - 1.0) < 1e-6) { gradientPercent = 6.0; gradientLevel = 1; return true; }
                if (Math.Abs(rawVal - 2.0) < 1e-6) { gradientPercent = 8.0; gradientLevel = 2; return true; }

                error = $"gradient ({rawVal:0.##}) must be 4% (0), 6% (1), or 8% (2).";
                return false;
            }
        }

        private void ExecuteAutoCrop(ScriptContext context, string stmt, ExecutionReport report, RunCache cache)
        {
            StructureSet ss = context.StructureSet;

            if (!TryParseAutoCropGradient(stmt, out double gradientPercent, out int gradientLevel, out string parseError))
            {
                report.Failed.Add($"[{stmt}] -> Error: {parseError}");
                return;
            }

            double doseGradient = gradientPercent / 100.0;

            List<Structure> allPtvTypeStructures = ss.Structures
                .Where(s => s.DicomType.Equals("PTV", StringComparison.OrdinalIgnoreCase) && s.HasSegment && !s.IsEmpty)
                .ToList();

            if (allPtvTypeStructures.Count == 0)
            {
                report.Failed.Add($"[{stmt}] -> Error: There is no non-empty PTV type structure in the current Structure Set.");
                return;
            }

            Dictionary<int, List<Structure>> doseGroups = new Dictionary<int, List<Structure>>();
            List<string> ignoredPtvs = new List<string>();

            foreach (Structure s in allPtvTypeStructures)
            {
                if (TryExtractDoseFromPtvName(s.Id, out double doseVal))
                {
                    int doseCgy = (int)Math.Round(doseVal);
                    if (!doseGroups.ContainsKey(doseCgy))
                        doseGroups[doseCgy] = new List<Structure>();
                    doseGroups[doseCgy].Add(s);
                }
                else
                {
                    ignoredPtvs.Add(s.Id);
                }
            }

            if (ignoredPtvs.Count > 0)
            {
                report.Notices.Add($"[autocrop] Ignored PTV-type structure(s) without a dose number in name: {string.Join(", ", ignoredPtvs)}.");
            }

            if (doseGroups.Count == 0)
            {
                report.Failed.Add($"[{stmt}] -> Error: There is no PTV type structure with dose in its name (expected PTVXXXX_Site or PTV_XXXX, e.g., PTV7000_ENT).");
                return;
            }

            if (doseGroups.Count == 1)
            {
                int onlyDose = doseGroups.Keys.First();
                report.Failed.Add($"[{stmt}] -> Error: Only one PTV dose level ({onlyDose} cGy) was found. At least two distinct PTV dose levels are required.");
                return;
            }

            List<int> sortedDoses = doseGroups.Keys.OrderBy(d => d).ToList();
            int n = sortedDoses.Count;

            Dictionary<int, SegmentVolume> levelVolumes = new Dictionary<int, SegmentVolume>();

            foreach (int dose in sortedDoses)
            {
                SegmentVolume unionVol = null;
                foreach (Structure ptv in doseGroups[dose])
                {
                    SegmentVolume v = GetSegmentVolumeAtResolution(ss, ptv, requireHighRes: true, cache);
                    unionVol = (unionVol == null) ? v : unionVol.Or(v);
                }
                levelVolumes[dose] = unionVol;
            }

            for (int i = 0; i < n - 1; i++)
            {
                int lowDose = sortedDoses[i];
                string optName = $"zPTV{lowDose.ToString(CultureInfo.InvariantCulture)}_opt";
                if (optName.Length > MaxStructureIdLength)
                {
                    report.Failed.Add($"[autocrop] Generated structure ID '{optName}' exceeds Eclipse's {MaxStructureIdLength}-character limit.");
                    continue;
                }

                SegmentVolume cropped = levelVolumes[lowDose];
                List<string> cropDetails = new List<string>();

                for (int j = i + 1; j < n; j++)
                {
                    int highDose = sortedDoses[j];
                    double marginMm = (highDose - lowDose) / (highDose * doseGradient);
                    SegmentVolume expandedHigh = ApplySymmetricMargin(levelVolumes[highDose], marginMm);
                    cropped = cropped.Sub(expandedHigh);
                    cropDetails.Add($"{highDose}cGy+{marginMm:F2}mm");
                }

                StructureOptions opts = new StructureOptions
                {
                    DicomType = "CONTROL",
                    TypeExplicit = true,
                    ColorExplicit = false,
                    HighResolution = true
                };

                Structure target = PrepareTargetStructure(context, optName, opts, targetHighRes: true, cache: cache, error: out string prepError);
                if (target == null)
                {
                    report.Failed.Add($"[autocrop] '{optName}': {prepError}");
                    continue;
                }

                target.SegmentVolume = cropped;
                cache.InvalidateStructureVolume(target);

                string emptyNote = target.IsEmpty ? " [Warning: resulting volume is empty]" : $" ({target.Volume:F2} cc)";
                report.Created.Add(
                    $"'{target.Id}' (base {lowDose} cGy cropped from {string.Join(", ", cropDetails)} @ {gradientPercent:0.##}%/mm (level {gradientLevel})) " +
                    $"[Type={target.DicomType}, HighRes={target.IsHighResolution}, Color={opts.AssignedColorName} (random)]{emptyNote}");
            }
        }

        // =========================================================================
        // 7. Structure Creation & Resolution Conversion Helpers
        // =========================================================================
        private Structure PrepareTargetStructure(
            ScriptContext context,
            string targetId,
            StructureOptions options,
            bool targetHighRes,
            RunCache cache,
            out string error,
            bool preserveExistingColor = false,
            bool preserveExistingType = false,
            bool deferHighResConversion = false)
        {
            error = string.Empty;
            StructureSet ss = context.StructureSet;

            Structure existing = FindStructureById(ss, targetId, cache);
            string desiredType = options.TypeExplicit
                ? options.DicomType
                : ((preserveExistingType && existing != null) ? existing.DicomType : "CONTROL");
            string desiredCodeName = options.CodeExplicit
                ? options.Code
                : (desiredType.Equals("CONTROL", StringComparison.OrdinalIgnoreCase) ? "Control Region" : null);

            Color? savedExistingColor = (existing != null && preserveExistingColor) ? existing.Color : (Color?)null;
            StructureCode savedExistingCode = (existing != null && preserveExistingType && !options.CodeExplicit) ? existing.StructureCode : null;
            Structure target = null;

            if (existing != null)
            {
                if (!existing.CanEditSegmentVolume(out string editErr))
                {
                    error = $"Existing structure cannot be edited ({editErr}).";
                    return null;
                }

                bool needDowngrade = !deferHighResConversion && existing.IsHighResolution && !targetHighRes;
                bool typeMismatch = options.TypeExplicit && !existing.DicomType.Equals(desiredType, StringComparison.OrdinalIgnoreCase);

                if (needDowngrade || typeMismatch)
                {
                    try
                    {
                        cache?.UnregisterStructure(existing);
                        ss.RemoveStructure(existing);
                        existing = null;
                    }
                    catch (Exception ex)
                    {
                        error = $"Could not delete existing structure '{targetId}' to recreate it: {ex.Message}";
                        return null;
                    }
                }
                else
                {
                    target = existing;
                }
            }

            bool createdNew = (target == null);
            if (target == null)
            {
                StructureCode matchedCode = !string.IsNullOrWhiteSpace(desiredCodeName)
                    ? FindStructureCode(context.StructureCodes, desiredCodeName, cache)
                    : null;

                // Only use AddStructure(StructureCodeInfo) when user explicitly specified [Code=...] without [Type=...]
                // so Eclipse derives the DICOM type from the code. For default CONTROL / explicit Type, AddStructure(type, id)
                // is direct and avoids auto-ID creation + rename overhead.
                if (matchedCode != null && options.CodeExplicit && !options.TypeExplicit)
                {
                    try
                    {
                        Structure created = ss.AddStructure(matchedCode.ToStructureCodeInfo());
                        if (!created.Id.Equals(targetId, StringComparison.OrdinalIgnoreCase))
                        {
                            StringBuilder idErr = new StringBuilder();
                            if (FindStructureById(ss, targetId, cache) == null && TypeBasedIdValidator.IsValidId(targetId, created, idErr))
                            {
                                created.Id = targetId;
                            }
                            else
                            {
                                SafeRemoveStructure(ss, created);
                                created = null;
                            }
                        }
                        target = created;
                    }
                    catch
                    {
                        target = null;
                    }
                }

                if (target == null)
                {
                    if (!ss.CanAddStructure(desiredType, targetId))
                    {
                        error = $"Cannot add structure '{targetId}' with DICOM type '{desiredType}'.";
                        return null;
                    }
                    target = ss.AddStructure(desiredType, targetId);

                    StructureCode codeToApply = matchedCode ?? savedExistingCode;
                    if (codeToApply != null)
                    {
                        try { target.StructureCode = codeToApply; } catch { }
                    }
                }

                cache?.RegisterStructure(target);
            }
            else if (options.CodeExplicit)
            {
                StructureCode matchedCode = FindStructureCode(context.StructureCodes, options.Code, cache);
                if (matchedCode != null)
                {
                    try { target.StructureCode = matchedCode; } catch { }
                }
            }

            if (!deferHighResConversion && targetHighRes && !target.IsHighResolution)
            {
                if (target.CanConvertToHighResolution())
                {
                    target.ConvertToHighResolution();
                }
                else if (!(ss.Image != null && ss.Image.XSize <= 256 && ss.Image.YSize <= 256))
                {
                    if (createdNew)
                    {
                        cache?.UnregisterStructure(target);
                        SafeRemoveStructure(ss, target);
                    }
                    error = $"Structure '{target.Id}' could not be converted to high-resolution.";
                    return null;
                }
            }

            if (options.ColorExplicit)
            {
                target.Color = options.Color;
                options.AssignedColorName = options.ColorName;
            }
            else if (savedExistingColor.HasValue)
            {
                if (createdNew)
                {
                    target.Color = savedExistingColor.Value;
                }
                options.AssignedColorName = "kept";
            }
            else
            {
                target.Color = PickRandomColor(out string randName);
                options.AssignedColorName = randName;
            }

            return target;
        }

        private StructureCode FindStructureCode(ActiveStructureCodeDictionaries dictionaries, string codeName, RunCache cache = null)
        {
            if (dictionaries == null || string.IsNullOrWhiteSpace(codeName)) return null;

            string trimmed = codeName.Trim();
            if (cache != null && cache.StructureCodeCache.TryGetValue(trimmed, out StructureCode cached))
                return cached;

            StructureCodeDictionary[] allDicts = new[]
            {
                dictionaries.VmsStructCode,
                dictionaries.Srt,
                dictionaries.RadLex,
                dictionaries.Fma
            };

            StructureCode found = null;
            foreach (StructureCodeDictionary dict in allDicts)
            {
                if (dict == null) continue;

                // O(1) direct dictionary key check before linear scan
                if (dict.TryGetValue(trimmed, out StructureCode direct) && direct != null)
                {
                    found = direct;
                    break;
                }

                foreach (StructureCode sc in dict.Values)
                {
                    if (string.Equals(sc.DisplayName, trimmed, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(sc.CodeMeaning, trimmed, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(sc.Code, trimmed, StringComparison.OrdinalIgnoreCase))
                    {
                        found = sc;
                        break;
                    }
                }

                if (found != null) break;
            }

            if (cache != null)
            {
                cache.StructureCodeCache[trimmed] = found;
            }

            return found;
        }

        private Structure FindStructureById(StructureSet ss, string id, RunCache cache = null)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (cache != null)
            {
                return cache.FindById(id);
            }
            return ss.Structures.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        }

        private Structure CreateTempStructure(StructureSet ss, bool requireHighRes, RunCache cache = null)
        {
            int startIdx = cache != null ? cache.NextTempIndex : 1;
            for (int attempt = 0; attempt < 999; attempt++)
            {
                int i = ((startIdx - 1 + attempt) % 999) + 1;
                string tmpId = $"_TMP_{i}";
                if ((cache == null || !cache.HasId(tmpId)) && ss.CanAddStructure("CONTROL", tmpId))
                {
                    if (cache != null) cache.NextTempIndex = (i % 999) + 1;
                    Structure tmp = ss.AddStructure("CONTROL", tmpId);
                    if (requireHighRes && !tmp.IsHighResolution && tmp.CanConvertToHighResolution())
                    {
                        tmp.ConvertToHighResolution();
                    }
                    return tmp;
                }
            }
            throw new InvalidOperationException("Unable to allocate a temporary CONTROL structure in the Structure Set.");
        }

        private SegmentVolume GetSegmentVolumeAtResolution(
            StructureSet ss,
            Structure src,
            bool requireHighRes,
            RunCache cache)
        {
            // Already matches requested resolution
            if (src.IsHighResolution == requireHighRes)
            {
                return src.SegmentVolume;
            }

            string cacheKey = RunCache.MakeResolutionKey(src.Id, requireHighRes);
            if (cache != null && cache.TempResCopies.TryGetValue(cacheKey, out Structure cachedTemp))
            {
                return cachedTemp.SegmentVolume;
            }

            if (requireHighRes)
            {
                // Upsample standard-res -> temporary high-res copy (original stays untouched)
                Structure tmp = CreateTempStructure(ss, requireHighRes: false, cache);
                tmp.SegmentVolume = src.SegmentVolume;
                if (tmp.CanConvertToHighResolution())
                {
                    tmp.ConvertToHighResolution();
                    if (cache != null) cache.TempResCopies[cacheKey] = tmp;
                    return tmp.SegmentVolume;
                }
                // Image does not support high-res conversion (e.g. <= 256x256); src is already at native max resolution
                SafeRemoveStructure(ss, tmp);
                return src.SegmentVolume;
            }
            else
            {
                // Downsample high-res -> temporary standard-res copy via slice contours (original stays untouched)
                if (ss.Image == null)
                {
                    throw new InvalidOperationException($"Cannot downsample high-resolution structure '{src.Id}' because Structure Set has no associated 3D image.");
                }
                Structure tmp = CreateTempStructure(ss, requireHighRes: false, cache);
                CopyContoursBetweenStructures(ss.Image, src, tmp);
                if (cache != null) cache.TempResCopies[cacheKey] = tmp;
                return tmp.SegmentVolume;
            }
        }

        private void CopyContoursBetweenStructures(Image image, Structure src, Structure dst)
        {
            if (image == null || src == null || dst == null) return;

            ImageGeometry? geom = null;
            int zSize = image.ZSize;

            for (int z = 0; z < zSize; z++)
            {
                VVector[][] contours = src.GetContoursOnImagePlane(z);
                if (contours == null || contours.Length == 0) continue;

                // Fast path for single-contour slices (vast majority of slices): skip pixel projection & nesting check
                if (contours.Length == 1)
                {
                    VVector[] single = contours[0];
                    if (single != null && single.Length >= 3)
                    {
                        dst.AddContourOnImagePlane(single, z);
                    }
                    continue;
                }

                if (!geom.HasValue) geom = new ImageGeometry(image);
                ImageGeometry g = geom.Value;

                List<VVector[]> validContours = new List<VVector[]>(contours.Length);
                List<Point[]> pixelPolys = new List<Point[]>(contours.Length);
                List<Rect> polyBounds = new List<Rect>(contours.Length);

                foreach (VVector[] c in contours)
                {
                    if (c == null || c.Length < 3) continue;
                    validContours.Add(c);

                    Point[] pts = new Point[c.Length];
                    double minX = double.MaxValue, maxX = double.MinValue;
                    double minY = double.MaxValue, maxY = double.MinValue;
                    for (int i = 0; i < c.Length; i++)
                    {
                        Point p = DicomToPixel(g, c[i]);
                        pts[i] = p;
                        if (p.X < minX) minX = p.X;
                        if (p.X > maxX) maxX = p.X;
                        if (p.Y < minY) minY = p.Y;
                        if (p.Y > maxY) maxY = p.Y;
                    }
                    pixelPolys.Add(pts);
                    polyBounds.Add(new Rect(minX, minY, Math.Max(0, maxX - minX), Math.Max(0, maxY - minY)));
                }

                if (validContours.Count == 0) continue;
                if (validContours.Count == 1)
                {
                    dst.AddContourOnImagePlane(validContours[0], z);
                    continue;
                }

                // Determine nesting depth to distinguish outer boundaries (even) from interior holes (odd)
                List<VVector[]> outers = new List<VVector[]>();
                List<VVector[]> holes = new List<VVector[]>();

                for (int i = 0; i < validContours.Count; i++)
                {
                    Point sample = pixelPolys[i][0];
                    int depth = 0;
                    for (int j = 0; j < validContours.Count; j++)
                    {
                        if (i == j) continue;
                        Rect b = polyBounds[j];
                        if (sample.X < b.Left || sample.X > b.Right || sample.Y < b.Top || sample.Y > b.Bottom)
                            continue;
                        if (IsPointInsideSinglePolygon(sample.X, sample.Y, pixelPolys[j]))
                        {
                            depth++;
                        }
                    }

                    if (depth % 2 == 0) outers.Add(validContours[i]);
                    else holes.Add(validContours[i]);
                }

                foreach (VVector[] outer in outers)
                {
                    dst.AddContourOnImagePlane(outer, z);
                }
                foreach (VVector[] hole in holes)
                {
                    dst.SubtractContourOnImagePlane(hole, z);
                }
            }
        }

        private void CleanupTempStructures(StructureSet ss, IEnumerable<Structure> temps)
        {
            foreach (Structure tmp in temps)
            {
                SafeRemoveStructure(ss, tmp);
            }
        }

        private void SafeRemoveStructure(StructureSet ss, Structure s)
        {
            if (s == null) return;
            try { ss.RemoveStructure(s); } catch { }
        }

        // =========================================================================
        // 8. AST Evaluation & Geometry Helpers (Margins, Rings, Wildcards)
        // =========================================================================
        private void CollectReferencedStructures(ExprNode node, StructureSet ss, RunCache cache, List<Structure> list, ref bool hasIsodoseInput)
        {
            if (node is StructureNode sn)
            {
                Structure s = FindStructureById(ss, sn.StructureId, cache);
                if (s == null)
                    throw new InvalidOperationException($"Structure '{sn.StructureId}' was not found in the active Structure Set.");
                if (!s.HasSegment || s.IsEmpty)
                    throw new InvalidOperationException($"Structure '{s.Id}' is empty.");
                if (!list.Contains(s)) list.Add(s);
            }
            else if (node is IsodoseNode)
            {
                hasIsodoseInput = true;
            }
            else if (node is WildcardNode wn)
            {
                List<Structure> matches = ResolveWildcardStructures(ss, wn.Prefix);
                if (matches.Count == 0)
                    throw new InvalidOperationException($"Wildcard '{wn.Prefix}*' matched no non-empty structures (DicomType='{wn.Prefix}' and name starting with '{wn.Prefix}').");
                foreach (Structure m in matches)
                {
                    if (!list.Contains(m)) list.Add(m);
                }
            }
            else if (node is BinaryNode bn)
            {
                CollectReferencedStructures(bn.Left, ss, cache, list, ref hasIsodoseInput);
                CollectReferencedStructures(bn.Right, ss, cache, list, ref hasIsodoseInput);
            }
            else if (node is MarginNode mn)
            {
                CollectReferencedStructures(mn.Inner, ss, cache, list, ref hasIsodoseInput);
            }
            else if (node is AsymMarginNode an)
            {
                CollectReferencedStructures(an.Inner, ss, cache, list, ref hasIsodoseInput);
            }
            else if (node is RingNode rn)
            {
                CollectReferencedStructures(rn.Inner, ss, cache, list, ref hasIsodoseInput);
            }
        }

        private List<Structure> ResolveWildcardStructures(StructureSet ss, string prefix)
        {
            if (prefix.Equals("ITV", StringComparison.OrdinalIgnoreCase))
            {
                return ss.Structures
                    .Where(s => s.HasSegment && !s.IsEmpty &&
                                s.Id.StartsWith("ITV", StringComparison.OrdinalIgnoreCase) &&
                                (s.DicomType.Equals("ITV", StringComparison.OrdinalIgnoreCase) ||
                                 s.DicomType.Equals("CTV", StringComparison.OrdinalIgnoreCase) ||
                                 s.DicomType.Equals("IRRAD_VOLUME", StringComparison.OrdinalIgnoreCase)))
                    .ToList();
            }

            return ss.Structures
                .Where(s => s.HasSegment && !s.IsEmpty &&
                            s.DicomType.Equals(prefix, StringComparison.OrdinalIgnoreCase) &&
                            s.Id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        internal static void ValidateRingMargins(double outerMm, double innerMm)
        {
            // Eclipse Contouring "Extract Wall" convention:
            //   outer > 0 moves outward (+outerMm), inner > 0 moves inward (-innerMm).
            //   Outer boundary (+outerMm) must be strictly outside inner boundary (-innerMm), i.e., outerMm + innerMm > 0.
            if (outerMm + innerMm <= 1e-6)
            {
                throw new ArgumentException(
                    $"Ring outer boundary ({outerMm:0.##} mm) must be strictly outside inner boundary ({-innerMm:0.##} mm). " +
                    $"In Extract Wall convention, positive inner expands inward (e.g., Ring(BODY, 0cm, 0.3cm) for 3mm skin; Ring(PTV, 2cm, -0.5cm) for a 5-20mm outer ring).");
            }
        }

        private SegmentVolume EvaluateAst(
            ExprNode node,
            ScriptContext context,
            StructureSet ss,
            bool highResMode,
            RunCache cache,
            List<Structure> tempExtraStructures)
        {
            if (node is StructureNode sn)
            {
                Structure s = FindStructureById(ss, sn.StructureId, cache);
                return GetSegmentVolumeAtResolution(ss, s, highResMode, cache);
            }

            if (node is IsodoseNode iso)
            {
                PlanSetup plan = context.PlanSetup;
                if (plan == null || plan.Dose == null)
                    throw new InvalidOperationException("isodose requires an open plan with a calculated dose.");

                Structure tmpDose = CreateTempStructure(ss, requireHighRes: false, cache);
                tempExtraStructures.Add(tmpDose);

                DoseValuePresentation originalPresentation = plan.DoseValuePresentation;
                try
                {
                    ConvertDoseLevelIntoStructure(plan, tmpDose, iso.Level);
                }
                finally
                {
                    try { plan.DoseValuePresentation = originalPresentation; } catch { }
                }

                // Upsample temporary isodose structure in-place if high-res is needed (avoids creating a second temp copy)
                if (highResMode && !tmpDose.IsHighResolution && tmpDose.CanConvertToHighResolution())
                {
                    tmpDose.ConvertToHighResolution();
                }

                return tmpDose.SegmentVolume;
            }

            if (node is WildcardNode wn)
            {
                string wildKey = RunCache.MakeResolutionKey(wn.Prefix.ToUpperInvariant(), highResMode);
                if (cache != null && cache.WildcardVolumeCache.TryGetValue(wildKey, out SegmentVolume cachedWild))
                {
                    return cachedWild;
                }

                List<Structure> matches = ResolveWildcardStructures(ss, wn.Prefix);
                SegmentVolume union = null;
                foreach (Structure m in matches)
                {
                    SegmentVolume v = GetSegmentVolumeAtResolution(ss, m, highResMode, cache);
                    union = (union == null) ? v : union.Or(v);
                }

                if (cache != null && union != null)
                {
                    cache.WildcardVolumeCache[wildKey] = union;
                }
                return union;
            }

            if (node is BinaryNode bn)
            {
                SegmentVolume left = EvaluateAst(bn.Left, context, ss, highResMode, cache, tempExtraStructures);
                SegmentVolume right = EvaluateAst(bn.Right, context, ss, highResMode, cache, tempExtraStructures);
                switch (bn.Operator)
                {
                    case BinaryOp.Or: return left.Or(right);
                    case BinaryOp.Sub: return left.Sub(right);
                    case BinaryOp.And: return left.And(right);
                    default: throw new InvalidOperationException($"Unsupported binary operator '{bn.Operator}'.");
                }
            }

            if (node is MarginNode mn)
            {
                SegmentVolume inner = EvaluateAst(mn.Inner, context, ss, highResMode, cache, tempExtraStructures);
                return ApplySymmetricMargin(inner, mn.MarginMm);
            }

            if (node is AsymMarginNode an)
            {
                SegmentVolume inner = EvaluateAst(an.Inner, context, ss, highResMode, cache, tempExtraStructures);
                return ApplyAsymmetricMargin(ss.Image, inner, an.Geometry, an.R, an.L, an.A, an.P, an.I, an.S);
            }

            if (node is RingNode rn)
            {
                ValidateRingMargins(rn.OuterMm, rn.InnerMm);

                SegmentVolume baseVol = EvaluateAst(rn.Inner, context, ss, highResMode, cache, tempExtraStructures);
                SegmentVolume outerShell = ApplySymmetricMargin(baseVol, rn.OuterMm);
                SegmentVolume innerShell = ApplySymmetricMargin(baseVol, -rn.InnerMm);
                return outerShell.Sub(innerShell);
            }

            throw new InvalidOperationException("Unknown AST node.");
        }

        private SegmentVolume ApplySymmetricMargin(SegmentVolume vol, double marginMm)
        {
            if (Math.Abs(marginMm) < 1e-6) return vol;

            double remaining = marginMm;
            SegmentVolume current = vol;
            while (Math.Abs(remaining) > 1e-6)
            {
                double step = Math.Sign(remaining) * Math.Min(50.0, Math.Abs(remaining));
                current = current.Margin(step);
                remaining -= step;
            }
            return current;
        }

        private SegmentVolume ApplyAsymmetricMargin(
            Image image,
            SegmentVolume vol,
            StructureMarginGeometry geometry,
            double rMm, double lMm,
            double aMm, double pMm,
            double iMm, double sMm)
        {
            if (rMm < 0 || lMm < 0 || aMm < 0 || pMm < 0 || iMm < 0 || sMm < 0)
                throw new ArgumentException("AsymMargin directional values must be >= 0 (use Outer or Inner to set expand/shrink).");

            // AxisAlignedMargins operates along the image's X/Y/Z axes, whereas Image.XDirection/YDirection/ZDirection
            // map image axes into DICOM patient LPS coordinates (-X=R, +X=L, -Y=A, +Y=P, -Z=I, +Z=S) for any patient orientation.
            VVector xDir = (image != null && !double.IsNaN(image.XDirection.x)) ? image.XDirection : new VVector(1, 0, 0);
            VVector yDir = (image != null && !double.IsNaN(image.YDirection.x)) ? image.YDirection : new VVector(0, 1, 0);
            VVector zDir = (image != null && !double.IsNaN(image.ZDirection.x)) ? image.ZDirection : new VVector(0, 0, 1);

            VVector negX = new VVector(-xDir.x, -xDir.y, -xDir.z);
            VVector negY = new VVector(-yDir.x, -yDir.y, -yDir.z);
            VVector negZ = new VVector(-zDir.x, -zDir.y, -zDir.z);

            double remX1 = MapImageAxisDirectionToAnatomicalMargin(negX, rMm, lMm, aMm, pMm, iMm, sMm);
            double remX2 = MapImageAxisDirectionToAnatomicalMargin(xDir, rMm, lMm, aMm, pMm, iMm, sMm);
            double remY1 = MapImageAxisDirectionToAnatomicalMargin(negY, rMm, lMm, aMm, pMm, iMm, sMm);
            double remY2 = MapImageAxisDirectionToAnatomicalMargin(yDir, rMm, lMm, aMm, pMm, iMm, sMm);
            double remZ1 = MapImageAxisDirectionToAnatomicalMargin(negZ, rMm, lMm, aMm, pMm, iMm, sMm);
            double remZ2 = MapImageAxisDirectionToAnatomicalMargin(zDir, rMm, lMm, aMm, pMm, iMm, sMm);

            SegmentVolume current = vol;
            while (remX1 > 1e-6 || remX2 > 1e-6 || remY1 > 1e-6 || remY2 > 1e-6 || remZ1 > 1e-6 || remZ2 > 1e-6)
            {
                double sx1 = Math.Min(50.0, remX1); remX1 -= sx1;
                double sx2 = Math.Min(50.0, remX2); remX2 -= sx2;
                double sy1 = Math.Min(50.0, remY1); remY1 -= sy1;
                double sy2 = Math.Min(50.0, remY2); remY2 -= sy2;
                double sz1 = Math.Min(50.0, remZ1); remZ1 -= sz1;
                double sz2 = Math.Min(50.0, remZ2); remZ2 -= sz2;

                AxisAlignedMargins margins = new AxisAlignedMargins(geometry, sx1, sy1, sz1, sx2, sy2, sz2);
                current = current.AsymmetricMargin(margins);
            }

            return current;
        }

        private double MapImageAxisDirectionToAnatomicalMargin(
            VVector axisDir,
            double rMm, double lMm,
            double aMm, double pMm,
            double iMm, double sMm)
        {
            double ax = Math.Abs(axisDir.x);
            double ay = Math.Abs(axisDir.y);
            double az = Math.Abs(axisDir.z);

            if (ax >= ay && ax >= az)
                return axisDir.x >= 0 ? lMm : rMm;
            if (ay >= ax && ay >= az)
                return axisDir.y >= 0 ? pMm : aMm;
            return axisDir.z >= 0 ? sMm : iMm;
        }

        // =========================================================================
        // 9. Wire Voxel Geometry, Connected-Component Filter & Polygon Tracing
        // =========================================================================
        private struct ImageGeometry
        {
            public readonly double OriginX, OriginY, OriginZ;
            public readonly double XDirX, XDirY, XDirZ;
            public readonly double YDirX, YDirY, YDirZ;
            public readonly double ZDirX, ZDirY, ZDirZ;
            public readonly double XRes, YRes, ZRes;

            public ImageGeometry(Image image)
            {
                VVector o = image.Origin;
                VVector xd = image.XDirection;
                VVector yd = image.YDirection;
                VVector zd = image.ZDirection;
                OriginX = o.x; OriginY = o.y; OriginZ = o.z;
                XDirX = xd.x; XDirY = xd.y; XDirZ = xd.z;
                YDirX = yd.x; YDirY = yd.y; YDirZ = yd.z;
                ZDirX = zd.x; ZDirY = zd.y; ZDirZ = zd.z;
                XRes = image.XRes;
                YRes = image.YRes;
                ZRes = image.ZRes;
            }
        }

        private Point DicomToPixel(ImageGeometry g, VVector p)
        {
            double dx = p.x - g.OriginX;
            double dy = p.y - g.OriginY;
            double dz = p.z - g.OriginZ;

            double px = (dx * g.XDirX + dy * g.XDirY + dz * g.XDirZ) / g.XRes;
            double py = (dx * g.YDirX + dy * g.YDirY + dz * g.YDirZ) / g.YRes;
            return new Point(px, py);
        }

        private VVector PixelToDicom(ImageGeometry g, double px, double py, int z)
        {
            double x = g.OriginX + px * g.XRes * g.XDirX + py * g.YRes * g.YDirX + z * g.ZRes * g.ZDirX;
            double y = g.OriginY + px * g.XRes * g.XDirY + py * g.YRes * g.YDirY + z * g.ZRes * g.ZDirY;
            double zv = g.OriginZ + px * g.XRes * g.XDirZ + py * g.YRes * g.YDirZ + z * g.ZRes * g.ZDirZ;
            return new VVector(x, y, zv);
        }

        internal bool IsPointInsideSinglePolygon(double x, double y, Point[] poly)
        {
            bool inside = false;
            int n = poly.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double xi = poly[i].X, yi = poly[i].Y;
                double xj = poly[j].X, yj = poly[j].Y;

                bool intersect = ((yi > y) != (yj > y)) &&
                                 (x < (xj - xi) * (y - yi) / (yj - yi) + xi);
                if (intersect) inside = !inside;
            }
            return inside;
        }

        internal static void ComputeScanlineIntersections(
            int y,
            List<Point[]> polygons,
            List<Rect> bounds,
            List<double> intersections)
        {
            intersections.Clear();
            for (int p = 0; p < polygons.Count; p++)
            {
                Rect b = bounds[p];
                if (y < b.Top || y > b.Bottom) continue;

                Point[] poly = polygons[p];
                int n = poly.Length;
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    double yi = poly[i].Y;
                    double yj = poly[j].Y;
                    if ((yi > y) != (yj > y))
                    {
                        double xi = poly[i].X;
                        double xj = poly[j].X;
                        intersections.Add((xj - xi) * (y - yi) / (yj - yi) + xi);
                    }
                }
            }
            if (intersections.Count > 1)
            {
                intersections.Sort();
            }
        }

        internal struct BodyEdge2D
        {
            public double X1, Y1;
            public double MinX, MaxX, MinY, MaxY;
            public double DxMm, DyMm, LenSqMm;
        }

        internal static BodyEdge2D[] BuildBodyEdges(List<Point[]> bodyPolys, double xResMm, double yResMm)
        {
            int totalEdges = 0;
            for (int p = 0; p < bodyPolys.Count; p++) totalEdges += bodyPolys[p].Length;
            BodyEdge2D[] edges = new BodyEdge2D[totalEdges];

            int idx = 0;
            for (int p = 0; p < bodyPolys.Count; p++)
            {
                Point[] poly = bodyPolys[p];
                int n = poly.Length;
                for (int i = 0; i < n; i++)
                {
                    Point p1 = poly[i];
                    Point p2 = poly[(i + 1) % n];
                    double dxMm = (p2.X - p1.X) * xResMm;
                    double dyMm = (p2.Y - p1.Y) * yResMm;
                    edges[idx++] = new BodyEdge2D
                    {
                        X1 = p1.X,
                        Y1 = p1.Y,
                        MinX = p1.X < p2.X ? p1.X : p2.X,
                        MaxX = p1.X > p2.X ? p1.X : p2.X,
                        MinY = p1.Y < p2.Y ? p1.Y : p2.Y,
                        MaxY = p1.Y > p2.Y ? p1.Y : p2.Y,
                        DxMm = dxMm,
                        DyMm = dyMm,
                        LenSqMm = dxMm * dxMm + dyMm * dyMm
                    };
                }
            }
            return edges;
        }

        internal static bool IsPixelInSkinBand(
            double x,
            double y,
            List<Point[]> bodyPolys,
            List<Rect> bodyBounds,
            BodyEdge2D[] bodyEdges,
            double xResMm,
            double yResMm,
            double outerMm,
            double innerMm)
        {
            double outerPadX = outerMm / xResMm;
            double outerPadY = outerMm / yResMm;
            double outerSq = outerMm * outerMm;
            double innerSq = innerMm * innerMm;
            double minDistSq = double.MaxValue;

            for (int i = 0; i < bodyEdges.Length; i++)
            {
                BodyEdge2D e = bodyEdges[i];
                if (x < e.MinX - outerPadX || x > e.MaxX + outerPadX ||
                    y < e.MinY - outerPadY || y > e.MaxY + outerPadY)
                {
                    continue;
                }

                double pxMm = (x - e.X1) * xResMm;
                double pyMm = (y - e.Y1) * yResMm;
                double distSq;
                if (e.LenSqMm > 1e-12)
                {
                    double t = (pxMm * e.DxMm + pyMm * e.DyMm) / e.LenSqMm;
                    if (t <= 0.0)
                    {
                        distSq = pxMm * pxMm + pyMm * pyMm;
                    }
                    else if (t >= 1.0)
                    {
                        double ex = pxMm - e.DxMm;
                        double ey = pyMm - e.DyMm;
                        distSq = ex * ex + ey * ey;
                    }
                    else
                    {
                        double cx = pxMm - t * e.DxMm;
                        double cy = pyMm - t * e.DyMm;
                        distSq = cx * cx + cy * cy;
                    }
                }
                else
                {
                    distSq = pxMm * pxMm + pyMm * pyMm;
                }

                // Within innerMm (3 mm) of BODY boundary: inside the skin band regardless of inside/outside
                if (distSq <= innerSq) return true;
                if (distSq < minDistSq) minDistSq = distSq;
            }

            if (minDistSq > outerSq) return false;

            // Between innerMm (3 mm) and outerMm (5 mm) of BODY boundary: keep only if OUTSIDE BODY
            bool insideBody = false;
            for (int p = 0; p < bodyPolys.Count; p++)
            {
                Rect b = bodyBounds[p];
                if (x < b.Left || x > b.Right || y < b.Top || y > b.Bottom) continue;
                Point[] poly = bodyPolys[p];
                int n = poly.Length;
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    double yi = poly[i].Y, yj = poly[j].Y;
                    if ((yi > y) != (yj > y) &&
                        (x < (poly[j].X - poly[i].X) * (y - yi) / (yj - yi) + poly[i].X))
                    {
                        insideBody = !insideBody;
                    }
                }
            }
            return !insideBody;
        }

        private static readonly int[] NeighborDx = { -1, 0, 1, -1, 1, -1, 0, 1 };
        private static readonly int[] NeighborDy = { -1, -1, -1, 0, 0, 1, 1, 1 };

        internal static void ComputeSrsWireScanRange(
            int zSize,
            double zResMm,
            double zDirZ,
            int seedMinZ,
            int seedMaxZ,
            double superiorPadMm,
            double inferiorPadMm,
            out int scanMinZ,
            out int scanMaxZ)
        {
            double safeZRes = Math.Abs(zResMm) > 1e-6 ? Math.Abs(zResMm) : 1.0;
            int supPadSlices = (int)Math.Ceiling(Math.Max(0.0, superiorPadMm) / safeZRes);
            int infPadSlices = (int)Math.Ceiling(Math.Max(0.0, inferiorPadMm) / safeZRes);

            // DICOM LPS: +Z is Superior, -Z is Inferior.
            if (zDirZ >= 0.0)
            {
                scanMinZ = Math.Max(0, seedMinZ - infPadSlices);
                scanMaxZ = Math.Min(zSize - 1, seedMaxZ + supPadSlices);
            }
            else
            {
                scanMinZ = Math.Max(0, seedMinZ - supPadSlices);
                scanMaxZ = Math.Min(zSize - 1, seedMaxZ + infPadSlices);
            }
        }

        private static void Extract2DWireBlobsSparse(
            bool[,] mask,
            bool[,] visited,
            List<int> hitPixels,
            int xMin, int xMax,
            int yMin, int yMax,
            int sliceZ,
            bool isInSeedZone,
            int minPixels,
            List<WireBlob2D> outBlobs)
        {
            Queue<int> queue = new Queue<int>(32);
            List<int> component = new List<int>(32);

            for (int h = 0; h < hitPixels.Count; h++)
            {
                int seed = hitPixels[h];
                int sx = seed >> 16;
                int sy = seed & 0xFFFF;
                if (!mask[sx, sy] || visited[sx, sy]) continue;

                component.Clear();
                visited[sx, sy] = true;
                queue.Enqueue(seed);

                int bMinX = sx, bMaxX = sx, bMinY = sy, bMaxY = sy;

                while (queue.Count > 0)
                {
                    int curr = queue.Dequeue();
                    int cx = curr >> 16;
                    int cy = curr & 0xFFFF;
                    component.Add(curr);

                    if (cx < bMinX) bMinX = cx;
                    if (cx > bMaxX) bMaxX = cx;
                    if (cy < bMinY) bMinY = cy;
                    if (cy > bMaxY) bMaxY = cy;

                    for (int k = 0; k < 8; k++)
                    {
                        int nx = cx + NeighborDx[k];
                        int ny = cy + NeighborDy[k];
                        if (nx >= xMin && nx <= xMax && ny >= yMin && ny <= yMax && mask[nx, ny] && !visited[nx, ny])
                        {
                            visited[nx, ny] = true;
                            queue.Enqueue((nx << 16) | ny);
                        }
                    }
                }

                if (component.Count >= minPixels)
                {
                    outBlobs.Add(new WireBlob2D
                    {
                        SliceZ = sliceZ,
                        Pixels = new List<int>(component),
                        MinX = bMinX,
                        MaxX = bMaxX,
                        MinY = bMinY,
                        MaxY = bMaxY,
                        IsInSeedZone = isInSeedZone
                    });
                }
            }
        }

        internal static List<WireBlob2D> SelectPrimaryWireLoopBlobs(
            List<WireBlob2D> allBlobs,
            double xResMm,
            double yResMm,
            double zResMm,
            bool requireSeedOverlap,
            double minWireDiagMm = 20.0)
        {
            if (allBlobs == null || allBlobs.Count == 0)
                return new List<WireBlob2D>();

            double safeX = Math.Abs(xResMm) > 1e-6 ? Math.Abs(xResMm) : 1.0;
            double safeY = Math.Abs(yResMm) > 1e-6 ? Math.Abs(yResMm) : 1.0;
            double safeZ = Math.Abs(zResMm) > 1e-6 ? Math.Abs(zResMm) : 1.0;

            // Bridge sloping wire segments and 1-2 slice partial-volume dropouts without merging distant artifacts
            int maxSliceDelta = Math.Max(2, (int)Math.Ceiling(5.0 / safeZ));
            double maxLinkDistMm = Math.Max(8.0, 2.5 * safeZ);
            double maxLinkDistSq = maxLinkDistMm * maxLinkDistMm;

            List<WireBlob2D> sorted = allBlobs.OrderBy(b => b.SliceZ).ToList();
            int n = sorted.Count;
            int[] parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;

            Func<int, int> find = (x) =>
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }
                return x;
            };

            for (int i = 0; i < n; i++)
            {
                WireBlob2D a = sorted[i];
                for (int j = i + 1; j < n; j++)
                {
                    WireBlob2D b = sorted[j];
                    int dzSlices = b.SliceZ - a.SliceZ;
                    if (dzSlices > maxSliceDelta) break;

                    int ra = find(i);
                    int rb = find(j);
                    if (ra == rb) continue;

                    double dzMm = dzSlices * safeZ;
                    double dzSq = dzMm * dzMm;
                    if (dzSq > maxLinkDistSq) continue;

                    int gapXPx = Math.Max(0, Math.Max(a.MinX - b.MaxX, b.MinX - a.MaxX));
                    int gapYPx = Math.Max(0, Math.Max(a.MinY - b.MaxY, b.MinY - a.MaxY));
                    double gapXMm = gapXPx * safeX;
                    double gapYMm = gapYPx * safeY;
                    if (gapXMm * gapXMm + gapYMm * gapYMm + dzSq > maxLinkDistSq) continue;

                    if (AreBlobsWithin3DDistance(a, b, safeX, safeY, dzSq, maxLinkDistSq))
                    {
                        parent[rb] = ra;
                    }
                }
            }

            Dictionary<int, List<WireBlob2D>> components = new Dictionary<int, List<WireBlob2D>>();
            for (int i = 0; i < n; i++)
            {
                int root = find(i);
                if (!components.TryGetValue(root, out List<WireBlob2D> list))
                {
                    list = new List<WireBlob2D>();
                    components[root] = list;
                }
                list.Add(sorted[i]);
            }

            List<WireBlob2D> bestComponent = null;
            double bestDiagMm = -1.0;
            int bestDistinctSlices = -1;
            int bestPixelCount = -1;

            foreach (List<WireBlob2D> comp in components.Values)
            {
                bool touchesSeed = false;
                int minX = int.MaxValue, maxX = int.MinValue;
                int minY = int.MaxValue, maxY = int.MinValue;
                int minZ = int.MaxValue, maxZ = int.MinValue;
                int totalPixels = 0;
                HashSet<int> slices = new HashSet<int>();

                foreach (WireBlob2D blob in comp)
                {
                    if (blob.IsInSeedZone) touchesSeed = true;
                    if (blob.MinX < minX) minX = blob.MinX;
                    if (blob.MaxX > maxX) maxX = blob.MaxX;
                    if (blob.MinY < minY) minY = blob.MinY;
                    if (blob.MaxY > maxY) maxY = blob.MaxY;
                    if (blob.SliceZ < minZ) minZ = blob.SliceZ;
                    if (blob.SliceZ > maxZ) maxZ = blob.SliceZ;
                    totalPixels += blob.Pixels.Count;
                    slices.Add(blob.SliceZ);
                }

                if (requireSeedOverlap && !touchesSeed)
                    continue;

                double dxMm = (maxX - minX) * safeX;
                double dyMm = (maxY - minY) * safeY;
                double dzMm = (maxZ - minZ) * safeZ;
                double diagMm = Math.Sqrt(dxMm * dxMm + dyMm * dyMm + dzMm * dzMm);

                if (diagMm < minWireDiagMm)
                    continue;

                bool isBetter =
                    (diagMm > bestDiagMm + 1e-6) ||
                    (Math.Abs(diagMm - bestDiagMm) <= 1e-6 && slices.Count > bestDistinctSlices) ||
                    (Math.Abs(diagMm - bestDiagMm) <= 1e-6 && slices.Count == bestDistinctSlices && totalPixels > bestPixelCount);

                if (isBetter)
                {
                    bestComponent = comp;
                    bestDiagMm = diagMm;
                    bestDistinctSlices = slices.Count;
                    bestPixelCount = totalPixels;
                }
            }

            return bestComponent ?? new List<WireBlob2D>();
        }

        private static bool AreBlobsWithin3DDistance(WireBlob2D a, WireBlob2D b, double xResMm, double yResMm, double dzSqMm, double maxDistSqMm)
        {
            double remSq = maxDistSqMm - dzSqMm;
            if (remSq < 0) return false;

            List<int> pa = a.Pixels;
            List<int> pb = b.Pixels;
            for (int i = 0; i < pa.Count; i++)
            {
                int ax = pa[i] >> 16;
                int ay = pa[i] & 0xFFFF;
                for (int j = 0; j < pb.Count; j++)
                {
                    int bx = pb[j] >> 16;
                    int by = pb[j] & 0xFFFF;
                    double dx = (ax - bx) * xResMm;
                    double dy = (ay - by) * yResMm;
                    if (dx * dx + dy * dy <= remSq)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static void FilterSmallComponentsSparse(
            bool[,] mask,
            bool[,] visited,
            bool[,] filtered,
            List<int> hitPixels,
            int xMin, int xMax,
            int yMin, int yMax,
            int minPixels,
            List<int> keptPixels)
        {
            Queue<int> queue = new Queue<int>(32);
            List<int> component = new List<int>(32);

            for (int h = 0; h < hitPixels.Count; h++)
            {
                int seed = hitPixels[h];
                int sx = seed >> 16;
                int sy = seed & 0xFFFF;
                if (!mask[sx, sy] || visited[sx, sy]) continue;

                component.Clear();
                visited[sx, sy] = true;
                queue.Enqueue(seed);

                while (queue.Count > 0)
                {
                    int curr = queue.Dequeue();
                    int cx = curr >> 16;
                    int cy = curr & 0xFFFF;
                    component.Add(curr);

                    for (int k = 0; k < 8; k++)
                    {
                        int nx = cx + NeighborDx[k];
                        int ny = cy + NeighborDy[k];
                        if (nx >= xMin && nx <= xMax && ny >= yMin && ny <= yMax && mask[nx, ny] && !visited[nx, ny])
                        {
                            visited[nx, ny] = true;
                            queue.Enqueue((nx << 16) | ny);
                        }
                    }
                }

                if (component.Count >= minPixels)
                {
                    for (int i = 0; i < component.Count; i++)
                    {
                        int pt = component[i];
                        filtered[pt >> 16, pt & 0xFFFF] = true;
                        keptPixels.Add(pt);
                    }
                }
            }
        }

        internal bool[,] FilterSmallComponents(bool[,] mask, int xMin, int xMax, int yMin, int yMax, int minPixels, out bool anyKept)
        {
            int xSize = mask.GetLength(0);
            int ySize = mask.GetLength(1);
            bool[,] visited = new bool[xSize, ySize];
            bool[,] filtered = new bool[xSize, ySize];

            List<int> hits = new List<int>();
            for (int x = xMin; x <= xMax; x++)
            {
                for (int y = yMin; y <= yMax; y++)
                {
                    if (mask[x, y]) hits.Add((x << 16) | y);
                }
            }

            List<int> kept = new List<int>();
            FilterSmallComponentsSparse(mask, visited, filtered, hits, xMin, xMax, yMin, yMax, minPixels, kept);
            anyKept = kept.Count > 0;
            return filtered;
        }

        private List<TracedPolygon> TraceMaskPolygonsFromPixels(ImageGeometry geom, bool[,] mask, List<int> pixels, int z)
        {
            int xSize = mask.GetLength(0);
            int ySize = mask.GetLength(1);

            Dictionary<long, List<GridEdge>> outgoing = new Dictionary<long, List<GridEdge>>();

            for (int idx = 0; idx < pixels.Count; idx++)
            {
                int packed = pixels[idx];
                int x = packed >> 16;
                int y = packed & 0xFFFF;
                if (!mask[x, y]) continue;

                int gx0 = 2 * x - 1, gx1 = 2 * x + 1;
                int gy0 = 2 * y - 1, gy1 = 2 * y + 1;

                if (y == 0 || !mask[x, y - 1])
                    AddGridEdge(outgoing, gx0, gy0, gx1, gy0);
                if (x == xSize - 1 || !mask[x + 1, y])
                    AddGridEdge(outgoing, gx1, gy0, gx1, gy1);
                if (y == ySize - 1 || !mask[x, y + 1])
                    AddGridEdge(outgoing, gx1, gy1, gx0, gy1);
                if (x == 0 || !mask[x - 1, y])
                    AddGridEdge(outgoing, gx0, gy1, gx0, gy0);
            }

            List<TracedPolygon> polygons = new List<TracedPolygon>();

            foreach (var kv in outgoing)
            {
                foreach (GridEdge startEdge in kv.Value)
                {
                    if (startEdge.Used) continue;

                    List<Tuple<int, int>> loop = new List<Tuple<int, int>>();
                    GridEdge curr = startEdge;
                    int startX = startEdge.X1;
                    int startY = startEdge.Y1;

                    while (curr != null && !curr.Used)
                    {
                        curr.Used = true;
                        loop.Add(Tuple.Create(curr.X1, curr.Y1));

                        if (curr.X2 == startX && curr.Y2 == startY)
                            break;

                        long nextKey = PackGridPoint(curr.X2, curr.Y2);
                        if (!outgoing.TryGetValue(nextKey, out List<GridEdge> candidates))
                            break;

                        curr = PickNextEdge(curr, candidates);
                    }

                    if (loop.Count < 3) continue;

                    List<Tuple<int, int>> simplified = SimplifyCollinear(loop);
                    if (simplified.Count < 3) continue;

                    long signedArea2 = 0;
                    for (int i = 0; i < simplified.Count; i++)
                    {
                        var p1 = simplified[i];
                        var p2 = simplified[(i + 1) % simplified.Count];
                        signedArea2 += (long)p1.Item1 * p2.Item2 - (long)p2.Item1 * p1.Item2;
                    }

                    VVector[] dicomPts = new VVector[simplified.Count];
                    for (int i = 0; i < simplified.Count; i++)
                    {
                        dicomPts[i] = PixelToDicom(geom, simplified[i].Item1 * 0.5, simplified[i].Item2 * 0.5, z);
                    }

                    polygons.Add(new TracedPolygon
                    {
                        Points = dicomPts,
                        IsHole = signedArea2 < 0
                    });
                }
            }

            return polygons;
        }

        private void ApplyTracedPolygons(Structure target, Dictionary<int, List<TracedPolygon>> polysBySlice)
        {
            foreach (var kv in polysBySlice)
            {
                int z = kv.Key;
                foreach (TracedPolygon poly in kv.Value.Where(p => !p.IsHole))
                {
                    target.AddContourOnImagePlane(poly.Points, z);
                }
                foreach (TracedPolygon poly in kv.Value.Where(p => p.IsHole))
                {
                    target.SubtractContourOnImagePlane(poly.Points, z);
                }
            }
        }

        private void AddGridEdge(Dictionary<long, List<GridEdge>> outgoing, int x1, int y1, int x2, int y2)
        {
            long key = PackGridPoint(x1, y1);
            if (!outgoing.TryGetValue(key, out List<GridEdge> list))
            {
                list = new List<GridEdge>();
                outgoing[key] = list;
            }
            list.Add(new GridEdge { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2 });
        }

        private long PackGridPoint(int gx, int gy)
        {
            return ((long)(gx + 100000) << 24) | (long)(gy + 100000);
        }

        private GridEdge PickNextEdge(GridEdge curr, List<GridEdge> candidates)
        {
            int dx = curr.X2 - curr.X1;
            int dy = curr.Y2 - curr.Y1;
            GridEdge fallback = null;

            foreach (GridEdge cand in candidates)
            {
                if (cand.Used) continue;
                if (fallback == null) fallback = cand;

                int ndx = cand.X2 - cand.X1;
                int ndy = cand.Y2 - cand.Y1;
                if (dx * ndy - dy * ndx > 0)
                    return cand;
            }
            return fallback;
        }

        internal List<Tuple<int, int>> SimplifyCollinear(List<Tuple<int, int>> pts)
        {
            List<Tuple<int, int>> result = new List<Tuple<int, int>>();
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                var prev = pts[(i - 1 + n) % n];
                var curr = pts[i];
                var next = pts[(i + 1) % n];

                bool collinear = (prev.Item1 == curr.Item1 && curr.Item1 == next.Item1) ||
                                 (prev.Item2 == curr.Item2 && curr.Item2 == next.Item2);
                if (!collinear)
                {
                    result.Add(curr);
                }
            }
            return result;
        }

        // =========================================================================
        // 10. Tokenizer & Recursive-Descent Parser
        // =========================================================================
        internal enum TokenKind { Identifier, Number, Unit, Operator, LParen, RParen, Comma, Equals }

        internal class Token
        {
            public TokenKind Kind;
            public string Text;
            public double NumericValue;
        }

        internal List<Token> Tokenize(string expr)
        {
            List<Token> tokens = new List<Token>();
            int i = 0;
            int len = expr.Length;

            while (i < len)
            {
                if (char.IsWhiteSpace(expr[i]))
                {
                    i++;
                    continue;
                }

                char c = expr[i];

                if (c == '"')
                {
                    int end = expr.IndexOf('"', i + 1);
                    if (end < 0) throw new FormatException("Unterminated double quote in expression.");
                    string quoted = expr.Substring(i + 1, end - i - 1);
                    tokens.Add(new Token { Kind = TokenKind.Identifier, Text = quoted });
                    i = end + 1;
                    continue;
                }

                if (c == '(') { tokens.Add(new Token { Kind = TokenKind.LParen, Text = "(" }); i++; continue; }
                if (c == ')') { tokens.Add(new Token { Kind = TokenKind.RParen, Text = ")" }); i++; continue; }
                if (c == ',') { tokens.Add(new Token { Kind = TokenKind.Comma, Text = "," }); i++; continue; }
                if (c == '=') { tokens.Add(new Token { Kind = TokenKind.Equals, Text = "=" }); i++; continue; }
                if (c == '%' && tokens.Count > 0 && tokens[tokens.Count - 1].Kind == TokenKind.Number)
                {
                    tokens.Add(new Token { Kind = TokenKind.Unit, Text = "%" });
                    i++;
                    continue;
                }

                if (c == '+' || c == '|')
                {
                    tokens.Add(new Token { Kind = TokenKind.Operator, Text = "+" });
                    i++;
                    continue;
                }

                if (c == '&')
                {
                    if (i + 1 < len && expr[i + 1] == '&') i += 2;
                    else i++;
                    tokens.Add(new Token { Kind = TokenKind.Operator, Text = "&" });
                    continue;
                }

                if (c == '-')
                {
                    bool prevIsSpace = (i > 0 && char.IsWhiteSpace(expr[i - 1]));
                    bool nextIsSpace = (i + 1 < len && char.IsWhiteSpace(expr[i + 1]));
                    bool nextIsDigit = (i + 1 < len && (char.IsDigit(expr[i + 1]) || expr[i + 1] == '.'));
                    bool prevIsDelim = (i == 0 || expr[i - 1] == '(' || expr[i - 1] == ',' || expr[i - 1] == '=' || expr[i - 1] == ')');
                    bool nextIsDelim = (i + 1 < len && (expr[i + 1] == '(' || expr[i + 1] == '"'));

                    if (prevIsSpace && !nextIsSpace && !nextIsDigit && !nextIsDelim)
                    {
                        throw new FormatException($"Ambiguous hyphen at '{expr.Substring(i)}'. Put spaces around '-' for subtraction (A - B), or use quotes for structure IDs.");
                    }

                    if ((prevIsSpace && nextIsSpace) || nextIsDigit || prevIsDelim || nextIsDelim)
                    {
                        tokens.Add(new Token { Kind = TokenKind.Operator, Text = "-" });
                        i++;
                        continue;
                    }

                    throw new FormatException($"Unexpected '-' at position {i} in '{expr}'.");
                }

                if (char.IsDigit(c) || (c == '.' && i + 1 < len && char.IsDigit(expr[i + 1])))
                {
                    int start = i;
                    bool hasDot = (c == '.');
                    i++;
                    while (i < len && (char.IsDigit(expr[i]) || (!hasDot && expr[i] == '.')))
                    {
                        if (expr[i] == '.') hasDot = true;
                        i++;
                    }
                    string numText = expr.Substring(start, i - start);
                    if (!double.TryParse(numText, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
                        throw new FormatException($"Invalid number '{numText}'.");

                    tokens.Add(new Token { Kind = TokenKind.Number, Text = numText, NumericValue = val });
                    continue;
                }

                if (char.IsLetter(c) || c == '_')
                {
                    int start = i;
                    i++;
                    while (i < len)
                    {
                        char ch = expr[i];
                        if (char.IsLetterOrDigit(ch) || ch == '_' || ch == '.' || ch == '*' || ch == '%')
                        {
                            i++;
                        }
                        else if (ch == '-')
                        {
                            bool nextValid = (i + 1 < len) && (char.IsLetterOrDigit(expr[i + 1]) || expr[i + 1] == '_');
                            if (nextValid)
                            {
                                i++;
                            }
                            else
                            {
                                throw new FormatException($"Ambiguous hyphen after '{expr.Substring(start, i - start)}'. Put spaces around '-' for subtraction (A - B), or use quotes.");
                            }
                        }
                        else
                        {
                            break;
                        }
                    }

                    string word = expr.Substring(start, i - start);
                    if ((word.Equals("mm", StringComparison.OrdinalIgnoreCase) ||
                         word.Equals("cm", StringComparison.OrdinalIgnoreCase) ||
                         word.Equals("cGy", StringComparison.OrdinalIgnoreCase) ||
                         word.Equals("Gy", StringComparison.OrdinalIgnoreCase)) &&
                        tokens.Count > 0 && tokens[tokens.Count - 1].Kind == TokenKind.Number)
                    {
                        tokens.Add(new Token { Kind = TokenKind.Unit, Text = word.ToLowerInvariant() });
                    }
                    else
                    {
                        tokens.Add(new Token { Kind = TokenKind.Identifier, Text = word });
                    }
                    continue;
                }

                throw new FormatException($"Unexpected character '{c}' in expression '{expr}'.");
            }

            return tokens;
        }

        internal class ExprParser
        {
            private readonly List<Token> _tokens;
            private int _pos;

            public ExprParser(List<Token> tokens)
            {
                _tokens = tokens;
                _pos = 0;
            }

            public ExprNode ParseExpression()
            {
                ExprNode node = ParseAdditive();
                if (_pos < _tokens.Count)
                    throw new FormatException($"Unexpected token '{_tokens[_pos].Text}' in expression.");
                return node;
            }

            private ExprNode ParseAdditive()
            {
                ExprNode left = ParseIntersection();
                while (PeekIsOperator("+") || PeekIsOperator("-"))
                {
                    string op = Consume().Text;
                    ExprNode right = ParseIntersection();
                    left = new BinaryNode
                    {
                        Left = left,
                        Right = right,
                        Operator = (op == "+") ? BinaryOp.Or : BinaryOp.Sub
                    };
                }
                return left;
            }

            private ExprNode ParseIntersection()
            {
                ExprNode left = ParsePostfixMargin();
                while (PeekIsOperator("&"))
                {
                    Consume();
                    ExprNode right = ParsePostfixMargin();
                    left = new BinaryNode { Left = left, Right = right, Operator = BinaryOp.And };
                }
                return left;
            }

            private ExprNode ParsePostfixMargin()
            {
                ExprNode node = ParsePrimary();
                while ((PeekIsOperator("+") || PeekIsOperator("-")) &&
                       (_pos + 1 < _tokens.Count && _tokens[_pos + 1].Kind == TokenKind.Number))
                {
                    string op = Consume().Text;
                    double distMm = ParseUnsignedDistanceMm();
                    double signedMm = (op == "-") ? -distMm : distMm;
                    node = new MarginNode { Inner = node, MarginMm = signedMm };
                }
                return node;
            }

            private ExprNode ParsePrimary()
            {
                if (_pos >= _tokens.Count)
                    throw new FormatException("Unexpected end of expression.");

                if (Peek().Kind == TokenKind.LParen)
                {
                    Consume();
                    ExprNode inner = ParseAdditive();
                    Expect(TokenKind.RParen, ")");
                    return inner;
                }

                Token tok = Consume();
                if (tok.Kind != TokenKind.Identifier)
                    throw new FormatException($"Expected structure name or function, found '{tok.Text}'.");

                if (_pos < _tokens.Count && Peek().Kind == TokenKind.LParen)
                {
                    if (tok.Text.Equals("Margin", StringComparison.OrdinalIgnoreCase))
                        return ParseMarginCall();
                    if (tok.Text.Equals("AsymMargin", StringComparison.OrdinalIgnoreCase))
                        return ParseAsymMarginCall();
                    if (tok.Text.Equals("Ring", StringComparison.OrdinalIgnoreCase))
                        return ParseRingCall();
                    if (tok.Text.Equals("isodose", StringComparison.OrdinalIgnoreCase))
                        return ParseIsodoseCall();

                    throw new FormatException($"Unknown function '{tok.Text}'. Supported: Margin, AsymMargin, Ring, isodose.");
                }

                if (tok.Text.EndsWith("*"))
                {
                    string prefix = tok.Text.Substring(0, tok.Text.Length - 1).ToUpperInvariant();
                    if (prefix == "PTV" || prefix == "GTV" || prefix == "CTV" || prefix == "ITV")
                    {
                        return new WildcardNode { Prefix = prefix };
                    }
                    throw new FormatException($"Unsupported wildcard '{tok.Text}'. Supported wildcards: PTV*, GTV*, CTV*, ITV*.");
                }

                return new StructureNode { StructureId = tok.Text };
            }

            private ExprNode ParseMarginCall()
            {
                Expect(TokenKind.LParen, "(");
                ExprNode target = ParseAdditive();
                Expect(TokenKind.Comma, ",");
                double distMm = ParseSignedDistanceMm();
                Expect(TokenKind.RParen, ")");
                return new MarginNode { Inner = target, MarginMm = distMm };
            }

            private ExprNode ParseAsymMarginCall()
            {
                Expect(TokenKind.LParen, "(");
                ExprNode target = ParseAdditive();
                Expect(TokenKind.Comma, ",");

                Token geomTok = Expect(TokenKind.Identifier, "Outer or Inner");
                StructureMarginGeometry geom;
                if (geomTok.Text.Equals("Outer", StringComparison.OrdinalIgnoreCase))
                    geom = StructureMarginGeometry.Outer;
                else if (geomTok.Text.Equals("Inner", StringComparison.OrdinalIgnoreCase))
                    geom = StructureMarginGeometry.Inner;
                else
                    throw new FormatException($"AsymMargin second argument must be 'Outer' or 'Inner', found '{geomTok.Text}'.");

                AsymMarginNode node = new AsymMarginNode { Inner = target, Geometry = geom };

                while (_pos < _tokens.Count && Peek().Kind == TokenKind.Comma)
                {
                    Consume();
                    Token dirTok = Expect(TokenKind.Identifier, "L/R/A/P/S/I");
                    Expect(TokenKind.Equals, "=");
                    double valMm = ParseSignedDistanceMm();

                    switch (dirTok.Text.ToUpperInvariant())
                    {
                        case "L": node.L = valMm; break;
                        case "R": node.R = valMm; break;
                        case "A": node.A = valMm; break;
                        case "P": node.P = valMm; break;
                        case "S": node.S = valMm; break;
                        case "I": node.I = valMm; break;
                        default:
                            throw new FormatException($"Unknown AsymMargin direction '{dirTok.Text}'. Use L, R, A, P, S, or I.");
                    }
                }

                Expect(TokenKind.RParen, ")");
                return node;
            }

            private ExprNode ParseRingCall()
            {
                Expect(TokenKind.LParen, "(");
                ExprNode target = ParseAdditive();
                Expect(TokenKind.Comma, ",");

                double? innerMm = null;
                double? outerMm = null;
                List<double> positional = new List<double>();

                for (int argIdx = 0; argIdx < 2; argIdx++)
                {
                    if (argIdx > 0) Expect(TokenKind.Comma, ",");

                    if (_pos + 1 < _tokens.Count && Peek().Kind == TokenKind.Identifier && _tokens[_pos + 1].Kind == TokenKind.Equals)
                    {
                        string name = Consume().Text;
                        Consume();
                        double val = ParseSignedDistanceMm();
                        if (name.Equals("inner", StringComparison.OrdinalIgnoreCase)) innerMm = val;
                        else if (name.Equals("outer", StringComparison.OrdinalIgnoreCase)) outerMm = val;
                        else throw new FormatException($"Unknown Ring parameter '{name}'. Use 'inner' and 'outer'.");
                    }
                    else
                    {
                        positional.Add(ParseSignedDistanceMm());
                    }
                }

                Expect(TokenKind.RParen, ")");

                // Extract Wall positional order: Ring(structure, outer, inner)
                if (positional.Count == 2)
                {
                    outerMm = positional[0];
                    innerMm = positional[1];
                }
                else if (positional.Count == 1)
                {
                    if (!outerMm.HasValue) outerMm = positional[0];
                    else if (!innerMm.HasValue) innerMm = positional[0];
                }

                if (!innerMm.HasValue || !outerMm.HasValue)
                    throw new FormatException("Ring() requires both outer and inner margins (e.g., Ring(BODY, outer=0cm, inner=0.3cm)).");

                return new RingNode { Inner = target, InnerMm = innerMm.Value, OuterMm = outerMm.Value };
            }

            private ExprNode ParseIsodoseCall()
            {
                Expect(TokenKind.LParen, "(");

                if (_pos < _tokens.Count && Peek().Kind == TokenKind.RParen)
                {
                    Consume();
                    return new IsodoseNode
                    {
                        Level = new IsodoseLevelSpec
                        {
                            Value = 100.0,
                            Unit = DoseValue.DoseUnit.Percent,
                            DisplayLabel = "100%",
                            BaseStructureId = "D100%"
                        }
                    };
                }

                if (_pos + 1 < _tokens.Count && Peek().Kind == TokenKind.Identifier && _tokens[_pos + 1].Kind == TokenKind.Equals)
                {
                    string key = Consume().Text;
                    Consume();
                    if (!key.Equals("dose", StringComparison.OrdinalIgnoreCase) &&
                        !key.Equals("level", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new FormatException($"Unknown isodose parameter '{key}'. Use 'dose' or 'level', or pass a dose value directly (e.g., isodose(105%)).");
                    }
                }

                Token numTok = Expect(TokenKind.Number, "dose value");
                double val = numTok.NumericValue;
                if (val <= 0)
                    throw new FormatException($"Dose value '{numTok.Text}' must be greater than 0.");

                if (_pos >= _tokens.Count || (Peek().Kind != TokenKind.Unit && Peek().Kind != TokenKind.Identifier))
                    throw new FormatException($"Missing dose unit after '{numTok.Text}'. Specify %, cGy, or Gy.");

                string unitText = Consume().Text;
                Expect(TokenKind.RParen, ")");

                string numLabel = val.ToString("0.####", CultureInfo.InvariantCulture);
                IsodoseLevelSpec spec;
                if (unitText == "%")
                {
                    spec = new IsodoseLevelSpec { Value = val, Unit = DoseValue.DoseUnit.Percent, DisplayLabel = $"{numLabel}%", BaseStructureId = $"D{numLabel}%" };
                }
                else if (unitText.Equals("gy", StringComparison.OrdinalIgnoreCase))
                {
                    string cgyLabel = Math.Round(val * 100.0, 4).ToString("0.####", CultureInfo.InvariantCulture);
                    spec = new IsodoseLevelSpec { Value = val, Unit = DoseValue.DoseUnit.Gy, DisplayLabel = $"{numLabel} Gy", BaseStructureId = $"D{cgyLabel}cGy" };
                }
                else if (unitText.Equals("cgy", StringComparison.OrdinalIgnoreCase))
                {
                    spec = new IsodoseLevelSpec { Value = val, Unit = DoseValue.DoseUnit.cGy, DisplayLabel = $"{numLabel} cGy", BaseStructureId = $"D{numLabel}cGy" };
                }
                else
                {
                    throw new FormatException($"Invalid dose unit '{unitText}'. Specify %, cGy, or Gy.");
                }

                return new IsodoseNode { Level = spec };
            }

            private double ParseSignedDistanceMm()
            {
                double sign = 1.0;
                if (PeekIsOperator("-")) { Consume(); sign = -1.0; }
                else if (PeekIsOperator("+")) { Consume(); }
                return sign * ParseUnsignedDistanceMm();
            }

            private double ParseUnsignedDistanceMm()
            {
                Token numTok = Expect(TokenKind.Number, "number");
                double val = numTok.NumericValue;

                if (_pos < _tokens.Count && (Peek().Kind == TokenKind.Unit || Peek().Kind == TokenKind.Identifier) &&
                    (Peek().Text.Equals("mm", StringComparison.OrdinalIgnoreCase) ||
                     Peek().Text.Equals("cm", StringComparison.OrdinalIgnoreCase)))
                {
                    string unit = Consume().Text.ToLowerInvariant();
                    if (unit == "cm") val *= 10.0;
                }
                return val;
            }

            private Token Peek() => _tokens[_pos];
            private Token Consume() => _tokens[_pos++];

            private bool PeekIsOperator(string op)
            {
                return _pos < _tokens.Count && _tokens[_pos].Kind == TokenKind.Operator && _tokens[_pos].Text == op;
            }

            private Token Expect(TokenKind kind, string expectedDesc)
            {
                if (_pos >= _tokens.Count || _tokens[_pos].Kind != kind)
                {
                    string found = _pos < _tokens.Count ? _tokens[_pos].Text : "end of expression";
                    throw new FormatException($"Expected {expectedDesc}, but found '{found}'.");
                }
                return _tokens[_pos++];
            }
        }

        // =========================================================================
        // 11. Supporting Data Structures & AST Nodes
        // =========================================================================
        internal class StructureOptions
        {
            public string Code = "Control Region";
            public bool CodeExplicit = false;
            public string DicomType = "CONTROL";
            public bool TypeExplicit = false;
            public Color Color = Colors.Magenta;
            public string ColorName = "Magenta";
            public string AssignedColorName = "Magenta";
            public bool ColorExplicit = false;
            public bool? HighResolution = null;
        }

        private class ExecutionReport
        {
            public List<string> Created { get; } = new List<string>();
            public List<string> Notices { get; } = new List<string>();
            public List<string> Skipped { get; } = new List<string>();
            public List<string> Failed { get; } = new List<string>();
        }

        internal class IsodoseLevelSpec
        {
            public double Value;
            public DoseValue.DoseUnit Unit;
            public string DisplayLabel;
            public string BaseStructureId;
        }

        internal class SnippetPlaceholder
        {
            public int Start;
            public int Length;
        }

        internal class SnippetSession
        {
            private readonly List<SnippetPlaceholder> _placeholders;
            private int _activeIndex;
            public int ExitOffset { get; private set; }

            public bool HasActivePlaceholder => _activeIndex >= 0 && _activeIndex < _placeholders.Count;
            public SnippetPlaceholder CurrentPlaceholder => HasActivePlaceholder ? _placeholders[_activeIndex] : null;

            public SnippetSession(int insertionStart, int insertedLength, List<SnippetPlaceholder> relativePlaceholders)
            {
                _placeholders = new List<SnippetPlaceholder>(relativePlaceholders.Count);
                for (int i = 0; i < relativePlaceholders.Count; i++)
                {
                    _placeholders.Add(new SnippetPlaceholder
                    {
                        Start = insertionStart + relativePlaceholders[i].Start,
                        Length = relativePlaceholders[i].Length
                    });
                }
                _activeIndex = 0;
                ExitOffset = insertionStart + insertedLength;
            }

            public bool IsSelectionInActivePlaceholder(int selStart, int selEnd)
            {
                if (!HasActivePlaceholder) return false;
                SnippetPlaceholder ph = _placeholders[_activeIndex];
                return selStart >= ph.Start && selEnd <= ph.Start + ph.Length;
            }

            public bool ApplyTextChange(int offset, int removedLength, int addedLength)
            {
                if (!HasActivePlaceholder) return false;

                SnippetPlaceholder active = _placeholders[_activeIndex];
                int activeEnd = active.Start + active.Length;

                // Cancel snippet session if user edited outside the active placeholder
                if (offset < active.Start || offset + removedLength > activeEnd)
                {
                    return false;
                }

                int delta = addedLength - removedLength;
                active.Length += delta;
                if (active.Length < 0) return false;

                for (int i = _activeIndex + 1; i < _placeholders.Count; i++)
                {
                    _placeholders[i].Start += delta;
                }
                ExitOffset += delta;
                return true;
            }

            public bool MoveNext()
            {
                if (_activeIndex + 1 < _placeholders.Count)
                {
                    _activeIndex++;
                    return true;
                }
                return false;
            }

            public bool MovePrevious()
            {
                if (_activeIndex > 0)
                {
                    _activeIndex--;
                    return true;
                }
                return false;
            }
        }

        internal class TemplatePreset
        {
            public string Name { get; set; }
            public string Body { get; set; }
            public override string ToString() => Name;
        }

        internal class AutocompleteItem
        {
            public string MatchText { get; set; }
            public string InsertText { get; set; }
            public string DisplayText { get; set; }
            public List<SnippetPlaceholder> Placeholders { get; set; }
            public bool HideOnExactMatch { get; set; } = true;
            public bool AutoRetriggerAfterAccept { get; set; } = false;
            public string SortGroup { get; set; }
            public int? GroupSortOrder { get; set; }
            public override string ToString() => DisplayText;
        }

        private sealed class RunCache
        {
            private readonly StructureSet _ss;
            private readonly Dictionary<string, Structure> _structuresById = new Dictionary<string, Structure>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, StructureCode> StructureCodeCache = new Dictionary<string, StructureCode>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, Structure> TempResCopies = new Dictionary<string, Structure>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, SegmentVolume> WildcardVolumeCache = new Dictionary<string, SegmentVolume>(StringComparer.OrdinalIgnoreCase);
            public int NextTempIndex = 1;

            public RunCache(ScriptContext context)
            {
                _ss = context.StructureSet;
                if (_ss != null && _ss.Structures != null)
                {
                    foreach (Structure s in _ss.Structures)
                    {
                        if (s != null && !string.IsNullOrEmpty(s.Id))
                        {
                            _structuresById[s.Id] = s;
                        }
                    }
                }
            }

            public static string MakeResolutionKey(string id, bool highRes)
            {
                return (highRes ? "1|" : "0|") + id;
            }

            public Structure FindById(string id)
            {
                if (string.IsNullOrEmpty(id)) return null;
                return _structuresById.TryGetValue(id, out Structure s) ? s : null;
            }

            public bool HasId(string id)
            {
                return !string.IsNullOrEmpty(id) && _structuresById.ContainsKey(id);
            }

            public void RegisterStructure(Structure s)
            {
                if (s == null || string.IsNullOrEmpty(s.Id)) return;
                _structuresById[s.Id] = s;
                InvalidateWildcardCacheIfRelevant(s.Id, s.DicomType);
            }

            public void UnregisterStructure(Structure s)
            {
                if (s == null || string.IsNullOrEmpty(s.Id)) return;
                string id = s.Id;
                string dicomType = s.DicomType;
                _structuresById.Remove(id);
                RemoveCachedResolutionCopies(id);
                InvalidateWildcardCacheIfRelevant(id, dicomType);
            }

            public void InvalidateStructureVolume(Structure s)
            {
                if (s == null || string.IsNullOrEmpty(s.Id)) return;
                _structuresById[s.Id] = s;
                RemoveCachedResolutionCopies(s.Id);
                InvalidateWildcardCacheIfRelevant(s.Id, s.DicomType);
            }

            private void RemoveCachedResolutionCopies(string id)
            {
                string key0 = MakeResolutionKey(id, false);
                if (TempResCopies.TryGetValue(key0, out Structure tmp0))
                {
                    TempResCopies.Remove(key0);
                    try { _ss.RemoveStructure(tmp0); } catch { }
                }

                string key1 = MakeResolutionKey(id, true);
                if (TempResCopies.TryGetValue(key1, out Structure tmp1))
                {
                    TempResCopies.Remove(key1);
                    try { _ss.RemoveStructure(tmp1); } catch { }
                }
            }

            private void InvalidateWildcardCacheIfRelevant(string id, string dicomType)
            {
                if (WildcardVolumeCache.Count == 0) return;
                if (MatchesWildcardPrefix(id) || MatchesWildcardPrefix(dicomType) ||
                    string.Equals(dicomType, "IRRAD_VOLUME", StringComparison.OrdinalIgnoreCase))
                {
                    WildcardVolumeCache.Clear();
                }
            }

            private static bool MatchesWildcardPrefix(string value)
            {
                if (string.IsNullOrEmpty(value)) return false;
                return value.StartsWith("PTV", StringComparison.OrdinalIgnoreCase) ||
                       value.StartsWith("CTV", StringComparison.OrdinalIgnoreCase) ||
                       value.StartsWith("GTV", StringComparison.OrdinalIgnoreCase) ||
                       value.StartsWith("ITV", StringComparison.OrdinalIgnoreCase);
            }

            public void CleanupAllTempStructures()
            {
                foreach (Structure tmp in TempResCopies.Values)
                {
                    if (tmp == null) continue;
                    try { _ss.RemoveStructure(tmp); } catch { }
                }
                TempResCopies.Clear();
                WildcardVolumeCache.Clear();
            }
        }

        internal sealed class WireBlob2D
        {
            public int SliceZ;
            public List<int> Pixels;
            public int MinX, MaxX, MinY, MaxY;
            public bool IsInSeedZone;
        }

        private class TracedPolygon
        {
            public VVector[] Points;
            public bool IsHole;
        }

        private class GridEdge
        {
            public int X1, Y1, X2, Y2;
            public bool Used;
        }

        internal enum BinaryOp { Or, Sub, And }

        internal abstract class ExprNode { }

        internal class StructureNode : ExprNode
        {
            public string StructureId;
        }

        internal class WildcardNode : ExprNode
        {
            public string Prefix;
        }

        internal class BinaryNode : ExprNode
        {
            public ExprNode Left;
            public ExprNode Right;
            public BinaryOp Operator;
        }

        internal class MarginNode : ExprNode
        {
            public ExprNode Inner;
            public double MarginMm;
        }

        internal class AsymMarginNode : ExprNode
        {
            public ExprNode Inner;
            public StructureMarginGeometry Geometry;
            public double L, R, A, P, I, S;
        }

        internal class RingNode : ExprNode
        {
            public ExprNode Inner;
            public double InnerMm;
            public double OuterMm;
        }

        internal class IsodoseNode : ExprNode
        {
            public IsodoseLevelSpec Level;
        }
    }
}