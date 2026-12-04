#nullable enable
using System;
using System.Numerics;

namespace Stratocraft.Core.Modding
{
    public enum TopologicalPortRole : byte
    {
        None = 0,
        ExhaustChimney = 1,
        AirIntakeTuyere = 2,
        FuelHatch = 3,
        PowerShaft = 4
    }

    public enum TopologicalCellKind : byte
    {
        EmptyAir = 0,
        ValidShell = 1,
        PortExhaustChimney = 2,
        PortAirIntakeTuyere = 3,
        PortFuelHatch = 4,
        InvalidForeignBlock = 5
    }

    public interface ITopologicalCellGrid
    {
        bool IsInBounds(int x, int y, int z);
        TopologicalCellKind SampleCell(int x, int y, int z);
    }

    /// <summary>
    /// Harita veya test sahneleri icin hizli yogun 3B topolojik hucre izgarasi.
    /// </summary>
    public sealed class DenseTopologicalCellGrid : ITopologicalCellGrid
    {
        public readonly int SizeX;
        public readonly int SizeY;
        public readonly int SizeZ;
        private readonly TopologicalCellKind[] _cells;

        public DenseTopologicalCellGrid(int sizeX, int sizeY, int sizeZ)
        {
            SizeX = System.Math.Max(1, sizeX);
            SizeY = System.Math.Max(1, sizeY);
            SizeZ = System.Math.Max(1, sizeZ);
            _cells = new TopologicalCellKind[SizeX * SizeY * SizeZ];
        }

        public bool IsInBounds(int x, int y, int z)
            => (uint)x < (uint)SizeX && (uint)y < (uint)SizeY && (uint)z < (uint)SizeZ;

        public TopologicalCellKind SampleCell(int x, int y, int z)
        {
            if (!IsInBounds(x, y, z)) return TopologicalCellKind.EmptyAir;
            return _cells[(y * SizeZ + z) * SizeX + x];
        }

        public void SetCell(int x, int y, int z, TopologicalCellKind kind)
        {
            if (!IsInBounds(x, y, z)) return;
            _cells[(y * SizeZ + z) * SizeX + x] = kind;
        }

        /// <summary>
        /// Verilen boyutlarda taban, duvarlar, ust baca ve alt tuyere portlu kapali bir izabe ocagi orer.
        /// </summary>
        public void BuildHollowFurnaceBox(int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
        {
            for (int y = minY; y <= maxY; y++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        bool onBoundary = x == minX || x == maxX || y == minY || y == maxY || z == minZ || z == maxZ;
                        SetCell(x, y, z, onBoundary ? TopologicalCellKind.ValidShell : TopologicalCellKind.EmptyAir);
                    }
                }
            }

            int midX = (minX + maxX) / 2;
            int midZ = (minZ + maxZ) / 2;
            SetCell(midX, maxY, midZ, TopologicalCellKind.PortExhaustChimney);
            SetCell(minX, System.Math.Min(maxY - 1, minY + 1), midZ, TopologicalCellKind.PortAirIntakeTuyere);
        }
    }

    public struct TopologicalMultiblockRule
    {
        public ModContentId RuleId;
        public int MinCavityCells;
        public int MaxCavityCells;
        public int MinHeightSpanCells;
        public int MaxBfsVisitBudget;
        public bool RequireSolidFloor;
        public bool RequireExhaustTopPort;
        public bool RequireTuyereSidePort;
        public float BaseCapacity;
        public float CapacityPerCell;
        public float BaseMaxTempC;
        public float TempPerHeightCellC;

        public static TopologicalMultiblockRule CreateSmelterDefault() => new TopologicalMultiblockRule
        {
            RuleId = ModContentId.Create("stratocraft", "rule_topological_smelter"),
            MinCavityCells = 1,
            MaxCavityCells = 512,
            MinHeightSpanCells = 2,
            MaxBfsVisitBudget = 4096,
            RequireSolidFloor = true,
            RequireExhaustTopPort = true,
            RequireTuyereSidePort = true,
            BaseCapacity = 1.0f,
            CapacityPerCell = 0.25f,
            BaseMaxTempC = 1085f,
            TempPerHeightCellC = 45f
        };
    }

    public struct TopologicalValidationResult
    {
        public bool IsValid;
        public int CavityCellCount;
        public int ShellBoundaryCount;
        public int HeightSpanCells;
        public float CapacityMultiplier;
        public float ComputedMaxTempC;
        public bool LeakDetected;
        public bool BudgetExceeded;
        public Vector3 LeakPointCell;
        public bool HasExhaustPort;
        public bool HasTuyerePort;
        public string Feedback;
    }

    /// <summary>
    /// Faz M4 (TM11..TM13): Olcek bagimsiz 3B cok-bloklu yapi dogrulayicisi.
    /// Kapali ic hacmi (Cavity) sinirli 3B BFS (MaxBfsVisitBudget) ile tarar;
    /// sizinti (LeakPointCell) veya butce asimini 0 donma ile yakalar, hacme gore kapasite olcekler.
    /// </summary>
    public static class TopologicalMultiblockSolver
    {
        private const int MaxCoordRange = 64;
        private const int CoordBias = 32;

        public static TopologicalValidationResult Validate(
            in TopologicalMultiblockRule rule,
            ITopologicalCellGrid grid,
            int seedX,
            int seedY,
            int seedZ)
        {
            var res = new TopologicalValidationResult();
            if (grid == null)
            {
                res.Feedback = "Gecersiz topoloji izgarasi.";
                return res;
            }

            if (grid.SampleCell(seedX, seedY, seedZ) != TopologicalCellKind.EmptyAir)
            {
                res.Feedback = "Tohum hucresi bos ic hacim (EmptyAir) olmalidir.";
                return res;
            }

            int budget = System.Math.Clamp(rule.MaxBfsVisitBudget <= 0 ? 4096 : rule.MaxBfsVisitBudget, 8, 16384);
            int[] queue = new int[budget * 3];
            int[] visitedKeys = new int[budget];
            int qHead = 0;
            int qTail = 0;
            int visitedCount = 0;

            static int PackRel(int dx, int dy, int dz)
                => ((dy + CoordBias) << 14) | ((dz + CoordBias) << 7) | (dx + CoordBias);

            static bool InRelWindow(int dx, int dy, int dz)
                => dx >= -CoordBias && dx < MaxCoordRange - CoordBias &&
                   dy >= -CoordBias && dy < MaxCoordRange - CoordBias &&
                   dz >= -CoordBias && dz < MaxCoordRange - CoordBias;

            static bool ContainsKey(int[] arr, int count, int key)
            {
                for (int i = 0; i < count; i++)
                {
                    if (arr[i] == key) return true;
                }
                return false;
            }

            visitedKeys[visitedCount++] = PackRel(0, 0, 0);
            queue[qTail++] = seedX;
            queue[qTail++] = seedY;
            queue[qTail++] = seedZ;

            int minY = seedY;
            int maxY = seedY;

            ReadOnlySpan<int> dxs = stackalloc int[] { 1, -1, 0, 0, 0, 0 };
            ReadOnlySpan<int> dys = stackalloc int[] { 0, 0, 1, -1, 0, 0 };
            ReadOnlySpan<int> dzs = stackalloc int[] { 0, 0, 0, 0, 1, -1 };

            while (qHead < qTail)
            {
                int cx = queue[qHead++];
                int cy = queue[qHead++];
                int cz = queue[qHead++];

                if (cy < minY) minY = cy;
                if (cy > maxY) maxY = cy;

                for (int dir = 0; dir < 6; dir++)
                {
                    int nx = cx + dxs[dir];
                    int ny = cy + dys[dir];
                    int nz = cz + dzs[dir];

                    if (!grid.IsInBounds(nx, ny, nz))
                    {
                        res.LeakDetected = true;
                        res.LeakPointCell = new Vector3(nx, ny, nz);
                        res.CavityCellCount = visitedCount;
                        res.Feedback = $"Kabuk sizintisi tespit edildi ({nx},{ny},{nz}).";
                        return res;
                    }

                    TopologicalCellKind cell = grid.SampleCell(nx, ny, nz);
                    if (cell == TopologicalCellKind.ValidShell)
                    {
                        res.ShellBoundaryCount++;
                        continue;
                    }
                    if (cell == TopologicalCellKind.PortExhaustChimney)
                    {
                        res.ShellBoundaryCount++;
                        if (dys[dir] >= 0) res.HasExhaustPort = true;
                        continue;
                    }
                    if (cell == TopologicalCellKind.PortAirIntakeTuyere)
                    {
                        res.ShellBoundaryCount++;
                        res.HasTuyerePort = true;
                        continue;
                    }
                    if (cell == TopologicalCellKind.PortFuelHatch)
                    {
                        res.ShellBoundaryCount++;
                        continue;
                    }
                    if (cell == TopologicalCellKind.InvalidForeignBlock)
                    {
                        res.LeakDetected = true;
                        res.LeakPointCell = new Vector3(nx, ny, nz);
                        res.CavityCellCount = visitedCount;
                        res.Feedback = $"Gecersiz yabanci blok ({nx},{ny},{nz}).";
                        return res;
                    }

                    // EmptyAir -> taban katmaninda alt hucre disari tasmamali (RequireSolidFloor kontrolu yukarida IsInBounds/Shell ile yakalanir)
                    int rdx = nx - seedX;
                    int rdy = ny - seedY;
                    int rdz = nz - seedZ;
                    if (!InRelWindow(rdx, rdy, rdz))
                    {
                        res.BudgetExceeded = true;
                        res.CavityCellCount = visitedCount;
                        res.Feedback = "Maksimum topoloji tarama penceresi asildi.";
                        return res;
                    }

                    int key = PackRel(rdx, rdy, rdz);
                    if (ContainsKey(visitedKeys, visitedCount, key)) continue;

                    if (visitedCount >= budget || qTail + 3 > queue.Length)
                    {
                        res.BudgetExceeded = true;
                        res.CavityCellCount = visitedCount;
                        res.Feedback = $"MaxBfsVisitBudget ({budget}) doldu — acik dunya tasmasi engellendi.";
                        return res;
                    }

                    visitedKeys[visitedCount++] = key;
                    queue[qTail++] = nx;
                    queue[qTail++] = ny;
                    queue[qTail++] = nz;
                }
            }

            res.CavityCellCount = visitedCount;
            res.HeightSpanCells = (maxY - minY) + 1;

            if (visitedCount < System.Math.Max(1, rule.MinCavityCells))
            {
                res.Feedback = $"Ic hacim yetersiz ({visitedCount} < {rule.MinCavityCells}).";
                return res;
            }
            if (rule.MaxCavityCells > 0 && visitedCount > rule.MaxCavityCells)
            {
                res.Feedback = $"Ic hacim tavanini asti ({visitedCount} > {rule.MaxCavityCells}).";
                return res;
            }
            if (res.HeightSpanCells < System.Math.Max(1, rule.MinHeightSpanCells))
            {
                res.Feedback = $"Yukseklik yetersiz ({res.HeightSpanCells} < {rule.MinHeightSpanCells}).";
                return res;
            }
            if (rule.RequireExhaustTopPort && !res.HasExhaustPort)
            {
                res.Feedback = "Ust baca cikis portu (PortExhaustChimney) eksik.";
                return res;
            }
            if (rule.RequireTuyereSidePort && !res.HasTuyerePort)
            {
                res.Feedback = "Alt hava giris portu (PortAirIntakeTuyere) eksik.";
                return res;
            }

            res.IsValid = true;
            res.CapacityMultiplier = MathF.Max(0.1f, rule.BaseCapacity + visitedCount * rule.CapacityPerCell);
            res.ComputedMaxTempC = rule.BaseMaxTempC + MathF.Max(0, res.HeightSpanCells - 1) * rule.TempPerHeightCellC;
            res.Feedback = $"Topoloji gecerli (Hacim={visitedCount}, Kapasite={res.CapacityMultiplier:F2}x).";
            return res;
        }
    }
}
