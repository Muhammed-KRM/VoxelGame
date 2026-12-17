#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz 3.4 (Paket 3C) Sozlesme Testleri:
    /// - T_RC1: Nurse-Saul (ASTM C1074) 20 C'de 90s yan kalip sokumu, 300s doseme dikmesi sokumu ve erken sokumde cokme
    /// - T_RC2: Sifir ve alti (-2 C) sogukta hidratasyon don kilidi
    /// - T_RC3: Vibrator uygulanmamis betonun %55 tavan dayanimda kalmasi ve yuk altinda kirilmasi
    /// - T_RC4: ReinforcedConcretePlanEmitter (Betonarme + Celik Iskelet) cok katli plan, DAG ve genis aciklik (<= 8.50m) analizi
    /// </summary>
    [TestFixture]
    public sealed class ConcreteAndSteelContractTests
    {
        [Test]
        public void T_RC1_NurseSaul_90sAllowsSideFormwork_300sAllowsSlabShoringStrip()
        {
            float maturity = 0f;
            float cure = 0f;
            byte flags = (byte)TemporarySupportFlags.IsVibratedConcrete;

            // 20 C x 90s = 1800 / 8000 = 0.225 -> yan kalip sokulebilir (>= 0.22), doseme dikmesi sokulemez (< 0.75)
            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(
                ref maturity, ref cure, ref flags,
                ambientTempCelsius: 20f, gameDeltaSeconds: 90f, isCreative: false);

            Assert.That(maturity, Is.EqualTo(1800f).Within(1e-2f));
            Assert.That(cure, Is.EqualTo(0.225f).Within(1e-3f));
            Assert.That(TimberStaticEquilibriumSolver.CanStripConcreteFormworkOrShoring(isSlabShoringProp: false, cure), Is.True,
                "90s at 20C must allow stripping side formwork.");
            Assert.That(TimberStaticEquilibriumSolver.CanStripConcreteFormworkOrShoring(isSlabShoringProp: true, cure), Is.False,
                "90s at 20C must NOT allow stripping slab shoring props.");

            // Fizik adasi dogrulamasi: doseme alti TelescopicShoringProp varken ayakta kalir, 90s'de dikme sokulunce coker!
            var solver = new TimberStaticEquilibriumSolver();
            var colA = RigidStructurePiece.Create(1u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 3.0f, 0.36f, new Vector3(-2.0f, 1.5f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            colA.Flags |= 2;
            colA.MassKg = 900f;

            var colB = RigidStructurePiece.Create(2u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 3.0f, 0.36f, new Vector3(2.0f, 1.5f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            colB.Flags |= 2;
            colB.MassKg = 900f;

            var prop = RigidStructurePiece.Create(3u, RigidTimberPieceKind.ShoringProp, TimberWoodSpecies.Oak, 2.95f, 0.12f, new Vector3(0f, 1.475f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            prop.Flags |= 2;
            prop.MassKg = 35f;

            var slab = RigidStructurePiece.Create(4u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 4.0f, 0.30f, new Vector3(0f, 3.0f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            slab.HalfExtents = new Vector3(2.0f, 0.12f, 1.5f);
            slab.MassKg = 1400f;

            RigidStructurePiece[] withPropPieces = { colA, colB, prop, slab };
            CornerBond4Interface[] withPropBonds =
            {
                ReducedAemBondEvaluator.CreateInterface(1u, in colA, in slab, new Vector3(-2.0f, 3.0f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(2u, in colB, in slab, new Vector3(2.0f, 3.0f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(3u, in prop, in slab, new Vector3(0f, 2.95f, 0f), Vector3.UnitY, 0.08f, 0.08f, TimberJoineryKind.SteelTorqueBolt)
            };
            byte[] mats = { MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.Steel, MaterialIdCatalog.WetPortlandConcrete };
            byte[] roles = { (byte)StructuralElementRole.TimberRingBeam, (byte)StructuralElementRole.TimberRingBeam, (byte)StructuralElementRole.TelescopicShoringProp, (byte)StructuralElementRole.TimberRingBeam };
            byte[] mortars = { (byte)MortarType.PortlandConcrete, (byte)MortarType.PortlandConcrete, (byte)MortarType.None, (byte)MortarType.PortlandConcrete };
            float[] cures = { 1f, 1f, 1f, cure };
            byte[] tFlags = { 0, 0, (byte)TemporarySupportFlags.TemporarySupport, flags };

            int wokenWithProp = solver.EvaluateDirtyIslandWithSnow(
                0, withPropPieces, Span<SoilEmbedProfile>.Empty, withPropBonds, Vector3.Zero, 1L, 0f,
                mats, roles, mortars, cures, tFlags);
            Assert.That(wokenWithProp, Is.EqualTo(0), "Fresh concrete slab supported by TelescopicShoringProp must stand.");

            // Dikmeyi 90s'de (cure = 0.225 < 0.75) erken sok!
            withPropPieces[2].State = RigidTimberState.DynamicActive;
            withPropBonds[2].IsActive = 0;

            int wokenEarlyStrip = solver.EvaluateDirtyIslandWithSnow(
                0, withPropPieces, Span<SoilEmbedProfile>.Empty, withPropBonds, Vector3.Zero, 2L, 0f,
                mats, roles, mortars, cures, tFlags);
            Assert.That(wokenEarlyStrip, Is.GreaterThanOrEqualTo(1), "Stripping shoring prop at 90s (cure < 0.75) must collapse uncured concrete slab.");
            Assert.That(withPropPieces[3].State, Is.EqualTo(RigidTimberState.DynamicActive));

            // 210s daha bekle -> toplam 300s -> cure = 0.75 -> dikme guvenle sokulebilir!
            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(
                ref maturity, ref cure, ref flags,
                ambientTempCelsius: 20f, gameDeltaSeconds: 210f, isCreative: false);
            Assert.That(cure, Is.EqualTo(0.75f).Within(1e-3f));
            Assert.That(TimberStaticEquilibriumSolver.CanStripConcreteFormworkOrShoring(isSlabShoringProp: true, cure), Is.True,
                "300s at 20C must allow stripping slab shoring props.");

            RigidStructurePiece[] strippedAt300s = { colA, colB, slab };
            strippedAt300s[2].State = RigidTimberState.StaticAnchored;
            CornerBond4Interface[] strippedBonds =
            {
                ReducedAemBondEvaluator.CreateInterface(10u, in colA, in strippedAt300s[2], new Vector3(-2.0f, 3.0f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(11u, in colB, in strippedAt300s[2], new Vector3(2.0f, 3.0f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.ConcreteMonolithicPour)
            };
            byte[] mats300 = { MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.CuredReinforcedConcrete };
            byte[] roles300 = { (byte)StructuralElementRole.TimberRingBeam, (byte)StructuralElementRole.TimberRingBeam, (byte)StructuralElementRole.TimberRingBeam };
            byte[] mortars300 = { (byte)MortarType.PortlandConcrete, (byte)MortarType.PortlandConcrete, (byte)MortarType.PortlandConcrete };
            float[] cures300 = { 1f, 1f, cure };
            byte[] tFlags300 = { 0, 0, flags };

            int wokenAt300s = solver.EvaluateDirtyIslandWithSnow(
                0, strippedAt300s, Span<SoilEmbedProfile>.Empty, strippedBonds, Vector3.Zero, 3L, 0f,
                mats300, roles300, mortars300, cures300, tFlags300);
            Assert.That(wokenAt300s, Is.EqualTo(0), "At 300s (cure >= 0.75), concrete slab must stand without shoring props.");
        }

        [Test]
        public void T_RC2_SubZeroFrostFreezesConcreteMaturity()
        {
            float maturity = 1200f;
            float cure = 0.15f;
            byte flags = (byte)TemporarySupportFlags.IsVibratedConcrete;

            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(
                ref maturity, ref cure, ref flags,
                ambientTempCelsius: -2.0f, gameDeltaSeconds: 300f, isCreative: false);

            Assert.That(maturity, Is.EqualTo(1200f).Within(1e-4f), "Sub-zero ambient temperature must freeze Nurse-Saul maturity M(t).");
            Assert.That(cure, Is.EqualTo(0.15f).Within(1e-4f), "Sub-zero ambient temperature must freeze concrete cure ratio.");

            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(
                ref maturity, ref cure, ref flags,
                ambientTempCelsius: 0.0f, gameDeltaSeconds: 180f, isCreative: false);
            Assert.That(maturity, Is.EqualTo(1200f).Within(1e-4f), "At datum T0 = 0C, concrete hydration must remain frozen.");
        }

        [Test]
        public void T_RC3_UnvibratedConcreteCapsStrengthAt55Percent()
        {
            float unvibratedMaturity = 0f;
            float unvibratedCure = 0f;
            byte unvibratedFlags = (byte)TemporarySupportFlags.None;

            // 20 C x 600s = 12000 (8000 tavanini asar) ama vibrator olmadigi icin cure <= 0.55f kalir!
            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(
                ref unvibratedMaturity, ref unvibratedCure, ref unvibratedFlags,
                ambientTempCelsius: 20f, gameDeltaSeconds: 600f, isCreative: false);

            Assert.That(unvibratedCure, Is.EqualTo(0.55f).Within(1e-3f),
                "Unvibrated concrete must cap cure/strength ratio at 0.55f due to internal segregation.");

            // Agir yuk altinda vibratorsuz (0.55f) beton CompressionCrush ile kirilirken, vibratorlu (1.0f) ayakta kalir!
            float heavyLoadN = 5.40e6f; // ~0.12 m2 mesnet alaninda 45 MPa -> 48 MPa tam beton (1.0) tasir, 0.55 kur (~35.5 MPa) ezilir!
            float areaM2 = 0.12f;

            MasonryStabilityOutcome unvibratedOutcome = TimberStaticEquilibriumSolver.EvaluateMasonryPieceStability(
                StructuralElementRole.TimberRingBeam,
                MaterialIdCatalog.CuredReinforcedConcrete,
                MortarType.PortlandConcrete,
                unvibratedCure,
                isGroundAnchored: true,
                accumulatedLoadN: heavyLoadN,
                bearingAreaM2: areaM2,
                clearSpanMeters: 0f,
                hasLintelOrArchSupport: true,
                hasCenteringOrFormwork: true,
                hasKeystoneLocked: false);
            Assert.That(unvibratedOutcome, Is.EqualTo(MasonryStabilityOutcome.CompressionCrush),
                "Unvibrated concrete capped at 55% cure must crush under heavy compressive load.");

            float vibratedMaturity = 0f;
            float vibratedCure = 0f;
            byte vibratedFlags = (byte)TemporarySupportFlags.IsVibratedConcrete;
            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(
                ref vibratedMaturity, ref vibratedCure, ref vibratedFlags,
                ambientTempCelsius: 20f, gameDeltaSeconds: 600f, isCreative: false);
            Assert.That(vibratedCure, Is.EqualTo(1.0f).Within(1e-4f));

            MasonryStabilityOutcome vibratedOutcome = TimberStaticEquilibriumSolver.EvaluateMasonryPieceStability(
                StructuralElementRole.TimberRingBeam,
                MaterialIdCatalog.CuredReinforcedConcrete,
                MortarType.PortlandConcrete,
                vibratedCure,
                isGroundAnchored: true,
                accumulatedLoadN: heavyLoadN,
                bearingAreaM2: areaM2,
                clearSpanMeters: 0f,
                hasLintelOrArchSupport: true,
                hasCenteringOrFormwork: true,
                hasKeystoneLocked: false);
            Assert.That(vibratedOutcome, Is.EqualTo(MasonryStabilityOutcome.Valid),
                "Vibrated concrete reaching 100% maturity must withstand the same load.");
        }

        [Test]
        public void T_RC4_ReinforcedConcreteAndSteelFrameEmitters_ProduceValidMultiStoryPlansAndDag()
        {
            var graph = new ModularBuildingPlanGraph();
            var probe = default(FlatTerrainProbe);
            graph.Clear();
            Assert.That(graph.TrySetBuildingSchool(BuildingSchoolPlanKind.ReinforcedConcrete), Is.True);

            // 6.40m x 6.40m (4x4 yarim-hucre) genis aciklikli 2 katli yapi (ahsap 4.20m limitini asar!)
            Assert.That(graph.TryAddRoomRectFullHeightToStory(1, new CellCoord(0, 0), new CellCoord(3, 3), in probe), Is.True);
            graph.AutoEnsureStairwellsForAllStories();
            graph.RebuildTopologyAndPostsSinglePass(in probe);

            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var emitter = new ReinforcedConcretePlanEmitter();
            var elements = new List<PlanElementEmit>(512);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(16);
            var macros = new List<PlannerMacroVolume>(512);
            var dagEmits = new List<StructuredPlanEmit>(512);
            var dagEdges = new List<DagEdgePair>(1024);
            var dag = new BlueprintDependencyDag(1024, 2048);

            // 1) Betonarme Modu (IsSteelFrameVariant == false)
            emitter.IsSteelFrameVariant = false;
            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macros, dagEmits, dagEdges);

            Assert.That(elements.Count, Is.GreaterThan(20));
            Assert.That(emitter.LastEmittedFormworkCount, Is.GreaterThan(0), "Concrete mode must emit column formwork panels.");
            Assert.That(emitter.LastEmittedShoringPropCount, Is.GreaterThan(0), "Concrete mode must emit slab TelescopicShoringProp grid.");

            int deepPits = 0;
            int shoringNodes = 0;
            int raftSlabNodes = 0;
            int formworkNodes = 0;
            int rebarNodes = 0;
            int rcColNodes = 0;
            int rcSlabNodes = 0;
            int brickInfillNodes = 0;
            int woodenGableRafterNodes = 0;

            for (int i = 0; i < dagEmits.Count; i++)
            {
                if (dagEmits[i].Layer == DagLayer.L0_FoundationPit)
                {
                    deepPits++;
                    Assert.That(dagEmits[i].PlannedEmbedDepthM, Is.GreaterThanOrEqualTo(0.70f));
                }
            }
            for (int i = 0; i < elements.Count; i++)
            {
                switch (elements[i].Kind)
                {
                    case PlanElementKind.ConcreteFoundationSlab: raftSlabNodes++; break;
                    case PlanElementKind.FormworkPanel: formworkNodes++; break;
                    case PlanElementKind.RebarCage: rebarNodes++; break;
                    case PlanElementKind.ConcreteColumn: rcColNodes++; break;
                    case PlanElementKind.ShoringProp: shoringNodes++; break;
                    case PlanElementKind.ConcreteSlabDeck: rcSlabNodes++; break;
                    case PlanElementKind.MasonryWallBlock: brickInfillNodes++; break;
                    case PlanElementKind.Rafter: woodenGableRafterNodes++; break;
                }
            }
            Assert.That(deepPits, Is.GreaterThanOrEqualTo(4));
            Assert.That(raftSlabNodes, Is.GreaterThan(0), "RC must emit ConcreteFoundationSlab.");
            Assert.That(formworkNodes, Is.GreaterThan(0), "RC must emit FormworkPanel.");
            Assert.That(rebarNodes, Is.GreaterThan(0), "RC must emit RebarCage.");
            Assert.That(rcColNodes, Is.GreaterThan(0), "RC must emit ConcreteColumn.");
            Assert.That(shoringNodes, Is.GreaterThan(0), "RC must emit ShoringProp.");
            Assert.That(rcSlabNodes, Is.GreaterThan(0), "RC must emit ConcreteSlabDeck.");
            Assert.That(brickInfillNodes, Is.GreaterThan(0), "RC must emit non-load-bearing brick MasonryWallBlock infill.");
            Assert.That(woodenGableRafterNodes, Is.EqualTo(0), "RC FlatTerrace default roof must emit 0 wooden rafters.");

            dag.BuildFromStructuredEmit(dagEmits.ToArray(), dagEdges.ToArray());
            Assert.That(dag.NodeCount, Is.EqualTo(dagEmits.Count));
            Assert.That(dag.ReadyDigCount, Is.EqualTo(deepPits));

            // Brick infill walls must depend on frame beam / upper skeleton in the DAG (cannot unlock before frame!)
            bool foundFrameToInfillEdge = false;
            for (int e = 0; e < dagEdges.Count; e++)
            {
                DagEdgePair edge = dagEdges[e];
                if ((uint)edge.ParentNodeId >= (uint)dagEmits.Count || (uint)edge.ChildNodeId >= (uint)dagEmits.Count) continue;
                var pre = dagEmits[edge.ParentNodeId];
                var dep = dagEmits[edge.ChildNodeId];
                if (pre.ElementKind == PlanElementKind.FloorBeam && dep.ElementKind == PlanElementKind.MasonryWallBlock)
                {
                    foundFrameToInfillEdge = true;
                    break;
                }
            }
            Assert.That(foundFrameToInfillEdge, Is.True, "RC brick infill walls must depend on frame beams in DAG.");

            BlueprintPlanSummary concreteSummary = AnalyzeEmittedPlan(elements, BuildingSchoolPlanKind.ReinforcedConcrete);
            Assert.That(concreteSummary.WillStand, Is.True, $"Concrete plan failed: {TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary()}");
            Assert.That(concreteSummary.CollapseCount, Is.EqualTo(0), TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary());

            // 2) Celik Iskelet Modu (IsSteelFrameVariant == true): dikmesiz + X ruzgar gergisi
            Assert.That(graph.TrySetSteelFrameVariant(true), Is.True);
            emitter.IsSteelFrameVariant = true;
            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macros, dagEmits, dagEdges);

            Assert.That(elements.Count, Is.GreaterThan(20));
            Assert.That(emitter.LastEmittedFormworkCount, Is.EqualTo(0), "Steel frame mode must NOT emit FormworkPanel.");
            Assert.That(emitter.LastEmittedShoringPropCount, Is.EqualTo(0), "Steel frame mode must NOT emit TelescopicShoringProp.");
            Assert.That(emitter.LastEmittedSteelBraceCount, Is.GreaterThan(0), "Steel frame mode must emit diagonal X wind bracing.");

            int steelShoringNodes = 0;
            int steelColNodes = 0;
            int steelBraceNodes = 0;
            int steelBraceMacroCount = 0;
            for (int i = 0; i < elements.Count; i++)
            {
                if (elements[i].Kind == PlanElementKind.ShoringProp) steelShoringNodes++;
                if (elements[i].Kind == PlanElementKind.SteelHColumn) steelColNodes++;
                if (elements[i].Kind == PlanElementKind.SteelXBrace) steelBraceNodes++;
            }
            for (int i = 0; i < macros.Count; i++)
            {
                if (macros[i].Kind == PlanElementKind.SteelXBrace) steelBraceMacroCount++;
            }
            Assert.That(steelShoringNodes, Is.EqualTo(0));
            Assert.That(steelColNodes, Is.GreaterThan(0));
            Assert.That(steelBraceNodes, Is.GreaterThan(0));
            Assert.That(steelBraceMacroCount, Is.EqualTo(steelBraceNodes), "All SteelXBrace elements must appear in macroVolumes for hologram visibility.");

            dag.BuildFromStructuredEmit(dagEmits.ToArray(), dagEdges.ToArray());
            Assert.That(dag.NodeCount, Is.EqualTo(dagEmits.Count));

            BlueprintPlanSummary steelSummary = AnalyzeEmittedPlan(elements, BuildingSchoolPlanKind.ReinforcedConcrete);
            Assert.That(steelSummary.WillStand, Is.True, $"Steel frame plan failed: {TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary()}");
            Assert.That(steelSummary.CollapseCount, Is.EqualTo(0), TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary());

            // 3) SteelTorqueBolt fizik adasi testi
            var solver = new TimberStaticEquilibriumSolver();
            var hColA = RigidStructurePiece.Create(21u, RigidTimberPieceKind.Post, TimberWoodSpecies.Ironwood, 3.0f, 0.30f, new Vector3(-3.0f, 1.5f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            hColA.Flags |= 2;
            hColA.MassKg = 450f;
            var hColB = RigidStructurePiece.Create(22u, RigidTimberPieceKind.Post, TimberWoodSpecies.Ironwood, 3.0f, 0.30f, new Vector3(3.0f, 1.5f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            hColB.Flags |= 2;
            hColB.MassKg = 450f;
            var hGirder = RigidStructurePiece.Create(23u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 6.0f, 0.24f, new Vector3(0f, 3.0f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f), RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            hGirder.MassKg = 320f;
            var hDeck = RigidStructurePiece.Create(24u, RigidTimberPieceKind.SteelDeck, TimberWoodSpecies.Ironwood, 6.0f, 0.07f, new Vector3(0f, 3.16f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            hDeck.HalfExtents = new Vector3(3.0f, 0.035f, 1.6f);
            hDeck.MassKg = 240f;

            RigidStructurePiece[] steelPieces = { hColA, hColB, hGirder, hDeck };
            CornerBond4Interface[] steelBonds =
            {
                ReducedAemBondEvaluator.CreateInterface(21u, in hColA, in hGirder, new Vector3(-3.0f, 3.0f, 0f), Vector3.UnitY, 0.15f, 0.15f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(22u, in hColB, in hGirder, new Vector3(3.0f, 3.0f, 0f), Vector3.UnitY, 0.15f, 0.15f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(23u, in hGirder, in hDeck, new Vector3(0f, 3.12f, 0f), Vector3.UnitY, 0.15f, 0.15f, TimberJoineryKind.SteelTorqueBolt)
            };
            int steelWoken = solver.EvaluateDirtyIsland(0, steelPieces, Span<SoilEmbedProfile>.Empty, steelBonds, Vector3.Zero, 1L);
            Assert.That(steelWoken, Is.EqualTo(0), "SteelTorqueBolt H-beam girder + corrugated deck must stand.");

            // 4) HousePlanGraph geriye donuk Emit testi
            var legacyGraph = new HousePlanGraph();
            legacyGraph.CreateFromTwoCorners(new Vector2(-3f, -3f), new Vector2(3f, 3f), FootprintPreset.Rectangle4, baseGroundY: 10f);
            legacyGraph.SetStoryCount(2);
            var legacyEls = new List<PlanElementEmit>(128);
            var legacyZones = new List<PlanCoverageZoneSpec>(8);
            var legacyOpens = new List<PlanOpeningEmit>(4);
            emitter.Emit(legacyGraph, legacyEls, legacyZones, legacyOpens);
            Assert.That(legacyEls.Count, Is.GreaterThan(0));
        }

        [Test]
        public void T_RC5_AllSchoolsArchitecturalContrast_160x144_ThreeStory_StandsCleanly()
        {
            var probe = default(FlatTerrainProbe);
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var elements = new List<PlanElementEmit>(1024);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(16);
            var macros = new List<PlannerMacroVolume>(1024);
            var dagEmits = new List<StructuredPlanEmit>(1024);
            var dagEdges = new List<DagEdgePair>(2048);

            // 16.0m x 14.4m (10 x 9 hucre), 3 katli dev yapi
            var logGraph = new ModularBuildingPlanGraph();
            Assert.That(logGraph.TryAddRoomRectFullHeightToStory(2, new CellCoord(0, 0), new CellCoord(9, 8), in probe), Is.True);
            int logPosts = logGraph.Posts.Count;

            var stoneGraph = new ModularBuildingPlanGraph();
            Assert.That(stoneGraph.TrySetBuildingSchool(BuildingSchoolPlanKind.StoneMasonry), Is.True);
            Assert.That(stoneGraph.TryAddRoomRectFullHeightToStory(2, new CellCoord(0, 0), new CellCoord(9, 8), in probe), Is.True);
            int stoneWallPosts = 0;
            for (int i = 0; i < stoneGraph.Posts.Count; i++)
            {
                if ((stoneGraph.Posts[i].Roles & (PostRoleFlags.InteriorGridSupport | PostRoleFlags.PorchColumn)) == 0)
                    stoneWallPosts++;
            }

            var rcGraph = new ModularBuildingPlanGraph();
            Assert.That(rcGraph.TrySetBuildingSchool(BuildingSchoolPlanKind.ReinforcedConcrete), Is.True);
            Assert.That(rcGraph.TryAddRoomRectFullHeightToStory(2, new CellCoord(0, 0), new CellCoord(9, 8), in probe), Is.True);
            rcGraph.AutoEnsureStairwellsForAllStories();
            int rcColumns = rcGraph.Posts.Count;

            var steelGraph = new ModularBuildingPlanGraph();
            Assert.That(steelGraph.TrySetBuildingSchool(BuildingSchoolPlanKind.ReinforcedConcrete), Is.True);
            Assert.That(steelGraph.TrySetSteelFrameVariant(true), Is.True);
            Assert.That(steelGraph.TryAddRoomRectFullHeightToStory(2, new CellCoord(0, 0), new CellCoord(9, 8), in probe), Is.True);
            steelGraph.AutoEnsureStairwellsForAllStories();
            int steelColumns = steelGraph.Posts.Count;

            Assert.That(logPosts, Is.GreaterThanOrEqualTo(30), "LogPostAndFill dense 3.2m grid should have >= 30 posts on 16x14.4m.");
            Assert.That(rcColumns, Is.LessThanOrEqualTo(20), "ReinforcedConcrete 6.4m bay grid should have <= 20 sparse columns.");
            Assert.That(steelColumns, Is.LessThanOrEqualTo(12), "SteelFrame 8.0m bay grid should have <= 12 columns.");
            Assert.That(rcColumns, Is.LessThan(logPosts));
            Assert.That(steelColumns, Is.LessThan(rcColumns));
            Assert.That(stoneWallPosts, Is.EqualTo(0), "StoneMasonry must emit 0 perimeter/corner wall posts.");

            var rcEmitter = new ReinforcedConcretePlanEmitter { IsSteelFrameVariant = false };
            rcEmitter.EmitModular(rcGraph, roofSolver, roofResult, elements, zones, openings, macros, dagEmits, dagEdges);
            BlueprintPlanSummary rcSum = AnalyzeEmittedPlan(elements, BuildingSchoolPlanKind.ReinforcedConcrete);
            Assert.That(rcSum.WillStand, Is.True, () => TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary());
            Assert.That(rcSum.CollapseCount, Is.EqualTo(0), () => TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary());

            rcEmitter.IsSteelFrameVariant = true;
            rcEmitter.EmitModular(steelGraph, roofSolver, roofResult, elements, zones, openings, macros, dagEmits, dagEdges);
            BlueprintPlanSummary steelSum = AnalyzeEmittedPlan(elements, BuildingSchoolPlanKind.ReinforcedConcrete);
            Assert.That(steelSum.WillStand, Is.True, () => TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary());
            Assert.That(steelSum.CollapseCount, Is.EqualTo(0), () => TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary());

            var stoneEmitter = new MasonryPlanEmitter();
            stoneEmitter.EmitModular(stoneGraph, roofSolver, roofResult, elements, zones, openings, macros, dagEmits, dagEdges);
            BlueprintPlanSummary stoneSum = AnalyzeEmittedPlan(elements, BuildingSchoolPlanKind.StoneMasonry);
            Assert.That(stoneSum.WillStand, Is.True, () => TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary());
            Assert.That(stoneSum.CollapseCount, Is.EqualTo(0), () => TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary());
        }

        private static BlueprintPlanSummary AnalyzeEmittedPlan(
            List<PlanElementEmit> elements,
            BuildingSchoolPlanKind school)
        {
            var specs = new BlueprintNodeSpec[elements.Count];
            var evals = new BlueprintNodeEvaluation[elements.Count];
            for (int i = 0; i < elements.Count; i++)
            {
                PlanElementEmit el = elements[i];
                BlueprintPieceKind bpKind = el.Kind switch
                {
                    PlanElementKind.Post or PlanElementKind.MasonryPier or PlanElementKind.ConcreteColumn or PlanElementKind.SteelHColumn or PlanElementKind.ShoringProp => BlueprintPieceKind.Post,
                    PlanElementKind.WallLog or PlanElementKind.MasonryWallBlock or PlanElementKind.FormworkPanel or PlanElementKind.RebarCage => BlueprintPieceKind.WallLog,
                    PlanElementKind.FloorBeam or PlanElementKind.ArchCenteringFrame or PlanElementKind.SteelXBrace => BlueprintPieceKind.FloorBeam,
                    PlanElementKind.RidgeOrTieBeam or PlanElementKind.ArchVoussoirStone or PlanElementKind.ArchKeystone => BlueprintPieceKind.RidgeOrTieBeam,
                    PlanElementKind.FloorPlank or PlanElementKind.VerticalLadderHatch or PlanElementKind.ConcreteFoundationSlab or PlanElementKind.ConcreteSlabDeck => BlueprintPieceKind.FloorDeck,
                    _ => BlueprintPieceKind.RoofSlope
                };
                specs[i] = new BlueprintNodeSpec
                {
                    Id = (uint)(i + 1),
                    Kind = bpKind,
                    Position = el.Position,
                    Rotation = el.Rotation,
                    LengthM = el.LengthM,
                    DiameterM = el.DiameterM,
                    HalfExtents = el.HalfExtents,
                    Species = TimberWoodSpecies.Oak,
                    IsGrounded = el.IsGrounded,
                    PlannedEmbedDepthM = el.IsGrounded ? ReinforcedConcretePlanEmitter.FoundationPitDepthM : 0f
                };
            }
            return TimberBlueprintStructuralAnalyzer.AnalyzePlan(specs, evals, school);
        }

        private readonly struct FlatTerrainProbe : ITerrainProbeSource
        {
            public TerrainProbeResult Sample(Vector2 worldXZ) => new TerrainProbeResult
            {
                GroundY = 10f,
                IsWater = false,
                IsSteepCliff = false,
                IsBlockedObstacle = false
            };
        }
    }
}
