using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Enums;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Moine (Pugiliste 2, Moine 20). Barres de la config DelvUI : Chakra, jauge du Maître (chakras bestiaux + Nadi + éclair), Équilibre parfait.
// Non faites : « Postures » (désactivée chez toi) et « Piles de chakra bestial » (posée exactement sur la barre Chakra chez toi).
// Statut : Équilibre parfait = 110 (20 s, 3 piles).
internal sealed class MonkGauge : IJobGauge
{
    private static readonly Slot Chakra = new(0, -32, 254, 20), Masters = new(0, -54, 254, 20), Balance = new(0, -76, 254, 20);
    private static readonly DpsLayout L = new(Chakra, Masters, Balance);
    private static readonly uint ChakraCol = Style.Col(0.8f, 0.451f, 0f), PBCol = Style.Col(0.59f, 1f, 1f);
    private static readonly uint Opo = Style.Col(0.76f, 0.32f, 0.49f), Raptor = Style.Col(0.55f, 0.40f, 0.73f), Coeurl = Style.Col(0.20f, 0.43f, 0.35f);
    private static readonly uint Lunar = Style.Col(0.85f, 0.53f, 1f), Solar = Style.Col(1f, 1f, 0.79f);

    public uint[] Jobs => [2, 20];
    public string[] NativeAddons => ["JobHudMNK0", "JobHudMNK1"];
    public Vector2 Size => L.Size;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k)
    {
        int chakra, pb; float blitz; BeastChakra[] beast = new BeastChakra[3]; bool lunar, solar; float pbLeft;
        if (ctx.Preview)
        {
            chakra = Dps.Count(ctx, 5); blitz = 0; pbLeft = (1 - Dps.Saw(ctx, 8)) * 20; pb = pbLeft > 0 ? 3 - (int)(Dps.Saw(ctx, 8) * 3) : 0;
            var n = Dps.Count(ctx, 3, 1.5f);
            for (var i = 0; i < n; i++) beast[i] = (BeastChakra)(1 + i % 3);
            lunar = Dps.Saw(ctx, 6) > 0.3f; solar = Dps.Saw(ctx, 6) > 0.6f;
        }
        else
        {
            var g = ctx.Gauges.Get<MNKGauge>();
            chakra = g.Chakra; blitz = g.BlitzTimeRemaining / 1000f;
            beast = [g.BeastChakra1, g.BeastChakra2, g.BeastChakra3];
            lunar = g.Nadi.HasFlag(Nadi.Lunar); solar = g.Nadi.HasFlag(Nadi.Solar);
            (pbLeft, pb) = Dps.Buff(ctx, 110);
        }

        Dps.Chunks(dl, L.Rect(origin, k, Chakra), 5, chakra, ChakraCol, k: k);

        var m = L.Rect(origin, k, Masters);
        Dps.ChunksBy(dl, m, 5,
            i => i < 3 ? beast[i] != BeastChakra.None : i == 3 ? lunar : solar,
            i => i < 3 ? beast[i] switch { BeastChakra.OpoOpo => Opo, BeastChakra.Raptor => Raptor, _ => Coeurl } : i == 3 ? Lunar : Solar, k: k);
        if (blitz > 0.05f) Style.TextIn(dl, Dps.Fs(m.max.Y - m.min.Y), m.min, m.max, 0.5f, 0xFFFFFFFF, Dps.Sec(blitz));

        var p = L.Rect(origin, k, Balance);
        Dps.Timer(dl, p, pbLeft, 20, PBCol);
        if (pb > 0) Style.TextIn(dl, Dps.Fs(p.max.Y - p.min.Y), p.min, p.max, 0, 0xFFFFFFFF, pb.ToString());
    }
}
