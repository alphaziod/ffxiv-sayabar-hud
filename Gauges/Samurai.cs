using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Samouraï (34). Barres : Sen (3 cases), Méditation (3), Kenki, Shifu/Fuka (gauche), Jinpu/Fugetsu (droite), Higanbana (DoT cible).
// Statuts (vérifiés dans la feuille Status) : Fuka 1299 (vitesse, 40 s), Fugetsu 1298 (dégâts, 40 s), Higanbana 1228 (DoT, 60 s).
internal sealed class SamuraiGauge : IJobGauge
{
    private static readonly Slot Sen = new(0, -17, 254, 10), Meditation = new(0, -5, 254, 10), Kenki = new(0, -34, 254, 20),
        Shifu = new(-64, -56, 126, 20), Jinpu = new(64, -56, 126, 20), Higanbana = new(0, -78, 254, 20);
    private static readonly DpsLayout L = new(Sen, Meditation, Kenki, Shifu, Jinpu, Higanbana);
    private static readonly uint SetsuCol = Style.Col(0.35f, 0.92f, 0.97f), GetsuCol = Style.Col(0.35f, 0.49f, 0.97f), KaCol = Style.Col(0.97f, 0.35f, 0.35f),
        MeditCol = Style.Col(0.97f, 0.64f, 0.35f), KenkiCol = Style.Col(1f, 0.32f, 0.32f, 0.53f), ShifuCol = Style.Col(0.86f, 0.83f, 0.53f),
        JinpuCol = Style.Col(0.53f, 0.57f, 0.86f), HigaCol = Style.Col(0.93f, 0.55f, 0.03f);

    public uint[] Jobs => [34];
    public string[] NativeAddons => ["JobHudSAM0", "JobHudSAM1"];
    public Vector2 Size => L.Size;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k)
    {
        bool setsu, getsu, ka; int kenki, medit; float shifu, jinpu, higa;
        if (ctx.Preview)
        {
            var n = Dps.Count(ctx, 3, 1.4f);
            setsu = n >= 1; getsu = n >= 2; ka = n >= 3; kenki = Dps.Count(ctx, 100, 0.05f); medit = Dps.Count(ctx, 3, 1.1f);
            shifu = (1 - Dps.Saw(ctx, 40)) * 40; jinpu = (1 - Dps.Saw(ctx, 40, 9)) * 40; higa = (1 - Dps.Saw(ctx, 60, 20)) * 60;
        }
        else
        {
            var g = ctx.Gauges.Get<SAMGauge>();
            setsu = g.HasSetsu; getsu = g.HasGetsu; ka = g.HasKa; kenki = g.Kenki; medit = g.MeditationStacks;
            shifu = Dps.Buff(ctx, 1299).left; jinpu = Dps.Buff(ctx, 1298).left; higa = Dps.Debuff(ctx, 1228).left;
        }

        Dps.ChunksBy(dl, L.Rect(origin, k, Sen), 3, i => i == 0 ? setsu : i == 1 ? getsu : ka, i => i == 0 ? SetsuCol : i == 1 ? GetsuCol : KaCol, k: k);
        Dps.Chunks(dl, L.Rect(origin, k, Meditation), 3, medit, MeditCol, k: k);
        Dps.Fill(dl, L.Rect(origin, k, Kenki), kenki / 100f, KenkiCol, kenki.ToString());
        Dps.Timer(dl, L.Rect(origin, k, Shifu), shifu, 40, ShifuCol);
        Dps.Timer(dl, L.Rect(origin, k, Jinpu), jinpu, 40, JinpuCol);
        Dps.Timer(dl, L.Rect(origin, k, Higanbana), higa, 60, HigaCol);
    }
}
