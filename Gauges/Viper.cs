using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Enums;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Vipère (41). Barres : Vipersight (progression du combo Dreadwinder / Pit of Dread + position à faire), Bobine, Offrandes du serpent
// (+ temps de Réveil), Tribut anguin.
// Statut : Reawakened 3670 (30 s). Les couleurs de position (flanc vert / arrière rouge) sont déduites de DreadCombo : à vérifier en jeu.
internal sealed class ViperGauge : IJobGauge
{
    private static readonly Slot Sight = new(0, -10, 254, 10), Coil = new(0, -34, 254, 10), Offer = new(0, -46, 254, 10), Tribute = new(0, -58, 254, 10);
    private static readonly DpsLayout L = new(Sight, Coil, Offer, Tribute);
    private static readonly uint StartCol = Style.Col(0.90f, 0.13f, 0.13f), FlankCol = Style.Col(0.18f, 0.89f, 0.16f), HindCol = Style.Col(0.90f, 0.13f, 0.13f),
        AoeCol = Style.Col(0.27f, 0.45f, 0.79f), CoilCol = Style.Col(0.80f, 0.16f, 0.16f), OfferCol = Style.Col(0.27f, 0.45f, 0.79f);

    public uint[] Jobs => [41];
    public string[] NativeAddons => ["JobHudRDB0", "JobHudRDB1"];
    public Vector2 Size => L.Size;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k)
    {
        DreadCombo combo; int coil, offer, tribute; float awake;
        if (ctx.Preview)
        {
            combo = (DreadCombo)Dps.Count(ctx, 6, 1.3f); coil = Dps.Count(ctx, 3); offer = Dps.Count(ctx, 100, 0.05f); tribute = Dps.Count(ctx, 5, 1.3f);
            awake = Dps.Saw(ctx, 10) > 0.5f ? (1 - (Dps.Saw(ctx, 10) - 0.5f) * 2) * 30 : 0;
        }
        else
        {
            var g = ctx.Gauges.Get<VPRGauge>();
            combo = g.DreadCombo; coil = g.RattlingCoilStacks; offer = g.SerpentOffering; tribute = g.AnguineTribute;
            awake = Dps.Buff(ctx, 3670).left;
        }

        // case 1 : combo commencé ; case 2 : prochaine étape (flanc / arrière / zone)
        var c = (int)combo;
        var started = c != 0;
        var second = c is 2 or 3 or 5 or 6;
        var endCol = c is 5 or 6 ? AoeCol : c == 3 ? FlankCol : HindCol;
        Dps.ChunksBy(dl, L.Rect(origin, k, Sight), 2, i => i == 0 ? started : second, i => i == 0 ? (c >= 4 ? AoeCol : StartCol) : endCol, k: k);
        Dps.Chunks(dl, L.Rect(origin, k, Coil), 3, coil, CoilCol, k: k);

        var o = L.Rect(origin, k, Offer);
        if (awake > 0.05f) Dps.Timer(dl, o, awake, 30, OfferCol);
        else Dps.Fill(dl, o, offer / 100f, OfferCol);
        Dps.Chunks(dl, L.Rect(origin, k, Tribute), 5, tribute, OfferCol, k: k);
    }
}
