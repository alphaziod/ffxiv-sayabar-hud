using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Guerrier (et Maraudeur) : Tempête déchaînante, jauge de Bête (2 cases de 50), piles de Déchaînement.
// Géométrie et couleurs : Tank/Warrior.json (jauge de ressource principale désactivée chez elle).
// Statuts : Surging Tempest 2677 (60 s max) ; Inner Release 1177 / Berserk 86 (3 piles) ;
// Nascent Chaos 1897 (change la couleur de la jauge) ; Primal Rend Ready 2624 / Primal Ruination Ready 3834 (cadre lumineux).
internal sealed class WarriorGauge : IJobGauge
{
    public uint[] Jobs => [3, 21];
    // JobHudWAR0 = « WAR - Beast Gauge » (FFXIVClientStructs.xml) ; seul addon JobHudWAR*.
    public string[] NativeAddons => ["JobHudWAR0"];
    public Vector2 Size => new(254, 64);

    private const float L = -127, T = -64;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 o, float k)
    {
        int beast, ir; float tempest; bool chaos, rend;
        if (ctx.Preview)
        {
            var t = ctx.Time;
            beast = (int)(100 * HT.Tri(t, 14)); ir = (int)(t / 2) % 4; tempest = 60 * (1 - HT.Saw(t, 40));
            chaos = HT.Tri(t, 12) > 0.75f; rend = ir == 0 && HT.Tri(t, 8) > 0.5f;
        }
        else
        {
            var g = ctx.Gauges.Get<WARGauge>();
            var me = HT.Me(ctx);
            beast = g.BeastGauge;
            tempest = HT.Status(ctx, me, [2677]).left;
            ir = HT.Status(ctx, me, [1177, 86]).stacks;
            chaos = HT.Status(ctx, me, [1897]).left > 0;
            rend = HT.Status(ctx, me, [2624, 3834]).left > 0;
        }

        var (a, b) = HT.Box(o, k, L, T, 0, -32, 254, 20);
        HT.Timer(dl, a, b, tempest, 60, Style.Col(1f, 0.533f, 0.573f), k);

        var bc = chaos ? Style.Col(0.941f, 0.69f, 0f) : Style.Col(0.788f, 0.051f, 0.051f);
        (a, b) = HT.Box(o, k, L, T, 0, -10, 254, 20);
        HT.Chunks(dl, a, b, 2, beast / 50, bc, k, (beast % 50) / 50f, bc);
        if (beast > 0) Style.TextIn(dl, HT.FontFor(a, b, k), a, b, 0.5f, 0xFFFFFFFF, beast.ToString());

        (a, b) = HT.Box(o, k, L, T, 0, -54, 254, 20);
        HT.Chunks(dl, a, b, 3, ir, Style.Col(1f, 0.533f, 0.573f), k,
            glow: rend ? Style.Col(0.965f, 0.118f, 0.533f) : null);
    }
}
