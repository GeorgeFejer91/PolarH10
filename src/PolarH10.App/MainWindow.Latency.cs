using System.Globalization;
using PolarH10.Protocol;
using PolarH10.Transport.Windows;

namespace PolarH10.App;

public partial class MainWindow
{
    private void ObserveEcgLatency(string address, DeviceContext ctx, PolarEcgFrame frame)
    {
        PolarLatencyEstimate estimate = ctx.LatencyEstimator.ObserveEcgFrame(frame);
        if (ctx.MarkFirstEcgLatencyLogged())
        {
            AddDiagLog($"[{address}] First ECG packet: {estimate.LastSampleCount} samples, {estimate.LastPacketSizeBytes} B PMD chunk, estimated span {FormatLatencyMs(estimate.LastPacketSpanMs)}");
        }

        LogLatencyClassChange(address, ctx);
        if (_selectedAddress?.Equals(address, StringComparison.OrdinalIgnoreCase) == true)
            UpdateLatencyPanel(address);
    }

    private void ObserveAccLatency(string address, DeviceContext ctx, PolarAccFrame frame)
    {
        PolarLatencyEstimate estimate = ctx.LatencyEstimator.ObserveAccFrame(frame);
        if (ctx.MarkFirstAccLatencyLogged())
        {
            AddDiagLog($"[{address}] First ACC packet: {estimate.LastSampleCount} samples, {estimate.LastPacketSizeBytes} B PMD chunk, estimated span {FormatLatencyMs(estimate.LastPacketSpanMs)} at {estimate.SampleRateHz:F1} Hz");
        }

        LogLatencyClassChange(address, ctx);
        if (_selectedAddress?.Equals(address, StringComparison.OrdinalIgnoreCase) == true)
            UpdateLatencyPanel(address);
    }

    private void LogTransportLatencyDiagnostics(string address, DeviceContext ctx)
    {
        if (ctx.MtuResult is not { } mtu)
            return;

        string mode = mtu.IsRequestControllable ? "controllable" : "Windows-managed";
        AddDiagLog($"[{address}] Computer BLE PDU/MTU {mtu.EffectiveMtuOrPdu} B; requested {mtu.RequestedMtu} B; {mode}. {mtu.Note}");
    }

    private void LogLatencyClassChange(string address, DeviceContext ctx)
    {
        PolarLatencySnapshot snapshot = ctx.LatencyEstimator.Snapshot;
        if (snapshot.FeedbackQuality == PolarLatencyQuality.Unknown ||
            snapshot.FeedbackQuality == ctx.LastLoggedLatencyQuality)
        {
            return;
        }

        if (!ctx.MarkLatencyQualityLogged(snapshot.FeedbackQuality))
            return;

        string delay = snapshot.EstimatedFeedbackDelayMs is { } ms ? FormatLatencyMs(ms) : "unknown";
        AddDiagLog($"[{address}] Latency class changed to {snapshot.FeedbackQuality}: estimated feedback delay {delay}");
    }

    private void UpdateLatencyPanel(string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            ResetLatencyPanel();
            return;
        }

        DeviceContext? ctx = _coordinator.GetDevice(address);
        if (ctx is null)
        {
            ResetLatencyPanel();
            return;
        }

        UpdateMtuText(ctx);
        PolarLatencySnapshot snapshot = ctx.LatencyEstimator.Snapshot;

        if (snapshot.EstimatedFeedbackDelayMs is not { } delayMs)
        {
            LatencyStatusText.Text = "Estimated feedback delay: waiting for packets";
            LatencyToplineText.Text = "Latency: waiting for first ECG/ACC packet";
            LatencyStatusText.Foreground = ResourceBrush("GraphiteBrush");
            LatencyToplineText.Foreground = ResourceBrush("GraphiteBrush");
            LatencyExplanationText.Text = "The estimate appears after the first ECG or ACC stream packet.";
        }
        else
        {
            LatencyStatusText.Text = $"Estimated feedback delay: {snapshot.FeedbackQuality} (~{FormatLatencyMs(delayMs)})";
            LatencyToplineText.Text = BuildLatencyTopline(ctx, snapshot, delayMs);
            LatencyStatusText.Foreground = ResourceBrush(LatencyBrushKey(snapshot.FeedbackQuality));
            LatencyToplineText.Foreground = ResourceBrush(LatencyBrushKey(snapshot.FeedbackQuality));
            LatencyExplanationText.Text = BuildLatencyExplanation(snapshot);
        }

        LatencyEcgText.Text = FormatSignalEstimate(snapshot.Ecg);
        LatencyAccText.Text = FormatSignalEstimate(snapshot.Acc);
        LatencyCadenceText.Text = FormatCadence(snapshot);
    }

    private void UpdateMtuText(DeviceContext ctx)
    {
        if (ctx.MtuResult is not { } mtu)
        {
            LatencyMtuText.Text = "pending";
            LatencyMtuText.Foreground = ResourceBrush("GraphiteBrush");
            return;
        }

        string mode = mtu.IsRequestControllable ? "controllable" : "Windows-managed";
        LatencyMtuText.Text = $"{mtu.EffectiveMtuOrPdu} B ({mode}; requested {mtu.RequestedMtu} B)";
        LatencyMtuText.Foreground = ResourceBrush(mtu.IsRequestControllable ? "TelemetryGreenBrush" : "SafetyOrangeBrush");
    }

    private void ResetLatencyPanel()
    {
        LatencyStatusText.Text = "Estimated feedback delay: waiting for stream";
        LatencyToplineText.Text = "Latency: waiting for stream";
        LatencyStatusText.Foreground = ResourceBrush("GraphiteBrush");
        LatencyToplineText.Foreground = ResourceBrush("GraphiteBrush");
        LatencyExplanationText.Text = "Connect and start ECG/ACC streaming to estimate packet delay.";
        LatencyMtuText.Text = "pending";
        LatencyMtuText.Foreground = ResourceBrush("GraphiteBrush");
        LatencyEcgText.Text = "waiting";
        LatencyAccText.Text = "waiting";
        LatencyCadenceText.Text = "Host receive cadence appears after multiple packets.";
        LatencyCadenceText.Foreground = ResourceBrush("GraphiteBrush");
    }

    private string BuildLatencyExplanation(PolarLatencySnapshot snapshot)
    {
        PolarLatencyEstimate? dominant = SelectDominantEstimate(snapshot);
        if (dominant is not { } estimate)
            return "The estimate is based on the latest PMD packet size and observed receive cadence.";

        string signal = estimate.SignalKind == PolarLatencySignalKind.Ecg ? "ECG" : "ACC";
        return $"This feedback is likely delayed by about {FormatLatencyMs(estimate.LastPacketSpanMs)} because the sensor sends {estimate.LastSampleCount} {signal} samples per packet.";
    }

    private static string BuildLatencyTopline(DeviceContext ctx, PolarLatencySnapshot snapshot, double delayMs)
    {
        string mtu = ctx.MtuResult is { } result
            ? $"PDU/MTU {result.EffectiveMtuOrPdu} B"
            : "PDU/MTU pending";

        PolarLatencyEstimate? dominant = SelectDominantEstimate(snapshot);
        string chunk = dominant is { } estimate
            ? $"{estimate.SignalKind.ToString().ToUpperInvariant()} chunk {estimate.LastSampleCount} samples/{estimate.LastPacketSizeBytes} B"
            : "chunk pending";

        return $"Latency: {snapshot.FeedbackQuality} ~{FormatLatencyMs(delayMs)} | {mtu} | {chunk}";
    }

    private static PolarLatencyEstimate? SelectDominantEstimate(PolarLatencySnapshot snapshot)
    {
        if (snapshot.Ecg is null)
            return snapshot.Acc;
        if (snapshot.Acc is null)
            return snapshot.Ecg;

        double ecgDelay = snapshot.Ecg.Value.MedianPacketSpanMs ?? snapshot.Ecg.Value.LastPacketSpanMs;
        double accDelay = snapshot.Acc.Value.MedianPacketSpanMs ?? snapshot.Acc.Value.LastPacketSpanMs;
        return ecgDelay >= accDelay ? snapshot.Ecg : snapshot.Acc;
    }

    private static string FormatSignalEstimate(PolarLatencyEstimate? estimate)
    {
        if (estimate is not { } value)
            return "waiting";

        string text = $"{value.LastSampleCount} samples, {value.LastPacketSizeBytes} B, ~{FormatLatencyMs(value.LastPacketSpanMs)}";
        if (value.ObservationCount > 1 && value.MedianPacketSpanMs is { } median)
            text += $", median ~{FormatLatencyMs(median)}";
        if (value.P95PacketSpanMs is { } p95 && value.ObservationCount >= 4)
            text += $", p95 ~{FormatLatencyMs(p95)}";
        return text;
    }

    private static string FormatCadence(PolarLatencySnapshot snapshot)
    {
        string ecgCadence = FormatPacketRate(snapshot.Ecg);
        string accCadence = FormatPacketRate(snapshot.Acc);

        if (ecgCadence.Length == 0 && accCadence.Length == 0)
            return "Host receive cadence appears after multiple packets.";

        return string.Join("   ", new[] { ecgCadence, accCadence }.Where(s => s.Length > 0));
    }

    private static string FormatPacketRate(PolarLatencyEstimate? estimate)
    {
        if (estimate?.PacketRateHz is not { } rate)
            return string.Empty;

        string signal = estimate.Value.SignalKind == PolarLatencySignalKind.Ecg ? "ECG" : "ACC";
        string p95 = estimate.Value.P95InterArrivalMs is { } p95Ms
            ? $", p95 interval {FormatLatencyMs(p95Ms)}"
            : string.Empty;
        return $"{signal} host cadence ~{rate:F1} Hz{p95}";
    }

    private static string FormatLatencyMs(double milliseconds)
    {
        string value = milliseconds >= 100.0
            ? milliseconds.ToString("F0", CultureInfo.InvariantCulture)
            : milliseconds.ToString("F1", CultureInfo.InvariantCulture);
        return $"{value} ms";
    }

    private static string LatencyBrushKey(PolarLatencyQuality quality) => quality switch
    {
        PolarLatencyQuality.Good => "TelemetryGreenBrush",
        PolarLatencyQuality.Limited => "SafetyOrangeBrush",
        PolarLatencyQuality.High => "SignalRedBrush",
        _ => "GraphiteBrush",
    };

    private void SeedPreviewLatencyPanel()
    {
        LatencyStatusText.Text = "Estimated feedback delay: High (~562 ms)";
        LatencyToplineText.Text = "Latency: High ~562 ms | PDU/MTU 232 B | ECG chunk 73 samples/229 B";
        LatencyStatusText.Foreground = ResourceBrush("SignalRedBrush");
        LatencyToplineText.Foreground = ResourceBrush("SignalRedBrush");
        LatencyExplanationText.Text = "This feedback is likely delayed by about 562 ms because the sensor sends 73 ECG samples per packet.";
        LatencyMtuText.Text = "232 B (Windows-managed; requested 70 B)";
        LatencyMtuText.Foreground = ResourceBrush("SafetyOrangeBrush");
        LatencyEcgText.Text = "73 samples, 229 B, ~562 ms";
        LatencyAccText.Text = "39 samples, 244 B, ~195 ms";
        LatencyCadenceText.Text = "ECG host cadence ~1.8 Hz   ACC host cadence ~5.1 Hz";
        LatencyCadenceText.Foreground = ResourceBrush("GraphiteBrush");
    }
}
