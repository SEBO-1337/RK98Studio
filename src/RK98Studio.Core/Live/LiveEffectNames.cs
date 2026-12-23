namespace RK98Studio.Core.Live;

/// <summary>
/// Live-Effekte werden in den App-Einstellungen unter ihrem Anzeigenamen gespeichert.
/// Bis Version 0.1.0 waren diese Namen deutsch; hier werden sie auf die englischen abgebildet.
/// </summary>
public static class LiveEffectNames
{
    private static readonly Dictionary<string, string> Old = new()
    {
        ["Feuer"] = "Fire",
        ["Regenbogenwelle"] = "Rainbow wave",
        ["Tipp-Reaktion"] = "Typing ripples",
        ["Musik"] = "Music",
        ["CPU-Last"] = "CPU load",
    };

    /// <summary>Alter Name → heutiger Name; alles andere bleibt unveraendert.</summary>
    public static string Upgrade(string name) => Old.GetValueOrDefault(name, name);
}
