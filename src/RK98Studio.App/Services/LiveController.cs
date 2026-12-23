using RK98Studio.Core.Layout;
using RK98Studio.Core.Live;
using RK98Studio.Core.Model;
using RK98Studio.Core.Protocol;

namespace RK98Studio.App.Services;

/// <summary>
/// Verwaltet die Live-Effekte der App: Parameter aus den Einstellungen, Start/Stopp,
/// Tastendruecke fuer die Tipp-Reaktion und die Vorschau des Farb-Editors.
/// </summary>
public sealed class LiveController
{
    private readonly KeyboardService _kb;
    private readonly AppSettings _s;
    private readonly KeyboardHook _hook;
    private ILiveEffect? _beforePreview;

    public FireEffect Fire { get; } = new();
    public RainbowWaveEffect Wave { get; } = new();
    public ReactiveEffect Reactive { get; } = new();
    public AudioSpectrumEffect Audio { get; } = new();
    public CpuLoadEffect Cpu { get; } = new();
    public StaticFrameEffect Preview { get; } = new();

    public IReadOnlyList<ILiveEffect> Effects => [Fire, Wave, Reactive, Audio, Cpu];

    public LiveController(KeyboardService kb, AppSettings settings, KeyboardHook hook)
    {
        _kb = kb;
        _s = settings;
        _hook = hook;
        _hook.KeyEvent += OnHookKey;
        ApplySettings();
    }

    public ILiveEffect? Current => _kb.Live.Current;
    public bool IsPreviewing => ReferenceEquals(_kb.Live.Current, Preview);

    public event Action? Changed;

    public ILiveEffect? Find(string? name) => Effects.FirstOrDefault(e => e.Name == name);

    public void ApplySettings()
    {
        Fire.Intensity = _s.FireIntensity;
        Fire.Speed = _s.FireSpeed;
        Fire.Palette = Enum.TryParse<FirePalette>(_s.FirePalette, out var p) ? p : FirePalette.Fire;
        Wave.Speed = _s.WaveSpeed;
        Wave.Spread = _s.WaveSpread;
        Wave.Reverse = _s.WaveReverse;
        Wave.Diagonal = _s.WaveDiagonal;
        Reactive.Rainbow = _s.ReactiveRainbow;
        if (Rgb.TryParseHex(_s.ReactiveColor, out var c)) Reactive.Color = c;
        if (Rgb.TryParseHex(_s.ReactiveBackground, out var bg)) Reactive.Background = bg;
        Reactive.Lifetime = _s.ReactiveLifetime;
        Audio.Sensitivity = _s.AudioSensitivity;
        Audio.Colors = _s.AudioRainbow ? SpectrumColors.Rainbow : SpectrumColors.Level;
        _kb.Live.Brightness = _s.LiveBrightness;
    }

    public void Start(ILiveEffect effect)
    {
        _beforePreview = null;
        _kb.Live.Start(effect);
        UpdateHook();
        _s.LastLiveEffect = effect.Name;
        _s.Save();
        Changed?.Invoke();
    }

    public void Stop()
    {
        _beforePreview = null;
        _kb.Live.Stop();
        UpdateHook();
        Changed?.Invoke();
    }

    /// <summary>Vorschau fuer den Farb-Editor: uebernimmt die Live-Bilder, merkt sich den laufenden Effekt.</summary>
    public void ShowPreview(IReadOnlyList<Rgb> colors)
    {
        Preview.SetColors(colors);
        if (IsPreviewing) return;
        _beforePreview = _kb.Live.Current;
        _kb.Live.Start(Preview);
        UpdateHook();
        Changed?.Invoke();
    }

    public void EndPreview()
    {
        if (!IsPreviewing) return;
        var back = _beforePreview;
        _beforePreview = null;
        if (back != null) _kb.Live.Start(back);
        else _kb.Live.Stop();
        UpdateHook();
        Changed?.Invoke();
    }

    private void UpdateHook()
    {
        if (_kb.Live.Current is IKeyReactiveEffect) _hook.Acquire(this);
        else _hook.Release(this);
    }

    private void OnHookKey(HookKeyEvent e)
    {
        if (!e.Down || _kb.Live.Current is not IKeyReactiveEffect) return;
        var idx = R98ProLayout.IndexFromScanCode(e.ScanCode, e.Extended);
        if (idx != null) _kb.Live.OnKeyDown(idx.Value);
    }
}
