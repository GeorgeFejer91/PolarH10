namespace PolarH10.Protocol;

/// <summary>
/// A decoded ECG data frame from the Polar H10 PMD stream.
/// </summary>
public readonly record struct PolarEcgFrame(
    long SensorTimestampNs,
    long ReceivedUtcTicks,
    int[] MicroVolts,
    int PmdFrameLengthBytes)
{
    public PolarEcgFrame(long sensorTimestampNs, long receivedUtcTicks, int[] microVolts)
        : this(sensorTimestampNs, receivedUtcTicks, microVolts, 0)
    {
    }

    public int SampleCount => MicroVolts.Length;
    public long ReceivedTimestampTicks => ReceivedUtcTicks;
    public int EffectivePmdFrameLengthBytes => PmdFrameLengthBytes > 0
        ? PmdFrameLengthBytes
        : PolarEcgDecoder.PmdHeaderSize + (SampleCount * PolarEcgDecoder.BytesPerSample);
}

/// <summary>
/// A single accelerometer sample in milli-g (mg).
/// </summary>
public readonly record struct AccSampleMg(short X, short Y, short Z)
{
    /// <summary>Convert to fractional g values (1 g = 1000 mg).</summary>
    public (float X, float Y, float Z) ToG() => (X * 0.001f, Y * 0.001f, Z * 0.001f);
}

/// <summary>
/// A decoded accelerometer data frame from the Polar H10 PMD stream.
/// </summary>
public readonly record struct PolarAccFrame(
    long SensorTimestampNs,
    long ReceivedUtcTicks,
    AccSampleMg[] Samples,
    int PmdFrameLengthBytes)
{
    public PolarAccFrame(long sensorTimestampNs, long receivedUtcTicks, AccSampleMg[] samples)
        : this(sensorTimestampNs, receivedUtcTicks, samples, 0)
    {
    }

    public int SampleCount => Samples.Length;
    public long ReceivedTimestampTicks => ReceivedUtcTicks;
    public int EffectivePmdFrameLengthBytes => PmdFrameLengthBytes > 0
        ? PmdFrameLengthBytes
        : PolarAccDecoder.PmdHeaderSize + (SampleCount * PolarAccDecoder.BytesPerUncompressedSample);
}
