using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Érudit : Biolyse sur la cible, jauge de fée / Séraphin, Flux d'éther, Sol sacré.
// Géométrie et couleurs : Healer/Scholar.json. Statuts : Biolysis 1895, Bio 179, Bio II 189 (cible, les miens) ;
// Sacred Soil 299 / 1944 (joueur). Séraphin : minuteur de la jauge (SeraphTimer, 22 s).
internal sealed class ScholarGauge : IJobGauge
{
    public uint[] Jobs => [28];
    // JobHudSCH0 = « SCH - Faerie Gauge », JobHudACN0 = « ACN / SCH - Aetherflow Gauge » (FFXIVClientStructs.xml).
    public string[] NativeAddons => ["JobHudSCH0", "JobHudACN0"];
    public Vector2 Size => new(254, 86);

    private const float L = -127, T = -86;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 o, float k)
    {
        int fairy, aether; float seraph, bio, soil;
        if (ctx.Preview)
        {
            var t = ctx.Time;
            fairy = (int)(100 * HT.Tri(t, 20)); aether = (int)(t / 3) % 4; seraph = HT.Tri(t, 30) > 0.7f ? 22 * (1 - HT.Saw(t, 5)) : 0;
            bio = 30 * (1 - HT.Saw(t, 30)); soil = 15 * (1 - HT.Saw(t, 10, 0.4f));
        }
        else
        {
            var g = ctx.Gauges.Get<SCHGauge>();
            fairy = g.FairyGauge; aether = g.Aetherflow; seraph = g.SeraphTimer / 1000f;
            bio = HT.Status(ctx, HT.Target(ctx), [1895, 179, 189], true).left;
            soil = HT.Status(ctx, HT.Me(ctx), [299, 1944]).left;
        }

        var (a, b) = HT.Box(o, k, L, T, 0, -10, 254, 20);
        HT.Timer(dl, a, b, bio, 30, Style.Col(0.196f, 0.365f, 0.145f), k);

        (a, b) = HT.Box(o, k, L, T, 0, -32, 254, 20);
        if (seraph > 0.05f) HT.Timer(dl, a, b, seraph, 22, Style.Col(0.91f, 1f, 1f), k);
        else HT.Value(dl, a, b, fairy, 100, Style.Col(0.271f, 0.78f, 0.643f), k);

        (a, b) = HT.Box(o, k, L, T, 0, -54, 254, 20);
        HT.Chunks(dl, a, b, 3, aether, Style.Col(0, 1f, 0), k);

        (a, b) = HT.Box(o, k, L, T, 0, -76, 254, 20);
        HT.Timer(dl, a, b, soil, 15, Style.Col(0.945f, 0.851f, 0.49f), k);
    }
}
