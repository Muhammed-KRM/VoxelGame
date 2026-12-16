#nullable enable
using System;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Core.Constants;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Data;
using Stratocraft.Physics.Systems;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz 3.1 Sozlesme Testleri:
    /// - Duz ovada deterministik gezici sinoptik alcak/yuksek basinc cepheleri + gercek yagis/ruzgar donusu
    /// - 450 sn (3 oyun saati) barometre halkasiyla firtina oncesi FitzRoy uyarisi
    /// - Meteorolojik GELDIGI yon pusulasi, yamaçta sahte gust yoklugu & yagmur olcer kuru ara sifirlama
    /// </summary>
    [TestFixture]
    public sealed class SynopticAtmosphereAndForecastTests
    {
        [Test]
        public void FlatValley_MultiDaySynopticFronts_ProduceRealisticPressureSwingsWindShiftsRainAndFitzRoyWarning()
        {
            var sim = new RegionalAtmosphereSimulationSystem(worldSeed: 1453);
            sim.ResetUniformTerrain(altitudeAboveSeaMeters: 6.0f, openWaterFraction01: 0.0f);
            sim.InitializeEquilibriumAtmosphere(totalWorldSeconds: 8.5 * 3600.0);

            var barometer = new PlacedWeatherInstrumentRecord();
            float minSlp = float.MaxValue;
            float maxSlp = float.MinValue;
            float maxPrecip = 0f;
            int rainySteps = 0;
            int fitzRoyAlerts = 0;
            float minWindZ = float.MaxValue;
            float maxWindZ = float.MinValue;

            double simTime = 8.5 * 3600.0;
            const float stepDt = 15.0f;
            int totalSteps = (int)((3.5 * StratocraftConstants.SecondsPerInGameDay) / stepDt); // 3.5 oyun gunu

            for (int i = 0; i < totalSteps; i++)
            {
                sim.StepAtmosphere(simTime, stepDt);
                simTime += stepDt;

                AtmosphereCellState c = sim.SampleBilinearAtWorldXZ(0f, 0f);
                float slp = WeatherForecastInstrumentsSystem.ComputeSeaLevelReducedPressureHpa(
                    c.StationPressureHpa, 6.0f, c.AirTempCelsius);
                float dP3h = PlacedWeatherInstrumentsSystem.AdvanceBarometer3HourHistory(ref barometer, slp, simTime);
                ZambrettiForecastResult zamb = WeatherForecastInstrumentsSystem.EvaluateZambrettiForecast(
                    slp, dP3h, c.WindVelX, c.WindVelZ, 0);

                if (slp < minSlp) minSlp = slp;
                if (slp > maxSlp) maxSlp = slp;
                if (c.SurfacePrecipMmPerHour > maxPrecip) maxPrecip = c.SurfacePrecipMmPerHour;
                if (c.SurfacePrecipMmPerHour >= 0.1f) rainySteps++;
                if (zamb.FitzRoyStormWarning) fitzRoyAlerts++;
                if (c.WindVelZ < minWindZ) minWindZ = c.WindVelZ;
                if (c.WindVelZ > maxWindZ) maxWindZ = c.WindVelZ;
            }

            Assert.That(minSlp, Is.LessThanOrEqualTo(996.0f), "Synoptic cyclones must drop flatland SLP <= 996 hPa.");
            Assert.That(maxSlp, Is.GreaterThanOrEqualTo(1018.0f), "Synoptic anticyclones must raise flatland SLP >= 1018 hPa.");
            Assert.That(fitzRoyAlerts, Is.GreaterThan(0), "450s barometer history must trigger FitzRoy warning during approaching cyclones.");
            Assert.That(rainySteps, Is.GreaterThan(0), "Traveling fronts must generate natural rain on flat terrain.");
            Assert.That(maxPrecip, Is.GreaterThanOrEqualTo(1.0f));
            Assert.That(maxWindZ - minWindZ, Is.GreaterThanOrEqualTo(4.0f), "Coriolis/Ekman synoptic deflection must shift meridional wind ahead/behind fronts.");
        }

        [Test]
        public void WindCompass_ReportsMeteorologicalFromDirection_AndHillsideZeroFakeGust()
        {
            WeatherForecastInstrumentsSystem.EvaluateWindCompassDirection8(10.0f, 0.0f, out _, out string westCode, out _);
            Assert.That(westCode, Is.EqualTo("B"), "+X West-to-East flow comes FROM the West (B).");

            WeatherForecastInstrumentsSystem.EvaluateWindCompassDirection8(0.0f, -10.0f, out _, out string northCode, out _);
            Assert.That(northCode, Is.EqualTo("K"), "-Z North-to-South flow comes FROM the North (K).");

            // Steep hillside with uniform sea-level pressure should NOT produce a fake 12 m/s hydrostatic gust
            var hill = new RegionalAtmosphereSimulationSystem(worldSeed: 100);
            for (int z = 0; z < RegionalAtmosphereSimulationSystem.GridSideCells; z++)
            {
                for (int x = 0; x < RegionalAtmosphereSimulationSystem.GridSideCells; x++)
                {
                    float alt = x >= 16 ? 220.0f : 0.0f;
                    float airT = 15.0f;
                    float statP = RegionalAtmosphereSimulationSystem.ComputeHydrostaticStationPressureHpa(1013.25f, alt, airT);
                    hill.SetCellTerrain(x, z, alt, 0f);
                    hill.SetCell(x, z, new AtmosphereCellState
                    {
                        AirTempCelsius = airT,
                        SurfaceTempCelsius = airT,
                        StationPressureHpa = statP,
                        VaporPressureHpa = 10.0f,
                        WindVelX = 2.0f,
                        WindVelZ = 0.0f
                    });
                }
            }

            float cliffWorldX = hill.OriginWorldX + 16 * RegionalAtmosphereSimulationSystem.CellSizeMeters;
            float cliffWorldZ = hill.OriginWorldZ + 16 * RegionalAtmosphereSimulationSystem.CellSizeMeters;
            var windSample = DynamicWindFieldSystem.EvaluateLocal3DWind(
                hill, new Vector3(cliffWorldX, 120.0f, cliffWorldZ), 110.0f, 1000.0, false, null);
            Assert.That(windSample.InstantGustBonusMps, Is.LessThan(1.5f), "Uniform sea-level pressure on steep cliff must not create fake hydrostatic gusts.");
        }

        [Test]
        public void RainGauge_ResetsStormAccumulatorAfterDryGap_And3HourBarometerRespondsWithin450s()
        {
            float stormMm = 12.0f;
            float rolling24Mm = 12.0f;
            float dryGap = 0f;

            // Rain stops -> accumulate 450s of dry time -> storm accumulator clears for next front
            WeatherForecastInstrumentsSystem.StepRainGaugeAccumulation(ref stormMm, ref rolling24Mm, ref dryGap, 0f, true, 400f);
            Assert.That(stormMm, Is.EqualTo(12.0f).Within(1e-3f));
            WeatherForecastInstrumentsSystem.StepRainGaugeAccumulation(ref stormMm, ref rolling24Mm, ref dryGap, 0f, true, 60f);
            Assert.That(stormMm, Is.EqualTo(0f));

            var baro = new PlacedWeatherInstrumentRecord();
            PlacedWeatherInstrumentsSystem.AdvanceBarometer3HourHistory(ref baro, 1018.0f, 1000.0);
            float dP = PlacedWeatherInstrumentsSystem.AdvanceBarometer3HourHistory(ref baro, 1011.0f, 1500.0); // +500s (> 450s = >3h)
            Assert.That(dP, Is.LessThanOrEqualTo(-5.0f), "4-slot barometer history must reflect 500s pressure drops (>3 in-game hours).");
        }
    }
}
