using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Pistosabreur : cartouches (3, plus 3 de Bloodfest en or) et Sans pitié.
// Géométrie et couleurs : Tank/Gunbreaker.json (jauge de ressource principale désactivée chez elle).
// Statut : No Mercy 1831 (20 s). Cartouches : Ammo de la jauge ; au-delà de 3 (Bloodfest), les cases en plus sont dorées.
internal sealed class GunbreakerGauge : IJobGauge
{
    public uint[] Jobs => [37];
    // JobHudGNB0 = « GNB - Powder Gauge » (FFXIVClientStructs.xml) ; seul addon JobHudGNB*.
    public string[] NativeAddons => ["JobHudGNB0"];
    public Vector2 Size => new(254, 42);

    private const float L = -127, T = -42;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 o, float k)
    {
        int ammo; float nm;
        if (ctx.Preview)
        {
            var t = ctx.Time;
            ammo = (int)(t / 2) % 7; nm = 20 * (1 - HT.Saw(t, 14, 0.2f));
        }
        else
        {
            ammo = ctx.Gauges.Get<GNBGauge>().Ammo;
            nm = HT.Status(ctx, HT.Me(ctx), [1831]).left;
        }

        var blue = Style.Col(0f, 0.635f, 0.988f);
        var gold = Style.Col(0.941f, 0.784f, 0f);
        var (a, b) = HT.Box(o, k, L, T, 0, -32, 254, 20);
        // cartouches de Bloodfest (au-delà de 3) : les premières cases passent en or
        HT.Chunks(dl, a, b, 3, Math.Min(ammo, 3), blue, k, colorOf: i => i < ammo - 3 ? gold : blue);

        (a, b) = HT.Box(o, k, L, T, 0, -10, 254, 20);
        HT.Timer(dl, a, b, nm, 20, Style.Col(0.988f, 0.8f, 1f), k);
    }
}
