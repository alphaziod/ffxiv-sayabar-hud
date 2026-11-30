using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Mage noir (Occultiste 7, Mage noir 25). Barres : PM (couleur feu / glace), Piles de feu astral / glace ombrale, Cœurs ombraux, Paradoxe,
// Enochian (durée), Polyglotte (ou Âme astrale quand elle est active, même place chez toi), Triplecast, DoT Foudre.
// Statuts : Triplecast 1211 (3 piles) ; Thunder 161/162/163 (Foudre I-III), 1210 (Foudre IV), 3871/3872 (Haute-foudre I/II) ; DoT 30 s.
internal sealed class BlackMageGauge : IJobGauge
{
    private static readonly Slot Mana = new(0, -10, 254, 18), Stacks = new(-67, -27, 120, 10), Hearts = new(67, -27, 120, 10), Paradox = new(0, -27, 10, 10),
        Enochian = new(-16, -41, 222, 14), Poly = new(112, -41, 30, 14), Triple = new(0, -55, 254, 10), Thunder = new(64, -69, 126, 14);
    private static readonly DpsLayout L = new(Mana, Stacks, Hearts, Paradox, Enochian, Poly, Triple, Thunder);
    private static readonly uint IceCol = Style.Col(0.27f, 0.45f, 0.79f), FireCol = Style.Col(0.80f, 0.16f, 0.16f), ManaCol = Style.Col(0.92f, 0.37f, 0.61f),
        HeartCol = Style.Col(0.49f, 0.76f, 0.80f), ParadoxCol = Style.Col(0.48f, 0.26f, 0.69f), SoulCol = Style.Col(0.86f, 0.71f, 0.71f), SoulFull = Style.Col(1f, 0.78f, 0.63f),
        TripleCol = Style.Col(1f, 1f, 1f), ThunderCol = Style.Col(0.26f, 0.73f, 1f);

    public uint[] Jobs => [7, 25];
    public string[] NativeAddons => ["JobHudBLM0", "JobHudBLM1"];
    public Vector2 Size => L.Size;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k)
    {
        uint mp, maxMp; int fire, ice, hearts, poly, soul, triple; bool paradox, enochian; float enoTime, thunder;
        if (ctx.Preview)
        {
            var ph = Dps.Saw(ctx, 12);
            maxMp = 10000; mp = (uint)(maxMp * (ph < 0.5f ? 1 - ph * 1.8f : (ph - 0.5f) * 2));
            fire = ph < 0.5f ? 3 : 0; ice = ph < 0.5f ? 0 : 3; hearts = ph < 0.5f ? 0 : Dps.Count(ctx, 3); paradox = Dps.Saw(ctx, 5) > 0.5f;
            enochian = true; enoTime = (1 - Dps.Saw(ctx, 15)) * 15; poly = Dps.Count(ctx, 3); soul = ph < 0.5f ? Dps.Count(ctx, 6) : 0;
            triple = Dps.Count(ctx, 3, 1.3f); thunder = (1 - Dps.Saw(ctx, 30, 5)) * 30;
        }
        else
        {
            var g = ctx.Gauges.Get<BLMGauge>();
            var me = Dps.Me(ctx);
            mp = me?.CurrentMp ?? 0; maxMp = Math.Max(1, me?.MaxMp ?? 10000);
            fire = g.AstralFireStacks; ice = g.UmbralIceStacks; hearts = g.UmbralHearts; paradox = g.IsParadoxActive;
            enochian = g.IsEnochianActive; enoTime = g.EnochianTimer / 1000f; poly = g.PolyglotStacks; soul = g.AstralSoulStacks;
            triple = Dps.Buff(ctx, 1211).stacks; thunder = Dps.Debuff(ctx, 163, 3871, 1210, 3872, 162, 161).left;
        }
        var elem = fire > 0 ? FireCol : ice > 0 ? IceCol : ManaCol;

        Dps.Fill(dl, L.Rect(origin, k, Mana), (float)mp / maxMp, elem, mp.ToString(), 0f);
        Dps.Chunks(dl, L.Rect(origin, k, Stacks), 3, fire > 0 ? fire : ice, fire > 0 ? FireCol : IceCol, k: k);
        Dps.Chunks(dl, L.Rect(origin, k, Hearts), 3, hearts, HeartCol, k: k);
        Style.Chunk(dl, L.Rect(origin, k, Paradox).min, L.Rect(origin, k, Paradox).max, paradox, fire > 0 ? FireCol : ice > 0 ? IceCol : ParadoxCol);

        var e = L.Rect(origin, k, Enochian);
        Dps.Fill(dl, e, enochian ? Math.Clamp(enoTime / 15f, 0, 1) : 0, ManaCol, enochian && enoTime > 0.05f ? Dps.Sec(enoTime) : null);

        var p = L.Rect(origin, k, Poly);
        if (soul > 0)
        {
            Style.Chunk(dl, p.min, p.max, true, soul >= 6 ? SoulFull : SoulCol);
            Style.TextIn(dl, Dps.Fs(p.max.Y - p.min.Y), p.min, p.max, 0.5f, 0xFFFFFFFF, soul.ToString(), 0);
        }
        else
        {
            Style.Chunk(dl, p.min, p.max, poly > 0, ManaCol);
            Style.TextIn(dl, Dps.Fs(p.max.Y - p.min.Y), p.min, p.max, 0.5f, 0xFFFFFFFF, poly.ToString(), 0);
        }

        Dps.Chunks(dl, L.Rect(origin, k, Triple), 3, triple, TripleCol, k: k);
        Dps.Timer(dl, L.Rect(origin, k, Thunder), thunder, 30, ThunderCol);
    }
}
