using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Enums;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Pictomancien (42). Barres : Palette (jauge 0-100), Arme / Paysage (motifs prêts), Peinture (5), Toile de créature (Pom, Ailes, Griffe, Crocs,
// puis portrait Moogle / Madeen), Hammer Time (3) ou Hyperphantasia (5) à la même place.
// Statuts : Subtractive Palette 3674, Monochrome Tones 3691 (peinture noire), Hammer Time 3680 (3 piles), Hyperphantasia 3688 (5 piles).
internal sealed class PictomancerGauge : IJobGauge
{
    private static readonly Slot Palette = new(0, -10, 152, 18), Weapon = new(-102.5f, -10, 49, 18), Landscape = new(102.5f, -10, 49, 18),
        Paint = new(0, -26, 254, 10), Creature = new(0, -38, 254, 10), Hammer = new(0, -50, 254, 10);
    private static readonly DpsLayout L = new(Palette, Weapon, Landscape, Paint, Creature, Hammer);
    private static readonly uint PaletteCol = Style.Col(0.78f, 0.78f, 0.62f), SubCol = Style.Col(0.69f, 0.42f, 0.68f), WhitePaint = Style.Col(0f, 1f, 1f), BlackPaint = Style.Col(0.86f, 0.34f, 0.86f),
        WeaponCol = Style.Col(0.77f, 0.38f, 0.42f), LandCol = Style.Col(0.53f, 0.56f, 0.90f), HammerCol = Style.Col(1f, 1f, 1f),
        Pom = Style.Col(0.90f, 0.58f, 0.47f), Wings = Style.Col(0.83f, 0.55f, 0.89f), Claw = Style.Col(0.63f, 0.41f, 0.33f), Fangs = Style.Col(0.50f, 0.75f, 0.74f),
        Moogle = Style.Col(0.65f, 0.27f, 0.78f), Madeen = Style.Col(0.58f, 0.81f, 0.49f);

    public uint[] Jobs => [42];
    public string[] NativeAddons => ["JobHudRPM0", "JobHudRPM1"];
    public Vector2 Size => L.Size;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k)
    {
        int pal, paint, hammer, hyper; bool sub, mono, weapon, land, moogle, madeen; bool[] creature = new bool[4];
        if (ctx.Preview)
        {
            pal = Dps.Count(ctx, 100, 0.05f); paint = Dps.Count(ctx, 5); sub = Dps.Saw(ctx, 10) > 0.5f; mono = Dps.Saw(ctx, 14) > 0.6f;
            weapon = Dps.Saw(ctx, 6) > 0.3f; land = Dps.Saw(ctx, 6, 2) > 0.5f;
            var n = Dps.Count(ctx, 4, 1.4f); for (var i = 0; i < n; i++) creature[i] = true;
            moogle = Dps.Saw(ctx, 12) > 0.8f; madeen = false;
            hammer = Dps.Saw(ctx, 8) < 0.5f ? Dps.Count(ctx, 3) : 0; hyper = hammer == 0 ? Dps.Count(ctx, 5, 0.8f) : 0;
        }
        else
        {
            var g = ctx.Gauges.Get<PCTGauge>();
            pal = g.PalleteGauge; paint = g.Paint; weapon = g.WeaponMotifDrawn; land = g.LandscapeMotifDrawn;
            moogle = g.MooglePortraitReady; madeen = g.MadeenPortraitReady;
            creature = [g.CreatureFlags.HasFlag(CreatureFlags.Pom), g.CreatureFlags.HasFlag(CreatureFlags.Wings), g.CreatureFlags.HasFlag(CreatureFlags.Claw), g.CanvasFlags.HasFlag(CanvasFlags.Maw)];
            sub = Dps.Buff(ctx, 3674).left > 0; mono = Dps.Buff(ctx, 3691).left > 0;
            hammer = Dps.Buff(ctx, 3680).stacks; hyper = Dps.Buff(ctx, 3688).stacks;
        }

        var p = L.Rect(origin, k, Palette);
        Dps.Fill(dl, p, pal / 100f, sub ? SubCol : PaletteCol, pal.ToString());
        var w = L.Rect(origin, k, Weapon); Style.Chunk(dl, w.min, w.max, weapon, WeaponCol);
        var l = L.Rect(origin, k, Landscape); Style.Chunk(dl, l.min, l.max, land, LandCol);

        Dps.Chunks(dl, L.Rect(origin, k, Paint), 5, paint, mono ? BlackPaint : WhitePaint, k: k);

        uint[] cc = [Pom, Wings, Claw, Fangs];
        Dps.ChunksBy(dl, L.Rect(origin, k, Creature), 4, i => moogle || madeen || creature[i], i => moogle ? Moogle : madeen ? Madeen : cc[i], k: k);

        if (hyper > 0) Dps.Chunks(dl, L.Rect(origin, k, Hammer), 5, hyper, HammerCol, k: k);
        else Dps.Chunks(dl, L.Rect(origin, k, Hammer), 3, hammer, HammerCol, k: k);
    }
}
