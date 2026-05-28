using System.Diagnostics;

namespace PolarH10.Protocol;

public enum PolarLatencySignalKind
{
    Ecg,
    Acc,
}

public enum PolarLatencyQuality
{
    Unknown,
    Good,
    Limited,
    High,
}

public readonly record struct PolarLatencyEstimate(
    PolarLatencySignalKind SignalKind,
    int LastSampleCount,
    int LastPacketSizeBytes,
    double SampleRateHz,
    double LastPacketSpanMs,
    double? MedianPacketSpanMs,
    double? P95PacketSpanMs,
    double? MedianInterArrivalMs,
    double? P95InterArrivalMs,
    double? PacketRateHz,
    int ObservationCount,
    long LastReceivedTimestampTicks,
    PolarLatencyQuality Quality);

public readonly record struct PolarLatencySnapshot(
    PolarLatencyEstimate? Ecg,
    PolarLatencyEstimate? Acc,
    PolarLatencyQuality FeedbackQuality,
    double? EstimatedFeedbackDelayMs)
{
    public static PolarLatencySnapshot Empty { get; } = new(null, null, PolarLatencyQuality.Unknown, null);
}

/// <summary>
/// Estimates practical feedback delay from observed Polar PMD packet sizes and host receive cadence.
/// </summary>
public sealed class PolarLatencyEstimator
{
    public const double DefaultEcgSampleRateHz = 130.0;
    public const double DefaultAccSampleRateHz = 200.0;
    private const double NanosecondsPerSecond = 1_000_000_000.0;

    private readonly RollingSignalWindow _ecg;
    private readonly RollingSignalWindow _acc;
    private PolarLatencyEstimate? _lastEcg;
    private PolarLatencyEstimate? _lastAcc;
    private long? _previousAccSensorTimestampNs;
    private double? _estimatedAccSampleRateHz;

    public PolarLatencyEstimator(int windowSize = 64)
    {
        if (windowSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(windowSize), "Window size must be positive.");

        _ecg = new RollingSignalWindow(windowSize);
        _acc = new RollingSignalWindow(windowSize);
    }

    public PolarLatencySnapshot Snapshot => BuildSnapshot();

    public PolarLatencyEstimate ObserveEcgFrame(PolarEcgFrame frame, double sampleRateHz = DefaultEcgSampleRateHz)
    {
        if (sampleRateHz <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRateHz), "Sample rate must be positive.");

        _lastEcg = ObserveFrame(
            PolarLatencySignalKind.Ecg,
            frame.SampleCount,
            frame.EffectivePmdFrameLengthBytes,
            sampleRateHz,
            frame.ReceivedTimestampTicks,
            _ecg);

        return _lastEcg.Value;
    }

    public PolarLatencyEstimate ObserveAccFrame(PolarAccFrame frame, double? configuredSampleRateHz = null)
    {
        double sampleRateHz = EstimateAccSampleRate(frame, configuredSampleRateHz);
        _lastAcc = ObserveFrame(
            PolarLatencySignalKind.Acc,
            frame.SampleCount,
            frame.EffectivePmdFrameLengthBytes,
            sampleRateHz,
            frame.ReceivedTimestampTicks,
            _acc);

        return _lastAcc.Value;
    }

    public static PolarLatencyQuality Classify(double packetSpanMs)
    {
        if (packetSpanMs <= 0 || double.IsNaN(packetSpanMs) || double.IsInfinity(packetSpanMs))
            return PolarLatencyQuality.Unknown;
        if (packetSpanMs < 200.0)
            return PolarLatencyQuality.Good;
        if (packetSpanMs <= 400.0)
            return PolarLatencyQuality.Limited;
        return PolarLatencyQuality.High;
    }

    private PolarLatencySnapshot BuildSnapshot()
    {
        double? feedbackDelayMs = null;

        if (_lastEcg is { } ecg)
            feedbackDelayMs = ecg.MedianPacketSpanMs ?? ecg.LastPacketSpanMs;
        if (_lastAcc is { } acc)
        {
            double accDelay = acc.MedianPacketSpanMs ?? acc.LastPacketSpanMs;
            feedbackDelayMs = feedbackDelayMs is null ? accDelay : Math.Max(feedbackDelayMs.Value, accDelay);
        }

        return new PolarLatencySnapshot(
            _lastEcg,
            _lastAcc,
            feedbackDelayMs is null ? PolarLatencyQuality.Unknown : Classify(feedbackDelayMs.Value),
            feedbackDelayMs);
    }

    private static PolarLatencyEstimate ObserveFrame(
        PolarLatencySignalKind kind,
        int sampleCount,
        int packetSizeBytes,
        double sampleRateHz,
        long receivedTimestampTicks,
        RollingSignalWindow window)
    {
        double packetSpanMs = sampleCount <= 0 ? 0.0 : (sampleCount / sampleRateHz) * 1000.0;
        double? interArrivalMs = null;

        if (window.LastReceivedTimestampTicks is { } previousTicks && receivedTimestampTicks > previousTicks)
            interArrivalMs = ((receivedTimestampTicks - previousTicks) * 1000.0) / Stopwatch.Frequency;

        window.Add(packetSpanMs, interArrivalMs, receivedTimestampTicks);

        double? medianInterArrival = window.MedianInterArrivalMs;
        double? packetRateHz = medianInterArrival is > 0.0 ? 1000.0 / medianInterArrival.Value : null;

        return new PolarLatencyEstimate(
            kind,
            sampleCount,
            packetSizeBytes,
            sampleRateHz,
            packetSpanMs,
            window.MedianPacketSpanMs,
            window.P95PacketSpanMs,
            medianInterArrival,
            window.P95InterArrivalMs,
            packetRateHz,
            window.ObservationCount,
            receivedTimestampTicks,
            Classify(packetSpanMs));
    }

    private double EstimateAccSampleRate(PolarAccFrame frame, double? configuredSampleRateHz)
    {
        double sampleRateHz = configuredSampleRateHz.GetValueOrDefault(_estimatedAccSampleRateHz ?? DefaultAccSampleRateHz);

        if (frame.SampleCount > 0 &&
            _previousAccSensorTimestampNs is { } previousTimestamp &&
            frame.SensorTimestampNs > previousTimestamp)
        {
            double elapsedSeconds = (frame.SensorTimestampNs - previousTimestamp) / NanosecondsPerSecond;
            double measuredRateHz = frame.SampleCount / elapsedSeconds;
            if (measuredRateHz is >= 1.0 and <= 1000.0)
            {
                sampleRateHz = _estimatedAccSampleRateHz is null
                    ? measuredRateHz
                    : (_estimatedAccSampleRateHz.Value * 0.80) + (measuredRateHz * 0.20);
                _estimatedAccSampleRateHz = sampleRateHz;
            }
        }

        _previousAccSensorTimestampNs = frame.SensorTimestampNs;
        return sampleRateHz;
    }

    private sealed class RollingSignalWindow
    {
        private readonly int _windowSize;
        private readonly Queue<double> _packetSpanMs = new();
        private readonly Queue<double> _interArrivalMs = new();

        public RollingSignalWindow(int windowSize)
        {
            _windowSize = windowSize;
        }

        public int ObservationCount { get; private set; }
        public long? LastReceivedTimestampTicks { get; private set; }
        public double? MedianPacketSpanMs => Percentile(_packetSpanMs, 0.50);
        public double? P95PacketSpanMs => Percentile(_packetSpanMs, 0.95);
        public double? MedianInterArrivalMs => Percentile(_interArrivalMs, 0.50);
        public double? P95InterArrivalMs => Percentile(_interArrivalMs, 0.95);

        public void Add(double packetSpanMs, double? interArrivalMs, long receivedTimestampTicks)
        {
            ObservationCount++;
            EnqueueBounded(_packetSpanMs, packetSpanMs);
            if (interArrivalMs is > 0.0)
                EnqueueBounded(_interArrivalMs, interArrivalMs.Value);
            LastReceivedTimestampTicks = receivedTimestampTicks;
        }

        private void EnqueueBounded(Queue<double> values, double value)
        {
            values.Enqueue(value);
            while (values.Count > _windowSize)
                values.Dequeue();
        }

        private static double? Percentile(Queue<double> values, double percentile)
        {
            if (values.Count == 0)
                return null;

            double[] sorted = values.ToArray();
            Array.Sort(sorted);
            int index = (int)Math.Ceiling(percentile * sorted.Length) - 1;
            index = Math.Clamp(index, 0, sorted.Length - 1);
            return sorted[index];
        }
    }
}
