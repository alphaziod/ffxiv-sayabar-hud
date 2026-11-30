using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Dragoon (Maître d'hast 4, Dragoon 22). Barres : Percée chaotique (DoT cible), Surtension (buff), Focus de Firstmind, Vie du dragon.
// Statuts : Chaos Thrust 118 / Chaotic Spring 2719 (DoT, 24 s) ; Power Surge 2720 (30 s).
internal sealed class DragoonGauge : IJobGauge
{
    private static readonly Slot Chaos = new(0, -76, 254, 20), Surge = new(0, -54, 254, 20), Focus = new(64, -32, 126, 20), Life = new(0, -10, 254, 20);
    private static readonly DpsLayout L = new(Chaos, Surge, Focus, Life);
    private static readonly uint ChaosCol = Style.Col(0.85f, 0.57f, 0.91f), SurgeCol = Style.Col(0.96f, 0.81f, 0.75f),
        FocusCol = Style.Col(0.53f, 0.47f, 1f), LifeCol = Style.Col(0.73f, 0f, 0.10f);

    public uint[] Jobs => [4, 22];
    public string[] NativeAddons => ["JobHudDRG0"];
    public Vector2 Size => L.Size;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k)
    {
        float chaos, surge, life; int focus;
        if (ctx.Preview)
        {
            chaos = (1 - Dps.Saw(ctx, 24)) * 24; surge = (1 - Dps.Saw(ctx, 30, 7)) * 30; life = (1 - Dps.Saw(ctx, 20, 3)) * 20; focus = Dps.Count(ctx, 2);
        }
        else
        {
            var g = ctx.Gauges.Get<DRGGauge>();
            chaos = Dps.Debuff(ctx, 2719, 118).left; surge = Dps.Buff(ctx, 2720).left;
            life = g.IsLOTDActive ? g.LOTDTimer / 1000f : 0; focus = g.FirstmindsFocusCount;
        }
        Dps.Timer(dl, L.Rect(origin, k, Chaos), chaos, 24, ChaosCol);
        Dps.Timer(dl, L.Rect(origin, k, Surge), surge, 30, SurgeCol);
        Dps.Chunks(dl, L.Rect(origin, k, Focus), 2, focus, FocusCol, k: k);
        Dps.Timer(dl, L.Rect(origin, k, Life), life, 20, LifeCol);
    }
}
