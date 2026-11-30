using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Enums;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Invocateur (Arcaniste 26, Invocateur 27). Barres : Éthéroflux (2 cases), Transe (durée du démi-dieu ou du primordial),
// Ifrit / Titan / Garuda (prêts), piles du primordial actif.
// Non faite : la barre de PM (chez toi DelvUI utilise la barre principale du cadre joueur).
// La couleur du démi-dieu (Bahamut / Phénix) est déduite de IsPhoenixReady : à vérifier en jeu.
internal sealed class SummonerGauge : IJobGauge
{
    private static readonly Slot Aether = new(0, -7, 254, 14), Trance = new(0, -23, 254, 14), Ifrit = new(-85, -39, 84, 14), Titan = new(0, -39, 84, 14),
        Garuda = new(85, -39, 84, 14), Stacks = new(0, -55, 254, 14);
    private static readonly DpsLayout L = new(Aether, Trance, Ifrit, Titan, Garuda, Stacks);
    private static readonly uint AetherCol = Style.Col(1f, 0.69f, 1f), BahaCol = Style.Col(0.50f, 1f, 1f), PhoenixCol = Style.Col(0.94f, 0.39f, 0.04f),
        IfritCol = Style.Col(0.78f, 0.16f, 0f), TitanCol = Style.Col(0.82f, 0.59f, 0.10f), GarudaCol = Style.Col(0.24f, 0.63f, 0.39f);

    public uint[] Jobs => [26, 27];
    public string[] NativeAddons => ["JobHudSMN0", "JobHudSMN1", "JobHudACN0"];
    public Vector2 Size => L.Size;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k)
    {
        int aether, att, attType; float demi, attLeft; bool ifrit, titan, garuda, phoenix;
        if (ctx.Preview)
        {
            var ph = Dps.Saw(ctx, 20);
            aether = Dps.Count(ctx, 2); phoenix = (int)(ctx.Time / 20) % 2 == 1;
            demi = ph > 0.5f ? (1 - (ph - 0.5f) * 2) * 15 : 0;
            attType = ph <= 0.5f ? 1 + (int)(ph * 6) % 3 : 0; att = attType == 0 ? 0 : attType == 1 ? 2 - (int)(ph * 12) % 3 % 2 : 4 - (int)(ph * 20) % 4;
            attLeft = attType == 0 ? 0 : (1 - ph * 2) * 30; ifrit = titan = garuda = true;
        }
        else
        {
            var g = ctx.Gauges.Get<SMNGauge>();
            aether = g.AetherflowStacks; demi = g.SummonTimerRemaining / 1000f; phoenix = g.IsPhoenixReady;
            attType = (int)g.AttunementType; att = g.AttunementCount; attLeft = g.AttunementTimerRemaining / 1000f;
            ifrit = g.IsIfritReady || g.IsIfritAttuned; titan = g.IsTitanReady || g.IsTitanAttuned; garuda = g.IsGarudaReady || g.IsGarudaAttuned;
        }
        var primal = attType == 1 ? IfritCol : attType == 2 ? TitanCol : GarudaCol;

        Dps.Chunks(dl, L.Rect(origin, k, Aether), 2, aether, AetherCol, k: k);

        var t = L.Rect(origin, k, Trance);
        if (attType != 0 && attLeft > 0.05f) Dps.Timer(dl, t, attLeft, 30, primal);
        else Dps.Timer(dl, t, demi, 15, phoenix ? PhoenixCol : BahaCol);

        Style.Chunk(dl, L.Rect(origin, k, Ifrit).min, L.Rect(origin, k, Ifrit).max, ifrit, IfritCol);
        Style.Chunk(dl, L.Rect(origin, k, Titan).min, L.Rect(origin, k, Titan).max, titan, TitanCol);
        Style.Chunk(dl, L.Rect(origin, k, Garuda).min, L.Rect(origin, k, Garuda).max, garuda, GarudaCol);

        var n = attType == 1 ? 2 : 4;
        Dps.Chunks(dl, L.Rect(origin, k, Stacks), n, attType == 0 ? 0 : att, primal, k: k);
    }
}
