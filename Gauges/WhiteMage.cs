using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Mage blanc (et Élémentaliste) : Lys, Lys de sang, Dia sur la cible, Asile, Présence d'esprit, Indulgence plénière, Tempérance.
// Géométrie et couleurs : config DelvUI de l'utilisatrice (Healer/White Mage.json), repère centré sur la jauge.
// Statuts (feuille Status, vérifiés par nom) : Dia 1871, Aero 143, Aero II 144 (cible, les miens) ; Asile 739 / 1911 ;
// Présence d'esprit 157 ; Confession (= Indulgence plénière) 1219 ; Tempérance 1872.
internal sealed class WhiteMageGauge : IJobGauge
{
    public uint[] Jobs => [6, 24];
    // JobHudWHM0 = « WHM - Healing Gauge » (FFXIVClientStructs.xml) ; il n'existe pas d'autre JobHudWHM*.
    public string[] NativeAddons => ["JobHudWHM0"];
    public Vector2 Size => new(254, 60);

    private const float L = -127, T = -59.5f;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 o, float k)
    {
        int lily, blood; float lilyTimer;
        float dia, asylum, pom, plenary, temp;
        if (ctx.Preview)
        {
            var t = ctx.Time;
            lily = (int)(t / 4) % 4; blood = (int)(t / 4 + 2) % 4; lilyTimer = HT.Saw(t, 4) * 20000;
            dia = 30 * (1 - HT.Saw(t, 30)); asylum = 24 * (1 - HT.Saw(t, 8, 0.1f)); pom = 15 * (1 - HT.Saw(t, 9, 0.3f));
            plenary = 10 * (1 - HT.Saw(t, 7, 0.5f)); temp = 20 * (1 - HT.Saw(t, 10, 0.7f));
        }
        else
        {
            var g = ctx.Gauges.Get<WHMGauge>();
            lily = g.Lily; blood = g.BloodLily; lilyTimer = g.LilyTimer;
            dia = HT.Status(ctx, HT.Target(ctx), [1871, 143, 144], true).left;
            var me = HT.Me(ctx);
            asylum = HT.Status(ctx, me, [739, 1911]).left;
            pom = HT.Status(ctx, me, [157]).left;
            plenary = HT.Status(ctx, me, [1219]).left;
            temp = HT.Status(ctx, me, [1872]).left;
        }

        var (a, b) = HT.Box(o, k, L, T, -64, -32, 126, 20);
        HT.Chunks(dl, a, b, 3, lily, Style.Col(0, 0.251f, 1f), k,
            lily < 3 ? Math.Clamp(lilyTimer / 20000f, 0, 1) : 0, Style.Col(0, 0.251f, 1f, 0.5f));
        (a, b) = HT.Box(o, k, L, T, 64, -32, 126, 20);
        HT.Chunks(dl, a, b, 3, blood, Style.Col(0.78f, 0.157f, 0.0353f), k,
            glow: blood >= 3 ? Style.Col(0.969f, 0.694f, 0.263f) : null);

        (a, b) = HT.Box(o, k, L, T, 0, -10, 254, 20);
        HT.Timer(dl, a, b, dia, 30, Style.Col(0, 0.251f, 1f), k);

        (a, b) = HT.Box(o, k, L, T, -96, -52, 62, 15);
        HT.Timer(dl, a, b, asylum, 24, Style.Col(0.945f, 0.851f, 0.49f), k);
        (a, b) = HT.Box(o, k, L, T, -32, -52, 62, 15);
        HT.Timer(dl, a, b, pom, 15, Style.Col(0.835f, 0.486f, 0.38f), k);
        (a, b) = HT.Box(o, k, L, T, 32, -52, 62, 15);
        HT.Timer(dl, a, b, plenary, 10, Style.Col(0.102f, 0.655f, 0.427f), k);
        (a, b) = HT.Box(o, k, L, T, 96, -52, 62, 15);
        HT.Timer(dl, a, b, temp, 20, Style.Col(0.392f, 0.812f, 0.827f), k);
    }
}
