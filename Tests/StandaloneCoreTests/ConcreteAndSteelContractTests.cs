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

            // 4) HousePlanGraph geriye donuk Emit testi (hem Celik Iskelet hem Betonarme)
            var legacyGraph = new HousePlanGraph();
            legacyGraph.CreateFromTwoCorners(new Vector2(-3f, -3f), new Vector2(3f, 3f), FootprintPreset.Rectangle4, baseGroundY: 10f);
            legacyGraph.SetStoryCount(2);
            var legacyEls = new List<PlanElementEmit>(256);
            var legacyZones = new List<PlanCoverageZoneSpec>(8);
            var legacyOpens = new List<PlanOpeningEmit>(8);
            emitter.IsSteelFrameVariant = true;
            emitter.Emit(legacyGraph, legacyEls, legacyZones, legacyOpens);
            Assert.That(legacyEls.Count, Is.GreaterThan(0));

            emitter.IsSteelFrameVariant = false;
            emitter.Emit(legacyGraph, legacyEls, legacyZones, legacyOpens);
            Assert.That(legacyEls.Count, Is.GreaterThan(40));
            Assert.That(emitter.LastEmittedFormworkCount, Is.GreaterThan(0));
        }

        [Test]
        public void T_RC6_TwoStoryBetonarmeFamilyHouse_CompleteColumns_ContinuousTieBeams_PairedFormworkRebar_AndNonClippingInfill()
        {
            var probe = default(FlatTerrainProbe);
            var graph = new ModularBuildingPlanGraph();
            graph.StampStarterPreset(StarterPresetKind.FamilyHouse2Story, Vector2.Zero, 0f, in probe);
            Assert.That(graph.TrySetBuildingSchool(BuildingSchoolPlanKind.ReinforcedConcrete), Is.True);
            graph.TrySetSteelFrameVariant(false);
            graph.TrySetRoofStyle(RoofStylePreset.FlatTerrace);
            Assert.That(graph.IsSteelFrameVariant, Is.False);
            Assert.That(graph.RoofStyle, Is.EqualTo(RoofStylePreset.FlatTerrace));
            graph.AutoEnsureStairwellsForAllStories();

            var emitter = new ReinforcedConcretePlanEmitter { IsSteelFrameVariant = false };
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var elements = new List<PlanElementEmit>(1024);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(32);
            var macros = new List<PlannerMacroVolume>(1024);
            var dagEmits = new List<StructuredPlanEmit>(1024);
            var dagEdges = new List<DagEdgePair>(2048);

            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macros, dagEmits, dagEdges);

            var dag = new BlueprintDependencyDag(2048, 4096);
            dag.BuildFromStructuredEmit(dagEmits.ToArray(), dagEdges.ToArray());
            Assert.That(dag.NodeCount, Is.EqualTo(dagEmits.Count));

            float baseY = graph.BaseGroundY;
            float storyH = graph.StoryHeightM;
            float beamHalfH = ReinforcedConcretePlanEmitter.ConcreteBeamDiameterM * 0.5f;
            float slabThick = ReinforcedConcretePlanEmitter.ConcreteSlabThicknessM;
            float colHalfW = ReinforcedConcretePlanEmitter.ColumnHalfWidthM;

            var story0Cols = new List<PlanElementEmit>();
            var story1Cols = new List<PlanElementEmit>();
            var allRebars = new List<PlanElementEmit>();
            var allFormworks = new List<PlanElementEmit>();
            var story0RingBeams = new List<PlanElementEmit>();
            var story1RingBeams = new List<PlanElementEmit>();
            var infillBricks = new List<PlanElementEmit>();
            var floorAndRoofSlabs = new List<PlanElementEmit>();

            foreach (PlanElementEmit el in elements)
            {
                switch (el.Kind)
                {
                    case PlanElementKind.ConcreteColumn:
                        if (el.StoryIndex == 0) story0Cols.Add(el);
                        else if (el.StoryIndex == 1) story1Cols.Add(el);
                        break;
                    case PlanElementKind.RebarCage:
                        allRebars.Add(el);
                        break;
                    case PlanElementKind.FormworkPanel:
                        allFormworks.Add(el);
                        break;
                    case PlanElementKind.FloorBeam:
                        if (el.Stage == PlanBuildStage.Stage3_BeamsAndFloor)
                        {
                            Vector3 bmAxis = Vector3.Transform(Vector3.UnitY, el.Rotation);
                            if (MathF.Abs(bmAxis.Y) <= 0.15f)
                            {
                                if (el.StoryIndex == 0) story0RingBeams.Add(el);
                                else if (el.StoryIndex == 1) story1RingBeams.Add(el);
                            }
                        }
                        break;
                    case PlanElementKind.MasonryWallBlock:
                        if (el.Stage == PlanBuildStage.Stage2_Walls) infillBricks.Add(el);
                        break;
                    case PlanElementKind.ConcreteFoundationSlab:
                    case PlanElementKind.ConcreteSlabDeck:
                        if (el.Stage != PlanBuildStage.Stage3_BeamsAndFloor || el.StoryIndex >= 1)
                        {
                            floorAndRoofSlabs.Add(el);
                        }
                        break;
                }
            }

            // 1) Story 0 VE Story 1: Her 4 dis kose, her 4 cevre bay bolumu ve merkez (0,0) kolonu eksiksiz olmali!
            Vector2[] expectedPerimeterAndCenterAxes =
            {
                new Vector2(-3.20f, -3.20f),
                new Vector2( 0.00f, -3.20f),
                new Vector2( 3.20f, -3.20f),
                new Vector2(-3.20f,  0.00f),
                new Vector2( 0.00f,  0.00f),
                new Vector2( 3.20f,  0.00f),
                new Vector2(-3.20f,  3.20f),
                new Vector2( 0.00f,  3.20f),
                new Vector2( 3.20f,  3.20f)
            };

            foreach (Vector2 expectedXZ in expectedPerimeterAndCenterAxes)
            {
                PlanElementEmit? c0 = FindColumnAtXZ(story0Cols, expectedXZ, 0.06f);
                PlanElementEmit? c1 = FindColumnAtXZ(story1Cols, expectedXZ, 0.06f);
                Assert.That(c0.HasValue, Is.True, $"Missing Story 0 ConcreteColumn at ({expectedXZ.X:F2}, {expectedXZ.Y:F2})!");
                Assert.That(c1.HasValue, Is.True, $"Missing Story 1 ConcreteColumn at ({expectedXZ.X:F2}, {expectedXZ.Y:F2})!");

                // 2) Sifir bosluk & sifir ust uste binme: Radye -> Story 0 Kolon -> Story 0 Hatil Kiris -> Story 1 Tabliye -> Story 1 Kolon -> Story 1 Hatil Kiris
                ComputeElementWorldAabb(c0!.Value, out Vector3 c0Min, out Vector3 c0Max);
                ComputeElementWorldAabb(c1!.Value, out Vector3 c1Min, out Vector3 c1Max);

                float expectedS0BeamSoffitY = baseY + storyH - beamHalfH;
                float expectedS1SlabTopY = baseY + storyH + beamHalfH + slabThick;
                float expectedS1BeamSoffitY = baseY + 2f * storyH - beamHalfH;

                Assert.That(c0.Value.IsGrounded, Is.True, "Story 0 ConcreteColumn must be grounded.");
                Assert.That(c0Min.Y, Is.LessThanOrEqualTo(baseY - ReinforcedConcretePlanEmitter.FoundationPitDepthM + 1e-3f),
                    "Story 0 ConcreteColumn must embed into foundation pit.");
                Assert.That(c0Max.Y, Is.EqualTo(expectedS0BeamSoffitY).Within(0.006f),
                    $"Story 0 ConcreteColumn at {expectedXZ} must rise flush to Story 0 beam soffit (0 floating gap / 0 beam penetration).");
                Assert.That(c1Min.Y, Is.EqualTo(expectedS1SlabTopY).Within(0.006f),
                    $"Story 1 ConcreteColumn at {expectedXZ} must sit flush on Story 1 slab top (0 floating gap / 0 slab penetration).");
                Assert.That(c1Max.Y, Is.EqualTo(expectedS1BeamSoffitY).Within(0.006f),
                    $"Story 1 ConcreteColumn at {expectedXZ} must rise flush to Story 1 beam soffit.");
                Assert.That(c1Min.Y, Is.GreaterThan(c0Max.Y + 0.10f),
                    "Story 0 and Story 1 ConcreteColumns must not overlap each other.");
            }

            // 3) HER kolon (Story 0 ve Story 1) eslesmis dikey RebarCage + 4 sokulebilir FormworkPanel kalip yuzune sahip olmali!
            var allCols = new List<PlanElementEmit>(story0Cols.Count + story1Cols.Count);
            allCols.AddRange(story0Cols);
            allCols.AddRange(story1Cols);

            foreach (PlanElementEmit col in allCols)
            {
                ComputeElementWorldAabb(in col, out Vector3 colMin, out Vector3 colMax);
                bool hasPairedRebar = false;
                foreach (PlanElementEmit rb in allRebars)
                {
                    if (rb.StoryIndex != col.StoryIndex) continue;
                    float dx = rb.Position.X - col.Position.X;
                    float dz = rb.Position.Z - col.Position.Z;
                    if (dx * dx + dz * dz <= 0.04f * 0.04f)
                    {
                        Vector3 rbUp = Vector3.Transform(Vector3.UnitY, rb.Rotation);
                        if (MathF.Abs(rbUp.Y) > 0.95f && rb.LengthM >= col.LengthM * 0.85f)
                        {
                            hasPairedRebar = true;
                            break;
                        }
                    }
                }
                Assert.That(hasPairedRebar, Is.True,
                    $"ConcreteColumn (story={col.StoryIndex}, pos={col.Position}) is missing its paired vertical RebarCage!");

                int sideMask = 0;
                int matchedPanels = 0;
                float expectedOff = colHalfW + ReinforcedConcretePlanEmitter.FormworkThicknessM * 0.5f;
                foreach (PlanElementEmit fw in allFormworks)
                {
                    if (fw.StoryIndex != col.StoryIndex) continue;
                    float dx = fw.Position.X - col.Position.X;
                    float dz = fw.Position.Z - col.Position.Z;
                    float horizDist = MathF.Sqrt(dx * dx + dz * dz);
                    if (MathF.Abs(horizDist - expectedOff) > 0.035f) continue;
                    if (MathF.Abs(fw.Position.Y - col.Position.Y) > ReinforcedConcretePlanEmitter.FoundationPitDepthM * 0.5f + 0.15f) continue;

                    matchedPanels++;
                    if (dx > 0.15f) sideMask |= 1;
                    else if (dx < -0.15f) sideMask |= 2;
                    else if (dz > 0.15f) sideMask |= 4;
                    else if (dz < -0.15f) sideMask |= 8;

                    ComputeElementWorldAabb(in fw, out Vector3 fwMin, out Vector3 fwMax);
                    Assert.That(BoxesOverlap3D(colMin, colMax, fwMin, fwMax, 0.01f), Is.False,
                        "Column FormworkPanel must surround the column cleanly without clipping into the concrete core.");
                }
                Assert.That(matchedPanels, Is.EqualTo(4),
                    $"ConcreteColumn (story={col.StoryIndex}, pos={col.Position}) must have 4 FormworkPanel surrounds, got {matchedPanels}.");
                Assert.That(sideMask, Is.EqualTo(15),
                    $"ConcreteColumn (story={col.StoryIndex}, pos={col.Position}) formwork must cover all 4 (+X,-X,+Z,-Z) faces.");
            }

            // 4) Kesintisiz cevre & merkez RC hatil kirisleri (Story 0 VE Story 1): her komsu cevre kolon cifti arasinda kiris,
            //    kirisler birbiriyle 3B cakismaz ve hicbir kiris ucu boslukta kalmaz!
            (Vector2 A, Vector2 B)[] perimeterSegments =
            {
                (new Vector2(-3.20f, -3.20f), new Vector2( 0.00f, -3.20f)),
                (new Vector2( 0.00f, -3.20f), new Vector2( 3.20f, -3.20f)),
                (new Vector2(-3.20f,  3.20f), new Vector2( 0.00f,  3.20f)),
                (new Vector2( 0.00f,  3.20f), new Vector2( 3.20f,  3.20f)),
                (new Vector2(-3.20f, -3.20f), new Vector2(-3.20f,  0.00f)),
                (new Vector2(-3.20f,  0.00f), new Vector2(-3.20f,  3.20f)),
                (new Vector2( 3.20f, -3.20f), new Vector2( 3.20f,  0.00f)),
                (new Vector2( 3.20f,  0.00f), new Vector2( 3.20f,  3.20f))
            };

            for (int story = 0; story <= 1; story++)
            {
                List<PlanElementEmit> storyBeams = story == 0 ? story0RingBeams : story1RingBeams;
                List<PlanElementEmit> storyCols = story == 0 ? story0Cols : story1Cols;
                float expectedBeamCenterY = baseY + (story + 1) * storyH;

                foreach (var seg in perimeterSegments)
                {
                    Vector2 mid = (seg.A + seg.B) * 0.5f;
                    bool bridged = false;
                    foreach (PlanElementEmit bm in storyBeams)
                    {
                        ComputeElementWorldAabb(in bm, out Vector3 bMin, out Vector3 bMax);
                        if (mid.X >= bMin.X - 0.05f && mid.X <= bMax.X + 0.05f &&
                            mid.Y >= bMin.Z - 0.05f && mid.Y <= bMax.Z + 0.05f &&
                            MathF.Abs(bm.Position.Y - expectedBeamCenterY) <= 0.02f)
                        {
                            bridged = true;
                            break;
                        }
                    }
                    Assert.That(bridged, Is.True,
                        $"Story {story} perimeter RC ring beam missing between ({seg.A}) and ({seg.B})!");
                }

                // Hicbir hatil/kat kirisi ayni kattaki diger kirisle 3B Z-fighting yapmamali ve her iki ucu kolon/trimmer ustunde olmali
                for (int i = 0; i < storyBeams.Count; i++)
                {
                    PlanElementEmit bmA = storyBeams[i];
                    Assert.That(bmA.Position.Y, Is.EqualTo(expectedBeamCenterY).Within(0.01f),
                        $"Story {story} RC beam Y={bmA.Position.Y:F3} misaligned from expected {expectedBeamCenterY:F3}!");
                    ComputeElementWorldAabb(in bmA, out Vector3 minA, out Vector3 maxA);

                    for (int j = i + 1; j < storyBeams.Count; j++)
                    {
                        ComputeElementWorldAabb(storyBeams[j], out Vector3 minB, out Vector3 maxB);
                        Assert.That(BoxesOverlap3D(minA, maxA, minB, maxB, 0.02f), Is.False,
                            $"Story {story} RC beams #{i} and #{j} overlap in 3D at corner/junction!");
                    }

                    Vector3 axisDir = Vector3.Normalize(Vector3.Transform(Vector3.UnitY, bmA.Rotation));
                    Vector3 end0 = bmA.Position - axisDir * (bmA.LengthM * 0.5f);
                    Vector3 end1 = bmA.Position + axisDir * (bmA.LengthM * 0.5f);
                    Assert.That(IsBeamEndSupported(end0, i, storyCols, storyBeams, colHalfW), Is.True,
                        $"Story {story} RC beam end ({end0.X:F2}, {end0.Z:F2}) is floating without column or trimmer support!");
                    Assert.That(IsBeamEndSupported(end1, i, storyCols, storyBeams, colHalfW), Is.True,
                        $"Story {story} RC beam end ({end1.X:F2}, {end1.Z:F2}) is floating without column or trimmer support!");
                }
            }

            // 5) Tugla dolgu duvarlar (MasonryWallBlock) yalnizca kolon ic yuzleri arasinda olmali (kolon, hatil kiris veya tabliyeyle 0 cakisma!)
            Assert.That(infillBricks.Count, Is.GreaterThan(20));
            foreach (PlanElementEmit brick in infillBricks)
            {
                ComputeElementWorldAabb(in brick, out Vector3 brMin, out Vector3 brMax);
                foreach (PlanElementEmit col in allCols)
                {
                    if (col.StoryIndex != brick.StoryIndex) continue;
                    ComputeElementWorldAabb(in col, out Vector3 cMin, out Vector3 cMax);
                    Assert.That(BoxesOverlap3D(brMin, brMax, cMin, cMax, 0.015f), Is.False,
                        $"Brick infill block at {brick.Position} (story={brick.StoryIndex}) clips through ConcreteColumn at {col.Position}!");
                }
                foreach (PlanElementEmit bm in (brick.StoryIndex == 0 ? story0RingBeams : story1RingBeams))
                {
                    ComputeElementWorldAabb(in bm, out Vector3 bMin, out Vector3 bMax);
                    Assert.That(BoxesOverlap3D(brMin, brMax, bMin, bMax, 0.015f), Is.False,
                        $"Brick infill block at {brick.Position} clips into RC ring beam at {bm.Position}!");
                }
                foreach (PlanElementEmit sl in floorAndRoofSlabs)
                {
                    ComputeElementWorldAabb(in sl, out Vector3 sMin, out Vector3 sMax);
                    Assert.That(BoxesOverlap3D(brMin, brMax, sMin, sMax, 0.015f), Is.False,
                        $"Brick infill block at {brick.Position} clips into concrete slab at {sl.Position}!");
                }
            }

            // 6) Kapi yuksekligi >= 2.20m + ustunde RC lento kirisi + tam yapisal denge
            int doorCount = 0;
            foreach (PlanOpeningEmit op in openings)
            {
                if (op.IsWindow) continue;
                doorCount++;
                float lowestAboveY = float.MaxValue;
                bool hasLintel = false;
                foreach (PlanElementEmit el in elements)
                {
                    if (el.StoryIndex != op.StoryIndex || el.WallBayId != op.WallBayId || el.Stage != PlanBuildStage.Stage2_Walls)
                        continue;
                    ComputeElementWorldAabb(in el, out Vector3 eMin, out _);
                    float dx = el.Position.X - op.BaseCenter.X;
                    float dz = el.Position.Z - op.BaseCenter.Z;
                    float elemHalfAlongWall = (el.Kind == PlanElementKind.MasonryWallBlock) ? (el.LengthM * 0.5f) : 0f;
                    if (eMin.Y > op.BaseCenter.Y + 0.50f && (MathF.Sqrt(dx * dx + dz * dz) - elemHalfAlongWall) < op.SpanM * 0.45f)
                    {
                        if (eMin.Y < lowestAboveY) lowestAboveY = eMin.Y;
                        if (el.Kind == PlanElementKind.FloorBeam) hasLintel = true;
                    }
                }
                Assert.That(hasLintel, Is.True, $"Doorway in bay {op.WallBayId} must have an RC lintel beam.");
                Assert.That(lowestAboveY - op.BaseCenter.Y, Is.GreaterThanOrEqualTo(2.20f),
                    $"Doorway clear height {lowestAboveY - op.BaseCenter.Y:F2}m must be >= 2.20m.");
            }
            Assert.That(doorCount, Is.GreaterThanOrEqualTo(2));

            BlueprintPlanSummary summary = AnalyzeEmittedPlan(elements, BuildingSchoolPlanKind.ReinforcedConcrete);
            Assert.That(summary.WillStand, Is.True, () => TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary());
            Assert.That(summary.CollapseCount, Is.EqualTo(0), () => TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary());
        }

        [Test]
        public void T_RC7_Canonical72x54TwoStoryHousePlanGraph_EmitsCompleteTwoStoryBetonarmeFrame()
        {
            var graph = new HousePlanGraph();
            ReinforcedConcretePlanEmitter.ConfigureCanonicalTwoStoryHousePlan(graph, Vector2.Zero, baseGroundY: 10f);

            Assert.That(graph.BoundsMaxXZ.X - graph.BoundsMinXZ.X, Is.EqualTo(7.20f).Within(0.02f));
            Assert.That(graph.BoundsMaxXZ.Y - graph.BoundsMinXZ.Y, Is.EqualTo(5.40f).Within(0.02f));
            Assert.That(graph.StoryCount, Is.EqualTo(2));

            var emitter = new ReinforcedConcretePlanEmitter { IsSteelFrameVariant = false };
            var elements = new List<PlanElementEmit>(512);
            var zones = new List<PlanCoverageZoneSpec>(16);
            var openings = new List<PlanOpeningEmit>(16);
            emitter.Emit(graph, elements, zones, openings);

            var s0Cols = new List<PlanElementEmit>();
            var s1Cols = new List<PlanElementEmit>();
            var rebars = new List<PlanElementEmit>();
            var formworks = new List<PlanElementEmit>();
            var s0Beams = new List<PlanElementEmit>();
            var s1Beams = new List<PlanElementEmit>();
            var bricks = new List<PlanElementEmit>();

            foreach (PlanElementEmit el in elements)
            {
                if (el.Kind == PlanElementKind.ConcreteColumn)
                {
                    if (el.StoryIndex == 0) s0Cols.Add(el);
                    else if (el.StoryIndex == 1) s1Cols.Add(el);
                }
                else if (el.Kind == PlanElementKind.RebarCage) rebars.Add(el);
                else if (el.Kind == PlanElementKind.FormworkPanel) formworks.Add(el);
                else if (el.Kind == PlanElementKind.FloorBeam && el.Stage == PlanBuildStage.Stage3_BeamsAndFloor)
                {
                    Vector3 bmAxis = Vector3.Transform(Vector3.UnitY, el.Rotation);
                    if (MathF.Abs(bmAxis.Y) <= 0.15f)
                    {
                        if (el.StoryIndex == 0) s0Beams.Add(el);
                        else if (el.StoryIndex == 1) s1Beams.Add(el);
                    }
                }
                else if (el.Kind == PlanElementKind.MasonryWallBlock && el.Stage == PlanBuildStage.Stage2_Walls)
                {
                    bricks.Add(el);
                }
            }

            // 7.20m x 5.40m (2x2 bay: 3.60m x 2.70m): 4 kose + 4 cevre orta + 1 merkez = 9 kolon/kat (Story 0 VE Story 1)
            Vector2[] corners =
            {
                new Vector2(-3.60f, -2.70f),
                new Vector2( 3.60f, -2.70f),
                new Vector2(-3.60f,  2.70f),
                new Vector2( 3.60f,  2.70f)
            };
            foreach (Vector2 c in corners)
            {
                Assert.That(FindColumnAtXZ(s0Cols, c, 0.08f).HasValue, Is.True, $"Missing Story 0 corner column at {c}.");
                Assert.That(FindColumnAtXZ(s1Cols, c, 0.08f).HasValue, Is.True, $"Missing Story 1 corner column at {c}.");
            }
            Assert.That(s0Cols.Count, Is.GreaterThanOrEqualTo(9));
            Assert.That(s1Cols.Count, Is.EqualTo(s0Cols.Count));
            Assert.That(s0Beams.Count, Is.GreaterThanOrEqualTo(10));
            Assert.That(s1Beams.Count, Is.GreaterThanOrEqualTo(10));
            Assert.That(formworks.Count, Is.EqualTo((s0Cols.Count + s1Cols.Count) * 4));
            Assert.That(rebars.Count, Is.GreaterThanOrEqualTo(s0Cols.Count + s1Cols.Count));
            Assert.That(bricks.Count, Is.GreaterThan(16));

            foreach (PlanElementEmit br in bricks)
            {
                ComputeElementWorldAabb(in br, out Vector3 brMin, out Vector3 brMax);
                foreach (PlanElementEmit col in (br.StoryIndex == 0 ? s0Cols : s1Cols))
                {
                    ComputeElementWorldAabb(in col, out Vector3 cMin, out Vector3 cMax);
                    Assert.That(BoxesOverlap3D(brMin, brMax, cMin, cMax, 0.015f), Is.False,
                        "7.2x5.4m HousePlanGraph brick infill must never clip through RC columns.");
                }
            }
        }

        private static PlanElementEmit? FindColumnAtXZ(List<PlanElementEmit> cols, Vector2 targetXZ, float tolM)
        {
            float tolSq = tolM * tolM;
            for (int i = 0; i < cols.Count; i++)
            {
                float dx = cols[i].Position.X - targetXZ.X;
                float dz = cols[i].Position.Z - targetXZ.Y;
                if (dx * dx + dz * dz <= tolSq) return cols[i];
            }
            return null;
        }

        private static void ComputeElementWorldAabb(in PlanElementEmit el, out Vector3 min, out Vector3 max)
        {
            Vector3 ax = Vector3.Transform(Vector3.UnitX, el.Rotation);
            Vector3 ay = Vector3.Transform(Vector3.UnitY, el.Rotation);
            Vector3 az = Vector3.Transform(Vector3.UnitZ, el.Rotation);
            Vector3 half = new Vector3(
                MathF.Abs(ax.X) * el.HalfExtents.X + MathF.Abs(ay.X) * el.HalfExtents.Y + MathF.Abs(az.X) * el.HalfExtents.Z,
                MathF.Abs(ax.Y) * el.HalfExtents.X + MathF.Abs(ay.Y) * el.HalfExtents.Y + MathF.Abs(az.Y) * el.HalfExtents.Z,
                MathF.Abs(ax.Z) * el.HalfExtents.X + MathF.Abs(ay.Z) * el.HalfExtents.Y + MathF.Abs(az.Z) * el.HalfExtents.Z);
            min = el.Position - half;
            max = el.Position + half;
        }

        private static bool BoxesOverlap3D(Vector3 minA, Vector3 maxA, Vector3 minB, Vector3 maxB, float eps)
        {
            float ox = MathF.Min(maxA.X, maxB.X) - MathF.Max(minA.X, minB.X);
            float oy = MathF.Min(maxA.Y, maxB.Y) - MathF.Max(minA.Y, minB.Y);
            float oz = MathF.Min(maxA.Z, maxB.Z) - MathF.Max(minA.Z, minB.Z);
            return ox > eps && oy > eps && oz > eps;
        }

        private static bool IsBeamEndSupported(
            Vector3 endWorld,
            int selfBeamIndex,
            List<PlanElementEmit> storyCols,
            List<PlanElementEmit> storyBeams,
            float colHalfW)
        {
            float colReachSq = (colHalfW + 0.08f) * (colHalfW + 0.08f);
            for (int i = 0; i < storyCols.Count; i++)
            {
                float dx = storyCols[i].Position.X - endWorld.X;
                float dz = storyCols[i].Position.Z - endWorld.Z;
                if (dx * dx + dz * dz <= colReachSq) return true;
            }
            for (int j = 0; j < storyBeams.Count; j++)
            {
                if (j == selfBeamIndex) continue;
                ComputeElementWorldAabb(storyBeams[j], out Vector3 bMin, out Vector3 bMax);
                if (endWorld.X >= bMin.X - 0.06f && endWorld.X <= bMax.X + 0.06f &&
                    endWorld.Z >= bMin.Z - 0.06f && endWorld.Z <= bMax.Z + 0.06f)
                {
                    return true;
                }
            }
            return false;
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
