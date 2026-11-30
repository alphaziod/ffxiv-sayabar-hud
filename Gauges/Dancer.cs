using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Danseur (38). Barres : Finition standard, Finition technique, Devilment, Esprit, Plumes, Cascade / Fontaine (procs),
// Pas de danse (se pose sur les procs, comme chez toi : les procs ne s'affichent que hors danse).
// Statuts : Standard Finish 1821, Technical Finish 1822, Devilment 1825, Silken Symmetry 2693 / Flourishing Symmetry 3017 (cascade),
// Silken Flow 2694 / Flourishing Flow 3018 (fontaine).
internal sealed class DancerGauge : IJobGauge
{
    private static readonly Slot Standard = new(0, -10, 254, 20), Technical = new(-64, -32, 126, 20), Devilment = new(64, -32, 126, 20),
        Esprit = new(0, -54, 254, 20), Feather = new(0, -71, 254, 10), Steps = new(0, -83, 254, 10),
        Cascade = new(-96, -83, 62, 10), Fountain = new(-32, -83, 62, 10);
    private static readonly DpsLayout L = new(Standard, Technical, Devilment, Esprit, Feather, Steps, Cascade, Fountain);
    private static readonly uint StandardCol = Style.Col(0f, 0.76f, 0.37f), TechCol = Style.Col(1f, 0.04f, 0.40f), DevilCol = Style.Col(0.20f, 0.31f, 0.11f),
        EspritCol = Style.Col(0.28f, 0.08f, 0.39f), FeatherCol = Style.Col(0.69f, 0.90f, 0.11f), CascadeCol = Style.Col(0f, 1f, 0f), FountainCol = Style.Col(1f, 0.84f, 0f);
    // 1 Emboîté, 2 Entrechat, 3 Jeté, 4 Pirouette
    private static readonly uint[] StepCol = [0, Style.Col(1f, 0f, 0f), Style.Col(0f, 0f, 1f), Style.Col(0f, 1f, 0f), Style.Col(1f, 0.84f, 0f)];

    public uint[] Jobs => [38];
    public string[] NativeAddons => ["JobHudDNC0", "JobHudDNC1"];
    public Vector2 Size => L.Size;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k)
    {
        float std, tech, dev, casc, fount; int esprit, feathers, done = 0; bool dancing; var steps = new int[4];
        if (ctx.Preview)
        {
            std = (1 - Dps.Saw(ctx, 60)) * 60; tech = (1 - Dps.Saw(ctx, 20, 3)) * 20; dev = (1 - Dps.Saw(ctx, 20, 9)) * 20;
            esprit = Dps.Count(ctx, 100, 0.05f); feathers = Dps.Count(ctx, 4);
            dancing = Dps.Saw(ctx, 10) > 0.5f; casc = (1 - Dps.Saw(ctx, 30)) * 30; fount = (1 - Dps.Saw(ctx, 30, 12)) * 30;
            steps = [1, 4, 2, 3]; done = (int)(Dps.Saw(ctx, 5) * 5) % 5;
        }
        else
        {
            var g = ctx.Gauges.Get<DNCGauge>();
            std = Dps.Buff(ctx, 1821).left; tech = Dps.Buff(ctx, 1822).left; dev = Dps.Buff(ctx, 1825).left;
            esprit = g.Esprit; feathers = g.Feathers; dancing = g.IsDancing; done = g.CompletedSteps;
            casc = Dps.Buff(ctx, 2693, 3017).left; fount = Dps.Buff(ctx, 2694, 3018).left;
            var s = g.Steps;
            for (var i = 0; i < 4 && s != null && i < s.Length; i++) steps[i] = (int)s[i] is >= 1 and <= 4 ? (int)s[i] : 0;
        }

        Dps.Timer(dl, L.Rect(origin, k, Standard), std, 60, StandardCol);
        Dps.Timer(dl, L.Rect(origin, k, Technical), tech, 20, TechCol);
        Dps.Timer(dl, L.Rect(origin, k, Devilment), dev, 20, DevilCol);
        Dps.Fill(dl, L.Rect(origin, k, Esprit), esprit / 100f, EspritCol, esprit.ToString());
        Dps.Chunks(dl, L.Rect(origin, k, Feather), 4, feathers, FeatherCol, k: k);

        if (dancing)
            Dps.ChunksBy(dl, L.Rect(origin, k, Steps), 4, i => i < done, i => StepCol[steps[i]], k: k);
        else
        {
            Dps.Timer(dl, L.Rect(origin, k, Cascade), casc, 30, CascadeCol);
            Dps.Timer(dl, L.Rect(origin, k, Fountain), fount, 30, FountainCol);
        }
    }
}
