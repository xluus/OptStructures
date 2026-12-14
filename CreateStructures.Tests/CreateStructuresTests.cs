using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using VMS.TPS;
using VMS.TPS.Common.Model.Types;

namespace CreateStructures.Tests
{
    [TestClass]
    public class CreateStructuresTests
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
        // 4. PTV Dose Extraction, CI Dose Parsing & 16-Char ID Indexing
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
        public void BuildIndexedStructureId_Respects16CharLimit()
        {
            Assert.AreEqual("D100%1", _script.BuildIndexedStructureId("D100%", 1));
            Assert.AreEqual("D2500cGy1", _script.BuildIndexedStructureId("D2500cGy", 1));

            string capped = _script.BuildIndexedStructureId("VeryLongStructureName", 12);
            Assert.AreEqual(16, capped.Length);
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

            // Ring with named args
            var rAst = new Script.ExprParser(_script.Tokenize("Ring(PTV, inner=0.5cm, outer=2cm)")).ParseExpression() as Script.RingNode;
            Assert.IsNotNull(rAst);
            Assert.AreEqual(5.0, rAst.InnerMm, 1e-6);
            Assert.AreEqual(20.0, rAst.OuterMm, 1e-6);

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
    }
}
