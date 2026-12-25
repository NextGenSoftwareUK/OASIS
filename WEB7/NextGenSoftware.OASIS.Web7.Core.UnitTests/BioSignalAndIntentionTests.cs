using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Web7.Core.Enums;
using NextGenSoftware.OASIS.Web7.Core.Managers;
using NextGenSoftware.OASIS.Web7.Core.Models;

namespace NextGenSoftware.OASIS.Web7.Core.UnitTests
{
    /// <summary>BioSignalProcessingManager and IntentionEngine on synthetic signals with known answers. Signed: Tess (Claude).</summary>
    [TestClass]
    public class BioSignalAndIntentionTests
    {
        private readonly BioSignalProcessingManager _dsp = new BioSignalProcessingManager();

        private static BioSignalSample Sine(double hz, int count = 512, double rate = 256) => new BioSignalSample
        {
            SignalType = BioSignalType.EEG,
            SampleRateHz = rate,
            Values = Enumerable.Range(0, count).Select(i => Math.Sin(2 * Math.PI * hz * i / rate)).ToList()
        };

        private static BioSignalSample Of(BioSignalType type, params double[] values) => new BioSignalSample { SignalType = type, Values = values.ToList() };

        [DataTestMethod]
        [DataRow(2.0, "delta")]
        [DataRow(6.0, "theta")]
        [DataRow(10.0, "alpha")]
        [DataRow(20.0, "beta")]
        [DataRow(38.0, "gamma")]
        public void EegBandPower_PutsAPureToneInItsBand(double hz, string band)
        {
            Dictionary<string, double> power = _dsp.ComputeEegBandPower(Sine(hz));

            Assert.AreEqual(band, power.OrderByDescending(p => p.Value).First().Key);
            Assert.IsTrue(power[band] > 0.9, $"{band} = {power[band]}");
        }

        [TestMethod]
        public void EegBandPower_NonPowerOfTwoLengthIsPaddedAndFlatSignalIsZero()
        {
            Assert.AreEqual("alpha", _dsp.ComputeEegBandPower(Sine(10, 300)).OrderByDescending(p => p.Value).First().Key);
            Assert.IsTrue(_dsp.ComputeEegBandPower(Of(BioSignalType.EEG, 0, 0, 0, 0)).Values.All(v => v == 0));
        }

        [TestMethod]
        public void HrvMetrics_MatchHandCalculatedValues()
        {
            Dictionary<string, double> hrv = _dsp.ComputeHrvMetrics(Of(BioSignalType.HRV, 800, 850, 800, 850));

            Assert.AreEqual(50.0, hrv["rmssd"], 1e-9);
            Assert.AreEqual(Math.Sqrt(2500.0 / 3), hrv["sdnn"], 1e-9);
            Assert.AreEqual(60000.0 / 825, hrv["meanHrBpm"], 1e-9);
            Assert.AreEqual(0, _dsp.ComputeHrvMetrics(Of(BioSignalType.HRV, 800))["rmssd"]);
        }

        [TestMethod]
        public void GsrMetrics_FlatSignalHasNoPhasicEnergyAndSpikesDo()
        {
            Dictionary<string, double> flat = _dsp.ComputeGsrMetrics(Of(BioSignalType.GSR, Enumerable.Repeat(5.0, 50).ToArray()));
            Assert.AreEqual(5.0, flat["tonicLevel"], 1e-9);
            Assert.AreEqual(0.0, flat["phasicEnergy"], 1e-9);

            double[] spiky = Enumerable.Range(0, 50).Select(i => i % 10 == 0 ? 9.0 : 5.0).ToArray();
            Assert.IsTrue(_dsp.ComputeGsrMetrics(Of(BioSignalType.GSR, spiky))["phasicEnergy"] > 0.5);
            Assert.AreEqual(0, _dsp.ComputeGsrMetrics(Of(BioSignalType.GSR))["phasicEnergy"]);
        }

        [TestMethod]
        public void EachMetric_RejectsTheWrongSignalType()
        {
            Assert.ThrowsException<ArgumentException>(() => _dsp.ComputeEegBandPower(Of(BioSignalType.HRV, 1, 2)));
            Assert.ThrowsException<ArgumentException>(() => _dsp.ComputeHrvMetrics(Of(BioSignalType.EEG, 1, 2)));
            Assert.ThrowsException<ArgumentException>(() => _dsp.ComputeHrvMetrics(Of(BioSignalType.HRV, 0, 0)));
            Assert.ThrowsException<ArgumentException>(() => _dsp.ComputeHrvMetrics(Of(BioSignalType.HRV, 800, -800)));
            Assert.ThrowsException<ArgumentException>(() => _dsp.ComputeGsrMetrics(Of(BioSignalType.EEG, 1, 2)));
        }

        [TestMethod]
        public void Intention_AlphaGivesFocusAndThetaGivesCognitiveLoad()
        {
            IntentionEngine engine = new IntentionEngine();

            IntentionState alpha = engine.ComputeIntentionState(new[] { Sine(10) });
            Assert.AreEqual(1.0, alpha.Focus, 1e-6);
            Assert.IsTrue(alpha.Features.ContainsKey("eeg_alpha_power"));

            IntentionState beta = engine.ComputeIntentionState(new[] { Sine(20) });
            Assert.IsTrue(beta.Focus < 0.1 && beta.CognitiveLoad < 0.1);

            Assert.IsTrue(engine.ComputeIntentionState(new[] { Sine(6) }).CognitiveLoad > 0.99);
        }

        [TestMethod]
        public void Intention_CalmHrvIsPositiveAndGsrSpikesRaiseArousalAndLowerValence()
        {
            IntentionEngine engine = new IntentionEngine();

            IntentionState calm = engine.ComputeIntentionState(new[] { Of(BioSignalType.HRV, 800, 900, 800, 900, 800) });
            Assert.AreEqual(0.5, calm.EmotionalValence, 1e-9);
            Assert.AreEqual(0, calm.Arousal);

            double[] spiky = Enumerable.Range(0, 50).Select(i => i % 5 == 0 ? 20.0 : 0.0).ToArray();
            IntentionState stressed = engine.ComputeIntentionState(new[] { Of(BioSignalType.GSR, spiky) });
            Assert.IsTrue(stressed.Arousal > 0.9);
            Assert.IsTrue(stressed.EmotionalValence < 0);
            Assert.IsTrue(stressed.EmotionalValence >= -1);
        }

        [TestMethod]
        public void Intention_NullOrSingleValueInputIsNeutral()
        {
            IntentionEngine engine = new IntentionEngine();
            foreach (IntentionState state in new[] { engine.ComputeIntentionState(null), engine.ComputeIntentionState(new[] { Of(BioSignalType.EEG, 1) }) })
            {
                Assert.AreEqual(0, state.Focus + state.Arousal + state.CognitiveLoad + state.EmotionalValence);
                Assert.AreEqual(0, state.Features.Count);
            }
        }
    }
}
