using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Astromancien : cartes tirées (3) + carte de la couronne, Combustion sur la cible, Étoile, Vitesse lumière.
// Géométrie et couleurs : Healer/Astrologian.json. Statuts : Combust 838, Combust II 843, Combust III 1881 (cible, les miens) ;
// Earthly Dominance 1224 puis Giant Dominance 1248 (Étoile, 10 s chacun) ; Lightspeed 841 / 1403 (15 s).
internal sealed class AstrologianGauge : IJobGauge
{
    public uint[] Jobs => [33];
    // JobHudAST0 = « AST - Arcana Gauge » (FFXIVClientStructs.xml) ; seul addon JobHudAST*.
    public string[] NativeAddons => ["JobHudAST0"];
    public Vector2 Size => new(254, 46);

    private const float L = -127, T = -36;

    private static uint CardColor(string name) => name switch
    {
        "Balance" => Style.Col(0.745f, 0.259f, 0.247f),
        "Arrow" => Style.Col(0.384f, 0.541f, 0.655f),
        "Spire" => Style.Col(0.784f, 0.639f, 0.282f),
        "Spear" => Style.Col(0.337f, 0.451f, 0.875f),
        "Bole" => Style.Col(0.604f, 0.796f, 0.467f),
        "Ewer" => Style.Col(0.498f, 0.741f, 1f),
        "Lord" or "LordOfCrowns" => Style.Col(0.792f, 0.212f, 0.251f),
        "Lady" or "LadyOfCrowns" => Style.Col(0.592f, 0.29f, 0.592f),
        _ => 0,
    };

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 o, float k)
    {
        var cards = new string[4];
        float dot, earthly, giant, speed;
        if (ctx.Preview)
        {
            var t = ctx.Time;
            string[] names = ["Balance", "Arrow", "Spire", "Spear", "Bole", "Ewer"];
            var n = (int)(t / 3) % 4;
            for (var i = 0; i < 3; i++) cards[i] = i < n ? names[(i + (int)(t / 12)) % 6] : "";
            cards[3] = n >= 2 ? (n == 2 ? "Lord" : "Lady") : "";
            dot = 30 * (1 - HT.Saw(t, 30)); speed = 15 * (1 - HT.Saw(t, 12, 0.3f));
            var s = HT.Saw(t, 20);
            earthly = s < 0.5f ? 10 * (1 - s * 2) : 0; giant = s >= 0.5f ? 10 * (1 - (s - 0.5f) * 2) : 0;
        }
        else
        {
            var g = ctx.Gauges.Get<ASTGauge>();
            cards[0] = g.Card1.ToString(); cards[1] = g.Card2.ToString(); cards[2] = g.Card3.ToString();
            cards[3] = g.DrawnCrownCard.ToString();
            dot = HT.Status(ctx, HT.Target(ctx), [838, 843, 1881], true).left;
            var me = HT.Me(ctx);
            earthly = HT.Status(ctx, me, [1224]).left; giant = HT.Status(ctx, me, [1248]).left;
            speed = HT.Status(ctx, me, [841, 1403]).left;
        }

        var (a, b) = HT.Box(o, k, L, T, 0, 0, 254, 20);
        var rank = Array.ConvertAll(cards, CardColor);
        DrawCards(dl, a, b, rank, k);

        (a, b) = HT.Box(o, k, L, T, -85, -29, 84, 14);
        HT.Timer(dl, a, b, dot, 30, Style.Col(0.0784f, 0.314f, 0.659f), k);

        (a, b) = HT.Box(o, k, L, T, 0, -29, 84, 14);
        if (earthly > 0.05f) HT.Timer(dl, a, b, earthly, 10, Style.Col(0.145f, 0.71f, 0.694f), k);
        else if (giant > 0.05f)
        {
            HT.Timer(dl, a, b, giant, 10, Style.Col(0.776f, 0.604f, 0.78f), k);
            HT.Glow(dl, a, b, Style.Col(1, 1, 1, 0.5f));
        }
        else HT.Timer(dl, a, b, 0, 10, 0, k);

        (a, b) = HT.Box(o, k, L, T, 85, -29, 84, 14);
        HT.Timer(dl, a, b, speed, 15, Style.Col(1f, 1f, 0.678f), k);
    }

    // 4 cases : chacune garde sa place (cartes 1 à 3, puis couronne), vide si pas de carte.
    private static void DrawCards(ImDrawListPtr dl, Vector2 min, Vector2 max, uint[] col, float k)
    {
        var gap = MathF.Round(2 * k);
        var cw = (max.X - min.X - gap * 3) / 4;
        for (var i = 0; i < 4; i++)
        {
            var a = new Vector2(MathF.Round(min.X + i * (cw + gap)), min.Y);
            var b = new Vector2(i == 3 ? max.X : MathF.Round(min.X + i * (cw + gap) + cw), max.Y);
            dl.AddRectFilled(a, b, Style.Empty);
            if (col[i] != 0) dl.AddRectFilled(a, b, col[i]);
            dl.AddRect(a, b, Style.Black, 0f, ImDrawFlags.None, 1f);
        }
    }
}
