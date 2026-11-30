using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Machiniste (31). Barres : Surchauffe (5 cases), Chaleur (2 cases), Batterie, Automate (durée), Feu sauvage (marque cible).
// Statut : Wildfire 861 sur la cible (10 s).
internal sealed class MachinistGauge : IJobGauge
{
    private static readonly Slot Overheat = new(0, -54, 254, 20), Heat = new(0, -32, 254, 20), Battery = new(-31, -10, 192, 20),
        Automaton = new(97, -10, 60, 20), Wildfire = new(0, -76, 254, 20);
    private static readonly DpsLayout L = new(Overheat, Heat, Battery, Automaton, Wildfire);
    private static readonly uint OverheatCol = Style.Col(1f, 0.94f, 0.05f), HeatCol = Style.Col(0.79f, 0.05f, 0.05f), BatteryCol = Style.Col(0.42f, 1f, 1f),
        AutomatonCol = Style.Col(0.60f, 0f, 1f), WildfireCol = Style.Col(1f, 0f, 0f);

    public uint[] Jobs => [31];
    public string[] NativeAddons => ["JobHudMCH0"];
    public Vector2 Size => L.Size;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k)
    {
        float over, auto, wild; int heat, battery;
        if (ctx.Preview)
        {
            var ph = Dps.Saw(ctx, 14);
            over = ph > 0.5f ? (1 - (ph - 0.5f) * 2) * 10 : 0; heat = ph > 0.5f ? 0 : (int)(ph * 2 * 100);
            battery = Dps.Count(ctx, 100, 0.06f); auto = (1 - Dps.Saw(ctx, 20, 4)) * 20; wild = (1 - Dps.Saw(ctx, 10, 2)) * 10;
        }
        else
        {
            var g = ctx.Gauges.Get<MCHGauge>();
            over = g.IsOverheated ? g.OverheatTimeRemaining / 1000f : 0; heat = g.Heat; battery = g.Battery;
            auto = g.IsRobotActive ? g.SummonTimeRemaining / 1000f : 0; wild = Dps.Debuff(ctx, 861).left;
        }
        Dps.Divided(dl, L.Rect(origin, k, Overheat), 5, over / 10f, OverheatCol, over > 0.05f ? Dps.Sec(over) : null);
        Dps.Chunks(dl, L.Rect(origin, k, Heat), 2, heat / 50f, HeatCol, partial: true, k: k);
        Dps.Fill(dl, L.Rect(origin, k, Battery), battery / 100f, BatteryCol, battery > 0 ? battery.ToString() : null);
        Dps.Timer(dl, L.Rect(origin, k, Automaton), auto, 20, AutomatonCol);
        Dps.Timer(dl, L.Rect(origin, k, Wildfire), wild, 10, WildfireCol);
    }
}
