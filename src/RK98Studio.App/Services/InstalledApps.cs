using System.IO;
using RK98Studio.Core.Menu;

namespace RK98Studio.App.Services;

/// <summary>Ein Programm aus dem Startmenue („Alle Apps“), auch Store-Apps.</summary>
public sealed record InstalledApp(string Name, string Target);

/// <summary>Liest die Liste „Alle Apps“ des Startmenues ueber den Shell-Ordner shell:AppsFolder.</summary>
public static class InstalledApps
{
    /// <summary>Dateiarten im Startmenue, die keine Programme sind (Handbuecher, Herstellerseiten …).</summary>
    private static readonly string[] SkipExtensions = [".chm", ".txt", ".pdf", ".htm", ".html", ".url", ".rtf", ".hlp", ".ini", ".log"];

    private static readonly string[] SkipWords = ["uninstall", "deinstall", "readme", "liesmich"];

    private static Task<List<InstalledApp>>? _cached;

    public static Task<List<InstalledApp>> LoadAsync() => _cached ??= ShellIcons.RunAsync(Read);

    private static List<InstalledApp> Read()
    {
        var shellType = Type.GetTypeFromProgID("Shell.Application") ?? throw new InvalidOperationException("Shell nicht verfügbar.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic folder = shell.NameSpace("shell:AppsFolder");
        dynamic items = folder.Items();
        var list = new List<InstalledApp>();
        int count = items.Count;
        for (var i = 0; i < count; i++)
        {
            dynamic item = items.Item(i);
            string name = item.Name;
            string path = item.Path;
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path)) continue;
            if (SkipWords.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase))) continue;
            if (SkipExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)) continue;
            // Links auf Herstellerseiten und Handbuecher
            if (MenuItemConfig.IsWebAddress(path)) continue;
            list.Add(new InstalledApp(name.Trim(), MenuItemConfig.AppsFolderPrefix + path));
        }
        return list
            .DistinctBy(a => a.Target, StringComparer.OrdinalIgnoreCase)
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}
