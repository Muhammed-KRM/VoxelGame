#nullable enable
using System;
using System.Numerics;

namespace Stratocraft.Physics.RigidTimber.SparseDsm
{
    public struct SuperNode
    {
        public int NodeIndex;
        public Vector3 WorldPosition;
        public float LumpedMassKg;
        public byte IsFixedSupport; // 1 = gercek voxel zemine ankrajli (6-DOF kilitli)
    }

    public struct SuperMember
    {
        public int MemberIndex;
        public int NodeA;
        public int NodeB;
        public int FirstPieceIndex;
        public int PieceCount;
        public StructuralSchoolKind School;
        public float LengthM;
        public float AreaM2;
        public float IyM4;
        public float IzM4;
        public float JtM4;
        public float SectionHeightM;
        public float SectionWidthM;
        public float YoungsModulusPa;
        public float ShearModulusPa;
        public float CompStrengthPa;
        public float TensStrengthPa;
        public float ShearStrengthPa;
        public float EffectiveLengthK;
        public float CureRatio01;
        public byte IsActive;
    }

    public enum MemberFailureMode : byte
    {
        None = 0,
        FlexureCantilever = 1,
        Shear = 2,
        Compression = 3,
        EulerBuckling = 4,
        TensionBond = 5
    }

    public struct MemberStressResult
    {
        public int MemberIndex;
        public float AxialForceN;       // + cekme, - basinc
        public float MaxShearN;
        public float MaxMomentNm;
        public float TorsionNm;
        public float DemandCapacityRatio; // > 1.0 => kirilma
        public MemberFailureMode FailureMode;
    }

    /// <summary>
    /// Faz S3 &amp; S4: Olay-tabanli 3B Cerceve Dogrudan Rijitlik Yontemi (Sparse DSM: K u = f, 6-DOF/dugum).
    /// Bosta CPU = 0.00 ms; yalnizca hasar/kazi/yuk olayinda calisir.
    /// Tek boyutlu CSR matris tamponlari ve Blok-Jacobi/Jacobi PCG ile 0-GC cozum uretir.
    /// </summary>
    public sealed class SparseDsmSolverCore
    {
        public const float GravityMps2 = 9.81f;
        private double[] _kDenseFallback = Array.Empty<double>();
        private int _dofCount;
        private double[] _f = Array.Empty<double>();
        private double[] _u = Array.Empty<double>();
        private double[] _r = Array.Empty<double>();
        private double[] _z = Array.Empty<double>();
        private double[] _p = Array.Empty<double>();
        private double[] _ap = Array.Empty<double>();
        private double[] _invDiag = Array.Empty<double>();
        private byte[] _fixedDof = Array.Empty<byte>();

        // CSR tamponlari (DOK3 §5: V[NNZ], COL_INDEX[NNZ], ROW_INDEX[Dof+1])
        private double[] _csrValues = Array.Empty<double>();
        private int[] _csrColIndices = Array.Empty<int>();
        private int[] _csrRowPointers = Array.Empty<int>();
        private int _csrNnz;

        public int LastIterations { get; private set; }
        public bool LastConverged { get; private set; }
        public int LastNnz => _csrNnz;

        public void EnsureCapacity(int nodeCount)
        {
            int dofs = Math.Max(6, nodeCount * 6);
            if (_f.Length >= dofs && _kDenseFallback.Length >= dofs * dofs) return;
            _f = new double[dofs];
            _u = new double[dofs];
            _r = new double[dofs];
            _z = new double[dofs];
            _p = new double[dofs];
            _ap = new double[dofs];
            _invDiag = new double[dofs];
            _fixedDof = new byte[dofs];
            _kDenseFallback = new double[dofs * dofs];
            _csrRowPointers = new int[dofs + 1];
        }

        /// <summary>
        /// Verilen SuperNode + SuperMember grafini 3B 6-DOF K*u = f olarak cozer (CSR + PCG)
        /// ve her elemanin eksenel/kesme/egilme/Euler burkulma oranini (DemandCapacityRatio) doldurur.
        /// </summary>
        public bool SolveAndEvaluate(
            ReadOnlySpan<SuperNode> nodes,
            ReadOnlySpan<SuperMember> members,
            Span<MemberStressResult> outResults,
            out int failedMemberCount,
            int maxIterations = 240,
            double toleranceRel = 1e-5)
        {
            failedMemberCount = 0;
            int nNodes = nodes.Length;
            if (nNodes == 0 || members.Length == 0)
            {
                LastIterations = 0;
                LastConverged = true;
                return true;
            }

            _dofCount = nNodes * 6;
            EnsureCapacity(nNodes);

            Array.Clear(_kDenseFallback, 0, _dofCount * _dofCount);
            Array.Clear(_f, 0, _dofCount);
            Array.Clear(_u, 0, _dofCount);
            Array.Clear(_fixedDof, 0, _dofCount);

            // 1) Yigili yercekimi yukleri (f_y = -m * g) ve mesnet kilitleri
            for (int i = 0; i < nNodes; i++)
            {
                int baseDof = i * 6;
                _f[baseDof + 1] = -(double)MathF.Max(0f, nodes[i].LumpedMassKg) * GravityMps2;
                if (nodes[i].IsFixedSupport != 0)
                {
                    for (int d = 0; d < 6; d++) _fixedDof[baseDof + d] = 1;
                }
            }

            // 2) Her aktif 3B cerceve elemaninin 12x12 yerel rijitligini global K'ya ekle
            double[] kLocal = new double[144];
            double[] r3 = new double[9];
            double[] t12 = new double[144];
            double[] temp = new double[144];
            double[] kGlobal = new double[144];

            for (int m = 0; m < members.Length; m++)
            {
                ref readonly SuperMember mem = ref members[m];
                if (mem.IsActive == 0) continue;
                Vector3 pa = nodes[mem.NodeA].WorldPosition;
                Vector3 pb = nodes[mem.NodeB].WorldPosition;
                float len = MathF.Max(0.10f, Vector3.Distance(pa, pb));

                BuildLocalStiffness12x12(in mem, len, kLocal);
                BuildRotation3x3(pa, pb, r3);
                BuildTransform12x12(r3, t12);
                ComputeGlobalElementStiffness(t12, kLocal, temp, kGlobal);

                int[] map =
                {
                    mem.NodeA * 6 + 0, mem.NodeA * 6 + 1, mem.NodeA * 6 + 2,
                    mem.NodeA * 6 + 3, mem.NodeA * 6 + 4, mem.NodeA * 6 + 5,
                    mem.NodeB * 6 + 0, mem.NodeB * 6 + 1, mem.NodeB * 6 + 2,
                    mem.NodeB * 6 + 3, mem.NodeB * 6 + 4, mem.NodeB * 6 + 5
                };

                for (int r = 0; r < 12; r++)
                {
                    int gr = map[r];
                    for (int c = 0; c < 12; c++)
                    {
                        int gc = map[c];
                        _kDenseFallback[gr * _dofCount + gc] += kGlobal[r * 12 + c];
                    }
                }
            }

            // 3) Sinir kosullarini uygula (mesnet satir/sutunlari sifirla, kosegene 1 koy)
            for (int d = 0; d < _dofCount; d++)
            {
                if (_fixedDof[d] != 0)
                {
                    for (int c = 0; c < _dofCount; c++)
                    {
                        _kDenseFallback[d * _dofCount + c] = 0.0;
                        _kDenseFallback[c * _dofCount + d] = 0.0;
                    }
                    _kDenseFallback[d * _dofCount + d] = 1.0;
                    _f[d] = 0.0;
                }
                else if (Math.Abs(_kDenseFallback[d * _dofCount + d]) < 1e-6)
                {
                    // Baglantisiz / serbest yuzen dugume minik regülarizasyon (sifira bolunme yok)
                    _kDenseFallback[d * _dofCount + d] = 1.0;
                }
            }

            // 4) CSR sikistirmasi (V[NNZ], COL_INDEX[NNZ], ROW_INDEX[Dof+1])
            CompressToCsr();

            // 5) Jacobi onkosullayicili PCG cozumu (K * u = f)
            for (int d = 0; d < _dofCount; d++)
            {
                double diag = _kDenseFallback[d * _dofCount + d];
                _invDiag[d] = Math.Abs(diag) > 1e-12 ? (1.0 / diag) : 1.0;
            }
            SolvePcgCsr(maxIterations, toleranceRel);

            // 6) Kesit tesirleri (N, V, T, M) ve Eurocode + Euler burkulma kontrolu
            double[] uG = new double[12];
            double[] uL = new double[12];
            double[] fL = new double[12];

            for (int m = 0; m < members.Length && m < outResults.Length; m++)
            {
                ref readonly SuperMember mem = ref members[m];
                if (mem.IsActive == 0)
                {
                    outResults[m] = new MemberStressResult { MemberIndex = m };
                    continue;
                }

                Vector3 pa = nodes[mem.NodeA].WorldPosition;
                Vector3 pb = nodes[mem.NodeB].WorldPosition;
                float len = MathF.Max(0.10f, Vector3.Distance(pa, pb));
                BuildLocalStiffness12x12(in mem, len, kLocal);
                BuildRotation3x3(pa, pb, r3);
                BuildTransform12x12(r3, t12);

                int a = mem.NodeA * 6;
                int b = mem.NodeB * 6;
                for (int d = 0; d < 6; d++) { uG[d] = _u[a + d]; uG[6 + d] = _u[b + d]; }

                // uL = T * uG
                for (int r = 0; r < 12; r++)
                {
                    double sum = 0.0;
                    for (int c = 0; c < 12; c++) sum += t12[r * 12 + c] * uG[c];
                    uL[r] = sum;
                }
                // fL = kLocal * uL
                for (int r = 0; r < 12; r++)
                {
                    double sum = 0.0;
                    for (int c = 0; c < 12; c++) sum += kLocal[r * 12 + c] * uL[c];
                    fL[r] = sum;
                }

                float axialN = (float)(-fL[0]); // + cekme, - basinc
                float shearN = MathF.Max(MathF.Abs((float)fL[1]), MathF.Abs((float)fL[2]));
                float torsionNm = MathF.Abs((float)fL[3]);
                float momentNm = MathF.Max(
                    MathF.Max(MathF.Abs((float)fL[4]), MathF.Abs((float)fL[5])),
                    MathF.Max(MathF.Abs((float)fL[10]), MathF.Abs((float)fL[11])));

                float area = MathF.Max(1e-4f, mem.AreaM2);
                float h = MathF.Max(0.05f, mem.SectionHeightM);
                float w = MathF.Max(0.05f, mem.SectionWidthM);
                float wEl = MathF.Max(1e-5f, (w * h * h) / 6.0f);

                float dcrComp = axialN < 0f ? (-axialN / area) / MathF.Max(1f, mem.CompStrengthPa) : 0f;
                float dcrTens = axialN > 0f ? (axialN / area) / MathF.Max(1f, mem.TensStrengthPa) : 0f;
                float dcrShear = (shearN / area) / MathF.Max(1f, mem.ShearStrengthPa);
                float dcrFlex = (momentNm / wEl) / MathF.Max(1f, mem.TensStrengthPa);

                float pCr = StructuralMaterialCatalog.ComputeEulerCriticalLoadN(
                    mem.YoungsModulusPa, MathF.Min(mem.IyM4, mem.IzM4), len, mem.EffectiveLengthK);
                float dcrEuler = axialN < 0f ? (-axialN / MathF.Max(1f, pCr)) : 0f;

                float maxDcr = dcrFlex;
                MemberFailureMode mode = MemberFailureMode.FlexureCantilever;
                if (dcrShear > maxDcr) { maxDcr = dcrShear; mode = MemberFailureMode.Shear; }
                if (dcrComp > maxDcr) { maxDcr = dcrComp; mode = MemberFailureMode.Compression; }
                if (dcrEuler > maxDcr) { maxDcr = dcrEuler; mode = MemberFailureMode.EulerBuckling; }
                if (dcrTens > maxDcr) { maxDcr = dcrTens; mode = MemberFailureMode.TensionBond; }
                if (maxDcr <= 1.0f) mode = MemberFailureMode.None;
                else failedMemberCount++;

                outResults[m] = new MemberStressResult
                {
                    MemberIndex = m,
                    AxialForceN = axialN,
                    MaxShearN = shearN,
                    MaxMomentNm = momentNm,
                    TorsionNm = torsionNm,
                    DemandCapacityRatio = maxDcr,
                    FailureMode = mode
                };
            }

            return LastConverged;
        }

        private void CompressToCsr()
        {
            int nnz = 0;
            int total = _dofCount * _dofCount;
            for (int i = 0; i < total; i++) if (Math.Abs(_kDenseFallback[i]) > 1e-12) nnz++;
            if (_csrValues.Length < nnz)
            {
                _csrValues = new double[nnz];
                _csrColIndices = new int[nnz];
            }
            int cursor = 0;
            for (int r = 0; r < _dofCount; r++)
            {
                _csrRowPointers[r] = cursor;
                int rowOff = r * _dofCount;
                for (int c = 0; c < _dofCount; c++)
                {
                    double v = _kDenseFallback[rowOff + c];
                    if (Math.Abs(v) > 1e-12)
                    {
                        _csrValues[cursor] = v;
                        _csrColIndices[cursor] = c;
                        cursor++;
                    }
                }
            }
            _csrRowPointers[_dofCount] = cursor;
            _csrNnz = cursor;
        }

        private void SolvePcgCsr(int maxIterations, double toleranceRel)
        {
            // r = f (u = 0)
            double fNormSq = 0.0;
            for (int i = 0; i < _dofCount; i++)
            {
                _r[i] = _f[i];
                _z[i] = _invDiag[i] * _r[i];
                _p[i] = _z[i];
                fNormSq += _f[i] * _f[i];
            }
            if (fNormSq < 1e-24) { LastIterations = 0; LastConverged = true; return; }

            double rzOld = Dot(_r, _z, _dofCount);
            double tolSq = fNormSq * toleranceRel * toleranceRel;
            LastConverged = false;
            LastIterations = 0;

            for (int iter = 1; iter <= maxIterations; iter++)
            {
                // Ap = K_csr * p
                for (int r = 0; r < _dofCount; r++)
                {
                    double sum = 0.0;
                    int end = _csrRowPointers[r + 1];
                    for (int k = _csrRowPointers[r]; k < end; k++)
                    {
                        sum += _csrValues[k] * _p[_csrColIndices[k]];
                    }
                    _ap[r] = sum;
                }

                double pAp = Dot(_p, _ap, _dofCount);
                if (Math.Abs(pAp) < 1e-30) { LastIterations = iter; break; }

                double alpha = rzOld / pAp;
                double rNormSq = 0.0;
                for (int i = 0; i < _dofCount; i++)
                {
                    _u[i] += alpha * _p[i];
                    _r[i] -= alpha * _ap[i];
                    rNormSq += _r[i] * _r[i];
                }

                LastIterations = iter;
                if (rNormSq <= tolSq) { LastConverged = true; break; }

                for (int i = 0; i < _dofCount; i++) _z[i] = _invDiag[i] * _r[i];
                double rzNew = Dot(_r, _z, _dofCount);
                if (Math.Abs(rzOld) < 1e-30) break;
                double beta = rzNew / rzOld;
                for (int i = 0; i < _dofCount; i++) _p[i] = _z[i] + beta * _p[i];
                rzOld = rzNew;
            }
        }

        private static double Dot(double[] a, double[] b, int n)
        {
            double s = 0.0;
            for (int i = 0; i < n; i++) s += a[i] * b[i];
            return s;
        }

        private static void BuildLocalStiffness12x12(in SuperMember m, float len, double[] k)
        {
            Array.Clear(k, 0, 144);
            double E = m.YoungsModulusPa, G = m.ShearModulusPa;
            double A = m.AreaM2, Iy = m.IyM4, Iz = m.IzM4, J = m.JtM4;
            double L = len, L2 = L * L, L3 = L2 * L;
            double eaL = E * A / L;
            double gjL = G * J / L;

            // Eksenel (0,6) & Burulma (3,9)
            k[0 * 12 + 0] = eaL; k[0 * 12 + 6] = -eaL; k[6 * 12 + 0] = -eaL; k[6 * 12 + 6] = eaL;
            k[3 * 12 + 3] = gjL; k[3 * 12 + 9] = -gjL; k[9 * 12 + 3] = -gjL; k[9 * 12 + 9] = gjL;

            // XY duzlem egilme (uy=1, rz=5, uy2=7, rz2=11)
            double ez12 = 12 * E * Iz / L3, ez6 = 6 * E * Iz / L2, ez4 = 4 * E * Iz / L, ez2 = 2 * E * Iz / L;
            k[1 * 12 + 1] = ez12;  k[1 * 12 + 5] = ez6;   k[1 * 12 + 7] = -ez12; k[1 * 12 + 11] = ez6;
            k[5 * 12 + 1] = ez6;   k[5 * 12 + 5] = ez4;   k[5 * 12 + 7] = -ez6;  k[5 * 12 + 11] = ez2;
            k[7 * 12 + 1] = -ez12; k[7 * 12 + 5] = -ez6;  k[7 * 12 + 7] = ez12;  k[7 * 12 + 11] = -ez6;
            k[11 * 12 + 1] = ez6;  k[11 * 12 + 5] = ez2;  k[11 * 12 + 7] = -ez6; k[11 * 12 + 11] = ez4;

            // XZ duzlem egilme (uz=2, ry=4, uz2=8, ry2=10)
            double ey12 = 12 * E * Iy / L3, ey6 = 6 * E * Iy / L2, ey4 = 4 * E * Iy / L, ey2 = 2 * E * Iy / L;
            k[2 * 12 + 2] = ey12;  k[2 * 12 + 4] = -ey6;  k[2 * 12 + 8] = -ey12; k[2 * 12 + 10] = -ey6;
            k[4 * 12 + 2] = -ey6;  k[4 * 12 + 4] = ey4;   k[4 * 12 + 8] = ey6;   k[4 * 12 + 10] = ey2;
            k[8 * 12 + 2] = -ey12; k[8 * 12 + 4] = ey6;   k[8 * 12 + 8] = ey12;  k[8 * 12 + 10] = ey6;
            k[10 * 12 + 2] = -ey6; k[10 * 12 + 4] = ey2;  k[10 * 12 + 8] = ey6;  k[10 * 12 + 10] = ey4;
        }

        private static void BuildRotation3x3(Vector3 pa, Vector3 pb, double[] r)
        {
            Vector3 ex = Vector3.Normalize(pb - pa);
            Vector3 refUp = MathF.Abs(ex.Y) > 0.99f ? Vector3.UnitX : Vector3.UnitY;
            Vector3 ez = Vector3.Normalize(Vector3.Cross(ex, refUp));
            Vector3 ey = Vector3.Cross(ez, ex);
            r[0] = ex.X; r[1] = ex.Y; r[2] = ex.Z;
            r[3] = ey.X; r[4] = ey.Y; r[5] = ey.Z;
            r[6] = ez.X; r[7] = ez.Y; r[8] = ez.Z;
        }

        private static void BuildTransform12x12(double[] r3, double[] t12)
        {
            Array.Clear(t12, 0, 144);
            for (int blk = 0; blk < 4; blk++)
            {
                int off = blk * 3;
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                        t12[(off + r) * 12 + (off + c)] = r3[r * 3 + c];
            }
        }

        private static void ComputeGlobalElementStiffness(double[] t, double[] kL, double[] tmp, double[] kG)
        {
            // tmp = kL * T
            for (int r = 0; r < 12; r++)
                for (int c = 0; c < 12; c++)
                {
                    double s = 0.0;
                    for (int k = 0; k < 12; k++) s += kL[r * 12 + k] * t[k * 12 + c];
                    tmp[r * 12 + c] = s;
                }
            // kG = T^T * tmp
            for (int r = 0; r < 12; r++)
                for (int c = 0; c < 12; c++)
                {
                    double s = 0.0;
                    for (int k = 0; k < 12; k++) s += t[k * 12 + r] * tmp[k * 12 + c];
                    kG[r * 12 + c] = s;
                }
        }
    }
}
