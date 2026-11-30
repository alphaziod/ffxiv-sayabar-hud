using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Mage rouge (35). Barres : Équilibre (rouge quand l'écart blanc/noir atteint 30), Mana blanc, Mana noir, Piles de mana (3),
// Dualcast, Verstone prête, Verfire prête.
// Statuts : Dualcast 1249 (15 s), Verfire Ready 1234 (30 s), Verstone Ready 1235 (30 s).
// Non faite : la barre de PM (chez toi DelvUI utilise la barre principale du cadre joueur).
internal sealed class RedMageGauge : IJobGauge
{
    private static readonly Slot Balance = new(0, -10, 20, 20), White = new(-69.5f, -10, 115, 20), Black = new(69.5f, -10, 115, 20),
        Stacks = new(0, -27, 254, 10), Dual = new(0, -41, 16, 14), Verstone = new(-68.5f, -41, 117, 14), Verfire = new(68.5f, -41, 117, 14);
    private static readonly DpsLayout L = new(Balance, White, Black, Stacks, Dual, Verstone, Verfire);
    private static readonly uint BalanceCol = Style.Col(0.76f, 0.14f, 0.14f), WhiteCol = Style.Col(0.87f, 0.83f, 0.83f), BlackCol = Style.Col(0.24f, 0.32f, 0.77f),
        StackCol = Style.Col(0.78f, 0.18f, 0.16f), DualCol = Style.Col(0.80f, 0.07f, 1f), StoneCol = Style.Col(0.89f, 0.74f, 0.57f, 0.9f), FireCol = Style.Col(0.93f, 0.47f, 0.07f, 0.9f);

    public uint[] Jobs => [35];
    public string[] NativeAddons => ["JobHudRDM0"];
    public Vector2 Size => L.Size;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k)
    {
        int white, black, stacks; float dual, stone, fire;
        if (ctx.Preview)
        {
            white = 20 + (int)(60 * (0.5f + 0.5f * MathF.Sin(ctx.Time * 0.6f))); black = 20 + (int)(60 * (0.5f + 0.5f * MathF.Sin(ctx.Time * 0.6f + 1.5f)));
            stacks = Dps.Count(ctx, 3); dual = Dps.Saw(ctx, 8) > 0.6f ? 10 : 0; stone = (1 - Dps.Saw(ctx, 30)) * 30; fire = (1 - Dps.Saw(ctx, 30, 15)) * 30;
        }
        else
        {
            var g = ctx.Gauges.Get<RDMGauge>();
            white = g.WhiteMana; black = g.BlackMana; stacks = g.ManaStacks;
            dual = Dps.Buff(ctx, 1249).left; stone = Dps.Buff(ctx, 1235).left; fire = Dps.Buff(ctx, 1234).left;
        }

        var b = L.Rect(origin, k, Balance);
        Style.Chunk(dl, b.min, b.max, Math.Abs(white - black) >= 30, BalanceCol);
        Dps.Fill(dl, L.Rect(origin, k, White), white / 100f, WhiteCol, white.ToString(), 0.5f);
        Dps.Fill(dl, L.Rect(origin, k, Black), black / 100f, BlackCol, black.ToString(), 0.5f);
        Dps.Chunks(dl, L.Rect(origin, k, Stacks), 3, stacks, StackCol, k: k);

        var d = L.Rect(origin, k, Dual);
        Style.Chunk(dl, d.min, d.max, dual > 0, DualCol);
        Dps.Timer(dl, L.Rect(origin, k, Verstone), stone, 30, StoneCol);
        Dps.Timer(dl, L.Rect(origin, k, Verfire), fire, 30, FireCol);
    }
}
