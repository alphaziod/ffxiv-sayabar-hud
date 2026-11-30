using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace SayaBar;

// Ninja (Surineur 29, Ninja 30). Barres : Ninki (2 cases), Kazematoi, Mudras (charges de Ten).
// Non faites : « Marque de Trick/Dokumori » et « Suiton » (désactivées chez toi).
// Statuts : Mudra 496, Kassatsu 497, Ten Chi Jin 1186. Charges de mudra lues sur la recharge de Ten (action 2259, 2 charges).
internal sealed class NinjaGauge : IJobGauge
{
    private static readonly Slot Mudra = new(0, -50, 254, 10), Kazematoi = new(0, -10, 254, 20), Ninki = new(0, -32, 254, 20);
    private static readonly DpsLayout L = new(Mudra, Kazematoi, Ninki);
    private static readonly uint MudraCol = Style.Col(0.83f, 0.65f, 0.31f), KassatsuCol = Style.Col(0.94f, 0.48f, 0.92f), TcjCol = Style.Col(0.71f, 0.13f, 0.17f),
        KazeCol = Style.Col(0.67f, 0.71f, 0.74f), NinkiCol = Style.Col(0.54f, 0.32f, 0.93f);

    public uint[] Jobs => [29, 30];
    public string[] NativeAddons => ["JobHudNIN0", "JobHudNIN1"];
    public Vector2 Size => L.Size;

    // charges de Ten (0..2, fractionnaire pour la case en recharge) et secondes avant la prochaine
    private static unsafe (float charges, float next) TenCharges()
    {
        var am = ActionManager.Instance();
        if (am == null) return (2, 0);
        var group = am->GetRecastGroup(1, 2259);
        var d = am->GetRecastGroupDetail(group);
        if (d == null || !d->IsActive || d->Total <= 0) return (2, 0);
        var per = d->Total / 2f;
        return (MathF.Min(2, d->Elapsed / per), per - d->Elapsed % per);
    }

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k)
    {
        float ninki, charges, next; int kaze; bool kassatsu, tcj;
        if (ctx.Preview)
        {
            ninki = Dps.Count(ctx, 100, 0.06f); kaze = Dps.Count(ctx, 5);
            charges = Dps.Saw(ctx, 6) * 2; next = (1 - charges % 1) * 20;
            kassatsu = false; tcj = Dps.Saw(ctx, 12) > 0.75f;
        }
        else
        {
            var g = ctx.Gauges.Get<NINGauge>();
            ninki = g.Ninki; kaze = g.Kazematoi;
            (charges, next) = TenCharges();
            kassatsu = Dps.Buff(ctx, 497).left > 0; tcj = Dps.Buff(ctx, 1186).left > 0;
        }

        var m = L.Rect(origin, k, Mudra);
        if (tcj) Dps.Chunks(dl, m, 1, 1, TcjCol, k: k);
        else if (kassatsu) Dps.Chunks(dl, m, 1, 1, KassatsuCol, k: k);
        else
        {
            Dps.Chunks(dl, m, 2, charges, MudraCol, partial: true, k: k);
            if (charges < 2 && next > 0.05f) Style.TextIn(dl, Dps.Fs(m.max.Y - m.min.Y), m.min, m.max, 0.5f, 0xFFFFFFFF, Dps.Sec(next));
        }

        Dps.Chunks(dl, L.Rect(origin, k, Kazematoi), 5, kaze, KazeCol, k: k);
        Dps.Chunks(dl, L.Rect(origin, k, Ninki), 2, ninki / 50f, NinkiCol, partial: true, k: k);
    }
}
