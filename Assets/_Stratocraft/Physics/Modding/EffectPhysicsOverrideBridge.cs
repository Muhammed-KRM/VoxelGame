#nullable enable
using System;
using System.Numerics;
using Stratocraft.Core.Modding;

namespace Stratocraft.Physics.Modding
{
    public enum WorldEffectFieldShape : byte
    {
        Sphere = 0,
        Cylinder = 1,
        Box = 2
    }

    public struct WorldEffectFieldInstance
    {
        public uint FieldId;
        public WorldEffectFieldShape Shape;
        public Vector3 Center;
        public Vector3 HalfExtentsOrRadius;
        public byte HasGravityOverride;
        public float GravityScaleOverride;
        public float DragMultiplier;
        public Vector3 WindForceNewtons;
        public float AmbientTempDeltaC;
        public int ScriptHandle;
    }

    /// <summary>
    /// Faz M5 (Alt Paket 4): Efekt &amp; Alan kartlarinin (yercekimi anomalisi, firtina ruzgari,
    /// elektrik/isi alani ve korumali sandbox betikleri) fizik cisimlerine 0-GC uygulanmasi.
    /// </summary>
    public static class EffectPhysicsOverrideBridge
    {
        public static bool IsPointInsideField(in WorldEffectFieldInstance f, Vector3 p)
        {
            Vector3 d = p - f.Center;
            switch (f.Shape)
            {
                case WorldEffectFieldShape.Cylinder:
                {
                    float r = MathF.Max(0.05f, f.HalfExtentsOrRadius.X);
                    float hh = MathF.Max(0.05f, f.HalfExtentsOrRadius.Y);
                    return (d.X * d.X + d.Z * d.Z) <= r * r && MathF.Abs(d.Y) <= hh;
                }
                case WorldEffectFieldShape.Box:
                    return MathF.Abs(d.X) <= f.HalfExtentsOrRadius.X &&
                           MathF.Abs(d.Y) <= f.HalfExtentsOrRadius.Y &&
                           MathF.Abs(d.Z) <= f.HalfExtentsOrRadius.Z;
                default: // Sphere
                {
                    float r = MathF.Max(0.05f, f.HalfExtentsOrRadius.X);
                    return d.LengthSquared() <= r * r;
                }
            }
        }

        public static Vector3 EvaluateAndApplyFields(
            ReadOnlySpan<WorldEffectFieldInstance> activeFields,
            SandboxedScriptHost? scriptHost,
            float baseGravityScale,
            ref ModProductPhysicsBody body,
            float dt,
            out float netTempDeltaC)
        {
            Vector3 totalForce = Vector3.Zero;
            netTempDeltaC = 0f;
            body.GravityScale = baseGravityScale;

            for (int i = 0; i < activeFields.Length; i++)
            {
                ref readonly WorldEffectFieldInstance f = ref activeFields[i];
                if (!IsPointInsideField(in f, body.Position)) continue;

                if (f.HasGravityOverride != 0)
                    body.GravityScale = f.GravityScaleOverride;

                totalForce += f.WindForceNewtons;
                netTempDeltaC += f.AmbientTempDeltaC;

                if (f.DragMultiplier > 0f && dt > 0f)
                {
                    float damp = MathF.Max(0f, 1.0f - f.DragMultiplier * dt);
                    body.LinearVelocity *= damp;
                }

                if (scriptHost != null && f.ScriptHandle >= 0)
                {
                    var ctx = new PhysicsHookContext
                    {
                        DeltaTime = dt,
                        Position = body.Position,
                        Velocity = body.LinearVelocity,
                        TemperatureC = 20f + netTempDeltaC
                    };
                    if (scriptHost.ExecuteTick(f.ScriptHandle, ref ctx) == SandboxExecResult.Completed)
                    {
                        totalForce += ctx.ExternalForceOut;
                        if (ctx.HasGravityOverride != 0f)
                            body.GravityScale = ctx.GravityScaleOverride;
                    }
                }
            }

            return totalForce;
        }
    }
}
