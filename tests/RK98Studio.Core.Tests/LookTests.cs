using RK98Studio.Core.Layout;

namespace RK98Studio.Core.Tests;

public class LookTests
{
    [Fact]
    public void Jede_Taste_hat_genau_ein_Aussehen() =>
        Assert.Equal(R98ProLayout.Keys.Select(k => k.Index).Order(), R98ProLook.Keys.Select(k => k.Index).Order());

    [Fact]
    public void Tasten_ueberlappen_nicht_und_bleiben_im_Gehaeuse()
    {
        // ISO-Enter besteht aus zwei Rechtecken
        var r = R98ProLook.Keys.SelectMany(k => k.Notch > 0
            ? new[] { (k.Index, k.X, k.Y, k.W, H: k.H / 2), (k.Index, X: k.X + k.Notch, Y: k.Y + k.H / 2, W: k.W - k.Notch, H: k.H / 2) }
            : [(k.Index, k.X, k.Y, k.W, k.H)]).ToList();
        const double e = 1e-6;
        foreach (var a in r)
        {
            Assert.True(a.X >= 0 && a.Y >= 0 && a.X + a.W <= R98ProLook.Width + e && a.Y + a.H <= R98ProLook.Height + e, $"{a.Index}");
            foreach (var b in r.Where(b => b.Index != a.Index))
                Assert.False(a.X + a.W > b.X + e && b.X + b.W > a.X + e && a.Y + a.H > b.Y + e && b.Y + b.H > a.Y + e, $"{a.Index} / {b.Index}");
        }
    }

    [Fact]
    public void Reihenfolge_links_nach_rechts_passt_zum_Layout()
    {
        // vertauschte Indizes wuerden Klicks und Farben auf die falsche Taste legen
        foreach (var row in R98ProLayout.Keys.GroupBy(k => k.Row))
            Assert.Equal(row.OrderBy(k => k.X).Select(k => k.Index), row.OrderBy(k => R98ProLook.Get(k.Index)!.X).Select(k => k.Index));
    }
}
