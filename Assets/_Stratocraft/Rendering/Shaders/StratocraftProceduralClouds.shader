Shader "Stratocraft/ProceduralClouds"
{
    // Paket 4A canli PlayMode duzeltmesi (v2):
    // - Tek bir buyuk bulut "slab" hacmi + tek bir yagmur hacmi cizilir (81 ayri kutu yerine) -> kutu kenari izgara
    //   cizgileri yok, overdraw = 1.
    // - Hucre basina bulut suyu ve yagis 9x9 AOI dizileri olarak (_CloudWater81 / _CloudPrecip81) GPU'ya yazilir ve
    //   dunya XZ'sinde bilinear orneklenir (izgara disinda kenar hucreleri ufka kadar uzatilir).
    // - Kamera isini hacimle (AABB) kesistirilir, sahne derinligiyle kirpilir (ZTest Always + _CameraDepthTexture),
    //   boylece alttan, icinden veya agac/arazi onunden bakildiginda dogru gorunur.
    // - 0 MB doku VRAM: tum gurultu ALU ile uretilir.
    Properties
    {
        _CloudBaseColor ("Cloud Illuminated Color", Color) = (0.97, 0.98, 1.0, 1.0)
        _CloudShadowColor ("Cloud Storm Underbelly Color", Color) = (0.36, 0.40, 0.48, 1.0)
        _CloudExtinctionSigma ("Beer-Lambert Extinction Sigma", Float) = 0.11
        _HenyeyForwardG ("Henyey-Greenstein Forward G", Range(0.0, 0.92)) = 0.60
        _HenyeyBackG ("Henyey-Greenstein Backscatter G", Range(-0.85, 0.0)) = -0.25
        _CloudNoiseScale ("Cloud Noise Scale", Float) = 0.0065
        _RainStreakColor ("Local Rain Streak Tint", Color) = (0.72, 0.80, 0.90, 0.60)
        _RainFallSpeed ("Rain Fall Speed (m/s)", Float) = 14.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+20"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }
        LOD 300

        Pass
        {
            Name "ProceduralCloudsAndLocalRainForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CloudRainVert
            #pragma fragment CloudRainFrag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CloudBaseColor;
                float4 _CloudShadowColor;
                float _CloudExtinctionSigma;
                float _HenyeyForwardG;
                float _HenyeyBackG;
                float _CloudNoiseScale;
                float4 _RainStreakColor;
                float _RainFallSpeed;
            CBUFFER_END

            // Kuresel atmosfer degiskenleri (Stage1AtmosphereCloudAndRainRenderer surer)
            float4 _GlobalCloudGridParams;     // x = ort. bulut suyu, y = taban Y, z = tepe Y, w = golge siddeti
            float4 _GlobalWindVector;          // x = ruzgar X, y = hiz, z = ruzgar Z, w = firtina kararma (0..1)
            float4 _GlobalHorizonOpticsParams; // x/y = bati/dogu nem, z = basinc, w = kizil ufuk siddeti
            float4 _CloudGridOrigin;           // x = izgara min X, y = izgara min Z, z = hucre boyu (64), w = kenar hucre sayisi (9)
            float4 _CloudSlabParams;           // x = bulut taban Y, y = bulut tepe Y, z = yagmur zemin Y, w = genel ortu (0..1)
            float _GlobalPrecipKind;           // 0 = None, 1 = Rain, 2 = Snow, 3 = Hail
            float _GlobalBlizzardFactor01;     // 0..1 tipi / bora beyazlama siddeti
            float _PlayerUnderRoof01;          // 0 = acik gokyuzu, 1 = cati/ic mekan alti (<= 12m yagis maskelenir)
            float _CloudWater81[81];
            float _CloudPrecip81[81];

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR; // R >= 0.5: yagmur hacmi, R < 0.5: bulut hacmi
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 vtxColor   : TEXCOORD1;
                float3 boxMinWS   : TEXCOORD2;
                float3 boxMaxWS   : TEXCOORD3;
            };

            // ------------------------------------------------------------------
            // PT-09: Puruzsuz, 0-izgara, 0-kareleme (C2 quintic + dondurulmus FBM + IGN dithering)
            // ------------------------------------------------------------------
            float InterleavedGradientNoise(float2 screenPx)
            {
                float3 magic = float3(0.06711056, 0.00583715, 52.9829189);
                return frac(magic.z * frac(dot(screenPx, magic.xy)));
            }

            float Hash31(float3 p)
            {
                p = frac(p * float3(443.8975, 397.2973, 491.1871));
                p += dot(p, p.yxz + 19.19);
                return frac((p.x + p.y) * p.z);
            }

            float ValueNoise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                // C2 surekli besinci derece (quintic) Hermite -> eksen hizali kare/kose izlerini %100 giderir
                float3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);

                float n000 = Hash31(i);
                float n100 = Hash31(i + float3(1, 0, 0));
                float n010 = Hash31(i + float3(0, 1, 0));
                float n110 = Hash31(i + float3(1, 1, 0));
                float n001 = Hash31(i + float3(0, 0, 1));
                float n101 = Hash31(i + float3(1, 0, 1));
                float n011 = Hash31(i + float3(0, 1, 1));
                float n111 = Hash31(i + float3(1, 1, 1));

                return lerp(
                    lerp(lerp(n000, n100, u.x), lerp(n010, n110, u.x), u.y),
                    lerp(lerp(n001, n101, u.x), lerp(n011, n111, u.x), u.y),
                    u.z);
            }

            float3 RotateOctave(float3 p)
            {
                // Eksen hizali izgara desenlerini tamamen kiran ortonormal 3B oktav donusu
                const float3x3 m = float3x3(
                     0.00,  0.80,  0.60,
                    -0.80,  0.36, -0.48,
                    -0.60, -0.48,  0.64);
                return mul(m, p);
            }

            float CloudFbm(float3 p)
            {
                float v = ValueNoise3D(p) * 0.52;
                p = RotateOctave(p * 2.04) + float3(17.3, 9.1, 23.7);
                v += ValueNoise3D(p) * 0.27;
                p = RotateOctave(p * 2.08) + float3(41.7, 13.4, 7.9);
                v += ValueNoise3D(p) * 0.14;
                p = RotateOctave(p * 2.11) + float3(11.2, 29.5, 37.1);
                v += ValueNoise3D(p) * 0.07;
                return v;
            }

            int GridIndex(int cx, int cz)
            {
                int side = (int)_CloudGridOrigin.w;
                cx = clamp(cx, 0, side - 1);
                cz = clamp(cz, 0, side - 1);
                return cz * side + cx;
            }

            float SampleWaterGrid(float2 xz)
            {
                // Organik alan carpitmasi + C2 quintic enterpolasyon + AOI sinir disi yumusak ufuk harmani (0 kare-izgara!)
                float2 warp = float2(
                    sin(xz.y * 0.011 + cos(xz.x * 0.009) * 1.3),
                    cos(xz.x * 0.011 - sin(xz.y * 0.009) * 1.3)) * 24.0;
                float2 warpedXZ = xz + warp;

                float cellSize = max(_CloudGridOrigin.z, 1.0);
                float side = max(_CloudGridOrigin.w, 1.0);
                float2 g = (warpedXZ - _CloudGridOrigin.xy) / cellSize - 0.5;
                int2 i0 = (int2)floor(g);
                float2 f = saturate(g - (float2)i0);
                float2 t = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);

                float a = _CloudWater81[GridIndex(i0.x, i0.y)];
                float b = _CloudWater81[GridIndex(i0.x + 1, i0.y)];
                float c = _CloudWater81[GridIndex(i0.x, i0.y + 1)];
                float d = _CloudWater81[GridIndex(i0.x + 1, i0.y + 1)];
                float gridWater = lerp(lerp(a, b, t.x), lerp(c, d, t.x), t.y);

                // 9x9 AOI penceresinin disinda kenar hucrelerini serit gibi uzatmak yerine kuresel ortalama bulut suyuna yumusak gec
                float2 gridCenter = _CloudGridOrigin.xy + (0.5 * side * cellSize);
                float distFromCenter = length(xz - gridCenter);
                float outerBlend = smoothstep(side * cellSize * 0.36, side * cellSize * 0.56, distFromCenter);
                float ambientWater = max(_GlobalCloudGridParams.x, _CloudSlabParams.w * 1.2);
                return lerp(gridWater, ambientWater, outerBlend);
            }

            float SamplePrecipGrid(float2 xz)
            {
                float2 warp = float2(sin(xz.y * 0.013), cos(xz.x * 0.013)) * 12.0;
                float cellSize = max(_CloudGridOrigin.z, 1.0);
                float2 g = ((xz + warp) - _CloudGridOrigin.xy) / cellSize - 0.5;
                int2 i0 = (int2)floor(g);
                float2 f = saturate(g - (float2)i0);
                float2 t = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
                float a = _CloudPrecip81[GridIndex(i0.x, i0.y)];
                float b = _CloudPrecip81[GridIndex(i0.x + 1, i0.y)];
                float c = _CloudPrecip81[GridIndex(i0.x, i0.y + 1)];
                float d = _CloudPrecip81[GridIndex(i0.x + 1, i0.y + 1)];
                return lerp(lerp(a, b, t.x), lerp(c, d, t.x), t.y);
            }

            bool RayBox(float3 ro, float3 rd, float3 bmin, float3 bmax, out float tNear, out float tFar)
            {
                float3 inv = 1.0 / (abs(rd) > 1e-5 ? rd : (rd >= 0 ? 1e-5 : -1e-5));
                float3 t0 = (bmin - ro) * inv;
                float3 t1 = (bmax - ro) * inv;
                float3 tmin = min(t0, t1);
                float3 tmax = max(t0, t1);
                tNear = max(max(tmin.x, tmin.y), tmin.z);
                tFar = min(min(tmax.x, tmax.y), tmax.z);
                return tFar > max(tNear, 0.0);
            }

            float HenyeyGreenstein(float cosTheta, float g)
            {
                float g2 = g * g;
                return (1.0 - g2) / (4.0 * 3.14159265 * pow(max(1e-4, 1.0 + g2 - 2.0 * g * cosTheta), 1.5));
            }

            Varyings CloudRainVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.vtxColor = input.color;
                o.boxMinWS = TransformObjectToWorld(float3(-0.5, -0.5, -0.5));
                o.boxMaxWS = TransformObjectToWorld(float3(0.5, 0.5, 0.5));
                return o;
            }

            half4 CloudRainFrag(Varyings input) : SV_Target
            {
                float3 ro = _WorldSpaceCameraPos;
                float3 rd = normalize(input.positionWS - ro);
                float3 bmin = min(input.boxMinWS, input.boxMaxWS);
                float3 bmax = max(input.boxMinWS, input.boxMaxWS);

                float tNear, tFar;
                if (!RayBox(ro, rd, bmin, bmax, tNear, tFar))
                {
                    discard;
                }

                // Sahne derinligi ile kirp (agac/arazi/cati onundeki kisim cizilir, arkasindaki gizlenir)
                float2 screenUv = input.positionCS.xy / _ScaledScreenParams.xy;
                float rawDepth = SampleSceneDepth(screenUv);
                float eyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float3 camFwd = -UNITY_MATRIX_V[2].xyz;
                float sceneDist = eyeDepth / max(1e-3, dot(rd, camFwd));

                float tEnter = max(tNear, 0.0);
                float tExit = min(tFar, sceneDist);
                if (tExit <= tEnter)
                {
                    discard;
                }

                Light mainLight = GetMainLight();
                float3 sunDir = normalize(mainLight.direction);
                float3 lightCol = mainLight.color;
                float3 ambientUp = max(SampleSH(float3(0.0, 1.0, 0.0)), 0.02);
                float3 wind = float3(_GlobalWindVector.x, 0.0, _GlobalWindVector.z);
                float storm01 = saturate(_GlobalWindVector.w);
                int precipKind = (int)round(_GlobalPrecipKind);
                float blizzard01 = saturate(_GlobalBlizzardFactor01);
                bool isSnow = (precipKind == 2);
                bool isHail = (precipKind == 3);
                // IGN ekran-uzayi jitter -> bulut raymarch dilimlenmesi / kare-kare banding'i sifirlar
                float jitter = InterleavedGradientNoise(input.positionCS.xy + frac(_Time.y * 7.0) * 64.0);

                // ==============================================================
                // YAGIS HACMI (COLOR.r >= 0.5): Yagmur (1), Kar / Tipi (2), Dolu (3)
                // ==============================================================
                if (input.vtxColor.r >= 0.5)
                {
                    float segLen = min(tExit - tEnter, 220.0);
                    float closeIndoorFade = 1.0 - saturate(_PlayerUnderRoof01) * 0.92;
                    float haze = 0.0;
                    [unroll]
                    for (int s = 0; s < 5; s++)
                    {
                        float tt = tEnter + segLen * ((s + jitter) / 5.0);
                        float3 p = ro + rd * tt;
                        float precipMm = SamplePrecipGrid(p.xz);
                        float closeMask = lerp(closeIndoorFade, 1.0, smoothstep(8.0, 12.0, tt));
                        haze += saturate(precipMm / (isSnow ? 5.0 : 10.0)) * (segLen / 5.0) * closeMask;
                    }
                    float hazeRate = isSnow ? lerp(0.0085, 0.024, blizzard01) : 0.0065;
                    float hazeAlpha = 1.0 - exp(-haze * hazeRate);

                    // Yakin dusen yagis parcaciklari (v_term: yagmur ~7.5 m/s, kar ~1.2 m/s, dolu ~14.0 m/s)
                    float streak = 0.0;
                    float windTiltScale = isSnow ? 0.16 : (isHail ? 0.016 : 0.030);
                    float fallSpeedScale = isSnow ? 2.4 : (isHail ? max(_RainFallSpeed * 1.35, 9.0) * 0.45 : max(_RainFallSpeed, 4.0) * 0.35);

                    [unroll]
                    for (int k = 0; k < 2; k++)
                    {
                        float dist = (k == 0 ? 2.5 : 6.0);
                        float tt = tEnter + dist;
                        if (tt < tExit)
                        {
                            float3 p = ro + rd * tt;
                            float precip01 = saturate(SamplePrecipGrid(p.xz) / (isSnow ? 4.0 : 8.0));
                            float3 tp = p;
                            tp.xz -= wind.xz * (p.y * windTiltScale);
                            if (isSnow)
                            {
                                tp.x += sin(_Time.y * 2.6 + p.y * 1.3 + k * 1.7) * 0.35;
                                tp.z += cos(_Time.y * 2.1 + p.y * 1.1) * 0.35;
                            }
                            float fall = tp.y * 0.35 + _Time.y * fallSpeedScale;
                            float2 cell = tp.xz * (isSnow ? (k == 0 ? 6.5 : 4.0) : (k == 0 ? 9.0 : 5.0));
                            float h = Hash31(float3(floor(cell), k * 7.0));
                            float2 fr = frac(cell) - 0.5;
                            float core = isSnow
                                ? smoothstep(0.24, 0.04, length(fr))
                                : (isHail
                                    ? smoothstep(0.16, 0.02, abs(fr.x)) * smoothstep(0.26, 0.06, abs(fr.y))
                                    : smoothstep(0.10, 0.0, abs(fr.x)) * smoothstep(0.45, 0.2, abs(fr.y)));
                            float pulse = isSnow
                                ? smoothstep(0.25, 0.85, frac(fall + h * 5.3))
                                : smoothstep(0.6, 0.95, frac(fall + h * 5.3));
                            float densityGate = isSnow ? step(lerp(0.45, 0.15, blizzard01), h) : step(0.55, h);
                            float streakMask = lerp(closeIndoorFade, 1.0, smoothstep(8.0, 12.0, tt));
                            streak += core * pulse * densityGate * precip01 * streakMask;
                        }
                    }

                    float3 baseTint = isSnow
                        ? float3(0.90, 0.94, 0.99)
                        : (isHail ? float3(0.88, 0.93, 0.99) : _RainStreakColor.rgb);
                    float3 precipCol = baseTint * (lightCol * (isSnow ? 0.72 : 0.55) + ambientUp * (isSnow ? 1.15 : 0.9));
                    float alphaMult = isSnow ? lerp(1.35, 1.85, blizzard01) : 1.4;
                    float alpha = saturate(hazeAlpha * (isSnow ? 0.90 : 0.75) + streak * (isSnow ? 0.65 : 0.45)) * _RainStreakColor.a * alphaMult;
                    if (alpha <= 0.003) discard;
                    return half4(precipCol, (half)alpha);
                }

                // ==============================================================
                // BULUT SLAB HACMI (COLOR.r < 0.5) — PT-09: 20 adim, yumusak ic-bulut ucus hissiyati & ufuk egriligi
                // ==============================================================
                float baseY = _CloudSlabParams.x;
                float topY = max(_CloudSlabParams.y, baseY + 12.0);
                float thickness = topY - baseY;
                bool cameraInsideClouds = (tNear <= 0.0);

                tExit = min(tExit, tEnter + 1050.0);
                const int STEPS = 20;
                float stepLen = (tExit - tEnter) / STEPS;
                float transmittance = 1.0;
                float3 scattered = 0.0;
                float cosTheta = dot(rd, sunDir);
                float phase = lerp(HenyeyGreenstein(cosTheta, _HenyeyBackG), HenyeyGreenstein(cosTheta, _HenyeyForwardG), 0.7) * 4.0 * 3.14159265;
                float noiseScale = max(_CloudNoiseScale, 0.001);
                float3 windOffset = wind * _Time.y * 0.6;
                float sigma = max(_CloudExtinctionSigma, 0.005);

                [loop]
                for (int i = 0; i < STEPS; i++)
                {
                    float tt = tEnter + stepLen * (i + jitter);
                    float3 p = ro + rd * tt;
                    // Gezegen ufuk egriligi: uzak bulutlar duz kutu kesigi yerine ufka dogal egilir
                    float2 horizDelta = p.xz - ro.xz;
                    float horizDistSq = dot(horizDelta, horizDelta);
                    float curvedY = p.y + (horizDistSq * 0.0000085);
                    float h01 = saturate((curvedY - baseY) / thickness);
                    float heightProfile = smoothstep(0.0, 0.16, h01) * smoothstep(1.0, 0.36, h01);
                    float water = SampleWaterGrid(p.xz);
                    float coverage = saturate(water / 1.8);
                    if (water < 0.05 || heightProfile < 0.01)
                    {
                        continue;
                    }

                    float n = CloudFbm((p - windOffset) * noiseScale);
                    float threshold = lerp(0.64, 0.32, coverage);
                    float density = saturate((n - threshold) * 3.6) * heightProfile;
                    if (cameraInsideClouds)
                    {
                        // Kamera bulut icine girdiginde sert yakin-duzlem kesigi yerine ipeksi sisli hacim gecisi
                        float nearSoft = smoothstep(0.0, 12.0, tt);
                        density = max(density * nearSoft, coverage * heightProfile * 0.22 * nearSoft);
                    }
                    if (density < 0.002)
                    {
                        continue;
                    }

                    float ext = density * sigma;
                    float stepT = exp(-ext * stepLen);

                    // Isik: tepeye ve gunese bakan kisim parlak beyaz, taban (ozellikle firtinada) koyu kursuni;
                    // kar/tipi bulutlarinda soguk gumus-arduvaz kapali gokyuzu tonu
                    float sunLit = saturate(0.45 + h01 * 0.75) * (0.6 + 0.4 * saturate(sunDir.y + 0.2));
                    float3 stormUnderbelly = lerp(_CloudShadowColor.rgb, float3(0.16, 0.18, 0.22), storm01);
                    float3 underbelly = lerp(stormUnderbelly, float3(0.42, 0.46, 0.54), (isSnow ? 0.50 : 0.0) + blizzard01 * 0.35);
                    float3 lit = _CloudBaseColor.rgb * (lightCol * sunLit * (0.95 + 0.30 * phase) + ambientUp * 1.15);
                    float3 shade = underbelly * (ambientUp * 1.35 + lightCol * 0.30);
                    float3 col = lerp(shade, lit, saturate(h01 * 0.85 + 0.35 - density * 0.30));

                    scattered += transmittance * (1.0 - stepT) * col;
                    transmittance *= stepT;
                    if (transmittance < 0.02)
                    {
                        break;
                    }
                }

                float alphaC = 1.0 - transmittance;
                // Uzak ufukta puruzsuz sise karis (sert kutu kenarini tamamen gizler)
                float fade = saturate(1.0 - (tEnter - 950.0) / 1100.0);
                alphaC *= fade;
                if (alphaC <= 0.003)
                {
                    discard;
                }

                float3 outCol = scattered / max(1.0 - transmittance, 1e-3);
                float fogFactor = ComputeFogFactor(TransformWorldToHClip(ro + rd * tEnter).z);
                outCol = MixFog(outCol, fogFactor);
                return half4(outCol, (half)alphaC);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
