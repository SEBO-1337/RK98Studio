using NAudio.Dsp;
using NAudio.Wave;
using RK98Studio.Core.Layout;
using RK98Studio.Core.Model;

namespace RK98Studio.Core.Live;

/// <summary>
/// Musik-Visualizer: nimmt per WASAPI-Loopback auf, was der PC gerade abspielt, und zeigt ein Spektrum.
/// Jede LED-Spalte ist ein Frequenzband (links tief, rechts hoch), die Hoehe waechst von unten nach oben.
/// </summary>
public sealed class AudioSpectrumEffect : ILiveEffect
{
    private const int FftSize = 2048;
    private const int FftExponent = 11;
    private const int Bands = 19; // belegte LED-Spalten 0..18

    private readonly object _lock = new();
    private readonly float[] _ring = new float[FftSize];
    private int _ringPos;
    private int _sampleRate = 48000;
    private readonly double[] _levels = new double[Bands];
    private readonly double[] _peaks = new double[Bands];
    private double _agc = 0.02;
    private WasapiLoopbackCapture? _capture;

    public string Name => "Musik";
    /// <summary>Verstaerkung 0.2..3.</summary>
    public double Sensitivity { get; set; } = 1.0;
    public SpectrumColors Colors { get; set; } = SpectrumColors.Level;
    public string? Error { get; private set; }

    public void Start()
    {
        try
        {
            _capture = new WasapiLoopbackCapture();
            _sampleRate = _capture.WaveFormat.SampleRate;
            _capture.DataAvailable += OnData;
            _capture.StartRecording();
            Error = null;
        }
        catch (Exception ex)
        {
            Error = "Audio-Aufnahme nicht möglich: " + ex.Message;
            _capture = null;
        }
    }

    public void Stop()
    {
        try
        {
            _capture?.StopRecording();
            _capture?.Dispose();
        }
        catch
        {
            // beim Beenden egal
        }
        _capture = null;
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        var fmt = _capture?.WaveFormat;
        if (fmt == null || fmt.Encoding != WaveFormatEncoding.IeeeFloat && fmt.Encoding != WaveFormatEncoding.Extensible) return;
        if (fmt.BitsPerSample != 32) return;
        var ch = fmt.Channels;
        var frames = e.BytesRecorded / 4 / ch;
        lock (_lock)
        {
            for (var f = 0; f < frames; f++)
            {
                float sum = 0;
                for (var c = 0; c < ch; c++) sum += BitConverter.ToSingle(e.Buffer, (f * ch + c) * 4);
                _ring[_ringPos] = sum / ch;
                _ringPos = (_ringPos + 1) % FftSize;
            }
        }
    }

    public void Render(double t, double dt, Rgb[] leds)
    {
        var bins = new Complex[FftSize];
        lock (_lock)
        {
            for (var i = 0; i < FftSize; i++)
            {
                var s = _ring[(_ringPos + i) % FftSize];
                bins[i].X = (float)(s * FastFourierTransform.HannWindow(i, FftSize));
                bins[i].Y = 0;
            }
        }
        FastFourierTransform.FFT(true, FftExponent, bins);

        // Baender logarithmisch von 40 Hz bis 16 kHz
        var maxLevel = 0.0;
        var raw = new double[Bands];
        for (var b = 0; b < Bands; b++)
        {
            var f0 = 40 * Math.Pow(16000.0 / 40, (double)b / Bands);
            var f1 = 40 * Math.Pow(16000.0 / 40, (double)(b + 1) / Bands);
            int i0 = Math.Max(1, (int)(f0 * FftSize / _sampleRate)), i1 = Math.Max(i0 + 1, (int)(f1 * FftSize / _sampleRate));
            double sum = 0;
            for (var i = i0; i < i1 && i < FftSize / 2; i++) sum += Math.Sqrt(bins[i].X * bins[i].X + bins[i].Y * bins[i].Y);
            raw[b] = sum / (i1 - i0) * (1 + b * 0.15); // Hoehen leicht anheben
            maxLevel = Math.Max(maxLevel, raw[b]);
        }

        // automatische Aussteuerung, damit leise und laute Musik beide gut aussehen
        _agc = Math.Max(0.0005, maxLevel > _agc ? _agc + (maxLevel - _agc) * 0.3 : _agc * (1 - dt * 0.25));
        for (var b = 0; b < Bands; b++)
        {
            var v = Math.Clamp(raw[b] / _agc * Sensitivity * 0.9, 0, 1);
            _levels[b] = v > _levels[b] ? v : Math.Max(v, _levels[b] - dt * 2.2);
            _peaks[b] = Math.Max(_levels[b], _peaks[b] - dt * 0.6);
        }

        foreach (var k in Geo.Keys)
        {
            var band = Math.Clamp(k.Column, 0, Bands - 1);
            var height = (Geo.Rows - k.Row) / (double)Geo.Rows; // unterste Reihe ~0.17, oberste 1.0
            var level = _levels[band];
            var lit = Math.Clamp((level - (height - 1.0 / Geo.Rows)) * Geo.Rows, 0, 1);
            var peakRow = Math.Abs(_peaks[band] - height) < 0.5 / Geo.Rows;
            var color = Colors == SpectrumColors.Rainbow
                ? Rgb.FromHsv(band * 300.0 / Bands + t * 20, 1, 1)
                : height < 0.5 ? new Rgb(0, 255, 70) : height < 0.84 ? new Rgb(255, 190, 0) : new Rgb(255, 20, 0);
            var c = color.Scale(lit);
            if (peakRow && _peaks[band] > 0.05) c = Rgb.Add(c, new Rgb(90, 90, 90));
            leds[k.Index] = Rgb.Add(c, new Rgb(0, 0, 3)); // Grundlicht, damit das Bild nie ganz schwarz ist
        }
    }
}

public enum SpectrumColors { Level, Rainbow }
