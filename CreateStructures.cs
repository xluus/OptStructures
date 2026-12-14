using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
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
// ESAPI Structure Formula Generator (ARIA 18.1 / ESAPI 18.0)
// ==============================================================================
// <copyright file="CreateStructures.cs">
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
//   * If all input structures in a formula are PTVs (DicomType == "PTV" and
//     name starting with "PTV", case-insensitive), High_Resolution defaults to true.
//   * Random color palette:
//     Gray, Lime, Cyan, Magenta, Purple, Red, Gold, Yellow, Orange, DeepSkyBlue, Green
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
//   Ring / Shell:        NS_Ring = Ring(PTV, inner=0.5cm, outer=2cm)
//                        NS_Ring = Ring(PTV, 0.5cm, 2cm) & BODY
//   Wildcards (*):       PTV*, GTV*, CTV*, ITV*
//                        (Union of all non-empty structures with matching DicomType & name prefix)
//
// Formula Examples:
//   PTV5500_Liver = ((GTV5000_Liver + 0.5 cm) - (Bowel_PRV + Stomach_PRV)) - 1 cm [High_Resolution=true]
//   NS_Ring = Ring(PTV, 0.5cm, 2cm) & BODY [Code=Ring, Type=CONTROL, Color=Magenta]
//   optOAR = OAR - (PTV3000_Brainstem + 0.5cm) [Type=Avoidance]
//   BODY = BODY - NS_Wires [High_Resolution=false]
//
// Built-in Commands:
//   srs_wire
//     Creates NS_Wires [Type=CONTROL, Color=DeepSkyBlue, High_Resolution=true] (900-30000 HU, >=2 px,
//     inside skin ring BODY+5mm - BODY-3mm on Brain slices), Body_Identify = BODY + NS_Wires
//     [Type=Organ, Color=Brown, High_Resolution=true], and updates BODY = BODY - NS_Wires [High_Resolution=false].
//
//   autocrop(dose_gradient = 2)
//     dose_gradient levels: 0 = 4%, 1 = 6%, 2 = 8% (default: 2). Reads dose from PTVXXXX_Site or PTV_XXXX (DicomType == PTV),
//     unions same-dose PTVs, and crops each lower level from all higher levels:
//       margin = (HighDose - LowDose) / (HighDose * gradient)
//     Outputs [Type=CONTROL, High_Resolution=true, Color=random]:
//       zPTV<dose>_opt for each lower dose level (e.g., zPTV5660_opt, zPTV6000_opt; highest dose stays uncropped)
//
//   // HI(HS = 110%, CS = 95%)   (to be developed)
//
//   CI
//   CI(PTV3500_ENT, 3500cGy)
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
//   isodose(50%, 95%, 100%, 105%)
//   isodose(3200cGy)
//   isodose(25.45Gy) [Type=CONTROL, Color=Red, High_Resolution=false]
//   dose_100%abc = isodose
//   MyHotspot = isodose(105%) [Color=Red, High_Resolution=true]
//   Hotspot = isodose(105%) & PTV
//     Requires an open plan with calculated dose (context.PlanSetup with Dose != null).
//     Defaults to 100% when called with no arguments.
//     Accepts relative dose (%) via Eclipse native relative presentation (DoseValuePresentation.Relative)
//     or absolute dose (cGy / Gy) via DoseValuePresentation.Absolute.
//     Supports positional values, optional 'dose=' or 'level=' keys, multiple comma-separated levels,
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


[assembly: AssemblyTitle("CreateStructures")]
[assembly: AssemblyDescription("ESAPI Structure Formula Generator")]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyCompany("")]
[assembly: AssemblyProduct("CreateStructures")]
[assembly: AssemblyCopyright("Copyright © 2026 Xueyan Lu (MIT License)")]
[assembly: AssemblyVersion("1.2.*")]
[assembly: AssemblyInformationalVersion("1.2")]
[assembly: ESAPIScript(IsWriteable = true)]
[assembly: InternalsVisibleTo("CreateStructures.Tests")]

namespace VMS.TPS
{
    public class Script
    {
        private const int MaxStructureIdLength = 16;

        private const string CiHighDoseSpillBaseName = "NS_HDSpill";
        private const string CiColdspotBaseName = "NS_CS";

        // Random color palette
        private static readonly string[] RandomColorNames = new[]
        {
            "Gray", "Lime", "Cyan", "Magenta", "Purple",
            "Red", "Gold", "Yellow", "Orange", "DeepSkyBlue", "Green"
        };

        private static readonly Dictionary<string, Color> NamedColors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase)
        {
            { "Gray",        Colors.Gray },
            { "Grey",        Colors.Gray },
            { "Lime",        Colors.Lime },
            { "Cyan",        Colors.Cyan },
            { "Magenta",     Colors.Magenta },
            { "Purple",      Colors.Purple },
            { "Red",         Colors.Red },
            { "Gold",        Colors.Gold },
            { "Yellow",      Colors.Yellow },
            { "Orange",      Colors.Orange },
            { "DeepSkyBlue", Colors.DeepSkyBlue },
            { "Green",       Colors.Green },
            { "Brown",       Colors.Brown }
        };

        private readonly Random _rng = new Random();

        public void Execute(ScriptContext context)
        {
            if (context.Patient == null || context.StructureSet == null)
            {
                MessageBox.Show(
                    "Please open a patient with an active Structure Set before running this script.",
                    "Structure Formula Generator",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            // 1. Show minimal blank WPF popup (multi-line text box + autocomplete + Help/Run/Cancel)
            List<AutocompleteItem> autocompleteItems = BuildAutocompleteItems(context.StructureSet);
            string inputText = ShowFormulaInputWindow(autocompleteItems);
            if (inputText == null)
            {
                return; // User clicked Cancel or closed window
            }

            List<string> statements = ExtractStatements(inputText);
            if (statements.Count == 0)
            {
                MessageBox.Show(
                    "No executable formulas or commands were entered.",
                    "Structure Formula Generator",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            // 2. Enable modifications and execute statements top-to-bottom
            context.Patient.BeginModifications();

            ExecutionReport report = new ExecutionReport();

            foreach (string rawStatement in statements)
            {
                string stmt = rawStatement.Trim();
                if (string.IsNullOrEmpty(stmt)) continue;

                try
                {
                    if (IsSrsWireCommand(stmt))
                    {
                        ExecuteSrsWire(context, report);
                    }
                    else if (IsAutoCropCommand(stmt))
                    {
                        ExecuteAutoCrop(context, stmt, report);
                    }
                    else if (IsIsodoseCommand(stmt))
                    {
                        ExecuteIsodoseCommand(context, stmt, report);
                    }
                    else if (IsCiCommand(stmt))
                    {
                        ExecuteCiCommand(context, stmt, report);
                    }
                    else if (IsHiCommand(stmt))
                    {
                        report.Notices.Add($"'{stmt}': HI command is not yet implemented (planned for future development).");
                    }
                    else
                    {
                        ExecuteFormulaStatement(context, stmt, report);
                    }
                }
                catch (Exception ex)
                {
                    report.Failed.Add($"[{stmt}] -> {ex.Message}");
                }
            }

            // 3. Display summary window
            ShowSummaryWindow(report);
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

        private List<AutocompleteItem> BuildAutocompleteItems(StructureSet ss)
        {
            List<AutocompleteItem> items = new List<AutocompleteItem>();

            if (ss != null && ss.Structures != null)
            {
                foreach (Structure s in ss.Structures
                    .Where(st => st != null && !string.IsNullOrWhiteSpace(st.Id) && !st.Id.StartsWith("_TMP_", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(st => st.Id, StringComparer.OrdinalIgnoreCase))
                {
                    bool needsQuotes = s.Id.Any(char.IsWhiteSpace) || char.IsDigit(s.Id[0]) || s.Id[0] == '.';
                    string insertText = needsQuotes ? $"\"{s.Id}\"" : s.Id;
                    string displayText = s.IsEmpty ? $"{s.Id}  (empty)" : s.Id;
                    items.Add(new AutocompleteItem
                    {
                        MatchText = s.Id,
                        InsertText = insertText,
                        DisplayText = displayText
                    });
                }
            }

            AddBuiltInAutocompleteItems(items);
            return items;
        }

        internal static void AddBuiltInAutocompleteItems(List<AutocompleteItem> items)
        {
            items.Add(new AutocompleteItem { MatchText = "Margin",     InsertText = "Margin(",     DisplayText = "Margin(...)  [fn]" });
            items.Add(new AutocompleteItem { MatchText = "AsymMargin", InsertText = "AsymMargin(", DisplayText = "AsymMargin(...)  [fn]" });
            items.Add(new AutocompleteItem { MatchText = "Ring",       InsertText = "Ring(",       DisplayText = "Ring(...)  [fn]" });
            items.Add(new AutocompleteItem { MatchText = "isodose",    InsertText = "isodose",     DisplayText = "isodose  [cmd]" });
            items.Add(new AutocompleteItem { MatchText = "autocrop",   InsertText = "autocrop",    DisplayText = "autocrop  [cmd]" });
            items.Add(new AutocompleteItem { MatchText = "CI",         InsertText = "CI",          DisplayText = "CI  [cmd]" });
            items.Add(new AutocompleteItem { MatchText = "srs_wire",   InsertText = "srs_wire",    DisplayText = "srs_wire  [cmd]" });
            items.Add(new AutocompleteItem { MatchText = "PTV*",       InsertText = "PTV*",        DisplayText = "PTV*  [wildcard]" });
            items.Add(new AutocompleteItem { MatchText = "CTV*",       InsertText = "CTV*",        DisplayText = "CTV*  [wildcard]" });
            items.Add(new AutocompleteItem { MatchText = "GTV*",       InsertText = "GTV*",        DisplayText = "GTV*  [wildcard]" });
            items.Add(new AutocompleteItem { MatchText = "ITV*",       InsertText = "ITV*",        DisplayText = "ITV*  [wildcard]" });
        }

        internal static bool TryGetAutocompleteToken(string text, int caretIndex, out int tokenStart, out string prefix, out bool startsWithQuote)
        {
            tokenStart = caretIndex;
            prefix = string.Empty;
            startsWithQuote = false;

            if (string.IsNullOrEmpty(text) || caretIndex <= 0 || caretIndex > text.Length)
                return false;

            int lineStart = text.LastIndexOf('\n', caretIndex - 1) + 1;

            // Suppress autocomplete if caret is inside a comment (# or //) on the current line
            bool inQuotes = false;
            int lastOpenQuote = -1;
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
                }
            }

            if (inQuotes && lastOpenQuote >= lineStart)
            {
                startsWithQuote = true;
                tokenStart = lastOpenQuote;
                prefix = text.Substring(lastOpenQuote + 1, caretIndex - lastOpenQuote - 1);
                return prefix.Length >= 1;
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
            if (tokenStart >= caretIndex) return false;

            prefix = text.Substring(tokenStart, caretIndex - tokenStart);
            return prefix.Length > 0;
        }

        internal static List<AutocompleteItem> FilterAutocompleteItems(List<AutocompleteItem> allItems, string prefix, string rawToken, bool startsWithQuote = false)
        {
            if (allItems == null || string.IsNullOrEmpty(prefix))
                return new List<AutocompleteItem>();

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

            prefixMatches.Sort((a, b) => string.Compare(a.MatchText, b.MatchText, StringComparison.OrdinalIgnoreCase));
            containsMatches.Sort((a, b) => string.Compare(a.MatchText, b.MatchText, StringComparison.OrdinalIgnoreCase));

            List<AutocompleteItem> combined = new List<AutocompleteItem>(prefixMatches.Count + containsMatches.Count);
            combined.AddRange(prefixMatches);
            combined.AddRange(containsMatches);

            // If the user already typed the only exact match, hide the popup so Enter inserts a newline naturally
            if (combined.Count == 1 &&
                (combined[0].InsertText.Equals(rawToken, StringComparison.OrdinalIgnoreCase) ||
                 combined[0].MatchText.Equals(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                return new List<AutocompleteItem>();
            }

            return combined;
        }

        private string ShowFormulaInputWindow(List<AutocompleteItem> autocompleteItems)
        {
            Window win = new Window
            {
                Title = "ESAPI Structure Formula Generator (ARIA 18.1)",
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

            TextBox tb = CreateStyledTextBox(string.Empty, fontSize: 13, readOnly: false, padding: 6);
            Grid.SetRow(tb, 0);
            grid.Children.Add(tb);

            // IntelliSense-style autocomplete popup anchored to the caret
            ListBox acList = new ListBox
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12.5,
                Background = Brushes.White,
                Foreground = Brushes.Black,
                BorderThickness = new Thickness(0),
                MinWidth = 220,
                MaxWidth = 380,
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
            int activeTokenStart = 0;

            Action hideAutocomplete = () => { acPopup.IsOpen = false; };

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
                string currentText = tb.Text ?? string.Empty;

                suppressAutocomplete = true;
                try
                {
                    string before = currentText.Substring(0, start);
                    string after = currentText.Substring(caret);
                    tb.Text = before + chosen.InsertText + after;
                    tb.CaretIndex = start + chosen.InsertText.Length;
                    acPopup.IsOpen = false;
                }
                finally
                {
                    suppressAutocomplete = false;
                }
            };

            Action updateAutocomplete = () =>
            {
                if (suppressAutocomplete || autocompleteItems == null || autocompleteItems.Count == 0)
                {
                    hideAutocomplete();
                    return;
                }

                int caret = tb.CaretIndex;
                string text = tb.Text ?? string.Empty;
                if (!TryGetAutocompleteToken(text, caret, out int tokenStart, out string prefix, out bool startsWithQuote))
                {
                    hideAutocomplete();
                    return;
                }

                string rawToken = text.Substring(tokenStart, caret - tokenStart);
                List<AutocompleteItem> matches = FilterAutocompleteItems(autocompleteItems, prefix, rawToken, startsWithQuote);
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

            tb.TextChanged += (s, e) => updateAutocomplete();

            tb.PreviewKeyDown += (s, e) =>
            {
                if (!acPopup.IsOpen) return;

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

            Button btnHelp = CreateStyledButton("Help", 80, 30);
            btnHelp.HorizontalAlignment = HorizontalAlignment.Left;
            Grid.SetColumn(btnHelp, 0);
            bottomBar.Children.Add(btnHelp);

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
            win.Loaded += (s, e) => { win.Activate(); tb.Focus(); };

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
  Ring:        NS_Ring = Ring(PTV, 0.5cm, 2cm) & BODY
  Wildcards:   PTV_All = PTV*     (also GTV*, CTV*, ITV*)

Options (defaults: Code=Control Region, Type=CONTROL, Color=random):
  NS_Ring = Ring(PTV, 0.5cm, 2cm) [Code=Ring, Type=CONTROL, Color=Magenta, High_Resolution=false]
  optOAR = OAR - (PTV + 5mm) [Type=Avoidance]

Built-in Commands:
  isodose       Convert plan isodose to structure (default: 100%)
                isodose
                isodose(105%)
                isodose(50%, 95%, 100%, 105%)
                D3200cGy = isodose(3200cGy)
                isodose(25.45Gy) [Color=Red, High_Resolution=true]
                Hotspot = isodose(105%) & PTV

  CI            Conformal index structures (DXXXXcGyn, NS_HDSpilln, NS_CSn)
                CI
                CI(PTV3500_ENT, 3500cGy)

  autocrop      Crop lower-dose PTVs from higher-dose PTVs (0=4%, 1=6%, 2=8% default)
                autocrop
                autocrop(dose_gradient = 1)

  srs_wire      Extract Brain skin wires (NS_Wires, Body_Identify, update BODY)
                srs_wire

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
                Title = "Structure Generation Summary",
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
        private void ExecuteFormulaStatement(ScriptContext context, string stmt, ExecutionReport report)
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
                ExecuteIsodoseCommand(context, stmt, report, explicitTargetId: targetId, explicitCommandBody: exprText, explicitOptions: options);
                return;
            }

            List<Token> tokens = Tokenize(exprText);
            ExprParser parser = new ExprParser(tokens);
            ExprNode ast = parser.ParseExpression();

            List<Structure> referencedInputs = new List<Structure>();
            bool hasIsodoseInput = false;
            CollectReferencedStructures(ast, ss, referencedInputs, ref hasIsodoseInput);

            if (referencedInputs.Count == 0 && !hasIsodoseInput)
                throw new InvalidOperationException($"No valid input structures found for '{targetId}'.");

            if (hasIsodoseInput && (context.PlanSetup == null || context.PlanSetup.Dose == null))
                throw new InvalidOperationException($"Formula for '{targetId}' uses isodose, which requires an open plan with a calculated dose.");

            Structure existing = FindStructureById(ss, targetId);

            // Default High_Resolution: true if all input structures are PTVs (and no isodose operand); otherwise false.
            // Both High_Resolution=true (temp upsample) and High_Resolution=false (temp standard-res copy)
            // keep all input structures' original resolutions unchanged.
            bool allInputsArePtv = !hasIsodoseInput && referencedInputs.All(IsPtvStructure);
            bool targetHighRes = options.HighResolution.HasValue ? options.HighResolution.Value : allInputsArePtv;

            Dictionary<Structure, Structure> tempResCopies = new Dictionary<Structure, Structure>();
            List<Structure> tempExtraStructures = new List<Structure>();
            Structure selfOverwriteSnapshot = null;

            try
            {
                SegmentVolume resultVolume = EvaluateAst(ast, context, ss, targetHighRes, tempResCopies, tempExtraStructures);

                if (existing != null && referencedInputs.Contains(existing))
                {
                    string desiredType = options.TypeExplicit ? options.DicomType : "CONTROL";
                    bool willDeleteExisting =
                        (existing.IsHighResolution && !targetHighRes) ||
                        (options.TypeExplicit && !existing.DicomType.Equals(desiredType, StringComparison.OrdinalIgnoreCase));

                    if (willDeleteExisting)
                    {
                        selfOverwriteSnapshot = CreateTempStructure(ss, targetHighRes);
                        selfOverwriteSnapshot.SegmentVolume = resultVolume;
                        resultVolume = selfOverwriteSnapshot.SegmentVolume;
                    }
                }

                Structure target = PrepareTargetStructure(context, targetId, options, targetHighRes, out string prepError);
                if (target == null)
                {
                    report.Failed.Add($"'{targetId}': {prepError}");
                    return;
                }

                target.SegmentVolume = resultVolume;

                string colorLabel = options.ColorExplicit ? options.ColorName : $"{options.AssignedColorName} (random)";
                string emptyNote = target.IsEmpty ? " [Warning: resulting volume is empty]" : $" ({target.Volume:F2} cc)";
                report.Created.Add($"'{target.Id}' [Type={target.DicomType}, HighRes={target.IsHighResolution}, Color={colorLabel}]{emptyNote}");
            }
            finally
            {
                SafeRemoveStructure(ss, selfOverwriteSnapshot);
                CleanupTempStructures(ss, tempResCopies.Values);
                CleanupTempStructures(ss, tempExtraStructures);
            }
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

        private Color PickRandomColor(out string chosenName)
        {
            chosenName = RandomColorNames[_rng.Next(RandomColorNames.Length)];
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
        private void ExecuteIsodoseCommand(
            ScriptContext context,
            string stmt,
            ExecutionReport report,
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

            Match cmdMatch = Regex.Match(commandBody, @"^isodose(?:\s*\((.*)\))?$", RegexOptions.IgnoreCase);
            if (!cmdMatch.Success)
            {
                report.Failed.Add($"[{stmt}] -> Error: Invalid isodose syntax. Examples: isodose, isodose(100%), isodose(3200cGy), isodose(50%, 95%, 100%).");
                return;
            }

            List<IsodoseLevelSpec> levels = new List<IsodoseLevelSpec>();
            if (cmdMatch.Groups[1].Success)
            {
                string inner = cmdMatch.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(inner))
                {
                    List<string> rawArgs = SplitOutsideQuotesAndBrackets(inner, ',')
                        .Select(a => a.Trim())
                        .Where(a => !string.IsNullOrEmpty(a))
                        .ToList();

                    foreach (string rawArg in rawArgs)
                    {
                        string valText = rawArg;
                        int eq = rawArg.IndexOf('=');
                        if (eq > 0)
                        {
                            string key = rawArg.Substring(0, eq).Trim();
                            if (!key.Equals("dose", StringComparison.OrdinalIgnoreCase) &&
                                !key.Equals("level", StringComparison.OrdinalIgnoreCase))
                            {
                                report.Failed.Add($"[{stmt}] -> Error: Unknown parameter '{key}'. Supported parameters: dose, level (or pass dose values directly, e.g., isodose(100%, 30Gy)).");
                                return;
                            }
                            valText = rawArg.Substring(eq + 1).Trim();
                        }

                        if (!TryParseIsodoseLevel(Unquote(valText), out IsodoseLevelSpec parsed, out string parseError))
                        {
                            report.Failed.Add($"[{stmt}] -> Error: {parseError}");
                            return;
                        }

                        levels.Add(parsed);
                    }
                }
            }

            // Default when called as 'isodose' or 'isodose()'
            if (levels.Count == 0)
            {
                levels.Add(new IsodoseLevelSpec
                {
                    Value = 100.0,
                    Unit = DoseValue.DoseUnit.Percent,
                    DisplayLabel = "100%",
                    BaseStructureId = "D100%"
                });
            }

            if (!string.IsNullOrWhiteSpace(explicitTargetId) && levels.Count > 1)
            {
                report.Failed.Add($"[{stmt}] -> Error: Cannot assign multiple isodose levels to a single structure '{explicitTargetId}'. Specify a single dose level or omit '{explicitTargetId} ='.");
                return;
            }

            StructureSet ss = context.StructureSet;
            bool targetHighRes = options.HighResolution.HasValue && options.HighResolution.Value;
            DoseValuePresentation originalPresentation = plan.DoseValuePresentation;

            try
            {
                foreach (IsodoseLevelSpec level in levels)
                {
                    string targetId = !string.IsNullOrWhiteSpace(explicitTargetId)
                        ? explicitTargetId
                        : ResolveNextIsodoseStructureId(ss, level.BaseStructureId);

                    if (targetId == null)
                    {
                        report.Failed.Add($"[{stmt}] -> Error: Unable to find an available structure ID for base '{level.BaseStructureId}'.");
                        continue;
                    }

                    Structure existingBefore = FindStructureById(ss, targetId);

                    // Always create standard-resolution first for ConvertDoseLevelToStructure, then upsample if requested
                    Structure doseStruct = PrepareTargetStructure(context, targetId, options, targetHighRes: false, out string prepError);
                    if (doseStruct == null)
                    {
                        report.Failed.Add($"[{stmt}] -> Error creating '{targetId}': {prepError}");
                        continue;
                    }

                    bool createdNew = (existingBefore == null || !ReferenceEquals(doseStruct, existingBefore));

                    try
                    {
                        if (!doseStruct.IsEmpty)
                        {
                            doseStruct.SegmentVolume = doseStruct.SegmentVolume.Sub(doseStruct.SegmentVolume);
                        }

                        ConvertDoseLevelIntoStructure(plan, doseStruct, level);

                        if (targetHighRes && !doseStruct.IsHighResolution)
                        {
                            if (doseStruct.CanConvertToHighResolution())
                            {
                                doseStruct.ConvertToHighResolution();
                            }
                            else if (!(ss.Image != null && ss.Image.XSize <= 256 && ss.Image.YSize <= 256))
                            {
                                if (createdNew) SafeRemoveStructure(ss, doseStruct);
                                report.Failed.Add($"[{stmt}] -> Error: Structure '{targetId}' could not be converted to high-resolution.");
                                continue;
                            }
                        }

                        string colorLabel = options.ColorExplicit ? options.ColorName : $"{options.AssignedColorName} (random)";
                        string emptyNote = doseStruct.IsEmpty ? " [Warning: isodose volume is empty]" : $" ({doseStruct.Volume:F2} cc)";
                        report.Created.Add($"'{doseStruct.Id}' ({level.DisplayLabel} isodose from plan '{plan.Id}') [Type={doseStruct.DicomType}, HighRes={doseStruct.IsHighResolution}, Color={colorLabel}]{emptyNote}");
                    }
                    catch (Exception ex)
                    {
                        if (createdNew) SafeRemoveStructure(ss, doseStruct);
                        report.Failed.Add($"[{stmt}] -> Error converting {level.DisplayLabel} isodose to '{targetId}': {ex.Message}");
                    }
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

        private string ResolveNextIsodoseStructureId(StructureSet ss, string baseName)
        {
            string baseCandidate = baseName.Length > MaxStructureIdLength
                ? baseName.Substring(0, MaxStructureIdLength)
                : baseName;

            if (FindStructureById(ss, baseCandidate) == null)
                return baseCandidate;

            for (int n = 1; n <= 999; n++)
            {
                string indexed = BuildIndexedStructureId(baseName, n);
                if (FindStructureById(ss, indexed) == null)
                    return indexed;
            }

            return null;
        }

        // =========================================================================
        // 4b. Built-in Command: CI(PTV, Dose)
        // =========================================================================
        private void ExecuteCiCommand(ScriptContext context, string stmt, ExecutionReport report)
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
                // Exact name match (case-sensitive)
                ptv = ss.Structures.FirstOrDefault(s => string.Equals(s.Id, ptvArg, StringComparison.Ordinal));
                if (ptv == null)
                {
                    Structure ciMatch = FindStructureById(ss, ptvArg);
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

                bool anyExists = FindStructureById(ss, doseStructId) != null ||
                                 FindStructureById(ss, highSpillId) != null ||
                                 FindStructureById(ss, coldspotId) != null;

                if (!anyExists) break;
                n++;

                if (n > 999)
                {
                    report.Failed.Add($"[{stmt}] -> Error: Unable to find an available synchronized index n for CI structures.");
                    return;
                }
            }

            // 6. Create DXXXXcGyn from plan isodose level
            if (!ss.CanAddStructure("CONTROL", doseStructId))
            {
                report.Failed.Add($"[{stmt}] -> Error: Cannot add structure '{doseStructId}'.");
                return;
            }

            Structure doseStruct = ss.AddStructure("CONTROL", doseStructId);
            doseStruct.Color = PickRandomColor(out string doseColorName);

            DoseValuePresentation originalPresentation = plan.DoseValuePresentation;
            try
            {
                plan.DoseValuePresentation = DoseValuePresentation.Absolute;
                DoseValue.DoseUnit doseUnit = plan.Dose.DoseMax3D.Unit;
                DoseValue targetDoseValue = (doseUnit == DoseValue.DoseUnit.Gy)
                    ? new DoseValue(doseCgy / 100.0, DoseValue.DoseUnit.Gy)
                    : new DoseValue(doseCgy, DoseValue.DoseUnit.cGy);

                doseStruct.ConvertDoseLevelToStructure(plan.Dose, targetDoseValue);
            }
            catch (Exception ex)
            {
                SafeRemoveStructure(ss, doseStruct);
                report.Failed.Add($"[{stmt}] -> Error converting {doseLabel} cGy isodose to '{doseStructId}': {ex.Message}");
                return;
            }
            finally
            {
                try { plan.DoseValuePresentation = originalPresentation; } catch { }
            }

            string doseEmptyNote = doseStruct.IsEmpty ? " [Warning: isodose volume is empty]" : $" ({doseStruct.Volume:F2} cc)";
            report.Created.Add($"'{doseStruct.Id}' ({doseLabel} cGy isodose from plan '{plan.Id}') [Type=CONTROL, HighRes={doseStruct.IsHighResolution}, Color={doseColorName} (random)]{doseEmptyNote}");

            // 7. Create NS_HDSpilln = DXXXXcGyn - PTV [High_Resolution = true]
            //    and    NS_CSn      = PTV - DXXXXcGyn [High_Resolution = true]
            Dictionary<Structure, Structure> tempResCopies = new Dictionary<Structure, Structure>();
            try
            {
                SegmentVolume doseVolHiRes = GetSegmentVolumeAtResolution(ss, doseStruct, requireHighRes: true, tempResCopies);
                SegmentVolume ptvVolHiRes = GetSegmentVolumeAtResolution(ss, ptv, requireHighRes: true, tempResCopies);

                // NS_HDSpilln
                if (!ss.CanAddStructure("CONTROL", highSpillId))
                {
                    report.Failed.Add($"[{stmt}] -> Error: Cannot add structure '{highSpillId}'.");
                }
                else
                {
                    Structure highSpill = ss.AddStructure("CONTROL", highSpillId);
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
            finally
            {
                CleanupTempStructures(ss, tempResCopies.Values);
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
        private void ExecuteSrsWire(ScriptContext context, ExecutionReport report)
        {
            StructureSet ss = context.StructureSet;
            Image image = ss.Image;
            if (image == null)
            {
                report.Failed.Add("[srs_wire] -> No CT Image associated with the active Structure Set.");
                return;
            }

            // Locate BODY: name == "BODY" and DicomType == EXTERNAL (or BODY)
            Structure body = ss.Structures.FirstOrDefault(s =>
                s.Id.Equals("BODY", StringComparison.OrdinalIgnoreCase) &&
                (s.DicomType.Equals("EXTERNAL", StringComparison.OrdinalIgnoreCase) ||
                 s.DicomType.Equals("BODY", StringComparison.OrdinalIgnoreCase)) &&
                s.HasSegment && !s.IsEmpty);

            if (body == null)
            {
                report.Failed.Add("[srs_wire] -> Required non-empty structure 'BODY' (DicomType EXTERNAL/BODY) was not found.");
                return;
            }

            // Locate Brain: exact ID "Brain" (case-insensitive)
            Structure brain = ss.Structures.FirstOrDefault(s =>
                s.Id.Equals("Brain", StringComparison.OrdinalIgnoreCase) &&
                s.HasSegment && !s.IsEmpty);

            if (brain == null)
            {
                report.Failed.Add("[srs_wire] -> Required non-empty structure 'Brain' (exact ID, case-insensitive) was not found.");
                return;
            }

            // Determine S/I slice indices where Brain has contours
            List<int> brainSlices = new List<int>();
            for (int z = 0; z < image.ZSize; z++)
            {
                VVector[][] brainContours = brain.GetContoursOnImagePlane(z);
                if (brainContours != null && brainContours.Length > 0)
                {
                    brainSlices.Add(z);
                }
            }

            if (brainSlices.Count == 0)
            {
                report.Failed.Add("[srs_wire] -> Structure 'Brain' has no contours on any image slice.");
                return;
            }

            // Build skin surface shell Ring(BODY, -0.3cm, 0.5cm) = BODY.Margin(+5mm) - BODY.Margin(-3mm)
            Structure tempSkinRing = CreateTempStructure(ss, body.IsHighResolution);
            Dictionary<int, List<TracedPolygon>> wirePolygonsBySlice = new Dictionary<int, List<TracedPolygon>>();

            try
            {
                tempSkinRing.SegmentVolume = body.Margin(5.0).Sub(body.Margin(-3.0));

                ImageGeometry geom = new ImageGeometry(image);
                int xSize = image.XSize;
                int ySize = image.YSize;
                int[,] voxelBuffer = new int[xSize, ySize];
                bool[,] mask = new bool[xSize, ySize];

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

                foreach (int z in brainSlices)
                {
                    VVector[][] ringContours = tempSkinRing.GetContoursOnImagePlane(z);
                    if (ringContours == null || ringContours.Length == 0) continue;

                    List<Point[]> pixelPolys = new List<Point[]>();
                    List<Rect> polyBounds = new List<Rect>();
                    double minPx = double.MaxValue, maxPx = double.MinValue;
                    double minPy = double.MaxValue, maxPy = double.MinValue;

                    foreach (VVector[] contour in ringContours)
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
                        pixelPolys.Add(pts);
                        polyBounds.Add(new Rect(pMinX, pMinY, Math.Max(0, pMaxX - pMinX), Math.Max(0, pMaxY - pMinY)));
                    }

                    if (pixelPolys.Count == 0) continue;

                    int xMin = Math.Max(0, (int)Math.Floor(minPx) - 1);
                    int xMax = Math.Min(xSize - 1, (int)Math.Ceiling(maxPx) + 1);
                    int yMin = Math.Max(0, (int)Math.Floor(minPy) - 1);
                    int yMax = Math.Min(ySize - 1, (int)Math.Ceiling(maxPy) + 1);

                    image.GetVoxels(z, voxelBuffer);

                    bool anyHit = false;
                    for (int x = xMin; x <= xMax; x++)
                    {
                        for (int y = yMin; y <= yMax; y++)
                        {
                            mask[x, y] = false;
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

                            if (inHuRange && IsPointInsidePolygonsEvenOdd(x, y, pixelPolys, polyBounds))
                            {
                                mask[x, y] = true;
                                anyHit = true;
                            }
                        }
                    }

                    if (!anyHit) continue;

                    // Filter isolated 1-pixel noise speckles (require >= 2 connected pixels)
                    bool[,] filteredMask = FilterSmallComponents(mask, xMin, xMax, yMin, yMax, minPixels: 2, out bool hasFiltered);
                    if (!hasFiltered) continue;

                    List<TracedPolygon> slicePolys = TraceMaskPolygons(geom, filteredMask, xMin, xMax, yMin, yMax, z);
                    if (slicePolys.Count > 0)
                    {
                        wirePolygonsBySlice[z] = slicePolys;
                    }
                }
            }
            finally
            {
                SafeRemoveStructure(ss, tempSkinRing);
            }

            // 1. Create / Replace NS_Wires [Type=CONTROL, Color=DeepSkyBlue, High_Resolution=true]
            StructureOptions wireOpts = new StructureOptions
            {
                DicomType = "CONTROL",
                TypeExplicit = true,
                Color = Colors.DeepSkyBlue,
                ColorName = "DeepSkyBlue",
                ColorExplicit = true,
                HighResolution = true
            };

            Structure nsWires = PrepareTargetStructure(context, "NS_Wires", wireOpts, targetHighRes: true, out string wireErr);
            if (nsWires == null)
            {
                report.Failed.Add($"[srs_wire] 'NS_Wires': {wireErr}");
                return;
            }

            if (!nsWires.IsEmpty)
            {
                nsWires.SegmentVolume = nsWires.SegmentVolume.Sub(nsWires.SegmentVolume);
            }

            ApplyTracedPolygons(nsWires, wirePolygonsBySlice);

            string wireEmptyNote = nsWires.IsEmpty
                ? " [Warning: no wire voxels (900-30000 HU) found inside Brain skin ring]"
                : $" ({nsWires.Volume:F3} cc across {wirePolygonsBySlice.Count} slice(s))";
            report.Created.Add($"'NS_Wires' [Type={nsWires.DicomType}, HighRes={nsWires.IsHighResolution}, Color=DeepSkyBlue]{wireEmptyNote}");

            if (!nsWires.IsHighResolution)
            {
                if (nsWires.CanConvertToHighResolution())
                {
                    nsWires.ConvertToHighResolution();
                }
                else if (!(image.XSize <= 256 && image.YSize <= 256))
                {
                    report.Failed.Add("[srs_wire] Existing 'NS_Wires' could not be converted to high-resolution.");
                    return;
                }
            }

            // 2. Create / Replace Body_Identify = BODY + NS_Wires [Type=Organ, Color=Brown, High_Resolution=true]
            StructureOptions bodyIdOpts = new StructureOptions
            {
                DicomType = "ORGAN",
                TypeExplicit = true,
                Color = Colors.Brown,
                ColorName = "Brown",
                ColorExplicit = true,
                HighResolution = true
            };

            Structure bodyIdentify = PrepareTargetStructure(context, "Body_Identify", bodyIdOpts, targetHighRes: true, out string bodyIdErr);
            if (bodyIdentify == null)
            {
                report.Failed.Add($"[srs_wire] 'Body_Identify': {bodyIdErr}");
            }
            else
            {
                Structure tempBody = null;
                try
                {
                    SegmentVolume bodyVol;
                    if (nsWires.IsHighResolution)
                    {
                        if (!body.IsHighResolution)
                        {
                            tempBody = CreateTempStructure(ss, requireHighRes: false);
                            tempBody.SegmentVolume = body.SegmentVolume;
                            if (tempBody.CanConvertToHighResolution())
                                tempBody.ConvertToHighResolution();
                            bodyVol = tempBody.SegmentVolume;
                        }
                        else
                        {
                            bodyVol = body.SegmentVolume;
                        }

                        if (!bodyIdentify.IsHighResolution && bodyIdentify.CanConvertToHighResolution())
                        {
                            bodyIdentify.ConvertToHighResolution();
                        }
                    }
                    else
                    {
                        if (body.IsHighResolution)
                        {
                            tempBody = CreateTempStructure(ss, requireHighRes: false);
                            CopyContoursBetweenStructures(image, body, tempBody);
                            bodyVol = tempBody.SegmentVolume;
                        }
                        else
                        {
                            bodyVol = body.SegmentVolume;
                        }
                    }

                    bodyIdentify.SegmentVolume = bodyVol.Or(nsWires.SegmentVolume);
                }
                finally
                {
                    SafeRemoveStructure(ss, tempBody);
                }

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
                Structure tempWireStd = CreateTempStructure(ss, requireHighRes: false);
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

            report.Created.Add($"'BODY' updated (BODY = BODY - NS_Wires) [HighRes={body.IsHighResolution}] ({body.Volume:F2} cc)");
        }

        // =========================================================================
        // 6. Built-in Command: autocrop(dose_gradient = 2)   [0 = 4%, 1 = 6%, 2 = 8%]
        // =========================================================================
        private void ExecuteAutoCrop(ScriptContext context, string stmt, ExecutionReport report)
        {
            StructureSet ss = context.StructureSet;

            int gradientLevel = 2;
            Match argMatch = Regex.Match(stmt, @"^autocrop\s*\((.*)\)$", RegexOptions.IgnoreCase);
            if (argMatch.Success)
            {
                string inner = argMatch.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(inner))
                {
                    Match gMatch = Regex.Match(inner, @"^(?:dose_gradient\s*=\s*)?([+-]?\d+)$", RegexOptions.IgnoreCase);
                    if (!gMatch.Success || !int.TryParse(gMatch.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out gradientLevel))
                    {
                        report.Failed.Add($"[{stmt}] -> Invalid dose_gradient parameter. Expected 0 (4%), 1 (6%), or 2 (8%). Example: autocrop(dose_gradient = 2)");
                        return;
                    }
                }
            }

            double gradientPercent;
            switch (gradientLevel)
            {
                case 0:
                    gradientPercent = 4.0;
                    break;
                case 1:
                    gradientPercent = 6.0;
                    break;
                case 2:
                    gradientPercent = 8.0;
                    break;
                default:
                    report.Failed.Add($"[{stmt}] -> Error: dose_gradient ({gradientLevel}) must be 0 (4%), 1 (6%), or 2 (8%).");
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

            Dictionary<Structure, Structure> tempResCopies = new Dictionary<Structure, Structure>();
            Dictionary<int, SegmentVolume> levelVolumes = new Dictionary<int, SegmentVolume>();

            try
            {
                foreach (int dose in sortedDoses)
                {
                    SegmentVolume unionVol = null;
                    foreach (Structure ptv in doseGroups[dose])
                    {
                        SegmentVolume v = GetSegmentVolumeAtResolution(ss, ptv, requireHighRes: true, tempResCopies);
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

                    Structure target = PrepareTargetStructure(context, optName, opts, targetHighRes: true, out string prepError);
                    if (target == null)
                    {
                        report.Failed.Add($"[autocrop] '{optName}': {prepError}");
                        continue;
                    }

                    target.SegmentVolume = cropped;

                    string emptyNote = target.IsEmpty ? " [Warning: resulting volume is empty]" : $" ({target.Volume:F2} cc)";
                    report.Created.Add(
                        $"'{target.Id}' (base {lowDose} cGy cropped from {string.Join(", ", cropDetails)} @ {gradientPercent:0.##}%/mm (level {gradientLevel})) " +
                        $"[Type={target.DicomType}, HighRes={target.IsHighResolution}, Color={opts.AssignedColorName} (random)]{emptyNote}");
                }
            }
            finally
            {
                CleanupTempStructures(ss, tempResCopies.Values);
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
            out string error)
        {
            error = string.Empty;
            StructureSet ss = context.StructureSet;
            string desiredType = options.TypeExplicit ? options.DicomType : "CONTROL";
            string desiredCodeName = options.CodeExplicit ? options.Code : (desiredType == "CONTROL" ? "Control Region" : null);

            Structure existing = FindStructureById(ss, targetId);
            Structure target = null;

            if (existing != null)
            {
                if (!existing.CanEditSegmentVolume(out string editErr))
                {
                    error = $"Existing structure cannot be edited ({editErr}).";
                    return null;
                }

                bool needDowngrade = existing.IsHighResolution && !targetHighRes;
                bool typeMismatch = options.TypeExplicit && !existing.DicomType.Equals(desiredType, StringComparison.OrdinalIgnoreCase);

                if (needDowngrade || typeMismatch)
                {
                    try
                    {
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
                    ? FindStructureCode(context.StructureCodes, desiredCodeName)
                    : null;

                if (matchedCode != null && !options.TypeExplicit)
                {
                    try
                    {
                        Structure created = ss.AddStructure(matchedCode.ToStructureCodeInfo());
                        if (!created.Id.Equals(targetId, StringComparison.OrdinalIgnoreCase))
                        {
                            StringBuilder idErr = new StringBuilder();
                            if (FindStructureById(ss, targetId) == null && TypeBasedIdValidator.IsValidId(targetId, created, idErr))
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

                    if (matchedCode != null)
                    {
                        try { target.StructureCode = matchedCode; } catch { }
                    }
                }
            }
            else if (options.CodeExplicit)
            {
                StructureCode matchedCode = FindStructureCode(context.StructureCodes, options.Code);
                if (matchedCode != null)
                {
                    try { target.StructureCode = matchedCode; } catch { }
                }
            }

            if (targetHighRes && !target.IsHighResolution)
            {
                if (target.CanConvertToHighResolution())
                {
                    target.ConvertToHighResolution();
                }
                else if (!(ss.Image != null && ss.Image.XSize <= 256 && ss.Image.YSize <= 256))
                {
                    if (createdNew) SafeRemoveStructure(ss, target);
                    error = $"Structure '{target.Id}' could not be converted to high-resolution.";
                    return null;
                }
            }

            if (options.ColorExplicit)
            {
                target.Color = options.Color;
                options.AssignedColorName = options.ColorName;
            }
            else
            {
                target.Color = PickRandomColor(out string randName);
                options.AssignedColorName = randName;
            }

            return target;
        }

        private StructureCode FindStructureCode(ActiveStructureCodeDictionaries dictionaries, string codeName)
        {
            if (dictionaries == null || string.IsNullOrWhiteSpace(codeName)) return null;

            StructureCodeDictionary[] allDicts = new[]
            {
                dictionaries.VmsStructCode,
                dictionaries.Srt,
                dictionaries.RadLex,
                dictionaries.Fma
            };

            foreach (StructureCodeDictionary dict in allDicts)
            {
                if (dict == null) continue;
                StructureCode match = dict.Values.FirstOrDefault(sc =>
                    string.Equals(sc.DisplayName, codeName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(sc.CodeMeaning, codeName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(sc.Code, codeName, StringComparison.OrdinalIgnoreCase));

                if (match != null) return match;
            }

            return null;
        }

        private Structure FindStructureById(StructureSet ss, string id)
        {
            return ss.Structures.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        }

        private Structure CreateTempStructure(StructureSet ss, bool requireHighRes)
        {
            for (int i = 1; i <= 999; i++)
            {
                string tmpId = $"_TMP_{i}";
                if (ss.CanAddStructure("CONTROL", tmpId))
                {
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
            Dictionary<Structure, Structure> tempCache)
        {
            // Already matches requested resolution
            if (src.IsHighResolution == requireHighRes)
            {
                return src.SegmentVolume;
            }

            if (tempCache.TryGetValue(src, out Structure cachedTemp))
            {
                return cachedTemp.SegmentVolume;
            }

            if (requireHighRes)
            {
                // Upsample standard-res -> temporary high-res copy (original stays untouched)
                Structure tmp = CreateTempStructure(ss, requireHighRes: false);
                tmp.SegmentVolume = src.SegmentVolume;
                if (tmp.CanConvertToHighResolution())
                {
                    tmp.ConvertToHighResolution();
                    tempCache[src] = tmp;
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
                Structure tmp = CreateTempStructure(ss, requireHighRes: false);
                CopyContoursBetweenStructures(ss.Image, src, tmp);
                tempCache[src] = tmp;
                return tmp.SegmentVolume;
            }
        }

        private void CopyContoursBetweenStructures(Image image, Structure src, Structure dst)
        {
            if (image == null || src == null || dst == null) return;

            ImageGeometry geom = new ImageGeometry(image);
            int zSize = image.ZSize;

            for (int z = 0; z < zSize; z++)
            {
                VVector[][] contours = src.GetContoursOnImagePlane(z);
                if (contours == null || contours.Length == 0) continue;

                List<VVector[]> validContours = new List<VVector[]>();
                List<Point[]> pixelPolys = new List<Point[]>();

                foreach (VVector[] c in contours)
                {
                    if (c == null || c.Length < 3) continue;
                    validContours.Add(c);

                    Point[] pts = new Point[c.Length];
                    for (int i = 0; i < c.Length; i++)
                    {
                        pts[i] = DicomToPixel(geom, c[i]);
                    }
                    pixelPolys.Add(pts);
                }

                if (validContours.Count == 0) continue;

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
        private void CollectReferencedStructures(ExprNode node, StructureSet ss, List<Structure> list, ref bool hasIsodoseInput)
        {
            if (node is StructureNode sn)
            {
                Structure s = FindStructureById(ss, sn.StructureId);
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
                CollectReferencedStructures(bn.Left, ss, list, ref hasIsodoseInput);
                CollectReferencedStructures(bn.Right, ss, list, ref hasIsodoseInput);
            }
            else if (node is MarginNode mn)
            {
                CollectReferencedStructures(mn.Inner, ss, list, ref hasIsodoseInput);
            }
            else if (node is AsymMarginNode an)
            {
                CollectReferencedStructures(an.Inner, ss, list, ref hasIsodoseInput);
            }
            else if (node is RingNode rn)
            {
                CollectReferencedStructures(rn.Inner, ss, list, ref hasIsodoseInput);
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

        private SegmentVolume EvaluateAst(
            ExprNode node,
            ScriptContext context,
            StructureSet ss,
            bool highResMode,
            Dictionary<Structure, Structure> tempCache,
            List<Structure> tempExtraStructures)
        {
            if (node is StructureNode sn)
            {
                Structure s = FindStructureById(ss, sn.StructureId);
                return GetSegmentVolumeAtResolution(ss, s, highResMode, tempCache);
            }

            if (node is IsodoseNode iso)
            {
                PlanSetup plan = context.PlanSetup;
                if (plan == null || plan.Dose == null)
                    throw new InvalidOperationException("isodose requires an open plan with a calculated dose.");

                Structure tmpDose = CreateTempStructure(ss, requireHighRes: false);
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

                return GetSegmentVolumeAtResolution(ss, tmpDose, highResMode, tempCache);
            }

            if (node is WildcardNode wn)
            {
                List<Structure> matches = ResolveWildcardStructures(ss, wn.Prefix);
                SegmentVolume union = null;
                foreach (Structure m in matches)
                {
                    SegmentVolume v = GetSegmentVolumeAtResolution(ss, m, highResMode, tempCache);
                    union = (union == null) ? v : union.Or(v);
                }
                return union;
            }

            if (node is BinaryNode bn)
            {
                SegmentVolume left = EvaluateAst(bn.Left, context, ss, highResMode, tempCache, tempExtraStructures);
                SegmentVolume right = EvaluateAst(bn.Right, context, ss, highResMode, tempCache, tempExtraStructures);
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
                SegmentVolume inner = EvaluateAst(mn.Inner, context, ss, highResMode, tempCache, tempExtraStructures);
                return ApplySymmetricMargin(inner, mn.MarginMm);
            }

            if (node is AsymMarginNode an)
            {
                SegmentVolume inner = EvaluateAst(an.Inner, context, ss, highResMode, tempCache, tempExtraStructures);
                return ApplyAsymmetricMargin(ss.Image, inner, an.Geometry, an.R, an.L, an.A, an.P, an.I, an.S);
            }

            if (node is RingNode rn)
            {
                if (rn.OuterMm <= rn.InnerMm)
                    throw new ArgumentException($"Ring outer margin ({rn.OuterMm} mm) must be greater than inner margin ({rn.InnerMm} mm).");

                SegmentVolume innerVol = EvaluateAst(rn.Inner, context, ss, highResMode, tempCache, tempExtraStructures);
                SegmentVolume outerShell = ApplySymmetricMargin(innerVol, rn.OuterMm);
                SegmentVolume innerShell = ApplySymmetricMargin(innerVol, rn.InnerMm);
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

        private bool IsPointInsidePolygonsEvenOdd(double x, double y, List<Point[]> polygons, List<Rect> bounds)
        {
            bool inside = false;
            for (int i = 0; i < polygons.Count; i++)
            {
                Rect b = bounds[i];
                if (x < b.Left || x > b.Right || y < b.Top || y > b.Bottom) continue;
                if (IsPointInsideSinglePolygon(x, y, polygons[i])) inside = !inside;
            }
            return inside;
        }

        internal bool[,] FilterSmallComponents(bool[,] mask, int xMin, int xMax, int yMin, int yMax, int minPixels, out bool anyKept)
        {
            int xSize = mask.GetLength(0);
            int ySize = mask.GetLength(1);
            bool[,] visited = new bool[xSize, ySize];
            bool[,] filtered = new bool[xSize, ySize];
            anyKept = false;

            int[] dx = { -1, 0, 1, -1, 1, -1, 0, 1 };
            int[] dy = { -1, -1, -1, 0, 0, 1, 1, 1 };

            Queue<Tuple<int, int>> queue = new Queue<Tuple<int, int>>();
            List<Tuple<int, int>> component = new List<Tuple<int, int>>();

            for (int x = xMin; x <= xMax; x++)
            {
                for (int y = yMin; y <= yMax; y++)
                {
                    if (!mask[x, y] || visited[x, y]) continue;

                    component.Clear();
                    visited[x, y] = true;
                    queue.Enqueue(Tuple.Create(x, y));

                    while (queue.Count > 0)
                    {
                        Tuple<int, int> curr = queue.Dequeue();
                        component.Add(curr);

                        for (int k = 0; k < 8; k++)
                        {
                            int nx = curr.Item1 + dx[k];
                            int ny = curr.Item2 + dy[k];
                            if (nx >= xMin && nx <= xMax && ny >= yMin && ny <= yMax && mask[nx, ny] && !visited[nx, ny])
                            {
                                visited[nx, ny] = true;
                                queue.Enqueue(Tuple.Create(nx, ny));
                            }
                        }
                    }

                    if (component.Count >= minPixels)
                    {
                        anyKept = true;
                        foreach (Tuple<int, int> pt in component)
                        {
                            filtered[pt.Item1, pt.Item2] = true;
                        }
                    }
                }
            }

            return filtered;
        }

        private List<TracedPolygon> TraceMaskPolygons(ImageGeometry geom, bool[,] mask, int xMin, int xMax, int yMin, int yMax, int z)
        {
            int xSize = mask.GetLength(0);
            int ySize = mask.GetLength(1);

            Dictionary<long, List<GridEdge>> outgoing = new Dictionary<long, List<GridEdge>>();

            for (int x = xMin; x <= xMax; x++)
            {
                for (int y = yMin; y <= yMax; y++)
                {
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

                if (positional.Count == 2)
                {
                    innerMm = positional[0];
                    outerMm = positional[1];
                }
                else if (positional.Count == 1)
                {
                    if (!innerMm.HasValue) innerMm = positional[0];
                    else if (!outerMm.HasValue) outerMm = positional[0];
                }

                if (!innerMm.HasValue || !outerMm.HasValue)
                    throw new FormatException("Ring() requires both inner and outer margins.");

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

        internal class AutocompleteItem
        {
            public string MatchText { get; set; }
            public string InsertText { get; set; }
            public string DisplayText { get; set; }
            public override string ToString() => DisplayText;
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