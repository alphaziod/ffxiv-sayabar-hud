using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Sage : Adersgall, Aiguillon, Dosis eukrasique sur la cible, Képhalie (Kerachole), Physis.
// Géométrie et couleurs : Healer/Sage.json. Statuts : Eukrasian Dosis 2614, II 2615, III 2616 / 2864 (cible, les miens) ;
// Kerachole 2618 ; Physis 2617, Physis II 2620. Eukrasie active (jauge) : cadre lumineux autour de la barre de Dosis.
internal sealed class SageGauge : IJobGauge
{
    public uint[] Jobs => [40];
    // JobHudGFF0 = « SGE - Eukrasia Gauge », JobHudGFF1 = « SGE - Addersgall Gauge » (FFXIVClientStructs.xml).
    public string[] NativeAddons => ["JobHudGFF0", "JobHudGFF1"];
    public Vector2 Size => new(254, 60);

    private const float L = -127, T = -59.5f;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 o, float k)
    {
        int gall, sting; float gallTimer, dot, kera, physis; bool eukrasia;
        if (ctx.Preview)
        {
            var t = ctx.Time;
            gall = (int)(t / 4) % 4; sting = (int)(t / 4 + 1) % 4; gallTimer = HT.Saw(t, 4) * 20000;
            dot = 30 * (1 - HT.Saw(t, 30)); kera = 15 * (1 - HT.Saw(t, 9, 0.2f)); physis = 15 * (1 - HT.Saw(t, 11, 0.6f));
            eukrasia = HT.Tri(t, 12) > 0.8f;
        }
        else
        {
            var g = ctx.Gauges.Get<SGEGauge>();
            gall = g.Addersgall; sting = g.Addersting; gallTimer = g.AddersgallTimer; eukrasia = g.Eukrasia;
            dot = HT.Status(ctx, HT.Target(ctx), [2614, 2615, 2616, 2864], true).left;
            var me = HT.Me(ctx);
            kera = HT.Status(ctx, me, [2618]).left;
            physis = HT.Status(ctx, me, [2617, 2620]).left;
        }
        var gold = Style.Col(0.969f, 0.694f, 0.263f);

        var (a, b) = HT.Box(o, k, L, T, -64, -32, 126, 20);
        HT.Chunks(dl, a, b, 3, gall, Style.Col(0.773f, 0.969f, 1f), k,
            gall < 3 ? Math.Clamp(gallTimer / 20000f, 0, 1) : 0, Style.Col(0.773f, 0.969f, 1f, 0.5f), glow: gall >= 3 ? gold : null);
        (a, b) = HT.Box(o, k, L, T, 64, -32, 126, 20);
        HT.Chunks(dl, a, b, 3, sting, Style.Col(1f, 0.91f, 1f), k, glow: sting >= 3 ? gold : null);

        (a, b) = HT.Box(o, k, L, T, 0, -10, 254, 20);
        HT.Timer(dl, a, b, dot, 30, Style.Col(0.161f, 0.557f, 0.565f), k);
        if (eukrasia) HT.Glow(dl, a, b, gold);

        (a, b) = HT.Box(o, k, L, T, -64, -52, 126, 15);
        HT.Timer(dl, a, b, physis, 15, Style.Col(0.102f, 0.655f, 0.427f), k);
        (a, b) = HT.Box(o, k, L, T, 64, -52, 126, 15);
        HT.Timer(dl, a, b, kera, 15, Style.Col(0.392f, 0.812f, 0.827f), k);
    }
}
