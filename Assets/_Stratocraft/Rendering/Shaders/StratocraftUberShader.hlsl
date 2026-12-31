#ifndef STRATOCRAFT_UBER_SHADER_INCLUDED
#define STRATOCRAFT_UBER_SHADER_INCLUDED

// ==============================================================================
// Stratocraft UV-Free Procedural Uber-Shader Cekirdegi (URP 17 Forward+ & DOTS)
// - Color32 Sozlesmesi: R=MaterialID (nointerpolation uint), G=Temperature (T^4),
//   B=Sharpness/FacetContrast, A=CavityAO
// - Astroneer / Deep Rock Galactic ddx/ddy Flat-Faceted Low-Poly Normaller
// - Kuresel 256x16 LUT + 16x MatCap + 2-Tap IQ Biplanar MicroDetail + SSAO + Golge
// - SRP Batcher & Entities Graphics (BatchRendererGroup) %100 Uyumlu
// ==============================================================================

#include "StratocraftInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

struct StratocraftAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float4 color      : COLOR;     // R=MaterialID (veya Direct RGB), G=Temp, B=Sharpness/FacetTone, A=CavityAO
    float4 uv1        : TEXCOORD1; // Opsiyonel yedek metadata
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct StratocraftVaryings
{
    float4 positionCS               : SV_POSITION;
    float3 positionWS               : TEXCOORD0;
    float3 normalWS                 : TEXCOORD1;
    float3 positionOS               : TEXCOORD2;
    nointerpolation uint matId      : TEXCOORD3;
    float3 tempSharpAo              : TEXCOORD4;
    float4 directColorAndFog        : TEXCOORD5; // rgb = vertexCol.rgb, a = fogFactor
    float3 structureVisualMeta      : TEXCOORD6; // x = mortarWetness01, y = stressCrack01, z = charDepth01 (0 VRAM)
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

/// sRGB (0..1) tablo rengini aktif renk uzayina (Linear ise dogrusal uzaya) cevirir.
float3 ConvertLutSrgbToActiveColorSpace(float3 srgbCol)
{
#if defined(UNITY_COLORSPACE_GAMMA)
    return srgbCol;
#else
    // Exact piecewise sRGB -> Linear
    float3 lo = srgbCol / 12.92;
    float3 hi = pow(max((srgbCol + 0.055) / 1.055, 0.0), 2.4);
    return (srgbCol <= 0.04045) ? lo : hi;
#endif
}

/// Unity Linear Color Space modunda GPU Input Assembler Color32.rgb (UInt8 UNORM_SRGB) kanallarini
/// otomatik Linear uzaya cevirir. Ters parcali donusum ile 0..255 tam sayilari %100 kayipsiz geri kazanilir.
float3 RecoverRawColor32Bytes01(float3 gpuColorRgb)
{
#if defined(UNITY_COLORSPACE_GAMMA)
    return saturate(gpuColorRgb);
#else
    float3 c = max(gpuColorRgb, 0.0);
    float3 lo = c * 12.92;
    float3 hi = 1.055 * pow(c, 1.0 / 2.4) - 0.055;
    return saturate((c <= 0.0031308) ? lo : hi);
#endif
}

/// 256x16 LUT dokusundan MaterialID (0..255) ve satir (0..15) texel'ini filtre/mip olmadan tam okur.
/// Not: Unity PNG yukleyicisi dikey ekseni ters cevirdigi icin PIL lut[0] satiri GPU bellekte y = 15 satirindadir.
float4 LoadMaterialLutExact(uint matId, uint rowIdx)
{
    int flippedY = 15 - (int)min(rowIdx, 15u);
    int2 coord = int2((int)(matId & 255u), flippedY);
    return LOAD_TEXTURE2D(_MaterialPaletteLUT, coord);
}

/// 4x4 (16 kure) MatCap atlasindan gorunum-uzayi normaline gore sifir-isik maliyetli yansima okur.
float3 SampleMatCap16x(float3 normalWS, uint matCapIndex)
{
    float3 normalVS = normalize(mul((float3x3)UNITY_MATRIX_V, normalWS));
    float2 localUv = clamp(normalVS.xy * 0.48 + 0.5, 0.02, 0.98);
    uint tileX = matCapIndex & 3u;
    uint tileY = (matCapIndex >> 2u) & 3u;
    float2 atlasUv = (float2((float)tileX, (float)(3u - tileY)) + localUv) * 0.25;
    float3 rawMc = SAMPLE_TEXTURE2D(_MatCapAtlas16x, sampler_MatCapAtlas16x, atlasUv).rgb;
    return rawMc;
}

/// Inigo Quilez 2-Tap Biplanar Mapping (textureGrad ile eksen gecisinde mip dikis hatasini onler).
float4 SampleBiplanarMicroDetail(float3 posWS, float3 normalWS, float layerIdx, float2 screenPosPx)
{
    float3 p = posWS * max(_BiplanarTileScale, 0.05);
    float3 dpdx = ddx(p);
    float3 dpdy = ddy(p);
    float3 n = abs(normalWS);

    uint3 ma = (n.x > n.y && n.x > n.z) ? uint3(0, 1, 2) :
               ((n.y > n.z)             ? uint3(1, 2, 0) : uint3(2, 0, 1));
    uint3 mi = (n.x < n.y && n.x < n.z) ? uint3(0, 1, 2) :
               ((n.y < n.z)             ? uint3(1, 2, 0) : uint3(2, 0, 1));
    uint3 me = uint3(3, 3, 3) - mi - ma;

    float2 uvMajor  = float2(p[ma.y], p[ma.z]);
    float2 dxMajor  = float2(dpdx[ma.y], dpdx[ma.z]);
    float2 dyMajor  = float2(dpdy[ma.y], dpdy[ma.z]);

    float2 uvMedian = float2(p[me.y], p[me.z]);
    float2 dxMedian = float2(dpdx[me.y], dpdx[me.z]);
    float2 dyMedian = float2(dpdy[me.y], dpdy[me.z]);

#if defined(_STRATOCRAFT_LOWSPEC_1TAP)
    float dither = frac(dot(screenPosPx, float2(0.375, 0.125)));
    float majorW = saturate((n[ma.x] - 0.5773) / (1.0 - 0.5773));
    bool pickMajor = majorW > dither;
    float2 chosenUv = pickMajor ? uvMajor : uvMedian;
    float2 chosenDx = pickMajor ? dxMajor : dxMedian;
    float2 chosenDy = pickMajor ? dyMajor : dyMedian;
    return SAMPLE_TEXTURE2D_ARRAY_GRAD(_MicroDetailArray, sampler_MicroDetailArray, chosenUv, layerIdx, chosenDx, chosenDy);
#else
    float2 w = float2(n[ma.x], n[me.x]);
    w = saturate((w - 0.5773) / (1.0 - 0.5773));
    w = w * w * w;
    w = w * w;
    w /= max(w.x + w.y, 1e-4);

    float4 s1 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_MicroDetailArray, sampler_MicroDetailArray, uvMajor, layerIdx, dxMajor, dyMajor);
    float4 s2 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_MicroDetailArray, sampler_MicroDetailArray, uvMedian, layerIdx, dxMedian, dyMedian);
    return s1 * w.x + s2 * w.y;
#endif
}

/// 3B Prosedurel Kati Doku: 1 = Sam Celigi (Damascus Sine-Wave), 2 = Ahsap Damari (Kutuk/Kalas), 3 = Kristal Faset
float3 ApplyProceduralSolidPattern(float3 baseAlbedo, float3 posOS, uint procMode, uint matId)
{
    if (procMode == 1u)
    {
        float3 sp = posOS * max(_DamascusFrequency, 8.0);
        float fold = sin(sp.x * 2.3 + cos(sp.y * 3.7)) + cos(sp.z * 2.9 + sin(sp.x * 3.1));
        float band = 0.5 + 0.5 * sin(sp.y * 9.0 + fold * 2.6);
        return baseAlbedo * lerp(0.80, 1.20, smoothstep(0.25, 0.75, band));
    }
    if (procMode == 2u)
    {
        bool isSawnPlank = (matId == 121u || matId == 136u || matId == 141u || matId == 142u || matId == 152u);
        if (isSawnPlank)
        {
            // Bicilmis kalaslarda (yerlesik/elde +Z ve yerdeki uzun kalasta +Y) uzun eksen boyunca paralel ahsap damari
            float3 wp = posOS;
            float longCoord = wp.z + wp.y;
            float plankWave = (wp.x + 0.14) * 28.0 + sin(longCoord * 2.8) * 1.15 + cos(longCoord * 1.1) * 0.45;
            float grain = 0.5 + 0.5 * sin(plankWave * 2.2);
            float fineStreak = 0.5 + 0.5 * sin(wp.x * 95.0 + sin(longCoord * 4.5) * 2.2);
            return baseAlbedo * lerp(0.86, 1.12, grain * 0.72 + fineStreak * 0.28);
        }
        float3 wp = posOS * 12.0;
        float radial = length(wp.xz) + 0.18 * sin(wp.y * 1.7 + wp.x * 2.1);
        float grain = 0.5 + 0.5 * sin(radial * 8.5);
        return baseAlbedo * lerp(0.84, 1.14, grain);
    }
    if (procMode == 3u)
    {
        float3 cp = posOS * 16.0;
        float sparkle = abs(sin(cp.x) * cos(cp.y) * sin(cp.z));
        return baseAlbedo * (0.92 + 0.30 * sparkle);
    }
    return baseAlbedo;
}

/// Cevher, komur, kukurt ve mucevher damari araligi (30..49 ve 52..59).
bool IsOreOrGemVeinMat(uint matId)
{
    return (matId >= 30u && matId <= 49u) || (matId >= 52u && matId <= 59u);
}

/// 0 MB ek doku VRAM ile 3B alan-carpitmali sirt gurultusu uzerinden ana kayac matrisi (veinMask01=0)
/// ve parlak cevher/kristal damari (veinMask01=1) + oksit halkasi ayrimini uretir.
/// Floating-Origin (K * 32m) gecislerinde %100 dikissiz ve kaymasiz kalmasi icin 2*PI/32 harmonikleri kullanir.
void ApplyProceduralOreVeinAndGlint(
    uint matId, float3 posWS, float sharpnessOrTone,
    inout float3 albedo, inout float roughness, inout float metallic, out float veinMask01)
{
    const float kStep = 0.19634954; // 2 * PI / 32.0 (32m Floating Origin periyodik kilidi)
    float3 p = posWS - floor(posWS * (1.0 / 32.0)) * 32.0;

    float3 warp = 0.46 * sin(p.yzx * (19.0 * kStep)) + 0.22 * cos(p.zxy * (31.0 * kStep));
    float3 q1 = p * (29.0 * kStep) + warp * 2.45;
    float ridge1 = 1.0 - abs(sin(q1.x + cos(q1.y)) * cos(q1.z - sin(q1.x)));

    float3 q2 = p * (53.0 * kStep) - warp.yzx * 1.90;
    float ridge2 = 1.0 - abs(sin(q2.y + sin(q2.z)) * cos(q2.x + cos(q2.y)));

    float pocket = 0.5 + 0.5 * (sin(p.x * (17.0 * kStep) + warp.y) * cos(p.y * (23.0 * kStep) - warp.z));
    float rawVein = saturate(ridge1 * 0.66 + ridge2 * 0.34 + (pocket - 0.45) * 0.22 + (sharpnessOrTone - 0.5) * 0.18);

    veinMask01 = smoothstep(0.45, 0.69, rawVein);
    float haloMask01 = saturate(smoothstep(0.32, 0.50, rawVein) - veinMask01);

    // Yan kayac matrisi (host rock): sig magarada koyu kirec/silikat tasi, derin katmanda koyu bazalt
    float deepBasaltBlend = saturate((52.0 - posWS.y) / 28.0);
    float3 stoneHost = ConvertLutSrgbToActiveColorSpace(float3(0.33, 0.35, 0.39));
    float3 basaltHost = ConvertLutSrgbToActiveColorSpace(float3(0.22, 0.24, 0.28));
    float3 hostAlbedo = lerp(stoneHost, basaltHost, deepBasaltBlend) * lerp(0.88, 1.08, sharpnessOrTone);
    float hostRoughness = 0.84;
    float hostMetallic = 0.04;

    float3 oreAlbedo = albedo;
    float3 haloAlbedo = hostAlbedo * 0.85;
    float oreRoughness = roughness;
    float oreMetallic = metallic;

    if (matId == 30u) // Bakir Cevheri: kizil-turuncu kalkopirit damar + hafif malakit yesil oksit kenar
    {
        oreAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.88, 0.42, 0.20));
        haloAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.20, 0.50, 0.40));
        oreRoughness = 0.23;
        oreMetallic = 0.90;
    }
    else if (matId == 31u) // Kalay Cevheri: kalay-gumus kasiterit + kahve oksit kenar
    {
        oreAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.76, 0.79, 0.81));
        haloAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.42, 0.30, 0.22));
        oreRoughness = 0.27;
        oreMetallic = 0.86;
    }
    else if (matId == 32u) // Demir Cevheri: parlak celik manyetit damar + pasli kizil hematit oksit halkasi
    {
        oreAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.72, 0.75, 0.80));
        haloAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.48, 0.22, 0.14));
        oreRoughness = 0.25;
        oreMetallic = 0.90;
    }
    else if (matId == 33u) // Boksit / Aluminyum
    {
        oreAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.82, 0.56, 0.46));
        haloAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.54, 0.34, 0.22));
        oreRoughness = 0.34;
        oreMetallic = 0.74;
    }
    else if (matId == 34u) // Gumus Cevheri
    {
        oreAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.93, 0.95, 0.98));
        haloAlbedo = hostAlbedo * 0.75;
        oreRoughness = 0.15;
        oreMetallic = 0.96;
    }
    else if (matId == 35u) // Altin Cevheri: yuksek yansiticilikli saf altin + acik kuvars damar yatagi
    {
        oreAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.98, 0.79, 0.22));
        haloAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.70, 0.68, 0.62));
        oreRoughness = 0.14;
        oreMetallic = 0.98;
    }
    else if (matId == 36u) // Titanyum Cevheri
    {
        oreAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.80, 0.86, 0.94));
        haloAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.30, 0.36, 0.46));
        oreRoughness = 0.19;
        oreMetallic = 0.94;
    }
    else if (matId == 37u) // Mithril Cevheri
    {
        oreAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.44, 0.86, 0.98));
        haloAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.22, 0.48, 0.64));
        oreRoughness = 0.14;
        oreMetallic = 0.97;
    }
    else if (matId == 44u) // Komur Damari: mat tas icinde kirikli antrasit-siyah camsi (vitreous) seritler
    {
        oreAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.06, 0.06, 0.07));
        haloAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.16, 0.16, 0.18));
        oreRoughness = 0.22;
        oreMetallic = 0.18;
    }
    else if (matId == 52u) // Kukurt Cevheri: parlak kanarya sarisi kristal kukurt
    {
        oreAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.92, 0.88, 0.18));
        haloAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.48, 0.46, 0.18));
        oreRoughness = 0.32;
        oreMetallic = 0.14;
    }
    else if (matId == 41u || (matId >= 46u && matId <= 49u) || (matId >= 53u && matId <= 59u))
    {
        // Kuvars, Ametist, Safir, Zumrut, Yakut, Elmas, Kizil Elmas, Astral & Yildiz Kristalleri
        float prism = 0.5 + 0.5 * sin(q2.x * 1.7 + q1.y * 1.3);
        oreAlbedo = albedo * lerp(1.08, 1.38, prism);
        haloAlbedo = lerp(hostAlbedo, oreAlbedo, 0.35);
        oreRoughness = 0.11;
        oreMetallic = max(metallic, 0.56);
    }
    else // Orichalcum, Cehennem Demiri, Ilahi Metal, Adamantite, Hiclik Metali, Karanlik Madde (38..43, 45)
    {
        oreAlbedo = albedo * 1.18;
        haloAlbedo = lerp(hostAlbedo, oreAlbedo, 0.30);
        oreRoughness = clamp(roughness * 0.55, 0.14, 0.26);
        oreMetallic = max(metallic, 0.92);
    }

    float3 baseWithHalo = lerp(hostAlbedo, haloAlbedo, haloMask01 * 0.85);
    albedo = lerp(baseWithHalo, oreAlbedo, veinMask01);
    roughness = lerp(hostRoughness, oreRoughness, veinMask01);
    metallic = lerp(hostMetallic, oreMetallic, veinMask01);
}

/// MagmaBlock (MaterialId=11, Temp=220) icin koyu soguyan volkanik bazalt kabugu ve
/// catlaklarindan (magmaCrack01 -> 1) sicak turuncu-kirmizi kor isinimi ureten 3B maske.
float EvaluateMagmaBlockCrustFissure01(float3 posWS)
{
    const float kStep = 0.19634954; // 2 * PI / 32.0
    float3 p = posWS - floor(posWS * (1.0 / 32.0)) * 32.0;
    float3 mw = 0.38 * sin(p.yzx * (23.0 * kStep)) + 0.19 * cos(p.zxy * (41.0 * kStep));
    float3 mq1 = p * (37.0 * kStep) + mw * 2.6;
    float3 mq2 = p * (61.0 * kStep) - mw.yzx * 2.1;
    float crackA = 1.0 - abs(sin(mq1.x + cos(mq1.z)) * cos(mq1.y - sin(mq1.x)));
    float crackB = 1.0 - abs(sin(mq2.y + sin(mq2.x)) * cos(mq2.z + cos(mq2.y)));
    return saturate(smoothstep(0.60, 0.88, crackA) + 0.55 * smoothstep(0.68, 0.92, crackB));
}

// Paket 4A Faz 4A.3: Kuresel Bulut Golgesi ve Ruzgar Vektoru (SRP Batcher UnityPerMaterial disi global uniformlar)
// _GlobalCloudGridParams: x = avgCloudWaterKgM2, y = cloudBaseY, z = cloudTopY, w = cloudShadowStrength (set edilmediginde 0.0 -> %100 1.0 carpan!)
float4 _GlobalCloudGridParams;
float4 _GlobalWindVector;
// Paket 4A gece-gunduz: 0 = gunduz (set edilmediginde varsayilan, eski gorunum korunur), 1 = tam gece.
// Sabit gokyuzu/zemin yari-kure ortam tabanini geceleri karartir (aksi halde gece de arazi gunduz kadar aydinlik kalir).
float _StratoNightDim01;

// PT-10: 6 Bolge Cok-Biyomlu Sanat Anayasasi kuresel renk paleti (0.0 MB VRAM, SRP-Batcher uyumlu)
// _StratoBiomeGrassPrimary.w = harman aktifligi (0 = devre disi, 1 = aktif)
float4 _StratoBiomeGrassPrimary;
float4 _StratoBiomeGrassSecondary;
float4 _StratoBiomeCliffStone;
float4 _StratoBiomeShadowTint;
float4 _StratoBiomeFogTint;
float4 _StratoBiomeNeonA;
float4 _StratoBiomeNeonB;

// Birlesik 4-Ekollu Insaat Gorsel Durum Globalleri (0.0 MB VRAM, SRP-Batcher uyumlu)
// x = globalWetMortarOverride, y = globalStressCrackOverride, z = globalCharDepthOverride, w = activeMask
float4 _StratoStructureVisualParams;

/// Dunya normaline gore eksen-hizali yatay duvar teget koordinati secer.
/// Ust/alt yatay yuzeylerde ve 0/30/45/-45/90 derece donuk binalarda 45 derece capraz serit / moire uretmez.
float SelectTriplanarWallTangentCoord(float3 p, float3 normalWS)
{
    float3 an = abs(normalWS);
    if (an.x >= an.z && an.x >= an.y)
    {
        return p.z;
    }
    if (an.z >= an.x && an.z >= an.y)
    {
        return p.x;
    }
    return (an.x > an.z + 0.05) ? p.z : p.x;
}

/// Cati egimi boyunca yatay sira/oluk tekrar eksenini normalWS'e gore eksen-hizali secer.
float SelectTriplanarSlopeAcrossCoord(float3 p, float3 normalWS)
{
    float3 an = abs(normalWS);
    return (an.x > an.z) ? p.z : p.x;
}

/// 0 MB VRAM: 9-Ekol mimari yapi bloklari ve 4x4x4 mikro-voksel mobilyalarda (MaterialId 120..152)
/// ayrik tugla/kesme tas dogal firinlama-mineral mikro tonu, makro voksel duvar harc derzleri,
/// islak->kuru kirec harci kurlesmesi, terracotta kiremit oluklari, kertikli kutuk derz dolgulari,
/// ahsap kalas/kiris lifleri, sikistirilmis toprak katmanlari, kursunlu cam kayitlari ve kirec badana
/// siva dokusunu eksen-hizali triplanar projeksiyon ile uygular.
void ApplyProceduralMortarCureTone(
    uint matId,
    float3 posWS,
    float3 normalWS,
    float mortarWetness01,
    inout float3 albedo,
    inout float roughness)
{
    // Ayrik 3B pahli/derzli geometriye sahip tugla & kesme tas parcalari + monolitik dokme betonarme:
    // Sahte dunya-uzayi izgara derz cizgisi CIZILMEZ (herhangi bir bina yaw acisinda 0/30/45/-45/90 kaymis serit/moire = 0;
    // harc derzi ve pah golgesi dogrudan MasonryBrickMeshBuilder 3B geometrisinden ve parca FacetShade tonundan gelir).
    bool isDiscreteMasonryUnit = (matId == 120u || matId == 123u || matId == 126u ||
                                  matId == 127u || matId == 128u || matId == 130u);
    bool isMonolithicConcrete = (matId == 146u || matId == 147u);
    // Yalnizca 1x1x1m makro harc-derzli voksel duvar bloklari (LimeMortarStoneWall=132, EnglishBondBrickMasonry=137)
    bool isMacroMortarVoxelWall = (matId == 132u || matId == 137u);
    bool isMasonryMat = isDiscreteMasonryUnit || isMonolithicConcrete || isMacroMortarVoxelWall;
    bool isRoofTileOrShingle = (matId == 124u || matId == 129u || matId == 136u);
    bool isTimberOrLogMat = (matId == 121u || matId == 133u || matId == 141u ||
                             matId == 142u || matId == 143u || matId == 152u);
    bool isEarthOrPlasterMat = (matId == 131u || matId == 138u || matId == 139u ||
                                matId == 140u || matId == 144u || matId == 150u ||
                                matId == 151u || (matId >= 200u && matId <= 207u));
    bool isArchGlassOrSteel = (matId == 122u || matId == 125u || matId == 134u ||
                               matId == 135u || matId == 145u || matId == 148u ||
                               matId == 149u);
    bool isArchMat = isMasonryMat || isRoofTileOrShingle || isTimberOrLogMat ||
                     isEarthOrPlasterMat || isArchGlassOrSteel;

    if (!isArchMat && mortarWetness01 <= 0.005)
    {
        return;
    }

    const float kStep = 0.19634954; // 2*PI / 32m Floating-Origin kilitli
    float3 p = posWS - floor(posWS * (1.0 / 32.0)) * 32.0;
    float wet = saturate(mortarWetness01);

    if (isDiscreteMasonryUnit || isMonolithicConcrete)
    {
        // Izotropik 3B dusuk-frekansli kil/firinlama/mineral bulutu (izgara cizgisi veya yone bagli serit YOK!)
        float kilnMineralCloud = 0.5 + 0.5 * (
            sin(p.x * (13.0 * kStep) + p.y * (19.0 * kStep) + cos(p.z * (17.0 * kStep))) *
            cos(p.z * (11.0 * kStep) - p.y * (15.0 * kStep) + sin(p.x * (23.0 * kStep))));
        float toneSpread = (matId == 128u || matId == 130u) ? 0.038 : ((matId == 127u) ? 0.025 : 0.032);
        albedo *= lerp(1.0 - toneSpread, 1.0 + toneSpread, kilnMineralCloud);

        if (matId == 127u) // Islenmis Mermer: ince mineral damar dalgasi
        {
            float marbleVein = 0.5 + 0.5 * sin(p.x * (11.0 * kStep) + p.y * (17.0 * kStep) + sin(p.z * (13.0 * kStep)));
            albedo *= lerp(0.95, 1.05, marbleVein);
        }

        float effectiveWet = (matId == 146u) ? max(wet, 0.55) : wet;
        if (effectiveWet > 0.005)
        {
            albedo *= lerp(1.0, 0.74, effectiveWet);
            roughness = lerp(roughness, 0.24, effectiveWet);
        }
        return;
    }

    if (isMacroMortarVoxelWall || (!isArchMat && wet > 0.005))
    {
        // Makro 1m voksel duvarlari: 0.225m fiziksel tugla kursu (1 / 0.225 = 4.444444) vs 0.50m tas kursu (2.0)
        float courseRate = (matId == 137u) ? 4.444444 : 2.0;
        bool isHorizontalCap = abs(normalWS.y) > 0.707;
        float vCoord = isHorizontalCap ? p.z : p.y;
        float uTangent = isHorizontalCap ? p.x : SelectTriplanarWallTangentCoord(p, normalWS);

        float courseIdx = floor(vCoord * courseRate);
        float horizFrac = frac(vCoord * courseRate);
        float jointHalfWidthH = (matId == 132u) ? 0.14 : 0.11;
        float horizJoint = 1.0 - smoothstep(0.035, jointHalfWidthH, min(horizFrac, 1.0 - horizFrac));

        // Ingiliz bagi (137): bir sira boyuna (2.222222/m = 0.45m), bir sira enine kelle tugla (3.571429/m = 0.28m)
        float isHeaderCourse = step(0.5, frac(courseIdx * 0.5));
        float blockRateU = (matId == 137u)
            ? lerp(2.222222, 3.571429, isHeaderCourse)
            : 2.0;
        float stagger = frac(courseIdx * 0.5) * 0.5;
        float vertCoord = uTangent * blockRateU + stagger;
        float vertFrac = frac(vertCoord);
        float jointHalfWidthV = (matId == 132u) ? 0.12 : 0.09;
        float vertJoint = 1.0 - smoothstep(0.03, jointHalfWidthV, min(vertFrac, 1.0 - vertFrac));

        float cellSeed = floor(vertCoord) + courseIdx * 19.0 + (float)matId * 7.0;
        float blockHash = frac(sin(cellSeed * 12.9898 + 78.233) * 43758.5453);
        float toneSpread = (matId == 137u) ? 0.09 : 0.07;
        albedo *= lerp(1.0 - toneSpread, 1.0 + toneSpread, blockHash);

        float jointMask = saturate(max(horizJoint, vertJoint * 0.88));
        float3 dryLimeMortar = ConvertLutSrgbToActiveColorSpace(float3(0.78, 0.75, 0.69));
        float3 wetLimeMortar = ConvertLutSrgbToActiveColorSpace(float3(0.32, 0.30, 0.27));
        float3 mortarCol = lerp(dryLimeMortar, wetLimeMortar, wet);
        float mortarRough = lerp(0.90, 0.22, wet);

        float blendW = isMacroMortarVoxelWall ? (jointMask * 0.78) : (jointMask * wet * 0.65);
        albedo = lerp(albedo, mortarCol, blendW);
        roughness = lerp(roughness, mortarRough, blendW);
        return;
    }

    if (isRoofTileOrShingle)
    {
        float courseIdx = floor(p.y * 4.0);
        float courseFrac = frac(p.y * 4.0);
        float overlapShadow = smoothstep(0.0, 0.20, courseFrac);
        float acrossU = SelectTriplanarSlopeAcrossCoord(p, normalWS);

        if (matId == 129u) // RoofClayTile: Terracotta oluklu kiremit siralari
        {
            float barrelCoord = acrossU * 5.0;
            float barrelWave = 0.5 + 0.5 * sin(barrelCoord * 6.2831853);
            float tileHash = frac(sin((floor(barrelCoord) + courseIdx * 13.0) * 12.9898) * 43758.5453);
            albedo *= lerp(0.76, 1.09, overlapShadow * lerp(0.84, 1.12, barrelWave)) * lerp(0.93, 1.07, tileHash);
            roughness = saturate(lerp(roughness + 0.08, roughness - 0.06, barrelWave));
        }
        else // TimberShingleRoof (136) & ThatchTile (124)
        {
            float stagger = frac(courseIdx * 0.5) * 0.5;
            float shingleCoord = acrossU * 4.0 + stagger;
            float shingleFrac = frac(shingleCoord);
            float slitMask = smoothstep(0.03, 0.10, min(shingleFrac, 1.0 - shingleFrac));
            float shingleHash = frac(sin((floor(shingleCoord) + courseIdx * 17.0) * 12.9898) * 43758.5453);
            albedo *= lerp(0.78, 1.06, overlapShadow * lerp(0.80, 1.02, slitMask)) * lerp(0.92, 1.08, shingleHash);
        }
        return;
    }

    if (isTimberOrLogMat)
    {
        float uTimber = SelectTriplanarWallTangentCoord(p, normalWS);
        if (matId == 133u || matId == 143u) // ChinkedLogBlock (133) & GroovedLogTimber (143)
        {
            float logCoord = (matId == 143u) ? (uTimber * 4.0) : (p.y * 4.0);
            float logIdx = floor(logCoord);
            float logFrac = frac(logCoord);
            float chinkSeam = 1.0 - smoothstep(0.05, 0.14, min(logFrac, 1.0 - logFrac));
            float logProfile = 0.86 + 0.20 * sin(logFrac * 3.14159265);
            float logHash = frac(sin(logIdx * 19.19 + 47.3) * 43758.5453);
            float3 chinkCol = ConvertLutSrgbToActiveColorSpace(
                lerp(float3(0.76, 0.68, 0.46), float3(0.38, 0.33, 0.22), wet));
            albedo = lerp(albedo * logProfile * lerp(0.93, 1.07, logHash), chinkCol, chinkSeam * 0.80);
            roughness = lerp(roughness, lerp(0.92, 0.30, wet), chinkSeam * 0.80);
        }
        else // WoodPlank (121), PlywoodOsbPanel (141), TreatedTimberBeam (142), FormworkTimberBoard (152) + 4x4x4 mobilya
        {
            bool isHorizDeck = abs(normalWS.y) > 0.707;
            float vPlank = isHorizDeck ? p.z : p.y;
            float uPlank = isHorizDeck ? p.x : uTimber;
            float plankIdx = floor(vPlank * 4.0);
            float plankFracV = frac(vPlank * 4.0);
            float seamY = 1.0 - smoothstep(0.025, 0.075, min(plankFracV, 1.0 - plankFracV));
            float stagger = frac(plankIdx * 0.5) * 0.5;
            float boardCoordU = uPlank * 2.0 + stagger;
            float seamXZ = 1.0 - smoothstep(0.02, 0.06, min(frac(boardCoordU), 1.0 - frac(boardCoordU)));
            float seamMask = saturate(max(seamY, seamXZ * 0.70));

            float boardHash = frac(sin((floor(boardCoordU) + plankIdx * 23.0) * 12.9898) * 43758.5453);
            float fineGrain = 0.5 + 0.5 * sin(uPlank * 28.0 + vPlank * 6.0 + boardHash * 6.2831853);
            albedo *= lerp(0.92, 1.08, boardHash) * lerp(0.94, 1.06, fineGrain);
            albedo *= lerp(1.0, 0.74, seamMask * 0.65);
            roughness = saturate(roughness + seamMask * 0.12);
        }
        return;
    }

    if (isEarthOrPlasterMat)
    {
        if (matId == 138u || matId == 139u || matId == 140u) // Cob (138) & RammedEarth (139, 140)
        {
            float uEarth = SelectTriplanarWallTangentCoord(p, normalWS);
            float strataWave = 0.5 + 0.5 * sin(p.y * 18.849556 + 0.45 * sin(uEarth * 3.14159265));
            float liftSeam = 1.0 - smoothstep(0.03, 0.09, min(frac(p.y * 2.0), 1.0 - frac(p.y * 2.0)));
            albedo *= lerp(0.89, 1.11, strataWave) * lerp(1.0, 0.85, liftSeam * 0.55);
        }
        else // WattleDaub (131), LimeWashPlaster (144), StrawChinking (150), CrushedLimeAggregate (151), Paint (200..207)
        {
            float trowelPatch = 0.5 + 0.5 * (sin(p.x * (29.0 * kStep) + p.y * (37.0 * kStep)) *
                                             cos(p.z * (31.0 * kStep) - p.y * (23.0 * kStep)));
            float spread = (matId == 144u || (matId >= 200u && matId <= 207u)) ? 0.045 : 0.075;
            albedo *= lerp(1.0 - spread, 1.0 + spread, trowelPatch);
            if (wet > 0.005)
            {
                albedo *= lerp(1.0, 0.72, wet);
                roughness = lerp(roughness, 0.28, wet);
            }
        }
        return;
    }

    if (isArchGlassOrSteel)
    {
        float uArch = SelectTriplanarWallTangentCoord(p, normalWS);
        bool isHorizArch = abs(normalWS.y) > 0.707;
        if (matId == 135u) // LeadedGlassPane: 0.25m kursun kafes kayitlari + parlak cam
        {
            float vArch = isHorizArch ? p.z : p.y;
            float uPane = isHorizArch ? p.x : uArch;
            float gx = min(frac(uPane * 4.0), 1.0 - frac(uPane * 4.0));
            float gy = min(frac(vArch * 4.0), 1.0 - frac(vArch * 4.0));
            float leadCame = 1.0 - smoothstep(0.03, 0.085, min(gx, gy));
            float3 leadCol = ConvertLutSrgbToActiveColorSpace(float3(0.22, 0.24, 0.27));
            albedo = lerp(albedo * 1.06, leadCol, leadCame * 0.88);
            roughness = lerp(0.10, 0.68, leadCame);
        }
        else if (matId == 125u || matId == 145u || matId == 149u) // Grating / Rebar / CorrugatedSteelDeck
        {
            float ribCoord = isHorizArch ? p.z : uArch;
            float ribWave = 0.5 + 0.5 * sin(ribCoord * 25.132741); // 8 oluk/m
            albedo *= lerp(0.88, 1.12, ribWave);
        }
    }
}

/// 0 MB VRAM: Asiri yuklu yapi dugumlerinde (stressCrack01 > 0) 3B prosedurel stres catlaklari ve kritik kehribar vurgusu.
void ApplyProceduralStructuralStressCracks(
    float3 posWS,
    float stressCrack01,
    inout float3 albedo,
    inout float roughness,
    out float3 stressCrackEmission)
{
    stressCrackEmission = float3(0.0, 0.0, 0.0);
    if (stressCrack01 <= 0.01)
    {
        return;
    }

    const float kStep = 0.19634954;
    float3 p = posWS - floor(posWS * (1.0 / 32.0)) * 32.0;
    float3 warp = 0.28 * sin(p.yzx * (29.0 * kStep));
    float3 q = p * (43.0 * kStep) + warp * 2.2;
    float ridgeA = 1.0 - abs(sin(q.x + cos(q.y)) * cos(q.z - sin(q.x)));
    float ridgeB = 1.0 - abs(sin(q.y * 1.7 - sin(q.z)) * cos(q.x * 1.4));
    float crackRaw = saturate(max(ridgeA, ridgeB * 0.92));

    float crackThreshold = lerp(0.90, 0.66, saturate(stressCrack01));
    float crackMask = smoothstep(crackThreshold, min(0.99, crackThreshold + 0.12), crackRaw) * saturate(stressCrack01);

    float3 darkFissure = ConvertLutSrgbToActiveColorSpace(float3(0.07, 0.06, 0.055));
    albedo = lerp(albedo, darkFissure, crackMask * 0.88);
    roughness = lerp(roughness, 0.94, crackMask);

    // Kritik yuk esiginde (> 0.65) catlak kenarinda hafif turuncu-kizil gerilme vurgusu
    float warnPulse = 0.75 + 0.25 * sin(_Time.y * 8.0);
    float warnEdge = saturate(stressCrack01 - 0.65) * 2.85 * crackMask * warnPulse;
    stressCrackEmission = ConvertLutSrgbToActiveColorSpace(float3(0.92, 0.34, 0.06)) * (warnEdge * 0.32);
}

/// 0 MB VRAM: Eurocode 5 ahsap komurlesmesi (CharDepth0_15 / 15.0 -> Charred) — timsah derisi catlakli siyah komur kabugu.
void ApplyProceduralWoodCharring(
    float3 posWS,
    float charDepth01,
    inout float3 albedo,
    inout float roughness,
    inout float metallic)
{
    if (charDepth01 <= 0.01)
    {
        return;
    }

    float c = saturate(charDepth01);
    const float kStep = 0.19634954;
    float3 p = posWS - floor(posWS * (1.0 / 32.0)) * 32.0;
    float charCell = abs(sin(p.x * (57.0 * kStep)) * cos(p.y * (49.0 * kStep)) * sin(p.z * (53.0 * kStep)));
    float charCrackle = smoothstep(0.06, 0.28, charCell);

    float3 charcoalBase = ConvertLutSrgbToActiveColorSpace(float3(0.045, 0.040, 0.038));
    float3 ashCrack = ConvertLutSrgbToActiveColorSpace(float3(0.11, 0.095, 0.088));
    float3 charredCol = lerp(charcoalBase, ashCrack, charCrackle * 0.45);

    float charBlend = smoothstep(0.04, 0.85, c);
    albedo = lerp(albedo, charredCol, charBlend * 0.94);
    roughness = lerp(roughness, 0.94, charBlend);
    metallic = lerp(metallic, 0.0, charBlend);
}

/// Paket 4A Faz 4A.3: Gunes vektoru yonunde dunya-uzayi 3B bulut katmani izdusumu ile
/// zemin uzerine yumusak dinamik bulut golgesi [0.25 .. 1.0] dusurur.
/// Globaller set edilmediginde (_GlobalCloudGridParams.w <= 0.001 veya x <= 0.005) %100 1.0 doner!
float EvaluateWorldSpaceCloudShadowAttenuation(float3 posWS, float3 sunDirWS)
{
    float shadowStrength = saturate(_GlobalCloudGridParams.w);
    float cloudWaterKgM2 = _GlobalCloudGridParams.x;
    if (shadowStrength <= 0.001 || cloudWaterKgM2 <= 0.005 || sunDirWS.y <= -0.05)
    {
        return 1.0;
    }

    float cloudBaseY = (_GlobalCloudGridParams.y > 1.0) ? _GlobalCloudGridParams.y : 180.0;
    float rayT = max(0.0, (cloudBaseY - posWS.y) / max(0.08, sunDirWS.y));
    float2 cloudXZ = posWS.xz + sunDirWS.xz * rayT - _GlobalWindVector.xz * _Time.y;

    float2 p = cloudXZ * 0.025;
    float n1 = sin(p.x * 1.7 + cos(p.y * 1.3));
    float n2 = cos(p.y * 2.9 - sin(p.x * 2.1));
    float cloudNoise01 = saturate(0.5 + 0.28 * n1 + 0.22 * n2);

    float opticalDepth = cloudWaterKgM2 * (0.48 + 0.32 * cloudNoise01);
    float cloudAtten = clamp(exp(-opticalDepth), 0.25, 1.0);
    return lerp(1.0, cloudAtten, shadowStrength);
}

float3 ComputeFacetedWorldNormal(float3 posWS, float3 interpNormalWS)
{
    float3 dpdx = ddx(posWS);
    float3 dpdy = ddy(posWS);
    float3 crossN = cross(dpdy, dpdx);
    float lenSq = dot(crossN, crossN);
    float3 vtxN = normalize(interpNormalWS);
    if (lenSq < 1e-12)
    {
        return vtxN;
    }

    float3 geoN = crossN * rsqrt(lenSq);
    if (dot(geoN, vtxN) < 0.0)
    {
        geoN = -geoN;
    }
    return normalize(lerp(geoN, vtxN, saturate(_SmoothFacetBlend)));
}

StratocraftVaryings StratocraftUberVert(StratocraftAttributes input)
{
    StratocraftVaryings output = (StratocraftVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs nrmInputs = GetVertexNormalInputs(input.normalOS);

    // VertexAttributeFormat.UNorm8 (DXGI_FORMAT_R8G8B8A8_UNORM) baytlari dogrudan byte / 255.0f olarak gecirir
    uint rawMatId = (uint)round(saturate(input.color.r) * 255.0);
    uint resolvedMatId = (rawMatId == 0u && input.uv1.x > 0.001)
        ? (uint)round(saturate(input.uv1.x) * 255.0)
        : rawMatId;

    float3 posWS = posInputs.positionWS;
    float4 posCS = posInputs.positionCS;

    // Paket 4B: Yaprak / cali ruzgar salinimi YALNIZCA Grass (3u) icin uygulanir!
    // Floatstone (18u) gokyuzu adasi kayasi oldugu icin KESINLIKLE harictir!
    float windSpeed = _GlobalWindVector.y;
    if (resolvedMatId == 3u && resolvedMatId != 18u && windSpeed > 0.1)
    {
        float2 windDir = _GlobalWindVector.xz / max(windSpeed, 0.001);
        float foliageWeight = (input.positionOS.y < 3.0) ? saturate(input.positionOS.y * 1.6) : 0.35;
        float swayPhase = sin(_Time.y * 2.8 + dot(posWS.xyz, 0.7));
        float swayAmp = clamp(windSpeed * 0.012, 0.0, 0.22) * foliageWeight;
        posWS.xz += windDir * (swayPhase * swayAmp);
        posCS = TransformWorldToHClip(posWS);
    }

    output.positionCS = posCS;
    output.positionWS = posWS;
    output.normalWS = NormalizeNormalPerVertex(nrmInputs.normalWS);
    output.positionOS = input.positionOS.xyz;
    output.matId = resolvedMatId;

    output.tempSharpAo = float3(
        saturate(input.color.g),
        saturate(input.color.b),
        saturate(input.color.a));

    output.directColorAndFog = float4(
        input.color.rgb,
        ComputeFogFactor(posCS.z));

    output.structureVisualMeta = saturate(input.uv1.yzw);

    return output;
}

half4 StratocraftUberFrag(StratocraftVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    float3 normalWS = ComputeFacetedWorldNormal(input.positionWS, input.normalWS);
    float3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
    float2 normalizedScreenUV = GetNormalizedScreenSpaceUV(input.positionCS);

    bool useLutMode = _UsePaletteLUT > 0.5;
    float rawHeatNorm = useLutMode ? input.tempSharpAo.x : 0.0;
    float rawTempByte = round(rawHeatNorm * 255.0);
    float heatNorm = rawHeatNorm;
    float sharpnessOrTone = useLutMode ? input.tempSharpAo.y : 0.25;
    float cavityAo = useLutMode
        ? lerp(0.42, 1.0, input.tempSharpAo.z)
        : lerp(0.72, 1.0, input.tempSharpAo.z);

    // Akkor isima ureten malzemeler: Magma=11, Lava=13, StarCore=46, Campfire=166, Kiln=167
    bool isIntrinsicHotMat = useLutMode &&
                             (input.matId == 11u || input.matId == 13u || input.matId == 46u ||
                              input.matId == 166u || input.matId == 167u);
    // Dogal emici zemin malzemeleri (Dirt=2, Grass=3, Sand=4, Gravel=9, LooseRubble=15, Clay=16)
    bool isWettableSoilMat = useLutMode &&
                             (input.matId == 2u || input.matId == 3u || input.matId == 4u ||
                              input.matId == 9u || input.matId == 15u || input.matId == 16u);
    float soilWetness01 = 0.0;
    float snowCover01 = 0.0;

    if (useLutMode && !isIntrinsicHotMat && rawTempByte < 169.5)
    {
        if (rawTempByte >= 1.0 && rawTempByte <= 120.4 && isWettableSoilMat)
        {
            // BANT 1 [1..120]: Paket 4A Islak Toprak ve Camur
            soilWetness01 = saturate(rawTempByte / 120.0);
        }
        else if (rawTempByte >= 125.5 && rawTempByte <= 166.5)
        {
            // BANT 3 [126..166]: Paket 4B Prosedurel Kar Ortusu (41 kademe SWE)
            snowCover01 = saturate((rawTempByte - 125.0) / 41.0);
        }

        // KRITIK EMNIYET KILIDI: rawTempByte < 169.5 icin heatNorm = 0.0 ZORUNLU sifirlamasi!
        // Kar [126..166], koruma bandi [121..125] ve islak toprak [1..120] Blackbody (>= 170) blogunda ASLA turuncu parlamaz!
        heatNorm = 0.0;
    }

    float3 albedo;
    float roughness = 0.72;
    float metallic = 0.0;
    float veinMask01 = 0.0;
    float magmaCrack01 = 1.0;
    uint procMode = 0u;
    float microLayer = 0.0;
    uint matCapIdx = 0u;

    if (_UsePaletteLUT > 0.5)
    {
        uint safeMatId = max(input.matId, 1u);
        float4 row0 = LoadMaterialLutExact(safeMatId, 0u);
        float4 row1 = LoadMaterialLutExact(safeMatId, 1u);

        albedo = ConvertLutSrgbToActiveColorSpace(row0.rgb);
        // B kanali (Sharpness / FacetContrast): ufak ucgen fasetler arasinda dogal DRG/Astroneer kontrast varyasyonu saglar
        float facetContrast = lerp(0.86, 1.14, sharpnessOrTone);
        albedo *= facetContrast;

        roughness = saturate(row0.a - sharpnessOrTone * 0.28);
        metallic = row1.r;
        procMode = (uint)round(row1.g * 3.0);
        microLayer = floor(row1.b * 31.0 + 0.5);
        matCapIdx = (uint)round(row1.a * 15.0);

        albedo = ApplyProceduralSolidPattern(albedo, input.positionOS, procMode, safeMatId);

        // PT-10: 6 Bolge Cok-Biyomlu Sanat Paleti (GrassPrimary/Secondary, CliffStoneColor, Biome NeonPair)
        float biomeBlend01 = saturate(_StratoBiomeGrassPrimary.w);
        if (biomeBlend01 > 0.01)
        {
            if (safeMatId == 3u) // Grass / Bitki Ortusu -> GrassPrimary & GrassSecondary organik harmani
            {
                float2 bp = input.positionWS.xz * 0.055;
                float grassPatch01 = saturate(0.5 + 0.32 * sin(bp.x + cos(bp.y * 1.25)) + 0.18 * cos(bp.y * 1.7 - sin(bp.x * 0.9)));
                float3 biomeGrassSrgb = lerp(_StratoBiomeGrassPrimary.rgb, _StratoBiomeGrassSecondary.rgb, grassPatch01);
                float3 biomeGrassLin = ConvertLutSrgbToActiveColorSpace(biomeGrassSrgb) * facetContrast;
                albedo = lerp(albedo, biomeGrassLin, biomeBlend01 * 0.78);
            }
            else if (safeMatId == 1u || safeMatId == 8u || safeMatId == 14u) // Yontulmus Kaya / Falez -> CliffStoneColor
            {
                float cliffWeight = lerp(0.32, 0.68, saturate(1.0 - abs(normalWS.y)));
                float3 cliffLin = ConvertLutSrgbToActiveColorSpace(_StratoBiomeCliffStone.rgb) * facetContrast;
                albedo = lerp(albedo, cliffLin, biomeBlend01 * cliffWeight);
            }
        }

        if (_MicroDetailStrength > 0.01)
        {
            float4 microSample = SampleBiplanarMicroDetail(input.positionWS, normalWS, microLayer, input.positionCS.xy);
            float microMod = lerp(1.0, lerp(0.84, 1.16, microSample.a), saturate(_MicroDetailStrength));
            albedo *= microMod;
        }

        if (IsOreOrGemVeinMat(safeMatId))
        {
            ApplyProceduralOreVeinAndGlint(
                safeMatId, input.positionWS, sharpnessOrTone,
                albedo, roughness, metallic, veinMask01);
        }
        else if (safeMatId == 11u) // MagmaBlock: koyu bazalt kabuk + kor turuncu-kirmizi catlaklar
        {
            magmaCrack01 = EvaluateMagmaBlockCrustFissure01(input.positionWS);
            float3 crustCol = ConvertLutSrgbToActiveColorSpace(float3(0.15, 0.13, 0.14)) * facetContrast;
            float3 fissureCol = ConvertLutSrgbToActiveColorSpace(float3(0.98, 0.30, 0.04));
            albedo = lerp(crustCol, fissureCol, magmaCrack01);
            roughness = lerp(0.86, 0.28, magmaCrack01);
            metallic = lerp(0.05, 0.02, magmaCrack01);
        }
    }
    else
    {
        // Dogrudan RGB Vertex Color modu (_UsePaletteLUT == 0, orn. Gercek Insan Karakteri & Zirh):
        // UNorm8 sRGB (0..1) kanallarini aktif Linear renk uzayina dogru cevirir; kar/camur/lav maskesi tetiklenmez!
        albedo = ConvertLutSrgbToActiveColorSpace(saturate(input.directColorAndFog.rgb));
        roughness = 0.68;
    }

    // Toprak islakligi ve camurlasma kararmasi: nem arttikca gozenekli renk koyulasir, doygunlukta koyu kahve camur ve islak parlama olusur
    if (soilWetness01 > 0.005)
    {
        float dampFactor = saturate(soilWetness01 * 2.35);
        albedo *= lerp(1.0, 0.52, dampFactor);

        float3 richMudLinear = ConvertLutSrgbToActiveColorSpace(float3(0.21, 0.125, 0.065));
        float mudColorShift = smoothstep(0.14, 0.72, soilWetness01);
        albedo = lerp(albedo, richMudLinear, mudColorShift * 0.92);

        roughness = lerp(roughness, 0.11, smoothstep(0.08, 0.80, soilWetness01));
    }

    // Paket 4B Prosedurel Kar Ortusu (0.0 MB doku VRAM): egim + mikro-yama + normal yumusatma
    float snowMask = 0.0;
    if (snowCover01 > 0.001)
    {
        float slopeAccept = smoothstep(0.18, 0.62, normalWS.y);
        float microPatch = frac(sin(dot(floor(input.positionWS * 6.0), float3(12.9898, 78.233, 37.719))) * 43758.5453);
        snowMask = saturate(snowCover01 * 1.35 * slopeAccept - (1.0 - snowCover01) * microPatch * 0.35);

        float3 freshSnowAlbedo = ConvertLutSrgbToActiveColorSpace(float3(0.90, 0.94, 0.98));
        albedo = lerp(albedo, freshSnowAlbedo, snowMask);
        roughness = lerp(roughness, 0.62, snowMask);
        metallic = lerp(metallic, 0.0, snowMask);
        normalWS = normalize(lerp(normalWS, float3(0.0, 1.0, 0.0), snowMask * 0.35));
    }

    // Birlesik 4-Ekollu Insaat (0 VRAM): Islak/kuru harc tonu, stres catlagi ve Eurocode 5 komurlesme (Charred)
    float mortarWet01 = max(input.structureVisualMeta.x, _StratoStructureVisualParams.x * _StratoStructureVisualParams.w);
    float stressCrack01 = max(input.structureVisualMeta.y, _StratoStructureVisualParams.y * _StratoStructureVisualParams.w);
    float charDepth01 = max(input.structureVisualMeta.z, _StratoStructureVisualParams.z * _StratoStructureVisualParams.w);

    uint archMatId = useLutMode ? input.matId : 0u;
    ApplyProceduralMortarCureTone(archMatId, input.positionWS, normalWS, mortarWet01, albedo, roughness);
    float3 stressCrackEmission = float3(0.0, 0.0, 0.0);
    ApplyProceduralStructuralStressCracks(input.positionWS, stressCrack01, albedo, roughness, stressCrackEmission);
    ApplyProceduralWoodCharring(input.positionWS, charDepth01, albedo, roughness, metallic);

    // Yukseklik bazli hafif jeolojik derinlik gradyani (magara ve falez tabanlarina hacim katar)
    float heightFactor = saturate((input.positionWS.y + 4.0) / 18.0);
    albedo *= lerp(0.78, 1.06, heightFactor);

    // SSAO (Screen Space Ambient Occlusion) entegrasyonu
    float ssaoDirect = 1.0;
    float ssaoIndirect = 1.0;
#if defined(_SCREEN_SPACE_OCCLUSION)
    AmbientOcclusionFactor aoFactor = GetScreenSpaceAmbientOcclusion(normalizedScreenUV);
    ssaoDirect = aoFactor.directAmbientOcclusion;
    ssaoIndirect = aoFactor.indirectAmbientOcclusion;
#endif
    float combinedIndirectAo = cavityAo * ssaoIndirect;

    // Ana yonlu gunes isigi, kaskad golgeleri ve Paket 4A dunya-uzayi 3B bulut golgesi
    float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
    Light mainLight = GetMainLight(shadowCoord);
    float cloudShadowAtten = EvaluateWorldSpaceCloudShadowAttenuation(input.positionWS, mainLight.direction);
    mainLight.shadowAttenuation *= ssaoDirect * cloudShadowAtten;

    float rawNdotL = dot(normalWS, mainLight.direction);
    float ndotl = saturate(rawNdotL);
    float wrappedFill = saturate(rawNdotL * 0.55 + 0.45) * 0.18;

    float3 halfDir = normalize(mainLight.direction + viewDirWS);
    float specPow = lerp(12.0, 96.0, 1.0 - roughness);
    float specStrength = lerp(0.10, 0.75, 1.0 - roughness);
    float specTerm = pow(saturate(dot(normalWS, halfDir)), specPow) * specStrength * mainLight.shadowAttenuation;

    // Kuresel SH + Gokyuzu-Zemin yari-kure ortam aydinlatmasi + PT-10 Renkli Golge (Safir/Murdum/Ametist/Kobalt)
    float3 shAmbient = SampleSH(normalWS);
    float upFactor = normalWS.y * 0.5 + 0.5;
    float3 skyHemi = float3(0.46, 0.56, 0.74);
    float3 groundHemi = float3(0.18, 0.15, 0.14);
    float biomeShadowActive = saturate(_StratoBiomeGrassPrimary.w);
    if (biomeShadowActive > 0.01)
    {
        float3 coloredShadowLin = ConvertLutSrgbToActiveColorSpace(_StratoBiomeShadowTint.rgb);
        float3 fogSkyLin = ConvertLutSrgbToActiveColorSpace(_StratoBiomeFogTint.rgb);
        skyHemi = lerp(skyHemi, lerp(fogSkyLin * 0.68, coloredShadowLin * 1.15, 0.35), biomeShadowActive * 0.62);
        groundHemi = lerp(groundHemi, coloredShadowLin * 0.72 + float3(0.03, 0.03, 0.04), biomeShadowActive * 0.78);
    }
    float hemiScale = 1.0 - 0.86 * saturate(_StratoNightDim01);
    skyHemi *= hemiScale;
    groundHemi *= hemiScale;
    float3 ambientTerm = max(shAmbient, lerp(groundHemi, skyHemi, upFactor)) * max(_AmbientStrength, 0.25) * combinedIndirectAo;

    float3 directDiffuse = mainLight.color * (ndotl * mainLight.shadowAttenuation + wrappedFill * combinedIndirectAo);
    float3 totalDiffuse = albedo * (ambientTerm + directDiffuse);
    float3 totalSpecular = mainLight.color * specTerm;
    float3 additionalLightIrradiance = float3(0.0, 0.0, 0.0);

    // PT-10: Biyoma Ozgu Canli Neon Cifti (Kristal/Mucevher Damarlari ve Parlayan Yosun)
    float3 biomeNeonEmission = float3(0.0, 0.0, 0.0);
    if (useLutMode && biomeShadowActive > 0.01)
    {
        bool isBiolumCrystalMat = (input.matId == 165u || input.matId == 41u || input.matId == 48u ||
                                   (input.matId >= 47u && input.matId <= 49u) ||
                                   (input.matId >= 53u && input.matId <= 59u));
        if (isBiolumCrystalMat)
        {
            float neonMix = smoothstep(-0.25, 0.25, sin(input.positionWS.x * 0.21 + input.positionWS.z * 0.17 + input.positionWS.y * 0.13));
            float3 neonColLin = ConvertLutSrgbToActiveColorSpace(lerp(_StratoBiomeNeonA.rgb, _StratoBiomeNeonB.rgb, neonMix));
            float neonMask = (input.matId == 165u) ? 0.62 : max(0.38, veinMask01);
            float neonPulse = 0.86 + 0.14 * sin(_Time.y * 2.2 + dot(input.positionWS.xz, 0.35));
            biomeNeonEmission = neonColLin * (neonMask * biomeShadowActive * neonPulse * 0.72);
        }
    }

    float3 glintMicroNormalWS = normalWS;
    if (veinMask01 > 0.35)
    {
        const float kGlintFreq = 11.97732; // 61 * (2*PI / 32.0)
        float3 pGlint = input.positionWS - floor(input.positionWS * (1.0 / 32.0)) * 32.0;
        glintMicroNormalWS = normalize(normalWS + 0.14 * sin(pGlint.yzx * kGlintFreq));
        float mainGlintDot = max(saturate(dot(normalWS, halfDir)), saturate(dot(glintMicroNormalWS, halfDir)));
        float mainGlintSpec = pow(saturate(mainGlintDot), 96.0) * (veinMask01 * 1.45) * mainLight.shadowAttenuation;
        float3 mainGlintTint = lerp(float3(1.0, 0.98, 0.94), max(albedo * 1.45, float3(0.35, 0.35, 0.35)), saturate(metallic * 0.75));
        totalSpecular += mainLight.color * mainGlintSpec * mainGlintTint;
    }

    if (snowMask > 0.01)
    {
        // Bakis-bagimli buz kristali mikro-pariltisi (Procedural Snow Micro-Glint, 0 MB Doku)
        float3 glintCell = floor(input.positionWS * 42.0);
        float3 glintHash = frac(sin(float3(
            dot(glintCell, float3(127.1, 311.7, 74.7)),
            dot(glintCell, float3(269.5, 183.3, 246.1)),
            dot(glintCell, float3(113.5, 271.9, 124.6)))) * 43758.5453);
        float3 glintDir = normalize(glintHash * 2.0 - 1.0);
        float glintSpec = pow(saturate(dot(halfDir, glintDir)), 96.0);
        float glintGate = step(0.965, glintHash.x);
        float extraSnowGlint = glintSpec * glintGate * snowMask * 1.8;
        totalSpecular += mainLight.color * (extraSnowGlint * mainLight.shadowAttenuation);
    }

    // URP 17 Forward+ (_CLUSTER_LIGHT_LOOP) ve Ek Nokta/Spot Isiklar (Mesale, Kamp Atesi, Magma)
#if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
    InputData inputData = (InputData)0;
    inputData.positionWS = input.positionWS;
    inputData.normalWS = normalWS;
    inputData.viewDirectionWS = viewDirWS;
    inputData.normalizedScreenSpaceUV = normalizedScreenUV;

    uint pixelLightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light addLight = GetAdditionalLight(lightIndex, input.positionWS, half4(1, 1, 1, 1));
        float addAtten = addLight.distanceAttenuation * addLight.shadowAttenuation;
        float addNdotL = saturate(dot(normalWS, addLight.direction));
        float3 addHalf = normalize(addLight.direction + viewDirWS);
        float addSpec = pow(saturate(dot(normalWS, addHalf)), specPow) * specStrength;
        float3 addIrradiance = addLight.color * (addNdotL * addAtten);
        additionalLightIrradiance += addIrradiance;
        totalDiffuse += albedo * addIrradiance;
        totalSpecular += addLight.color * (addSpec * addAtten);

        if (veinMask01 > 0.35)
        {
            float glintDot = max(saturate(dot(normalWS, addHalf)), saturate(dot(glintMicroNormalWS, addHalf)));
            float glintSpec = pow(saturate(glintDot), 96.0) * (veinMask01 * 2.45);
            float3 glintTint = lerp(float3(1.0, 0.98, 0.94), max(albedo * 1.45, float3(0.35, 0.35, 0.35)), saturate(metallic * 0.75));
            totalSpecular += addLight.color * (glintSpec * addAtten) * glintTint;
        }
    LIGHT_LOOP_END
#endif

    // Metalik MatCap yansima karisimi: ortam + gunes + mesale/nokta isik enerjisiyle module edilir ki
    // karanlik magarada yapay parlamasin ve mesale isigi MatCap tarafindan ezilmesin!
    float3 litRgb = totalDiffuse;
    if (_UsePaletteLUT > 0.5 && metallic > 0.05)
    {
        float3 matCapCol = SampleMatCap16x(normalWS, matCapIdx);
        float3 sceneLightEnergy = ambientTerm + directDiffuse + additionalLightIrradiance;
        float addLightLuma = dot(additionalLightIrradiance, float3(0.2126, 0.7152, 0.0722));
        float torchPreserveDamp = 1.0 / (1.0 + addLightLuma * 0.55);
        float3 metalTint = albedo * matCapCol * (sceneLightEnergy * 1.14 + 0.04);
        litRgb = lerp(litRgb, metalTint, saturate(metallic * _MatCapBlendWeight * torchPreserveDamp));
    }

    float fresnelRim = pow(1.0 - saturate(dot(normalWS, viewDirWS)), 3.2) * _RimLightStrength * combinedIndirectAo;
    float3 finalRgb = litRgb + totalSpecular * cavityAo + fresnelRim * float3(0.62, 0.74, 0.95) + biomeNeonEmission + stressCrackEmission;

    // Stefan-Boltzmann T^4 Kara Cisim (MagmaBlock Catlak Kor Isinimi / Lav / Demirci Orsu) Emisyonu
    float effectiveHeatNorm = (input.matId == 11u)
        ? (heatNorm * lerp(0.14, 1.06, magmaCrack01))
        : heatNorm;

    if (effectiveHeatNorm > 0.03)
    {
        float hClamped = saturate(effectiveHeatNorm);
        float3 heatColor;
        if (input.matId == 11u)
        {
            // Sicak Volkanik Kaya (MagmaBlock, Temp=220): catlaklardan sicak turuncu-kirmizi magma kor isinimi
            heatColor = ConvertLutSrgbToActiveColorSpace(
                lerp(float3(0.78, 0.10, 0.01), float3(1.0, 0.48, 0.06), saturate(magmaCrack01)));
        }
        else if (_UsePaletteLUT > 0.5)
        {
            uint heatRow = 2u + (uint)round(hClamped * 13.0);
            heatColor = ConvertLutSrgbToActiveColorSpace(LoadMaterialLutExact(max(input.matId, 1u), heatRow).rgb);
        }
        else
        {
            heatColor = lerp(float3(1.0, 0.24, 0.02), float3(1.0, 0.86, 0.28), hClamped);
        }
        float blackbodyT4 = (hClamped * hClamped) * (0.35 + 0.65 * hClamped * hClamped);
        finalRgb = lerp(finalRgb, heatColor, saturate(hClamped * 0.70)) + heatColor * (blackbodyT4 * _BlackbodyIntensity);
    }

    finalRgb = MixFog(finalRgb, input.directColorAndFog.a);
    return half4(finalRgb, 1.0h);
}

// ==============================================================================
// SSAO (Screen Space Ambient Occlusion) Icin Faset Uyumlu DepthNormals Pass
// ==============================================================================
struct StratocraftDepthNormalsAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct StratocraftDepthNormalsVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS   : TEXCOORD1;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

StratocraftDepthNormalsVaryings StratocraftDepthNormalsVert(StratocraftDepthNormalsAttributes input)
{
    StratocraftDepthNormalsVaryings output = (StratocraftDepthNormalsVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs nrmInputs = GetVertexNormalInputs(input.normalOS);

    output.positionCS = posInputs.positionCS;
    output.positionWS = posInputs.positionWS;
    output.normalWS = NormalizeNormalPerVertex(nrmInputs.normalWS);
    return output;
}

half4 StratocraftDepthNormalsFrag(StratocraftDepthNormalsVaryings input) : SV_Target0
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    float3 facetNormalWS = ComputeFacetedWorldNormal(input.positionWS, input.normalWS);
    return half4(NormalizeNormalPerPixel(facetNormalWS), 0.0h);
}

#endif // STRATOCRAFT_UBER_SHADER_INCLUDED
