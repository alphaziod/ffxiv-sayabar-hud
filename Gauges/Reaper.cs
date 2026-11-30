using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Faucheur (39). Barres : Death's Design (DoT/marque sur la cible), Âme, Linceul, Jauge de mort (Lemure / Vide + temps d'Enshroud).
// Statut : Death's Design 2586 (30 s en 7.x, barre sur 60 s pour ne pas déborder).
internal sealed class ReaperGauge : IJobGauge
{
    private static readonly Slot Design = new(0, -10, 254, 20), Soul = new(0, -32, 254, 20), Shroud = new(0, -54, 254, 20), Death = new(0, -76, 254, 20);
    private static readonly DpsLayout L = new(Design, Soul, Shroud, Death);
    private static readonly uint DesignCol = Style.Col(0.57f, 0f, 0.10f), SoulCol = Style.Col(1f, 0.08f, 0.37f), ShroudCol = Style.Col(0f, 0.69f, 0.77f),
        Lemure = Style.Col(0f, 0.69f, 0.77f), Void = Style.Col(0.59f, 0.35f, 0.56f);

    public uint[] Jobs => [39];
    public string[] NativeAddons => ["JobHudRRP0", "JobHudRRP1"];
    public Vector2 Size => L.Size;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k)
    {
        float design, enshroud; int soul, shroud, lemure, voids;
        if (ctx.Preview)
        {
            design = (1 - Dps.Saw(ctx, 30)) * 30; soul = Dps.Count(ctx, 100, 0.05f); shroud = Dps.Count(ctx, 100, 0.07f, 3);
            var ph = Dps.Saw(ctx, 12);
            enshroud = ph > 0.5f ? (1 - (ph - 0.5f) * 2) * 30 : 0;
            lemure = enshroud > 0 ? 5 - (int)((ph - 0.5f) * 2 * 5) : 0; voids = enshroud > 0 ? 5 - lemure : 0;
        }
        else
        {
            var g = ctx.Gauges.Get<RPRGauge>();
            design = Dps.Debuff(ctx, 2586).left; soul = g.Soul; shroud = g.Shroud;
            enshroud = g.EnshroudedTimeRemaining / 1000f; lemure = g.LemureShroud; voids = g.VoidShroud;
        }
        Dps.Fill(dl, L.Rect(origin, k, Design), Math.Clamp(design / 30f, 0, 1), DesignCol, design > 0.05f ? Dps.Sec(design) : null);
        Dps.Fill(dl, L.Rect(origin, k, Soul), soul / 100f, SoulCol, soul.ToString());
        Dps.Fill(dl, L.Rect(origin, k, Shroud), shroud / 100f, ShroudCol, shroud.ToString());

        var d = L.Rect(origin, k, Death);
        Dps.ChunksBy(dl, d, 5, i => i < lemure + voids, i => i < lemure ? Lemure : Void, k: k);
        if (enshroud > 0.05f) Style.TextIn(dl, Dps.Fs(d.max.Y - d.min.Y), d.min, d.max, 0.5f, 0xFFFFFFFF, Dps.Sec(enshroud));
    }
}
