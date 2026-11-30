using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;

namespace SayaBar;

// Aides communes aux jauges des soigneurs et des tanks (barres plates façon DelvUI).
// Géométrie DelvUI : chaque sous-barre a une Position relative au centre de la jauge, la barre étant centrée sur ce point.
internal static class HT
{
    // ---------- Géométrie ----------

    /// <summary>
    /// Rectangle d'une sous-barre. (left, top) = coin haut-gauche de la boîte englobante de la jauge, dans le repère DelvUI ;
    /// (cx, cy) = centre de la barre, (w, h) = sa taille. Tout est mis à l'échelle k et arrondi au pixel.
    /// </summary>
    internal static (Vector2 min, Vector2 max) Box(Vector2 origin, float k, float left, float top, float cx, float cy, float w, float h)
    {
        var x0 = MathF.Round(origin.X + (cx - w / 2 - left) * k);
        var y0 = MathF.Round(origin.Y + (cy - h / 2 - top) * k);
        var x1 = MathF.Round(origin.X + (cx + w / 2 - left) * k);
        var y1 = MathF.Round(origin.Y + (cy + h / 2 - top) * k);
        return (new Vector2(x0, y0), new Vector2(x1, y1));
    }

    internal static float FontFor(Vector2 min, Vector2 max, float k) =>
        MathF.Min(24f * k, (max.Y - min.Y) + 5f * k);

    // ---------- Dessin ----------

    /// <summary>Barre de durée : remplissage left/total, texte des secondes au centre quand elle est active.</summary>
    internal static void Timer(ImDrawListPtr dl, Vector2 min, Vector2 max, float left, float total, uint col, float k, bool label = true)
    {
        var on = left > 0.05f && total > 0;
        Style.Bar(dl, min, max, on ? left / total : 0, col);
        if (label)   // comme DelvUI : entier centré, « 0 » quand c'est inactif
            Style.TextIn(dl, FontFor(min, max, k), min, max, 0.5f, 0xFFFFFFFF, on ? Secs(left) : "0");
    }

    internal static string Secs(float s) => s >= 60 ? $"{(int)(s / 60)}m" : $"{(int)MathF.Ceiling(s)}";

    /// <summary>Barre de ressource : remplissage value/max, nombre au centre.</summary>
    internal static void Value(ImDrawListPtr dl, Vector2 min, Vector2 max, float value, float maxValue, uint col, float k, bool label = true)
    {
        Style.Bar(dl, min, max, maxValue > 0 ? value / maxValue : 0, col);
        if (label && value > 0)
            Style.TextIn(dl, FontFor(min, max, k), min, max, 0.5f, 0xFFFFFFFF, ((int)value).ToString());
    }

    /// <summary>
    /// Rangée de cases égales (charges, piles) séparées par « pad » px. « filled » cases pleines ;
    /// la suivante peut montrer une progression (partial 0..1, couleur partialCol). « glow » : cadre lumineux autour de la rangée.
    /// </summary>
    internal static void Chunks(ImDrawListPtr dl, Vector2 min, Vector2 max, int count, int filled, uint col, float k,
        float partial = 0, uint? partialCol = null, float pad = 2, uint? glow = null, Func<int, uint>? colorOf = null)
    {
        var gap = MathF.Round(pad * k);
        var w = max.X - min.X;
        var cw = (w - gap * (count - 1)) / count;
        for (var i = 0; i < count; i++)
        {
            var a = new Vector2(MathF.Round(min.X + i * (cw + gap)), min.Y);
            var b = new Vector2(i == count - 1 ? max.X : MathF.Round(min.X + i * (cw + gap) + cw), max.Y);
            dl.AddRectFilled(a, b, Style.Empty);
            if (i < filled) Style.Gradient(dl, a, b, colorOf?.Invoke(i) ?? col);
            else if (i == filled && partial > 0)
                Style.Gradient(dl, a, new Vector2(a.X + (b.X - a.X) * Math.Clamp(partial, 0, 1), b.Y), partialCol ?? Style.PartialFill);
            dl.AddRect(a, b, Style.Black, 0f, ImDrawFlags.None, 1f);
        }
        if (glow is uint g) Glow(dl, min, max, g);
    }

    /// <summary>Cadre lumineux (1 px) juste à l'extérieur d'une zone.</summary>
    internal static void Glow(ImDrawListPtr dl, Vector2 min, Vector2 max, uint col) =>
        dl.AddRect(min - new Vector2(1, 1), max + new Vector2(1, 1), col, 0f, ImDrawFlags.None, 1.5f);

    // ---------- Lecture du jeu ----------

    internal static IPlayerCharacter? Me(GaugeContext ctx) => ctx.Objects.LocalPlayer;

    /// <summary>Cible hostile du joueur (pour les DoT).</summary>
    internal static IBattleChara? Target(GaugeContext ctx) => ctx.Objects.LocalPlayer?.TargetObject as IBattleChara;

    /// <summary>
    /// Temps restant et piles du premier statut de « ids » trouvé sur « who ».
    /// mineOnly : ne compte que les statuts posés par le joueur (DoT sur une cible partagée avec d'autres soigneurs).
    /// </summary>
    internal static (float left, int stacks) Status(GaugeContext ctx, IBattleChara? who, uint[] ids, bool mineOnly = false)
    {
        if (who == null) return (0, 0);
        var myId = ctx.Objects.LocalPlayer?.EntityId ?? 0;
        foreach (var s in who.StatusList)
        {
            if (s == null || s.StatusId == 0 || Array.IndexOf(ids, s.StatusId) < 0) continue;
            if (mineOnly && s.SourceId != myId) continue;
            return (MathF.Max(0, s.RemainingTime), s.Param);
        }
        return (0, 0);
    }

    // ---------- Aperçu ----------

    /// <summary>Triangle 0..1..0 de période « period » secondes, décalé de « phase » (0..1).</summary>
    internal static float Tri(float t, float period, float phase = 0)
    {
        var x = (t / period + phase) % 1f;
        return x < 0.5f ? x * 2 : (1 - x) * 2;
    }

    /// <summary>Scie 0..1 de période « period ».</summary>
    internal static float Saw(float t, float period, float phase = 0) => ((t / period + phase) % 1f + 1f) % 1f;
}
