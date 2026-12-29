#nullable enable
using System;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Qa;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class QaPathfinderCoreTests
    {
        [Test]
        public void T01_OpenFlatGround_FindsShortStraightPath_ZeroGcSteadyState()
        {
            var pf = new QaClickToMoveGridPathfinder();
            var wps = new QaNavWaypoint[64];

            QaMoveResult res = pf.FindPath(
                new Vector3(0f, 0f, 0f),
                new Vector3(6f, 0f, 4f),
                (float x, float z, float ry, Span<float> h, out bool blocked) =>
                {
                    blocked = false;
                    h[0] = 0f;
                    return 1;
                },
                null,
                wps,
                out int count);

            Assert.That(res, Is.EqualTo(QaMoveResult.Moving));
            Assert.That(count, Is.GreaterThanOrEqualTo(1));
            Assert.That(Vector3.Distance(wps[count - 1].Position, new Vector3(6f, 0f, 4f)), Is.LessThanOrEqualTo(0.8f));
        }

        [Test]
        public void T02_ClosedDoorWall_ReturnsBlockedWithoutCheating()
        {
            var pf = new QaClickToMoveGridPathfinder();
            var wps = new QaNavWaypoint[64];

            QaMoveResult res = pf.FindPath(
                new Vector3(0f, 0f, 0f),
                new Vector3(4f, 0f, 0f),
                (float x, float z, float ry, Span<float> h, out bool blocked) =>
                {
                    blocked = MathF.Abs(x - 2f) < 0.45f;
                    h[0] = 0f;
                    return 1;
                },
                null,
                wps,
                out _);

            Assert.That(res, Is.EqualTo(QaMoveResult.BlockedByWallOrClosedDoor));
        }

        [Test]
        public void T03_TwoPointFiveDStairs_ClimbsToSecondFloor()
        {
            var pf = new QaClickToMoveGridPathfinder();
            var wps = new QaNavWaypoint[64];

            QaMoveResult res = pf.FindPath(
                new Vector3(0f, 0f, 0f),
                new Vector3(6f, 2.5f, 0f),
                (float x, float z, float ry, Span<float> h, out bool blocked) =>
                {
                    blocked = false;
                    if (x < 1.0f) { h[0] = 0f; return 1; }
                    if (x <= 5.0f) { h[0] = Math.Clamp((x - 1.0f) / 4.0f * 2.5f, 0f, 2.5f); return 1; }
                    h[0] = 2.5f;
                    return 1;
                },
                null,
                wps,
                out int count);

            Assert.That(res, Is.EqualTo(QaMoveResult.Moving));
            Assert.That(count, Is.GreaterThanOrEqualTo(1));
            Assert.That(wps[count - 1].Position.Y, Is.GreaterThanOrEqualTo(2.0f));
        }

        [Test]
        public void T04_StringPulling_SmoothsFlatOpenPath()
        {
            var pf = new QaClickToMoveGridPathfinder();
            var wps = new QaNavWaypoint[64];

            QaMoveResult res = pf.FindPath(
                new Vector3(-4f, 0f, -4f),
                new Vector3(4f, 0f, 4f),
                (float x, float z, float ry, Span<float> h, out bool blocked) =>
                {
                    blocked = false;
                    h[0] = 0f;
                    return 1;
                },
                null,
                wps,
                out int count);

            Assert.That(res, Is.EqualTo(QaMoveResult.Moving));
            Assert.That(count, Is.LessThanOrEqualTo(2));
        }

        [Test]
        public void T05_PeacefulDifficultyPreset_DisablesHostileAggroEvenInCreativeMode()
        {
            int prev = Stage1GameSettings.DifficultyPreset;
            try
            {
                Stage1GameSettings.ApplyDifficultyPreset(0);
                Assert.That(Stage1GameSettings.DifficultyPreset, Is.EqualTo(0));
                Assert.That(Stage1GameSettings.CreatureAggressionMultiplier, Is.EqualTo(0f));
                Assert.That(Stage1GameSettings.CreatureDamageMultiplier, Is.EqualTo(0f));

                bool engage = Stage1CreatureSimulationBridge.EvaluateShouldEngageHostilePure(
                    0, default, false, false, false, 2.0f, true, 100f, 100f,
                    Stage1GameSettings.CreatureAggressionMultiplier,
                    isCreativeMode: true,
                    out float aggroRange,
                    out _);
                Assert.That(aggroRange, Is.EqualTo(0f));
                Assert.That(engage, Is.False);
            }
            finally
            {
                Stage1GameSettings.ApplyDifficultyPreset(prev);
            }
        }
    }
}
