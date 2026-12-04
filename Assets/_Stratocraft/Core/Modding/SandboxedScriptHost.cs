#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;

namespace Stratocraft.Core.Modding
{
    public enum SandboxCompileStatus : byte
    {
        Success = 0,
        SyntaxError = 1,
        SecurityViolation = 2
    }

    public enum SandboxExecResult : byte
    {
        Completed = 0,
        QuotaExceeded = 1,
        Quarantined = 2,
        InvalidHandle = 3
    }

    public struct SandboxedScriptQuota
    {
        public int MaxInstructionsPerTick;
        public int MaxWallMicroseconds;
        public int QuarantineFaultThreshold;

        public static SandboxedScriptQuota Default => new SandboxedScriptQuota
        {
            MaxInstructionsPerTick = 2048,
            MaxWallMicroseconds = 150,
            QuarantineFaultThreshold = 3
        };
    }

    /// <summary>
    /// 0-GC betik kancasi veri tamponu (IPhysicsOverrideHook).
    /// </summary>
    public struct PhysicsHookContext
    {
        public float DeltaTime;
        public Vector3 Position;
        public Vector3 Velocity;
        public Vector3 ExternalForceOut;
        public float GravityScaleOverride;
        public float HasGravityOverride;
        public float TemperatureC;
        public float CustomVar0;
        public float CustomVar1;
    }

    /// <summary>
    /// Faz M5 (TM15, TM16): Korumali (Sandboxed) mod betik yurutucusu.
    /// - Derleme sirasinda System.IO, File, System.Net, Reflection, Thread, Process vb. erisimleri
    ///   SecurityViolation ile reddeder.
    /// - Calisma zamaninda duz bytecode uzerinden 0 B/kare tahsisle calisir; komut/sure kotasi (2048 komut / 150 us)
    ///   asildiginda betigi derhal keser ve 3 ardisik hatada modu karantinaya alir.
    /// </summary>
    public sealed class SandboxedScriptHost
    {
        private enum OpCode : byte
        {
            Halt = 0,
            LoadConst = 1,
            LoadCtx = 2,
            StoreCtx = 3,
            Add = 4,
            Sub = 5,
            Mul = 6,
            Div = 7,
            Jump = 8,
            JumpIfFalse = 9,
            CmpLt = 10,
            CmpGt = 11
        }

        private enum CtxField : byte
        {
            DeltaTime = 0,
            PosX = 1, PosY = 2, PosZ = 3,
            VelX = 4, VelY = 5, VelZ = 6,
            ForceX = 7, ForceY = 8, ForceZ = 9,
            GravityScale = 10,
            HasGravityOverride = 11,
            TempC = 12,
            Var0 = 13,
            Var1 = 14
        }

        private struct BytecodeInstr
        {
            public OpCode Op;
            public int OperandInt;
            public float OperandFloat;
        }

        private sealed class CompiledScriptEntry
        {
            public string ModId = string.Empty;
            public BytecodeInstr[] Instructions = Array.Empty<BytecodeInstr>();
            public int ConsecutiveFaults;
            public bool IsQuarantined;
            public int TotalAborts;
        }

        private static readonly string[] s_ForbiddenSecurityTokens =
        {
            "system.io",
            "system.net",
            "system.reflection",
            "system.diagnostics",
            "system.threading",
            "system.runtime.interopservices",
            "file.",
            "directory.",
            "path.",
            "httpclient",
            "socket",
            "assembly.",
            "activator.",
            "process.",
            "environment.",
            "marshal.",
            "dllimport",
            "unsafe",
            "io.",
            "os.",
            "debug.",
            "package.",
            "require(",
            "dofile(",
            "loadfile(",
            "loadstring("
        };

        private readonly List<CompiledScriptEntry> _scripts = new(32);
        private readonly SandboxedScriptQuota _quota;
        private readonly float[] _vmStack = new float[64];

        public SandboxedScriptHost(SandboxedScriptQuota? quota = null)
        {
            _quota = quota ?? SandboxedScriptQuota.Default;
        }

        public bool IsScriptQuarantined(int handle)
            => (uint)handle < (uint)_scripts.Count && _scripts[handle].IsQuarantined;

        public int GetConsecutiveFaultCount(int handle)
            => (uint)handle < (uint)_scripts.Count ? _scripts[handle].ConsecutiveFaults : 0;

        public bool TryCompileAndRegisterModScript(
            string modId,
            string scriptSource,
            out int scriptHandle,
            out SandboxCompileStatus status,
            out string diagnostic)
        {
            scriptHandle = -1;
            diagnostic = string.Empty;

            if (string.IsNullOrWhiteSpace(scriptSource))
            {
                status = SandboxCompileStatus.SyntaxError;
                diagnostic = "Bos betik kaynagi.";
                return false;
            }

            string lower = scriptSource.ToLowerInvariant();
            for (int i = 0; i < s_ForbiddenSecurityTokens.Length; i++)
            {
                if (lower.IndexOf(s_ForbiddenSecurityTokens[i], StringComparison.Ordinal) >= 0)
                {
                    status = SandboxCompileStatus.SecurityViolation;
                    diagnostic = $"Guvenlik ihlali: '{s_ForbiddenSecurityTokens[i]}' sandbox disi yasakli erisim.";
                    return false;
                }
            }

            if (!TryCompileLines(scriptSource, out BytecodeInstr[] code, out diagnostic))
            {
                status = SandboxCompileStatus.SyntaxError;
                return false;
            }

            scriptHandle = _scripts.Count;
            _scripts.Add(new CompiledScriptEntry
            {
                ModId = string.IsNullOrWhiteSpace(modId) ? "unknown_mod" : modId.Trim(),
                Instructions = code
            });
            status = SandboxCompileStatus.Success;
            return true;
        }

        /// <summary>
        /// Betigi 0 B GC Alloc ve kati komut/sure kotasiyla yurutur.
        /// </summary>
        public SandboxExecResult ExecuteTick(int scriptHandle, ref PhysicsHookContext ctx)
        {
            if ((uint)scriptHandle >= (uint)_scripts.Count)
                return SandboxExecResult.InvalidHandle;

            CompiledScriptEntry entry = _scripts[scriptHandle];
            if (entry.IsQuarantined)
                return SandboxExecResult.Quarantined;

            BytecodeInstr[] code = entry.Instructions;
            int ip = 0;
            int sp = 0;
            int instrCount = 0;
            int maxInstr = System.Math.Max(16, _quota.MaxInstructionsPerTick);
            long deadlineTicks = Stopwatch.GetTimestamp() +
                                 (long)(System.Math.Max(10, _quota.MaxWallMicroseconds) * (Stopwatch.Frequency / 1_000_000.0));

            while ((uint)ip < (uint)code.Length)
            {
                if (++instrCount > maxInstr || ((instrCount & 63) == 0 && Stopwatch.GetTimestamp() > deadlineTicks))
                {
                    entry.TotalAborts++;
                    entry.ConsecutiveFaults++;
                    if (entry.ConsecutiveFaults >= System.Math.Max(1, _quota.QuarantineFaultThreshold))
                    {
                        entry.IsQuarantined = true;
                    }
                    return SandboxExecResult.QuotaExceeded;
                }

                ref readonly BytecodeInstr ins = ref code[ip++];
                switch (ins.Op)
                {
                    case OpCode.Halt:
                        entry.ConsecutiveFaults = 0;
                        return SandboxExecResult.Completed;

                    case OpCode.LoadConst:
                        if (sp < _vmStack.Length) _vmStack[sp++] = ins.OperandFloat;
                        break;

                    case OpCode.LoadCtx:
                        if (sp < _vmStack.Length) _vmStack[sp++] = ReadCtxField(in ctx, (CtxField)ins.OperandInt);
                        break;

                    case OpCode.StoreCtx:
                        if (sp > 0) WriteCtxField(ref ctx, (CtxField)ins.OperandInt, _vmStack[--sp]);
                        break;

                    case OpCode.Add:
                        if (sp >= 2) { float b = _vmStack[--sp]; _vmStack[sp - 1] += b; }
                        break;

                    case OpCode.Sub:
                        if (sp >= 2) { float b = _vmStack[--sp]; _vmStack[sp - 1] -= b; }
                        break;

                    case OpCode.Mul:
                        if (sp >= 2) { float b = _vmStack[--sp]; _vmStack[sp - 1] *= b; }
                        break;

                    case OpCode.Div:
                        if (sp >= 2)
                        {
                            float b = _vmStack[--sp];
                            _vmStack[sp - 1] = MathF.Abs(b) > 1e-6f ? _vmStack[sp - 1] / b : 0f;
                        }
                        break;

                    case OpCode.CmpLt:
                        if (sp >= 2)
                        {
                            float b = _vmStack[--sp];
                            float a = _vmStack[--sp];
                            _vmStack[sp++] = a < b ? 1f : 0f;
                        }
                        break;

                    case OpCode.CmpGt:
                        if (sp >= 2)
                        {
                            float b = _vmStack[--sp];
                            float a = _vmStack[--sp];
                            _vmStack[sp++] = a > b ? 1f : 0f;
                        }
                        break;

                    case OpCode.Jump:
                        ip = ins.OperandInt;
                        break;

                    case OpCode.JumpIfFalse:
                        if (sp > 0 && _vmStack[--sp] == 0f) ip = ins.OperandInt;
                        break;
                }
            }

            entry.ConsecutiveFaults = 0;
            return SandboxExecResult.Completed;
        }

        private static float ReadCtxField(in PhysicsHookContext c, CtxField f) => f switch
        {
            CtxField.DeltaTime => c.DeltaTime,
            CtxField.PosX => c.Position.X,
            CtxField.PosY => c.Position.Y,
            CtxField.PosZ => c.Position.Z,
            CtxField.VelX => c.Velocity.X,
            CtxField.VelY => c.Velocity.Y,
            CtxField.VelZ => c.Velocity.Z,
            CtxField.ForceX => c.ExternalForceOut.X,
            CtxField.ForceY => c.ExternalForceOut.Y,
            CtxField.ForceZ => c.ExternalForceOut.Z,
            CtxField.GravityScale => c.GravityScaleOverride,
            CtxField.HasGravityOverride => c.HasGravityOverride,
            CtxField.TempC => c.TemperatureC,
            CtxField.Var0 => c.CustomVar0,
            _ => c.CustomVar1
        };

        private static void WriteCtxField(ref PhysicsHookContext c, CtxField f, float val)
        {
            switch (f)
            {
                case CtxField.ForceX: c.ExternalForceOut.X = val; break;
                case CtxField.ForceY: c.ExternalForceOut.Y = val; break;
                case CtxField.ForceZ: c.ExternalForceOut.Z = val; break;
                case CtxField.GravityScale:
                    c.GravityScaleOverride = val;
                    c.HasGravityOverride = 1f;
                    break;
                case CtxField.TempC: c.TemperatureC = val; break;
                case CtxField.Var0: c.CustomVar0 = val; break;
                case CtxField.Var1: c.CustomVar1 = val; break;
            }
        }

        private static bool TryMapField(string token, out CtxField field)
        {
            switch (token.Trim().ToLowerInvariant())
            {
                case "dt": field = CtxField.DeltaTime; return true;
                case "px": field = CtxField.PosX; return true;
                case "py": field = CtxField.PosY; return true;
                case "pz": field = CtxField.PosZ; return true;
                case "vx": field = CtxField.VelX; return true;
                case "vy": field = CtxField.VelY; return true;
                case "vz": field = CtxField.VelZ; return true;
                case "fx": field = CtxField.ForceX; return true;
                case "fy": field = CtxField.ForceY; return true;
                case "fz": field = CtxField.ForceZ; return true;
                case "gravity_scale": field = CtxField.GravityScale; return true;
                case "temp_c": field = CtxField.TempC; return true;
                case "v0": field = CtxField.Var0; return true;
                case "v1": field = CtxField.Var1; return true;
                default: field = CtxField.Var0; return false;
            }
        }

        private static bool TryCompileLines(string source, out BytecodeInstr[] result, out string error)
        {
            error = string.Empty;
            var code = new List<BytecodeInstr>(32);
            var loopStarts = new Stack<(int LoopStartIdx, int JumpFalsePatchIdx)>();

            string normalized = source.Replace(";", "\n");
            string[] lines = normalized.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            for (int l = 0; l < lines.Length; l++)
            {
                string line = lines[l].Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("--", StringComparison.Ordinal) || line.StartsWith("//", StringComparison.Ordinal))
                    continue;

                if (line.Equals("while true do", StringComparison.OrdinalIgnoreCase))
                {
                    int startIdx = code.Count;
                    code.Add(new BytecodeInstr { Op = OpCode.LoadConst, OperandFloat = 1f });
                    int patchIdx = code.Count;
                    code.Add(new BytecodeInstr { Op = OpCode.JumpIfFalse, OperandInt = 0 });
                    loopStarts.Push((startIdx, patchIdx));
                    continue;
                }

                if (line.Equals("end", StringComparison.OrdinalIgnoreCase))
                {
                    if (loopStarts.Count == 0)
                    {
                        error = $"Satir {l + 1}: eslesmeyen 'end'.";
                        result = Array.Empty<BytecodeInstr>();
                        return false;
                    }
                    var top = loopStarts.Pop();
                    code.Add(new BytecodeInstr { Op = OpCode.Jump, OperandInt = top.LoopStartIdx });
                    BytecodeInstr jif = code[top.JumpFalsePatchIdx];
                    jif.OperandInt = code.Count;
                    code[top.JumpFalsePatchIdx] = jif;
                    continue;
                }

                if (line.StartsWith("local ", StringComparison.OrdinalIgnoreCase))
                {
                    line = line.Substring(6).Trim();
                }

                int eqIdx = line.IndexOf('=');
                if (eqIdx <= 0)
                {
                    error = $"Satir {l + 1}: sozdizimi hatasi '{line}'.";
                    result = Array.Empty<BytecodeInstr>();
                    return false;
                }

                string lhs = line.Substring(0, eqIdx).Trim();
                string rhs = line.Substring(eqIdx + 1).Trim();
                if (!TryMapField(lhs, out CtxField dstField))
                {
                    error = $"Satir {l + 1}: bilinmeyen degisken '{lhs}'.";
                    result = Array.Empty<BytecodeInstr>();
                    return false;
                }

                if (!TryEmitSimpleExpr(rhs, code))
                {
                    error = $"Satir {l + 1}: gecersiz ifade '{rhs}'.";
                    result = Array.Empty<BytecodeInstr>();
                    return false;
                }
                code.Add(new BytecodeInstr { Op = OpCode.StoreCtx, OperandInt = (int)dstField });
            }

            if (loopStarts.Count > 0)
            {
                error = "Kapatilmamis 'while ... do' blogu.";
                result = Array.Empty<BytecodeInstr>();
                return false;
            }

            code.Add(new BytecodeInstr { Op = OpCode.Halt });
            result = code.ToArray();
            return true;
        }

        private static bool TryEmitSimpleExpr(string expr, List<BytecodeInstr> code)
        {
            char[] ops = { '+', '-', '*', '/' };
            for (int oi = 0; oi < ops.Length; oi++)
            {
                char opChar = ops[oi];
                int opIdx = expr.IndexOf(opChar, 1);
                if (opIdx > 0)
                {
                    string a = expr.Substring(0, opIdx).Trim();
                    string b = expr.Substring(opIdx + 1).Trim();
                    if (!TryEmitAtom(a, code) || !TryEmitAtom(b, code)) return false;
                    code.Add(new BytecodeInstr
                    {
                        Op = opChar switch
                        {
                            '+' => OpCode.Add,
                            '-' => OpCode.Sub,
                            '*' => OpCode.Mul,
                            _ => OpCode.Div
                        }
                    });
                    return true;
                }
            }
            return TryEmitAtom(expr, code);
        }

        private static bool TryEmitAtom(string token, List<BytecodeInstr> code)
        {
            if (float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float num))
            {
                code.Add(new BytecodeInstr { Op = OpCode.LoadConst, OperandFloat = num });
                return true;
            }
            if (TryMapField(token, out CtxField fld))
            {
                code.Add(new BytecodeInstr { Op = OpCode.LoadCtx, OperandInt = (int)fld });
                return true;
            }
            return false;
        }
    }
}
