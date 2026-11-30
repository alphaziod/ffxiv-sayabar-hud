using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Chevalier noir : Côté obscur, mana en 3 cases de 3000, Sang (2 cases de 50), Arme de sang, Délire, Ombre vivante.
// Géométrie et couleurs : Tank/Dark Knight.json (jauge de ressource principale désactivée chez elle, d'où la barre de mana ici).
// Statuts : Blood Weapon 742 (3 piles) ; Delirium 1972 / 3836 (3 piles). Côté obscur et Ombre vivante : minuteurs de la jauge ;
// Dark Arts : indicateur de la jauge (toutes les cases de mana passent au rouge).
internal sealed class DarkKnightGauge : IJobGauge
{
    public uint[] Jobs => [32];
    // JobHudDRK0 = « DRK - Blood Gauge », JobHudDRK1 = « DRK - Darkside Gauge » (FFXIVClientStructs.xml).
    public string[] NativeAddons => ["JobHudDRK0", "JobHudDRK1"];
    public Vector2 Size => new(254, 78);

    private const float L = -127, T = -78;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 o, float k)
    {
        int blood, bw, del; uint mp; float dark, shadow; bool arts;
        if (ctx.Preview)
        {
            var t = ctx.Time;
            blood = (int)(100 * HT.Tri(t, 15)); bw = (int)(t / 2) % 4; del = (int)(t / 2 + 1) % 4;
            mp = (uint)(10000 * HT.Tri(t, 18)); dark = 60 * (1 - HT.Saw(t, 45)); shadow = HT.Tri(t, 30) > 0.6f ? 24 * (1 - HT.Saw(t, 6)) : 0;
            arts = HT.Tri(t, 10) > 0.8f;
        }
        else
        {
            var g = ctx.Gauges.Get<DRKGauge>();
            var me = HT.Me(ctx);
            blood = g.Blood; dark = g.DarksideTimeRemaining / 1000f; shadow = g.ShadowTimeRemaining / 1000f; arts = g.HasDarkArts;
            mp = me?.CurrentMp ?? 0;
            bw = HT.Status(ctx, me, [742]).stacks;
            del = HT.Status(ctx, me, [1972, 3836]).stacks;
        }

        var (a, b) = HT.Box(o, k, L, T, 0, -73, 254, 10);
        HT.Timer(dl, a, b, dark, 60, Style.Col(0.82f, 0.149f, 0.358f), k);

        var mana = arts ? Style.Col(0.824f, 0.129f, 0.129f) : Style.Col(0f, 0.635f, 0.988f);
        (a, b) = HT.Box(o, k, L, T, 0, -61, 254, 10);
        HT.Chunks(dl, a, b, 3, (int)Math.Min(3, mp / 3000), mana, k, mp >= 9000 ? 0 : (mp % 3000) / 3000f, mana);

        var red = Style.Col(0.847f, 0f, 0.286f);
        (a, b) = HT.Box(o, k, L, T, 0, -49, 254, 10);
        HT.Chunks(dl, a, b, 2, blood / 50, red, k, (blood % 50) / 50f, red);

        (a, b) = HT.Box(o, k, L, T, -64, -32, 126, 20);
        HT.Chunks(dl, a, b, 3, bw, Style.Col(0.627f, 0f, 0f), k);
        (a, b) = HT.Box(o, k, L, T, 64, -32, 126, 20);
        HT.Chunks(dl, a, b, 3, del, Style.Col(1f, 1f, 1f), k);

        (a, b) = HT.Box(o, k, L, T, 0, -10, 254, 20);
        HT.Timer(dl, a, b, shadow, 24, Style.Col(1f, 0.412f, 0.804f), k);
    }
}
