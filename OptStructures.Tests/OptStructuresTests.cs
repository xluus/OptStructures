using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using VMS.TPS;
using VMS.TPS.Common.Model.Types;

namespace OptStructures.Tests
{
    [TestClass]
    public class OptStructuresTests
    {
        private Script _script;

        [TestInitialize]
        public void Setup()
        {
            _script = new Script();
        }

        // =====================================================================
        // 1. Statement Splitting & Comments
        // =====================================================================
        [TestMethod]
        public void ExtractStatements_SplitsLinesSemicolonsAndStripsComments()
        {
            string input =
                "# header comment\n" +
                "PTV_All = PTV1 + PTV2; optOAR = OAR - PTV_All // inline comment\n" +
                "   \n" +
                "isodose(100%) # trailing comment\n" +
                "NS_Test = \"Lung#1\" - PTV\n";

            List<string> stmts = _script.ExtractStatements(input);

            Assert.AreEqual(4, stmts.Count);
            Assert.AreEqual("PTV_All = PTV1 + PTV2", stmts[0]);
            Assert.AreEqual("optOAR = OAR - PTV_All", stmts[1]);
            Assert.AreEqual("isodose(100%)", stmts[2]);
            Assert.AreEqual("NS_Test = \"Lung#1\" - PTV", stmts[3]);
        }

        // =====================================================================
        // 2. Command Detection
        // =====================================================================
        [TestMethod]
        public void IsIsodoseCommand_MatchesValidStandaloneFormsOnly()
        {
            Assert.IsTrue(_script.IsIsodoseCommand("isodose"));
            Assert.IsTrue(_script.IsIsodoseCommand("ISODOSE()"));
            Assert.IsTrue(_script.IsIsodoseCommand("isodose(100%)"));
            Assert.IsTrue(_script.IsIsodoseCommand("isodose(dose = 3200cGy)"));
            Assert.IsTrue(_script.IsIsodoseCommand("isodose(50%, 95%, 100%, 105%) [Color=Red]"));

            // Deleted 'dose' alias must NOT be detected as an isodose command
            Assert.IsFalse(_script.IsIsodoseCommand("dose"));
            Assert.IsFalse(_script.IsIsodoseCommand("dose(100%)"));
            Assert.IsFalse(_script.IsIsodoseCommand("dose(dose = 100%)"));

            // Assignments and compound expressions must NOT match standalone isodose
            Assert.IsFalse(_script.IsIsodoseCommand("dose_100%abc = isodose"));
            Assert.IsFalse(_script.IsIsodoseCommand("dose = PTV + 5mm"));
            Assert.IsFalse(_script.IsIsodoseCommand("isodose(50%) - isodose(100%)"));
        }

        [TestMethod]
        public void IsAutoCropCommand_MatchesAutocropAndRejectsOldAutocropptv()
        {
            Assert.IsTrue(_script.IsAutoCropCommand("autocrop"));
            Assert.IsTrue(_script.IsAutoCropCommand("AutoCrop(1)"));
            Assert.IsTrue(_script.IsAutoCropCommand("autocrop(dose_gradient = 2)"));

            // Old name removed
            Assert.IsFalse(_script.IsAutoCropCommand("autocropptv"));
            Assert.IsFalse(_script.IsAutoCropCommand("autocropptv(dose_gradient = 2)"));
        }

        [TestMethod]
        public void BuiltInCommandDetectors_MatchSrsWireCiAndHi()
        {
            Assert.IsTrue(_script.IsSrsWireCommand("srs_wire"));
            Assert.IsTrue(_script.IsSrsWireCommand("SRS_WIRE()"));
            Assert.IsFalse(_script.IsSrsWireCommand("srs_wire(1)"));

            Assert.IsTrue(_script.IsCiCommand("CI"));
            Assert.IsTrue(_script.IsCiCommand("ci(PTV3500_ENT, 3500cGy)"));

            Assert.IsTrue(_script.IsHiCommand("HI"));
            Assert.IsTrue(_script.IsHiCommand("HI(HS = 110%, CS = 95%)"));
        }

        // =====================================================================
        // 3. Isodose Level Parsing & Default Naming
        // =====================================================================
        [TestMethod]
        public void TryParseIsodoseLevel_RelativePercent_UsesDPercentNaming()
        {
            Assert.IsTrue(_script.TryParseIsodoseLevel("100%", out var spec100, out _));
            Assert.AreEqual(100.0, spec100.Value, 1e-6);
            Assert.AreEqual(DoseValue.DoseUnit.Percent, spec100.Unit);
            Assert.AreEqual("D100%", spec100.BaseStructureId);

            Assert.IsTrue(_script.TryParseIsodoseLevel("109.5 %", out var spec109, out _));
            Assert.AreEqual(109.5, spec109.Value, 1e-6);
            Assert.AreEqual("D109.5%", spec109.BaseStructureId);
        }

        [TestMethod]
        public void TryParseIsodoseLevel_AbsoluteCgyAndGy_NormalizesNameToCgy()
        {
            Assert.IsTrue(_script.TryParseIsodoseLevel("3200cGy", out var specCgy, out _));
            Assert.AreEqual(3200.0, specCgy.Value, 1e-6);
            Assert.AreEqual(DoseValue.DoseUnit.cGy, specCgy.Unit);
            Assert.AreEqual("D3200cGy", specCgy.BaseStructureId);

            Assert.IsTrue(_script.TryParseIsodoseLevel("25Gy", out var spec25, out _));
            Assert.AreEqual(25.0, spec25.Value, 1e-6);
            Assert.AreEqual(DoseValue.DoseUnit.Gy, spec25.Unit);
            Assert.AreEqual("D2500cGy", spec25.BaseStructureId);

            Assert.IsTrue(_script.TryParseIsodoseLevel("25.45 Gy", out var spec2545, out _));
            Assert.AreEqual(25.45, spec2545.Value, 1e-6);
            Assert.AreEqual(DoseValue.DoseUnit.Gy, spec2545.Unit);
            Assert.AreEqual("D2545cGy", spec2545.BaseStructureId);
        }

        [TestMethod]
        public void TryParseIsodoseLevel_InvalidInputs_ReturnFalse()
        {
            Assert.IsFalse(_script.TryParseIsodoseLevel("", out _, out _));
            Assert.IsFalse(_script.TryParseIsodoseLevel("100", out _, out _));       // missing unit
            Assert.IsFalse(_script.TryParseIsodoseLevel("0%", out _, out _));        // non-positive
            Assert.IsFalse(_script.TryParseIsodoseLevel("-10Gy", out _, out _));     // negative
            Assert.IsFalse(_script.TryParseIsodoseLevel("30mm", out _, out _));      // wrong unit
        }

        // =====================================================================
        // 4. PTV Dose Extraction, CI Dose Parsing & 64-Char ID Indexing
        // =====================================================================
        [TestMethod]
        public void TryExtractDoseFromPtvName_ExtractsStrictFormatsOnly()
        {
            Assert.IsTrue(_script.TryExtractDoseFromPtvName("PTV7000_ENT", out double d1));
            Assert.AreEqual(7000.0, d1, 1e-6);

            Assert.IsTrue(_script.TryExtractDoseFromPtvName("PTV_5600", out double d2));
            Assert.AreEqual(5600.0, d2, 1e-6);

            Assert.IsFalse(_script.TryExtractDoseFromPtvName("PTV_All", out _));
            Assert.IsFalse(_script.TryExtractDoseFromPtvName("GTV5000_Lung", out _));
            Assert.IsFalse(_script.TryExtractDoseFromPtvName("PTV7000", out _));
        }

        [TestMethod]
        public void TryParseDoseCgy_ConvertsGyAndCgy()
        {
            Assert.IsTrue(_script.IsDoseLiteral("3500cGy"));
            Assert.IsTrue(_script.IsDoseLiteral("35Gy"));
            Assert.IsFalse(_script.IsDoseLiteral("PTV3500_ENT"));

            Assert.IsTrue(_script.TryParseDoseCgy("35Gy", out double gyInCgy));
            Assert.AreEqual(3500.0, gyInCgy, 1e-6);

            Assert.IsTrue(_script.TryParseDoseCgy("2000cGy", out double cgy));
            Assert.AreEqual(2000.0, cgy, 1e-6);
        }

        [TestMethod]
        public void BuildIndexedStructureId_Respects64CharLimit()
        {
            Assert.AreEqual("D100%1", _script.BuildIndexedStructureId("D100%", 1));
            Assert.AreEqual("D2500cGy1", _script.BuildIndexedStructureId("D2500cGy", 1));

            // Names longer than 16 chars (up to 64 chars) are preserved without truncation
            string medium = _script.BuildIndexedStructureId("VeryLongStructureName", 12);
            Assert.AreEqual("VeryLongStructureName12", medium);

            // Names exceeding 64 chars are capped to 64 chars while keeping the numeric suffix
            string longBase = new string('A', 70);
            string capped = _script.BuildIndexedStructureId(longBase, 12);
            Assert.AreEqual(64, capped.Length);
            Assert.IsTrue(capped.EndsWith("12"));
        }

        // =====================================================================
        // 5. Trailing Options Parsing
        // =====================================================================
        [TestMethod]
        public void ExtractTrailingOptions_ParsesAllSupportedOptions()
        {
            var opts = new Script.StructureOptions();
            string expr = _script.ExtractTrailingOptions(
                "Ring(PTV, 0.5cm, 2cm) & BODY [Code=Ring, Type=BODY, Color=Magenta, High_Resolution=true]",
                opts);

            Assert.AreEqual("Ring(PTV, 0.5cm, 2cm) & BODY", expr);
            Assert.IsTrue(opts.CodeExplicit);
            Assert.AreEqual("Ring", opts.Code);
            Assert.IsTrue(opts.TypeExplicit);
            Assert.AreEqual("EXTERNAL", opts.DicomType); // BODY normalizes to EXTERNAL
            Assert.IsTrue(opts.ColorExplicit);
            Assert.AreEqual(Colors.Magenta, opts.Color);
            Assert.AreEqual(true, opts.HighResolution);
        }

        [TestMethod]
        [ExpectedException(typeof(FormatException))]
        public void ExtractTrailingOptions_UnknownOptionKey_Throws()
        {
            var opts = new Script.StructureOptions();
            _script.ExtractTrailingOptions("PTV + 5mm [Unknown=123]", opts);
        }

        // =====================================================================
        // 6. Tokenizer & Formula AST Parser
        // =====================================================================
        [TestMethod]
        public void Parser_RespectsPrecedence_IntersectionBindsTighterThanUnionAndSub()
        {
            // Expected AST: A + (B & C)
            var tokens = _script.Tokenize("A + B & C");
            var ast = new Script.ExprParser(tokens).ParseExpression();

            var root = ast as Script.BinaryNode;
            Assert.IsNotNull(root);
            Assert.AreEqual(Script.BinaryOp.Or, root.Operator);
            Assert.AreEqual("A", ((Script.StructureNode)root.Left).StructureId);

            var right = root.Right as Script.BinaryNode;
            Assert.IsNotNull(right);
            Assert.AreEqual(Script.BinaryOp.And, right.Operator);
            Assert.AreEqual("B", ((Script.StructureNode)right.Left).StructureId);
            Assert.AreEqual("C", ((Script.StructureNode)right.Right).StructureId);
        }

        [TestMethod]
        public void Parser_SupportsHyphenatedAndPercentStructureIds()
        {
            var tokens = _script.Tokenize("dose_100%abc - Lung-GTV");
            var ast = new Script.ExprParser(tokens).ParseExpression();

            var sub = ast as Script.BinaryNode;
            Assert.IsNotNull(sub);
            Assert.AreEqual(Script.BinaryOp.Sub, sub.Operator);
            Assert.AreEqual("dose_100%abc", ((Script.StructureNode)sub.Left).StructureId);
            Assert.AreEqual("Lung-GTV", ((Script.StructureNode)sub.Right).StructureId);
        }

        [TestMethod]
        public void Parser_ParsesPostfixMarginAndRingAndAsymMargin()
        {
            // Postfix margin in cm -> mm
            var mAst = new Script.ExprParser(_script.Tokenize("CTV + 0.5 cm")).ParseExpression() as Script.MarginNode;
            Assert.IsNotNull(mAst);
            Assert.AreEqual(5.0, mAst.MarginMm, 1e-6);

            // Ring with named args (Extract Wall convention: outer > 0 outward, inner > 0 inward)
            var rAst = new Script.ExprParser(_script.Tokenize("Ring(PTV, outer=2cm, inner=-0.5cm)")).ParseExpression() as Script.RingNode;
            Assert.IsNotNull(rAst);
            Assert.AreEqual(20.0, rAst.OuterMm, 1e-6);
            Assert.AreEqual(-5.0, rAst.InnerMm, 1e-6);

            // Ring with positional args: Ring(structure, outer, inner) e.g. 3mm skin
            var rPos = new Script.ExprParser(_script.Tokenize("Ring(BODY, 0cm, 0.3cm)")).ParseExpression() as Script.RingNode;
            Assert.IsNotNull(rPos);
            Assert.AreEqual(0.0, rPos.OuterMm, 1e-6);
            Assert.AreEqual(3.0, rPos.InnerMm, 1e-6);

            // Ring with reversed named args
            var rNamed = new Script.ExprParser(_script.Tokenize("Ring(BODY, inner=0.3cm, outer=0cm)")).ParseExpression() as Script.RingNode;
            Assert.IsNotNull(rNamed);
            Assert.AreEqual(0.0, rNamed.OuterMm, 1e-6);
            Assert.AreEqual(3.0, rNamed.InnerMm, 1e-6);

            // Asymmetric margin
            var aAst = new Script.ExprParser(_script.Tokenize("AsymMargin(CTV, Outer, L=5mm, A=0.7cm, P=3mm)")).ParseExpression() as Script.AsymMarginNode;
            Assert.IsNotNull(aAst);
            Assert.AreEqual(StructureMarginGeometry.Outer, aAst.Geometry);
            Assert.AreEqual(5.0, aAst.L, 1e-6);
            Assert.AreEqual(0.0, aAst.R, 1e-6);
            Assert.AreEqual(7.0, aAst.A, 1e-6);
            Assert.AreEqual(3.0, aAst.P, 1e-6);
        }

        [TestMethod]
        public void Parser_ParsesInlineIsodoseInCompoundFormula()
        {
            var tokens = _script.Tokenize("isodose(105%) & PTV");
            var ast = new Script.ExprParser(tokens).ParseExpression() as Script.BinaryNode;

            Assert.IsNotNull(ast);
            Assert.AreEqual(Script.BinaryOp.And, ast.Operator);

            var iso = ast.Left as Script.IsodoseNode;
            Assert.IsNotNull(iso);
            Assert.AreEqual(105.0, iso.Level.Value, 1e-6);
            Assert.AreEqual(DoseValue.DoseUnit.Percent, iso.Level.Unit);
            Assert.AreEqual("D105%", iso.Level.BaseStructureId);

            Assert.AreEqual("PTV", ((Script.StructureNode)ast.Right).StructureId);
        }

        [TestMethod]
        public void Parser_InlineIsodoseWithEmptyParensDefaultsTo100Percent()
        {
            var ast = new Script.ExprParser(_script.Tokenize("isodose() - PTV")).ParseExpression() as Script.BinaryNode;
            Assert.IsNotNull(ast);
            var iso = ast.Left as Script.IsodoseNode;
            Assert.IsNotNull(iso);
            Assert.AreEqual(100.0, iso.Level.Value, 1e-6);
            Assert.AreEqual(DoseValue.DoseUnit.Percent, iso.Level.Unit);
        }

        [TestMethod]
        [ExpectedException(typeof(FormatException))]
        public void Parser_InlineDoseFunction_IsRejectedAfterRemovingDoseAlias()
        {
            var tokens = _script.Tokenize("dose(105%) & PTV");
            new Script.ExprParser(tokens).ParseExpression();
        }

        [TestMethod]
        public void Parser_SupportsValidWildcards()
        {
            var ptvWild = new Script.ExprParser(_script.Tokenize("PTV*")).ParseExpression() as Script.WildcardNode;
            Assert.IsNotNull(ptvWild);
            Assert.AreEqual("PTV", ptvWild.Prefix);

            var itvWild = new Script.ExprParser(_script.Tokenize("ITV*")).ParseExpression() as Script.WildcardNode;
            Assert.IsNotNull(itvWild);
            Assert.AreEqual("ITV", itvWild.Prefix);
        }

        [TestMethod]
        [ExpectedException(typeof(FormatException))]
        public void Parser_RejectsUnsupportedWildcard()
        {
            new Script.ExprParser(_script.Tokenize("OAR*")).ParseExpression();
        }

        // =====================================================================
        // 7. Wire Geometry Helpers
        // =====================================================================
        [TestMethod]
        public void IsPointInsideSinglePolygon_DetectsInsideAndOutside()
        {
            Point[] square = new[]
            {
                new Point(0, 0),
                new Point(10, 0),
                new Point(10, 10),
                new Point(0, 10)
            };

            Assert.IsTrue(_script.IsPointInsideSinglePolygon(5, 5, square));
            Assert.IsFalse(_script.IsPointInsideSinglePolygon(15, 5, square));
        }

        [TestMethod]
        public void FilterSmallComponents_RemovesSinglePixelSpeckleAndKeepsCluster()
        {
            bool[,] mask = new bool[6, 6];
            mask[1, 1] = true; // isolated 1-pixel noise
            mask[3, 3] = true; // 2-pixel cluster (8-connected)
            mask[4, 4] = true;

            bool[,] filtered = _script.FilterSmallComponents(mask, 0, 5, 0, 5, minPixels: 2, out bool anyKept);

            Assert.IsTrue(anyKept);
            Assert.IsFalse(filtered[1, 1]);
            Assert.IsTrue(filtered[3, 3]);
            Assert.IsTrue(filtered[4, 4]);
        }

        [TestMethod]
        public void IsPixelInSkinBand_MatchesOuter5mmAndInner3mmAroundBodyContour()
        {
            // 40x40 mm square BODY (pixel spacing 1.0 mm: x in [20..60], y in [20..60])
            Point[] bodySquare = new[]
            {
                new Point(20, 20),
                new Point(60, 20),
                new Point(60, 60),
                new Point(20, 60)
            };
            var polys = new List<Point[]> { bodySquare };
            var bounds = new List<Rect> { new Rect(20, 20, 40, 40) };
            var edges = Script.BuildBodyEdges(polys, xResMm: 1.0, yResMm: 1.0);

            // On boundary (0 mm) -> kept
            Assert.IsTrue(Script.IsPixelInSkinBand(20, 40, polys, bounds, edges, 1.0, 1.0, outerMm: 5.0, innerMm: 3.0));
            // 2 mm inside BODY -> kept
            Assert.IsTrue(Script.IsPixelInSkinBand(22, 40, polys, bounds, edges, 1.0, 1.0, outerMm: 5.0, innerMm: 3.0));
            // 4 mm inside BODY (skull bone) -> rejected
            Assert.IsFalse(Script.IsPixelInSkinBand(24, 40, polys, bounds, edges, 1.0, 1.0, outerMm: 5.0, innerMm: 3.0));
            // Deep interior (center of head) -> rejected
            Assert.IsFalse(Script.IsPixelInSkinBand(40, 40, polys, bounds, edges, 1.0, 1.0, outerMm: 5.0, innerMm: 3.0));
            // 4 mm outside BODY (wire on mask) -> kept
            Assert.IsTrue(Script.IsPixelInSkinBand(16, 40, polys, bounds, edges, 1.0, 1.0, outerMm: 5.0, innerMm: 3.0));
            // 6 mm outside BODY (air/hardware) -> rejected
            Assert.IsFalse(Script.IsPixelInSkinBand(14, 40, polys, bounds, edges, 1.0, 1.0, outerMm: 5.0, innerMm: 3.0));
        }

        [TestMethod]
        public void ComputeSrsWireScanRange_HandlesHfsAndReversedZDirections()
        {
            // Standard HFS (zDirZ = +1): larger z = Superior -> extend -120mm inferior (lower z), +25mm superior (higher z)
            Script.ComputeSrsWireScanRange(zSize: 200, zResMm: 1.25, zDirZ: 1.0, seedMinZ: 100, seedMaxZ: 170, superiorPadMm: 25.0, inferiorPadMm: 120.0, out int minHfs, out int maxHfs);
            Assert.AreEqual(4, minHfs);    // 100 - ceil(120 / 1.25) = 100 - 96 = 4
            Assert.AreEqual(190, maxHfs);  // 170 + ceil(25 / 1.25) = 170 + 20 = 190

            // Reversed Z (zDirZ = -1): smaller z = Superior -> extend -120mm inferior (higher z), +25mm superior (lower z)
            Script.ComputeSrsWireScanRange(zSize: 200, zResMm: 1.25, zDirZ: -1.0, seedMinZ: 30, seedMaxZ: 100, superiorPadMm: 25.0, inferiorPadMm: 120.0, out int minRev, out int maxRev);
            Assert.AreEqual(10, minRev);   // 30 - 20 = 10
            Assert.AreEqual(196, maxRev);  // 100 + 96 = 196
        }

        [TestMethod]
        public void SelectPrimaryWireLoopBlobs_TracksContinuousLoopBelowBrainAndRejectsDisconnectedArtifacts()
        {
            Script.WireBlob2D MakeBlob(int z, int x, int y, bool inSeed) => new Script.WireBlob2D
            {
                SliceZ = z,
                Pixels = new List<int> { (x << 16) | y, ((x + 1) << 16) | y },
                MinX = x,
                MaxX = x + 1,
                MinY = y,
                MaxY = y,
                IsInSeedZone = inSeed
            };

            var blobs = new List<Script.WireBlob2D>();

            // Continuous sloping SRS mask wire loop: starts in Brain slices (z=60..80), extends well below Brain down to z=35 (chin),
            // including a 1-slice partial-volume dropout at z=48
            for (int z = 35; z <= 80; z++)
            {
                if (z == 48) continue; // simulated 1-slice dropout (2.5 mm gap on 1.25 mm CT)
                int xShift = (80 - z) / 2;
                blobs.Add(MakeBlob(z, 100 + xShift, 80, inSeed: z >= 60));
            }

            // Disconnected skull clips/BBs inside Brain range (like red dots on skull) -> must be excluded
            blobs.Add(MakeBlob(72, 180, 150, inSeed: true));
            blobs.Add(MakeBlob(73, 180, 150, inSeed: true));

            // Disconnected large mask baseplate / shoulder hardware below Brain (never touches Brain seed) -> must be excluded
            for (int z = 5; z <= 25; z++)
            {
                blobs.Add(MakeBlob(z, 50 + z * 2, 200, inSeed: false));
            }

            var selected = Script.SelectPrimaryWireLoopBlobs(blobs, xResMm: 1.0, yResMm: 1.0, zResMm: 1.25, requireSeedOverlap: true);

            // All 45 slices of the continuous wire loop (z=35..80 minus dropout z=48) are kept - including z=35..59 below Brain!
            Assert.AreEqual(45, selected.Count);
            Assert.IsTrue(selected.Exists(b => b.SliceZ == 35));
            Assert.IsTrue(selected.Exists(b => b.SliceZ == 80));
            // Skull clip and lower baseplate hardware are both excluded
            Assert.IsFalse(selected.Exists(b => b.MinX == 180));
            Assert.IsFalse(selected.Exists(b => b.MinY == 200));
        }

        [TestMethod]
        public void SimplifyCollinear_RemovesIntermediateCollinearVertices()
        {
            var pts = new List<Tuple<int, int>>
            {
                Tuple.Create(0, 0),
                Tuple.Create(1, 0), // collinear on horizontal edge
                Tuple.Create(2, 0),
                Tuple.Create(2, 2),
                Tuple.Create(0, 2)
            };

            var simplified = _script.SimplifyCollinear(pts);
            Assert.AreEqual(4, simplified.Count);
        }

        // =====================================================================
        // 8. UI Control Templates & Autocomplete Helpers
        // =====================================================================
        [TestMethod]
        public void LightUiTemplates_ParseCleanly()
        {
            var tbTemplate = Script.CreateLightTextBoxTemplate();
            var btnTemplate = Script.CreateLightButtonTemplate();
            var lbTemplate = Script.CreateLightListBoxTemplate();
            var lbiStyle = Script.CreateLightListBoxItemStyle();
            var itemTemplate = Script.CreateLightAutocompleteItemTemplate();
            var cbTemplate = Script.CreateLightComboBoxTemplate();
            var cbiStyle = Script.CreateLightComboBoxItemStyle();

            Assert.IsNotNull(tbTemplate);
            Assert.IsNotNull(btnTemplate);
            Assert.IsNotNull(lbTemplate);
            Assert.IsNotNull(lbiStyle);
            Assert.IsNotNull(itemTemplate);
            Assert.IsNotNull(cbTemplate);
            Assert.IsNotNull(cbiStyle);
            Assert.IsNotNull(typeof(Script.AutocompleteItem).GetProperty("DisplayText"));
        }

        [TestMethod]
        public void TryGetAutocompleteToken_ExtractsPrefixAndSkipsCommentsAndNumbers()
        {
            // Inside function call
            string s1 = "NS_Ring = Ring(PTV";
            Assert.IsTrue(Script.TryGetAutocompleteToken(s1, s1.Length, out int start1, out string p1, out bool q1));
            Assert.AreEqual("PTV", p1);
            Assert.AreEqual(15, start1);
            Assert.IsFalse(q1);

            // Quoted structure name with spaces
            string s2 = "Cord = \"Spinal C";
            Assert.IsTrue(Script.TryGetAutocompleteToken(s2, s2.Length, out int start2, out string p2, out bool q2));
            Assert.AreEqual("Spinal C", p2);
            Assert.AreEqual(7, start2);
            Assert.IsTrue(q2);

            // Hyphenated ID vs subtraction
            string s3 = "A = Lung-G";
            Assert.IsTrue(Script.TryGetAutocompleteToken(s3, s3.Length, out _, out string p3, out _));
            Assert.AreEqual("Lung-G", p3);

            string s4 = "A = B - P";
            Assert.IsTrue(Script.TryGetAutocompleteToken(s4, s4.Length, out _, out string p4, out _));
            Assert.AreEqual("P", p4);

            // Comments must not trigger autocomplete
            string c1 = "# PTV";
            Assert.IsFalse(Script.TryGetAutocompleteToken(c1, c1.Length, out _, out _, out _));

            string c2 = "A = B // PTV";
            Assert.IsFalse(Script.TryGetAutocompleteToken(c2, c2.Length, out _, out _, out _));

            // Digit-starting tokens are extracted so structures like "1. GTV2000_R_Occipital" can match by prefix
            string n1 = "PTV = 1.";
            Assert.IsTrue(Script.TryGetAutocompleteToken(n1, n1.Length, out int startN, out string pN, out bool qN));
            Assert.AreEqual("1.", pN);
            Assert.AreEqual(6, startN);
            Assert.IsFalse(qN);
        }

        [TestMethod]
        public void FilterAutocompleteItems_RanksPrefixBeforeContainsAndSupportsDigitPrefixedStructures()
        {
            var items = new List<Script.AutocompleteItem>
            {
                new Script.AutocompleteItem { MatchText = "PTV3000_Brainstem",       InsertText = "PTV3000_Brainstem",         DisplayText = "PTV3000_Brainstem" },
                new Script.AutocompleteItem { MatchText = "Brainstem",               InsertText = "Brainstem",                 DisplayText = "Brainstem" },
                new Script.AutocompleteItem { MatchText = "Brain",                   InsertText = "Brain",                     DisplayText = "Brain" },
                new Script.AutocompleteItem { MatchText = "1. GTV2000_R_Occipital",  InsertText = "\"1. GTV2000_R_Occipital\"", DisplayText = "1. GTV2000_R_Occipital" }
            };
            Script.AddBuiltInAutocompleteItems(items);

            // Prefix matches first (alphabetical), then contains matches
            var brainMatches = Script.FilterAutocompleteItems(items, "brain", "brain");
            Assert.AreEqual(3, brainMatches.Count);
            Assert.AreEqual("Brain", brainMatches[0].MatchText);
            Assert.AreEqual("Brainstem", brainMatches[1].MatchText);
            Assert.AreEqual("PTV3000_Brainstem", brainMatches[2].MatchText);

            // Digit prefix matches structures starting with '1' / '1.' without matching 'PTV3000' on '3'
            var digitMatches = Script.FilterAutocompleteItems(items, "1.", "1.");
            Assert.AreEqual(1, digitMatches.Count);
            Assert.AreEqual("1. GTV2000_R_Occipital", digitMatches[0].MatchText);
            Assert.AreEqual("\"1. GTV2000_R_Occipital\"", digitMatches[0].InsertText);

            var marginDigitMatches = Script.FilterAutocompleteItems(items, "3", "3");
            Assert.AreEqual(0, marginDigitMatches.Count);

            // Built-in commands/functions appear with full VS Code-style snippet templates
            // Single self-explanatory parameter -> positional; 2+ order-sensitive parameters -> named
            var isoMatches = Script.FilterAutocompleteItems(items, "iso", "iso");
            Assert.AreEqual(4, isoMatches.Count); // 107%, 100%, 95%, and 0cGy (no plan open)
            Assert.AreEqual("isodose(107%)", isoMatches[0].InsertText);
            Assert.AreEqual("isodose(100%)", isoMatches[1].InsertText);
            Assert.AreEqual("isodose(95%)", isoMatches[2].InsertText);
            Assert.AreEqual("isodose(0cGy)", isoMatches[3].InsertText);

            var ringMatches = Script.FilterAutocompleteItems(items, "Ri", "Ri");
            Assert.AreEqual(1, ringMatches.Count);
            Assert.AreEqual("Ring(structure, outer=0mm, inner=0mm) & BODY", ringMatches[0].InsertText);

            // Typing full 'Ring' still offers the snippet because Ring requires arguments
            var ringExact = Script.FilterAutocompleteItems(items, "Ring", "Ring");
            Assert.AreEqual(1, ringExact.Count);

            var autoMatches = Script.FilterAutocompleteItems(items, "au", "au");
            Assert.AreEqual(3, autoMatches.Count);
            Assert.AreEqual("autocrop(0)", autoMatches[0].InsertText);
            Assert.AreEqual("autocrop(0)  [wide: 4%/mm, default]", autoMatches[0].DisplayText);
            Assert.AreEqual("autocrop(1)", autoMatches[1].InsertText);
            Assert.AreEqual("autocrop(2)", autoMatches[2].InsertText);

            var ciMatches = Script.FilterAutocompleteItems(items, "C", "C");
            var ciItem = ciMatches.Find(x => x.MatchText == "CI");
            Assert.IsNotNull(ciItem);
            Assert.AreEqual("CI(PTV=PTV, Dose=0cGy)", ciItem.InsertText);

            // Exact standalone match hides popup so Enter creates a newline cleanly
            var exactOnly = Script.FilterAutocompleteItems(items, "srs_wire", "srs_wire");
            Assert.AreEqual(0, exactOnly.Count);
        }

        // =====================================================================
        // 9. Ring Extract Wall Validation, AutoCrop Gradient, Snippets, PTV Preservation, Last Input & Scanline
        // =====================================================================
        [TestMethod]
        public void ValidateRingMargins_MatchesExtractWallConvention()
        {
            // Valid walls:
            //   3 mm skin: outer=0mm, inner=+3mm (outer + inner = +3 > 0)
            Script.ValidateRingMargins(outerMm: 0.0, innerMm: 3.0);
            //   5-20 mm outer ring: outer=+20mm, inner=-5mm (outer + inner = +15 > 0)
            Script.ValidateRingMargins(outerMm: 20.0, innerMm: -5.0);
            //   Straddling wall: outer=+5mm, inner=+3mm (outer + inner = +8 > 0)
            Script.ValidateRingMargins(outerMm: 5.0, innerMm: 3.0);
            //   Touching outer ring: outer=+15mm, inner=0mm
            Script.ValidateRingMargins(outerMm: 15.0, innerMm: 0.0);

            // Invalid walls (outer + inner <= 0):
            AssertThrows<ArgumentException>(() => Script.ValidateRingMargins(outerMm: 5.0, innerMm: -5.0));
            AssertThrows<ArgumentException>(() => Script.ValidateRingMargins(outerMm: 5.0, innerMm: -10.0));
            AssertThrows<ArgumentException>(() => Script.ValidateRingMargins(outerMm: 0.0, innerMm: 0.0));
        }

        private static void AssertThrows<TException>(Action action) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }
            Assert.Fail($"Expected exception of type {typeof(TException).Name} was not thrown.");
        }

        [TestMethod]
        public void TryParseAutoCropGradient_DefaultsTo4PercentAndSupportsPercentAndLevelCodes()
        {
            // Default = 4% (level 0)
            Assert.IsTrue(_script.TryParseAutoCropGradient("autocrop", out double gDef, out int lvlDef, out _));
            Assert.AreEqual(4.0, gDef, 1e-6);
            Assert.AreEqual(0, lvlDef);

            Assert.IsTrue(_script.TryParseAutoCropGradient("autocrop()", out double gEmpty, out int lvlEmpty, out _));
            Assert.AreEqual(4.0, gEmpty, 1e-6);
            Assert.AreEqual(0, lvlEmpty);

            // Percentage forms (positional, 'gradient =', and backward-compatible 'dose_gradient =')
            Assert.IsTrue(_script.TryParseAutoCropGradient("autocrop(gradient = 4%)", out double g4, out int l4, out _));
            Assert.AreEqual(4.0, g4, 1e-6);
            Assert.AreEqual(0, l4);

            Assert.IsTrue(_script.TryParseAutoCropGradient("autocrop(6%)", out double g6, out int l6, out _));
            Assert.AreEqual(6.0, g6, 1e-6);
            Assert.AreEqual(1, l6);

            Assert.IsTrue(_script.TryParseAutoCropGradient("autocrop(gradient = 8%)", out double g8, out int l8, out _));
            Assert.AreEqual(8.0, g8, 1e-6);
            Assert.AreEqual(2, l8);

            Assert.IsTrue(_script.TryParseAutoCropGradient("autocrop(dose_gradient = 8%)", out double g8Legacy, out _, out _));
            Assert.AreEqual(8.0, g8Legacy, 1e-6);

            // Backward-compatible level codes 0, 1, 2
            Assert.IsTrue(_script.TryParseAutoCropGradient("autocrop(0)", out double gl0, out _, out _));
            Assert.AreEqual(4.0, gl0, 1e-6);
            Assert.IsTrue(_script.TryParseAutoCropGradient("autocrop(gradient = 1)", out double gl1, out _, out _));
            Assert.AreEqual(6.0, gl1, 1e-6);
            Assert.IsTrue(_script.TryParseAutoCropGradient("autocrop(2)", out double gl2, out _, out _));
            Assert.AreEqual(8.0, gl2, 1e-6);

            // Invalid values
            Assert.IsFalse(_script.TryParseAutoCropGradient("autocrop(5%)", out _, out _, out _));
            Assert.IsFalse(_script.TryParseAutoCropGradient("autocrop(3)", out _, out _, out _));
            Assert.IsFalse(_script.TryParseAutoCropGradient("autocrop(gradient = fast)", out _, out _, out _));
        }

        [TestMethod]
        public void SnippetSession_ParsesPlaceholdersTracksEditsAndNavigatesTabStops()
        {
            Script.ParseSnippetTemplate(
                "Ring(${1:structure}, outer=${2:0mm}, inner=${3:0mm})",
                out string expanded,
                out var placeholders);

            Assert.AreEqual("Ring(structure, outer=0mm, inner=0mm)", expanded);
            Assert.AreEqual(3, placeholders.Count);
            Assert.AreEqual("structure", expanded.Substring(placeholders[0].Start, placeholders[0].Length));
            Assert.AreEqual("0mm", expanded.Substring(placeholders[1].Start, placeholders[1].Length));
            Assert.AreEqual("0mm", expanded.Substring(placeholders[2].Start, placeholders[2].Length));

            // Insert at offset 10 (e.g. after "NS_Ring = ")
            var session = new Script.SnippetSession(10, expanded.Length, placeholders);
            Assert.AreEqual(15, session.CurrentPlaceholder.Start);
            Assert.AreEqual(9, session.CurrentPlaceholder.Length);

            // Simulate replacing "structure" (len 9) with "BODY" (len 4) -> delta = -5
            Assert.IsTrue(session.ApplyTextChange(15, 9, 4));
            Assert.AreEqual(4, session.CurrentPlaceholder.Length);

            // Tab to outer placeholder (shifted by -5)
            Assert.IsTrue(session.MoveNext());
            Assert.AreEqual(10 + placeholders[1].Start - 5, session.CurrentPlaceholder.Start);
            Assert.AreEqual(3, session.CurrentPlaceholder.Length);

            // Replace "0mm" (len 3) with "0cm" (len 3) -> delta = 0
            Assert.IsTrue(session.ApplyTextChange(session.CurrentPlaceholder.Start, 3, 3));

            // Tab to inner placeholder
            Assert.IsTrue(session.MoveNext());
            Assert.AreEqual(10 + placeholders[2].Start - 5, session.CurrentPlaceholder.Start);

            // Replace "0mm" (len 3) with "0.3cm" (len 5) -> delta = +2
            Assert.IsTrue(session.ApplyTextChange(session.CurrentPlaceholder.Start, 3, 5));

            // Tab past last placeholder -> MoveNext returns false, ExitOffset is right after ')'
            Assert.IsFalse(session.MoveNext());
            Assert.AreEqual(10 + expanded.Length - 5 + 2, session.ExitOffset);
        }

        [TestMethod]
        public void ExistingPtvLhsPolicy_PreservesColorAndHighResolutionUnlessOverridden()
        {
            Assert.IsTrue(Script.IsPtvNamedId("PTV3000_Liver"));
            Assert.IsTrue(Script.IsPtvNamedId("PTV_5400"));
            Assert.IsTrue(Script.IsPtvNamedId("ptv_test"));
            Assert.IsFalse(Script.IsPtvNamedId("zPTV5660_opt"));
            Assert.IsFalse(Script.IsPtvNamedId("CTV_5400"));

            // Existing PTV keeps its existing High_Resolution (true or false) when not explicitly overridden
            Assert.IsTrue(Script.ResolveTargetHighResolution(null, existingExists: true, existingIsHighRes: true, "PTV3000_Liver", defaultHighRes: false));
            Assert.IsFalse(Script.ResolveTargetHighResolution(null, existingExists: true, existingIsHighRes: false, "PTV_5400", defaultHighRes: true));

            // Explicit High_Resolution option overrides
            Assert.IsFalse(Script.ResolveTargetHighResolution(false, existingExists: true, existingIsHighRes: true, "PTV3000_Liver", defaultHighRes: true));
            Assert.IsTrue(Script.ResolveTargetHighResolution(true, existingExists: true, existingIsHighRes: false, "PTV3000_Liver", defaultHighRes: false));

            // Non-existing PTV or non-PTV LHS uses defaultHighRes
            Assert.IsFalse(Script.ResolveTargetHighResolution(null, existingExists: false, existingIsHighRes: true, "PTV3000_Liver", defaultHighRes: false));
            Assert.IsFalse(Script.ResolveTargetHighResolution(null, existingExists: true, existingIsHighRes: true, "zPTV3000_opt", defaultHighRes: false));

            // Color preservation for existing PTV*
            Assert.IsTrue(Script.ShouldPreserveExistingColor(existingExists: true, "PTV3000_Liver", colorExplicit: false));
            Assert.IsFalse(Script.ShouldPreserveExistingColor(existingExists: true, "PTV3000_Liver", colorExplicit: true));
            Assert.IsFalse(Script.ShouldPreserveExistingColor(existingExists: false, "PTV3000_Liver", colorExplicit: false));
            Assert.IsFalse(Script.ShouldPreserveExistingColor(existingExists: true, "OAR_Opt", colorExplicit: false));

            // Self-referencing LHS (LHS appears on RHS, e.g. BODY = BODY - NS_Wires, Brainstem = Brainstem - PTV):
            // preserves existing Color, Type, and High_Resolution unless explicitly overridden
            Assert.IsTrue(Script.ResolveTargetHighResolution(null, existingExists: true, existingIsHighRes: true, "Brainstem", defaultHighRes: false, lhsAppearsOnRhs: true));
            Assert.IsFalse(Script.ResolveTargetHighResolution(null, existingExists: true, existingIsHighRes: false, "BODY", defaultHighRes: true, lhsAppearsOnRhs: true));
            Assert.IsTrue(Script.ShouldPreserveExistingColor(existingExists: true, "BODY", colorExplicit: false, lhsAppearsOnRhs: true));
            Assert.IsTrue(Script.ShouldPreserveExistingType(existingExists: true, "BODY", typeExplicit: false, lhsAppearsOnRhs: true));

            // Explicit overrides still take precedence even when LHS appears on RHS
            Assert.IsFalse(Script.ResolveTargetHighResolution(false, existingExists: true, existingIsHighRes: true, "Brainstem", defaultHighRes: true, lhsAppearsOnRhs: true));
            Assert.IsFalse(Script.ShouldPreserveExistingColor(existingExists: true, "BODY", colorExplicit: true, lhsAppearsOnRhs: true));
            Assert.IsFalse(Script.ShouldPreserveExistingType(existingExists: true, "BODY", typeExplicit: true, lhsAppearsOnRhs: true));

            // Non-PTV LHS that does NOT appear on RHS does not preserve Color/Type/High_Resolution
            Assert.IsFalse(Script.ShouldPreserveExistingColor(existingExists: true, "Brainstem", colorExplicit: false, lhsAppearsOnRhs: false));
            Assert.IsFalse(Script.ShouldPreserveExistingType(existingExists: true, "Brainstem", typeExplicit: false, lhsAppearsOnRhs: false));
        }

        [TestMethod]
        public void LastInputPersistence_MatchesPatientByHashAndHidesForDifferentPatient()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"OptStructures_Test_{Guid.NewGuid():N}.txt");
            try
            {
                string formula = "Skin = Ring(BODY, outer=0cm, inner=0.3cm)\nautocrop(dose_gradient = 4%)";
                Script.SaveLastInput("PAT-123456", formula, tempFile);

                // Verify raw patient ID is NOT written in plain text on disk
                string fileContents = File.ReadAllText(tempFile);
                Assert.IsFalse(fileContents.Contains("PAT-123456"));

                // Matching patient loads the exact formula text
                Assert.AreEqual(formula, Script.LoadLastInput("PAT-123456", tempFile));

                // Different patient gets null (button hidden)
                Assert.IsNull(Script.LoadLastInput("PAT-999999", tempFile));
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }

        [TestMethod]
        public void ComputeScanlineIntersections_MatchesPointInPolygonEvenOddForRingWithHole()
        {
            Point[] outer = new[] { new Point(2, 2), new Point(14, 2), new Point(14, 14), new Point(2, 14) };
            Point[] inner = new[] { new Point(5, 5), new Point(11, 5), new Point(11, 11), new Point(5, 11) };
            var polys = new List<Point[]> { outer, inner };
            var bounds = new List<Rect> { new Rect(2, 2, 12, 12), new Rect(5, 5, 6, 6) };

            var intersections = new List<double>();
            for (int y = 0; y <= 16; y++)
            {
                bool[] scanRow = new bool[17];
                Script.ComputeScanlineIntersections(y, polys, bounds, intersections);
                for (int k = 0; k + 1 < intersections.Count; k += 2)
                {
                    int startX = Math.Max(0, (int)Math.Ceiling(intersections[k]));
                    int endX = Math.Min(16, (int)Math.Ceiling(intersections[k + 1]) - 1);
                    for (int x = startX; x <= endX; x++)
                    {
                        scanRow[x] = true;
                    }
                }

                for (int x = 0; x <= 16; x++)
                {
                    bool expected = _script.IsPointInsideSinglePolygon(x, y, outer) ^
                                    _script.IsPointInsideSinglePolygon(x, y, inner);
                    Assert.AreEqual(expected, scanRow[x], $"Mismatch at ({x}, {y})");
                }
            }
        }

        // =====================================================================
        // 10. Clinic Site Templates (Config, Parser, '@' Trigger, Append Helper)
        // =====================================================================
        [TestMethod]
        public void ParseTemplatesText_ParsesSectionsPreservesInlineCommentsAndIgnoresTrailingOptions()
        {
            string sample =
                "# header comment before any section\n" +
                "\n" +
                "[H&N SIB]\n" +
                "# inline comment stays\n" +
                "autocrop(4%)\n" +
                "Skin = Ring(BODY, outer=0cm, inner=0.3cm) [Color=Yellow]\n" +
                "\n" +
                "[Empty Section]\n" +
                "   \n" +
                "[Brain SRS]\n" +
                "srs_wire\n" +
                "CI(PTV=PTV_SRS, Dose=20Gy)\n";

            var parsed = Script.ParseTemplatesText(sample);

            Assert.AreEqual(2, parsed.Count);
            Assert.AreEqual("H&N SIB", parsed[0].Name);
            Assert.IsTrue(parsed[0].Body.Contains("# inline comment stays"));
            Assert.IsTrue(parsed[0].Body.Contains("[Color=Yellow]"));
            Assert.AreEqual("Brain SRS", parsed[1].Name);
            Assert.IsTrue(parsed[1].Body.StartsWith("srs_wire"));
        }

        [TestMethod]
        public void ResolveTemplatesFilePath_PrefersSupportSubfolderAndSupportsConfigAndRootFallback()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"OptStructures_Cfg_{Guid.NewGuid():N}");
            string subDir = Path.Combine(tempDir, Script.SupportSubfolderName);
            Directory.CreateDirectory(tempDir);
            try
            {
                // 1. Neither subfolder nor root exists -> returns preferred subfolder path
                string defaultPath = Script.ResolveTemplatesFilePath(tempDir);
                Assert.AreEqual(Path.Combine(subDir, Script.DefaultTemplatesFileName), defaultPath);

                // 2. Root templates file exists (legacy layout) -> falls back to root file
                string rootTpl = Path.Combine(tempDir, Script.DefaultTemplatesFileName);
                File.WriteAllText(rootTpl, "[Root]\nsrs_wire\n");
                Assert.AreEqual(rootTpl, Script.ResolveTemplatesFilePath(tempDir));

                // 3. Subfolder templates file exists -> preferred over root file
                Directory.CreateDirectory(subDir);
                string subTpl = Path.Combine(subDir, Script.DefaultTemplatesFileName);
                File.WriteAllText(subTpl, "[Sub]\nsrs_wire\n");
                Assert.AreEqual(subTpl, Script.ResolveTemplatesFilePath(tempDir));

                // 4. Root config file with TemplatesPath = ...
                string rootCfg = Path.Combine(tempDir, Script.TemplatesConfigFileName);
                File.WriteAllText(rootCfg, "# comment\nTemplatesPath = \\\\server\\share\\OptStructures_templates.txt\n");
                Assert.AreEqual(@"\\server\share\OptStructures_templates.txt", Script.ResolveTemplatesFilePath(tempDir));

                // 5. Subfolder config file overrides root config and resolves relative paths against OptStructures\
                string subCfg = Path.Combine(subDir, Script.TemplatesConfigFileName);
                File.WriteAllText(subCfg, "TemplatesPath = clinic_presets.txt\n");
                Assert.AreEqual(Path.Combine(subDir, "clinic_presets.txt"), Script.ResolveTemplatesFilePath(tempDir));

                // 6. Subfolder config with plain quoted absolute path
                File.WriteAllText(subCfg, "\"C:\\Clinic\\Templates\\my_templates.txt\"\n");
                Assert.AreEqual(@"C:\Clinic\Templates\my_templates.txt", Script.ResolveTemplatesFilePath(tempDir));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }

        [TestMethod]
        public void LoadClinicTemplates_LoadsMultiplePathsFromConfigAndKeepsAllWithDisambiguatedDuplicates()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"OptStructures_Multi_{Guid.NewGuid():N}");
            string subDir = Path.Combine(tempDir, Script.SupportSubfolderName);
            Directory.CreateDirectory(subDir);
            try
            {
                string clinicFile = Path.Combine(subDir, "Clinic_templates.txt");
                string userFile = Path.Combine(subDir, "jsmith_templates.txt");
                string brainFile = Path.Combine(subDir, "Brain.txt");

                File.WriteAllText(clinicFile,
                    "[H&N SIB]\nautocrop(0)\n\n" +
                    "[Prostate]\nzRectum = Rectum - PTV\n");
                File.WriteAllText(userFile,
                    "[H&N SIB]\nautocrop(1)\n\n" +
                    "[Lung]\nzRing = Ring(PTV, 2cm, -0.5cm) & BODY\n");
                File.WriteAllText(brainFile,
                    "[H&N SIB]\nautocrop(2)\n\n" +
                    "[Brain SRS]\nsrs_wire\n");

                string cfgPath = Path.Combine(subDir, Script.TemplatesConfigFileName);
                File.WriteAllText(cfgPath,
                    "# Multiple template files (loaded in parallel; keep all)\n" +
                    "TemplatesPath = Clinic_templates.txt\n" +
                    "TemplatesPath = missing_offline_share.txt\n" +
                    "TemplatesPath = jsmith_templates.txt\n" +
                    "Brain.txt\n");

                var resolvedPaths = Script.ResolveTemplatesFilePaths(tempDir);
                Assert.AreEqual(4, resolvedPaths.Count);

                var loaded = Script.LoadClinicTemplates(tempDir);
                Assert.AreEqual(6, loaded.Count);

                // Duplicates keep ALL entries in config order and append source labels
                Assert.AreEqual("H&N SIB (Clinic)", loaded[0].Name);
                Assert.AreEqual("autocrop(0)", loaded[0].Body);
                // Unique names remain clean without redundant suffix
                Assert.AreEqual("Prostate", loaded[1].Name);
                Assert.AreEqual("H&N SIB (jsmith)", loaded[2].Name);
                Assert.AreEqual("autocrop(1)", loaded[2].Body);
                Assert.AreEqual("Lung", loaded[3].Name);
                Assert.AreEqual("H&N SIB (Brain)", loaded[4].Name);
                Assert.AreEqual("autocrop(2)", loaded[4].Body);
                Assert.AreEqual("Brain SRS", loaded[5].Name);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }

        [TestMethod]
        public void TemplateAutocomplete_TriggersOnAtSignFiltersAndAppendsSafely()
        {
            var templates = new List<Script.TemplatePreset>
            {
                new Script.TemplatePreset { Name = "H&N SIB", Body = "autocrop(4%)" },
                new Script.TemplatePreset { Name = "Brain SRS", Body = "srs_wire" },
                new Script.TemplatePreset { Name = "Prostate", Body = "zRectum = Rectum - PTV" }
            };

            // Bare '@' triggers template list with empty query -> all templates returned
            string s1 = "@";
            Assert.IsTrue(Script.TryGetAutocompleteToken(s1, s1.Length, out int start1, out string p1, out _, out bool isTpl1));
            Assert.IsTrue(isTpl1);
            Assert.AreEqual(0, start1);
            Assert.AreEqual("", p1);
            Assert.AreEqual(3, Script.FilterTemplateAutocompleteItems(templates, p1).Count);

            // '@Brain S' spans spaces and matches 'Brain SRS'
            string s2 = "srs_wire\n@Brain S";
            Assert.IsTrue(Script.TryGetAutocompleteToken(s2, s2.Length, out int start2, out string p2, out _, out bool isTpl2));
            Assert.IsTrue(isTpl2);
            Assert.AreEqual(9, start2);
            Assert.AreEqual("Brain S", p2);
            var matched = Script.FilterTemplateAutocompleteItems(templates, p2);
            Assert.AreEqual(1, matched.Count);
            Assert.AreEqual("Brain SRS  [template]", matched[0].DisplayText);
            Assert.AreEqual("srs_wire", matched[0].InsertText);

            // Append helper preserves existing formulas
            Assert.AreEqual("srs_wire", Script.BuildAppendedTemplateText("", "srs_wire"));
            string appended = Script.BuildAppendedTemplateText("autocrop(4%)", "srs_wire");
            Assert.AreEqual("autocrop(4%)" + Environment.NewLine + Environment.NewLine + "srs_wire", appended);
        }

        [TestMethod]
        public void IsodoseCommand_EnforcesSingleParameterAndDynamicPlanAutocompleteOrder()
        {
            // Single parameter and default succeed
            Assert.IsTrue(_script.TryParseIsodoseCommandArgs("isodose", out var defSpec, out _));
            Assert.AreEqual(100.0, defSpec.Value, 1e-6);

            Assert.IsTrue(_script.TryParseIsodoseCommandArgs("isodose(105%)", out var p105, out _));
            Assert.AreEqual(105.0, p105.Value, 1e-6);

            Assert.IsTrue(_script.TryParseIsodoseCommandArgs("isodose(dose = 30Gy)", out var d30, out _));
            Assert.AreEqual(30.0, d30.Value, 1e-6);

            // Multi-level comma-separated list is rejected cleanly
            Assert.IsFalse(_script.TryParseIsodoseCommandArgs("isodose(50%, 95%, 100%)", out _, out string multiErr));
            Assert.IsTrue(multiErr.Contains("at most 1 dose value"));

            // Compact 4-item clinical list with active plan's 100% absolute dose (e.g., 5000cGy)
            var items = new List<Script.AutocompleteItem>();
            Script.AddBuiltInAutocompleteItems(items, plan100PercentCgy: 5000.0);

            var matches = Script.FilterAutocompleteItems(items, "iso", "iso");
            Assert.AreEqual(4, matches.Count);
            Assert.AreEqual("isodose(107%)", matches[0].InsertText);
            Assert.AreEqual("isodose(100%)", matches[1].InsertText);
            Assert.AreEqual("isodose(95%)", matches[2].InsertText);
            Assert.AreEqual("isodose(5000cGy)", matches[3].InsertText);
            Assert.AreEqual("isodose(5000cGy)  [plan 100% dose]", matches[3].DisplayText);
        }

        [TestMethod]
        public void PickRandomColor_ExcludesGrayAndTargetColorsAndDoesNotRepeatWithinFullCycle()
        {
            var forbidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Gray", "Grey", "Black", "White", "Red", "Orange" };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < Script.RandomColorNames.Length; i++)
            {
                Color c = _script.PickRandomColor(out string name);
                Assert.IsFalse(forbidden.Contains(name), $"Color '{name}' should not be in the random non-target pool.");
                Assert.IsTrue(seen.Add(name), $"Color '{name}' repeated before exhausting the {Script.RandomColorNames.Length}-color pool.");
                Assert.AreNotEqual(Colors.Transparent, c);
            }

            Assert.AreEqual(Script.RandomColorNames.Length, seen.Count);
        }

        // =====================================================================
        // 11. Autocomplete Upgrades: Bracket Options, Defined-Above, AsymMargin/CI, Empty Exclusion & Ctrl+Space
        // =====================================================================
        [TestMethod]
        public void BracketOptionsAutocomplete_SuggestsKeysAndValuesInsideBrackets()
        {
            // Right after '[' -> OptionKey context lists all 5 option keys
            string s1 = "PTV = CTV + 5mm [";
            Assert.IsTrue(Script.TryGetAutocompleteContext(s1, s1.Length, allowEmpty: false, out int start1, out string p1, out _, out var ctx1, out _));
            Assert.AreEqual(Script.AutocompleteContext.OptionKey, ctx1);
            Assert.AreEqual("", p1);
            Assert.AreEqual(s1.Length, start1);
            var keys = Script.FilterOptionKeyAutocompleteItems(p1);
            Assert.AreEqual(5, keys.Count);
            Assert.AreEqual("High_Resolution=true", keys[0].InsertText);
            Assert.IsTrue(keys.Exists(k => k.InsertText == "Type=" && k.AutoRetriggerAfterAccept));
            Assert.IsTrue(keys.Exists(k => k.InsertText == "Color=" && k.AutoRetriggerAfterAccept));

            // Inside 'Type=' -> OptionValue context lists DICOM types
            string s2 = "PTV = CTV + 5mm [Type=";
            Assert.IsTrue(Script.TryGetAutocompleteContext(s2, s2.Length, allowEmpty: false, out _, out string p2, out _, out var ctx2, out string key2));
            Assert.AreEqual(Script.AutocompleteContext.OptionValue, ctx2);
            Assert.AreEqual("Type", key2);
            var typeVals = Script.FilterOptionValueAutocompleteItems(key2, p2);
            Assert.IsTrue(typeVals.Exists(v => v.InsertText == "PTV"));
            Assert.IsTrue(typeVals.Exists(v => v.InsertText == "AVOIDANCE"));

            // Second option after comma: ', Color=Cy' -> filters to Cyan
            string s3 = "optOAR = OAR - PTV [Type=AVOIDANCE, Color=Cy";
            Assert.IsTrue(Script.TryGetAutocompleteContext(s3, s3.Length, allowEmpty: false, out _, out string p3, out _, out var ctx3, out string key3));
            Assert.AreEqual(Script.AutocompleteContext.OptionValue, ctx3);
            Assert.AreEqual("Color", key3);
            var colorVals = Script.FilterOptionValueAutocompleteItems(key3, p3);
            Assert.AreEqual(1, colorVals.Count);
            Assert.AreEqual("Cyan", colorVals[0].InsertText);

            // After closing ']' -> back to Normal context
            string s4 = "PTV = CTV + 5mm [Type=PTV] ";
            Assert.IsFalse(Script.TryGetAutocompleteContext(s4, s4.Length, allowEmpty: false, out _, out _, out _, out _, out _));
        }

        [TestMethod]
        public void ExtractDefinedStructureItems_SuggestsEarlierLineLhsStructures()
        {
            string editorText =
                "PTV_All = PTV1 + PTV2\n" +
                "\"My Ring\" = Ring(PTV_All, outer=15mm, inner=0mm) & BODY\n" +
                "# Commented = PTV1\n" +
                "zOAR = OAR - PTV_";

            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "PTV1", "PTV2", "OAR", "BODY" };
            var defined = Script.ExtractDefinedStructureItems(editorText, editorText.Length, existing);

            Assert.AreEqual(2, defined.Count);
            Assert.AreEqual("PTV_All", defined[0].MatchText);
            Assert.AreEqual("PTV_All", defined[0].InsertText);
            Assert.AreEqual("PTV_All  (defined above)", defined[0].DisplayText);
            Assert.AreEqual("My Ring", defined[1].MatchText);
            Assert.AreEqual("\"My Ring\"", defined[1].InsertText);
        }

        [TestMethod]
        public void AsymMarginTwoChoices_SmartCiPrefill_ExcludesEmptyStructures_AndCtrlSpaceForceShow()
        {
            var items = new List<Script.AutocompleteItem>();
            Script.AddStructureAutocompleteItems(items, new[]
            {
                Tuple.Create("Parotid_Empty", false),
                Tuple.Create("Parotid_R", true),
                Tuple.Create("Spinal Cord", true)
            });
            Script.AddBuiltInAutocompleteItems(items, plan100PercentCgy: 5000.0, singlePtvId: "PTV3500_ENT");

            // AsymMargin offers 2 direct choices: Outer [expand], Inner [shrink]
            var asymMatches = Script.FilterAutocompleteItems(items, "Asym", "Asym");
            Assert.AreEqual(2, asymMatches.Count);
            Assert.IsTrue(asymMatches[0].DisplayText.Contains("Outer") && asymMatches[0].DisplayText.Contains("[expand]"));
            Assert.IsTrue(asymMatches[1].DisplayText.Contains("Inner") && asymMatches[1].DisplayText.Contains("[shrink]"));

            // CI smart pre-fill uses single PTV exact name and its extracted dose (3500cGy)
            var ciForced = Script.FilterAutocompleteItems(items, "CI", "CI", forceShow: true);
            Assert.AreEqual(1, ciForced.Count);
            Assert.AreEqual("CI(PTV=PTV3500_ENT, Dose=3500cGy)", ciForced[0].InsertText);

            // Empty structures are excluded from the autocomplete ListBox
            var parotidMatches = Script.FilterAutocompleteItems(items, "Parotid", "Parotid");
            Assert.AreEqual(1, parotidMatches.Count);
            Assert.AreEqual("Parotid_R", parotidMatches[0].MatchText);
            Assert.IsFalse(items.Exists(x => x.MatchText == "Parotid_Empty"));

            // Contoured structures with spaces are auto-quoted
            var cordMatches = Script.FilterAutocompleteItems(items, "Spinal", "Spinal");
            Assert.AreEqual(1, cordMatches.Count);
            Assert.AreEqual("\"Spinal Cord\"", cordMatches[0].InsertText);

            // Ctrl+Space forceShow=true on empty prefix returns all non-empty items
            var allForced = Script.FilterAutocompleteItems(items, "", "", forceShow: true);
            Assert.IsTrue(allForced.Count > 5);
            Assert.IsFalse(allForced.Exists(x => x.MatchText == "Parotid_Empty"));
        }

        [TestMethod]
        public void FindUnidentifiedVariableSpans_HighlightsMissingAndEmptyRhsVarsWhileIgnoringValidAndEarlierDefs()
        {
            var ctx = new Script.EditorValidationContext();
            ctx.ContouredIds.Add("BODY");
            ctx.ExactContouredIds.Add("BODY");
            ctx.ContouredIds.Add("Brainstem");
            ctx.ExactContouredIds.Add("Brainstem");
            ctx.ContouredIds.Add("PTV7000_HN");
            ctx.ExactContouredIds.Add("PTV7000_HN");
            ctx.ValidWildcards.Add("PTV");
            ctx.AutoCropOutputs.Add("zPTV5660_opt");

            string editorText =
                "# Comment with MissingCommentVar\r\n" +
                "autocrop(0)\r\n" +
                "srs_wire\r\n" +
                "zParotid_L = Parotid_L - (PTV* + 3mm) [Color=Cyan]\r\n" +
                "zCord_PRV = \"Spinal Cord\" + 5mm\r\n" +
                "zUseEarlier = zParotid_L + zPTV5660_opt + NS_Wires + Body_Identify\r\n" +
                "zRing = Ring(Brainstem, outer=2cm, inner=-0.5cm) & BODY\r\n" +
                "zAsym = AsymMargin(CTV*, Outer, L=5mm, P=3mm)\r\n" +
                "zIso = isodose(105%) & PTV7000_HN\r\n" +
                "CI(PTV=ptv7000_hn, Dose=70Gy)\r\n";

            var spans = Script.FindUnidentifiedVariableSpans(editorText, ctx);
            var highlighted = new List<string>();
            foreach (var sp in spans)
            {
                highlighted.Add(editorText.Substring(sp.Start, sp.Length));
            }

            // Should highlight ONLY: Parotid_L, "Spinal Cord", CTV* (no CTV contoured), and ptv7000_hn (wrong case for CI)
            Assert.AreEqual(4, highlighted.Count, "Highlighted: " + string.Join(", ", highlighted));
            Assert.AreEqual("Parotid_L", highlighted[0]);
            Assert.AreEqual("\"Spinal Cord\"", highlighted[1]);
            Assert.AreEqual("CTV*", highlighted[2]);
            Assert.AreEqual("ptv7000_hn", highlighted[3]);

            // Calm typing: suppress highlight on a token while caret is at its exact end
            string typingText = "zOpt = Paro";
            var typingSpans = Script.FindUnidentifiedVariableSpans(typingText, ctx, activeTypingCaret: typingText.Length);
            Assert.AreEqual(0, typingSpans.Count);

            // Once user adds space after Paro, it highlights immediately
            string afterSpace = "zOpt = Paro ";
            var afterSpaceSpans = Script.FindUnidentifiedVariableSpans(afterSpace, ctx, activeTypingCaret: afterSpace.Length);
            Assert.AreEqual(1, afterSpaceSpans.Count);
            Assert.AreEqual("Paro", afterSpace.Substring(afterSpaceSpans[0].Start, afterSpaceSpans[0].Length));
        }
    }
}
