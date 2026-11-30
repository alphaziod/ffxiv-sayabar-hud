using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Paladin (et Gladiateur) : Serment (2 cases de 50), Fight or Flight, piles de Requiescat.
// Géométrie et couleurs : Tank/Paladin.json. Statuts : Fight or Flight 76 (20 s) ; Requiescat 1368 (4 piles, 30 s).
internal sealed class PaladinGauge : IJobGauge
{
    public uint[] Jobs => [1, 19];
    // JobHudPLD0 = « PLD - Oath Gauge » (FFXIVClientStructs.xml) ; seul addon JobHudPLD*.
    public string[] NativeAddons => ["JobHudPLD0"];
    public Vector2 Size => new(254, 42);

    private const float L = -127, T = -64;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 o, float k)
    {
        int oath, req; float fof;
        if (ctx.Preview)
        {
            var t = ctx.Time;
            oath = (int)(100 * HT.Tri(t, 16)); req = (int)(t / 2) % 5; fof = 20 * (1 - HT.Saw(t, 12, 0.3f));
        }
        else
        {
            var g = ctx.Gauges.Get<PLDGauge>();
            var me = HT.Me(ctx);
            oath = g.OathGauge;
            fof = HT.Status(ctx, me, [76]).left;
            req = HT.Status(ctx, me, [1368]).stacks;
        }

        var blue = Style.Col(0.0941f, 0.314f, 0.686f);
        var (a, b) = HT.Box(o, k, L, T, 0, -54, 254, 20);
        HT.Chunks(dl, a, b, 2, oath / 50, blue, k, (oath % 50) / 50f, blue);
        if (oath > 0) Style.TextIn(dl, HT.FontFor(a, b, k), a, b, 0.5f, 0xFFFFFFFF, oath.ToString());

        (a, b) = HT.Box(o, k, L, T, -64, -32, 126, 20);
        HT.Timer(dl, a, b, fof, 20, Style.Col(0.941f, 0.196f, 0f), k);

        (a, b) = HT.Box(o, k, L, T, 64, -32, 126, 20);
        HT.Chunks(dl, a, b, 4, req, Style.Col(0.239f, 0.239f, 1f), k);
    }
}
