using System.Diagnostics;
using PolarH10.Protocol;
using Xunit;

namespace PolarH10.Protocol.Tests;

public class PolarLatencyEstimatorTests
{
    [Fact]
    public void ObserveEcgFrame_SeventyThreeSamplesAt130Hz_IsHigh()
    {
        var estimator = new PolarLatencyEstimator();
        var frame = new PolarEcgFrame(0, TicksFromMs(0), new int[73]);

        PolarLatencyEstimate estimate = estimator.ObserveEcgFrame(frame);

        Assert.Equal(73, estimate.LastSampleCount);
        Assert.Equal(229, estimate.LastPacketSizeBytes);
        Assert.Equal(561.5, estimate.LastPacketSpanMs, precision: 1);
        Assert.Equal(PolarLatencyQuality.High, estimate.Quality);
        Assert.Equal(PolarLatencyQuality.High, estimator.Snapshot.FeedbackQuality);
    }

    [Fact]
    public void ObserveEcgFrame_NineteenSamplesAt130Hz_IsGood()
    {
        var estimator = new PolarLatencyEstimator();
        var frame = new PolarEcgFrame(0, TicksFromMs(0), new int[19]);

        PolarLatencyEstimate estimate = estimator.ObserveEcgFrame(frame);

        Assert.Equal(19, estimate.LastSampleCount);
        Assert.Equal(67, estimate.LastPacketSizeBytes);
        Assert.Equal(146.2, estimate.LastPacketSpanMs, precision: 1);
        Assert.Equal(PolarLatencyQuality.Good, estimate.Quality);
        Assert.Equal(PolarLatencyQuality.Good, estimator.Snapshot.FeedbackQuality);
    }

    [Fact]
    public void ObserveAccFrame_UsesMeasuredSensorRate()
    {
        var estimator = new PolarLatencyEstimator();
        estimator.ObserveAccFrame(new PolarAccFrame(0, TicksFromMs(0), BuildAccSamples(20)));

        PolarLatencyEstimate estimate = estimator.ObserveAccFrame(
            new PolarAccFrame(100_000_000, TicksFromMs(100), BuildAccSamples(20)));

        Assert.Equal(200.0, estimate.SampleRateHz, precision: 1);
        Assert.Equal(130, estimate.LastPacketSizeBytes);
        Assert.Equal(100.0, estimate.LastPacketSpanMs, precision: 1);
        Assert.Equal(PolarLatencyQuality.Good, estimate.Quality);
    }

    [Fact]
    public void SyntheticStream_SeventyThreeSamplePackets_UpdateSnapshotAndCadence()
    {
        var estimator = new PolarLatencyEstimator();

        for (int i = 0; i < 5; i++)
            estimator.ObserveEcgFrame(new PolarEcgFrame(i * 562_000_000L, TicksFromMs(i * 562.0), new int[73]));

        PolarLatencySnapshot snapshot = estimator.Snapshot;

        Assert.NotNull(snapshot.Ecg);
        Assert.Equal(73, snapshot.Ecg!.Value.LastSampleCount);
        Assert.Equal(PolarLatencyQuality.High, snapshot.FeedbackQuality);
        Assert.Equal(561.5, snapshot.EstimatedFeedbackDelayMs!.Value, precision: 1);
        Assert.InRange(snapshot.Ecg.Value.PacketRateHz!.Value, 1.7, 1.9);
    }

    [Fact]
    public void SyntheticStream_NineteenSamplePackets_UpdateSnapshotAndCadence()
    {
        var estimator = new PolarLatencyEstimator();

        for (int i = 0; i < 5; i++)
            estimator.ObserveEcgFrame(new PolarEcgFrame(i * 146_000_000L, TicksFromMs(i * 146.0), new int[19]));

        PolarLatencySnapshot snapshot = estimator.Snapshot;

        Assert.NotNull(snapshot.Ecg);
        Assert.Equal(19, snapshot.Ecg!.Value.LastSampleCount);
        Assert.Equal(PolarLatencyQuality.Good, snapshot.FeedbackQuality);
        Assert.Equal(146.2, snapshot.EstimatedFeedbackDelayMs!.Value, precision: 1);
        Assert.InRange(snapshot.Ecg.Value.PacketRateHz!.Value, 6.7, 6.9);
    }

    private static AccSampleMg[] BuildAccSamples(int count)
    {
        var samples = new AccSampleMg[count];
        Array.Fill(samples, new AccSampleMg(0, 0, 0));
        return samples;
    }

    private static long TicksFromMs(double milliseconds)
        => (long)((milliseconds / 1000.0) * Stopwatch.Frequency);
}
