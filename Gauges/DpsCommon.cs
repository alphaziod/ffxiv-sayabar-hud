using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;

namespace SayaBar;

// Aides communes aux jauges des jobs DPS (mêlée, distance, magie).
// Les positions sont celles de DelvUI : centre de la barre, relatif à un point commun (x vers la droite, y vers le bas).

/// <summary>Emplacement d'une sous-barre, comme dans la config DelvUI (X/Y = centre, W/H = taille).</summary>
internal readonly record struct Slot(float X, float Y, float W, float H);

/// <summary>Boîte englobante d'un ensemble de sous-barres : donne la taille de la toile et le rectangle de chaque barre.</summary>
internal sealed class DpsLayout
{
    private readonly float minX, minY;
    public Vector2 Size { get; }

    public DpsLayout(params Slot[] slots)
    {
        minX = slots.Min(s => s.X - s.W / 2);
        minY = slots.Min(s => s.Y - s.H / 2);
        Size = new Vector2(slots.Max(s => s.X + s.W / 2) - minX, slots.Max(s => s.Y + s.H / 2) - minY);
    }

    public (Vector2 min, Vector2 max) Rect(Vector2 origin, float k, Slot s)
    {
        var min = origin + new Vector2((s.X - s.W / 2 - minX) * k, (s.Y - s.H / 2 - minY) * k);
        return (min, min + new Vector2(s.W * k, s.H * k));
    }
}

internal static class Dps
{
    // ---------- Lecture du jeu ----------

    internal static IPlayerCharacter? Me(GaugeContext ctx) => ctx.Objects.LocalPlayer;

    /// <summary>Un de mes statuts (ou n'importe lequel venant de moi ou du groupe) sur moi : (durée restante, piles).</summary>
    internal static (float left, int stacks) Buff(GaugeContext ctx, params uint[] ids)
    {
        var me = Me(ctx);
        if (me == null) return (0, 0);
        foreach (var s in me.StatusList)
            if (s != null && s.StatusId != 0 && Array.IndexOf(ids, s.StatusId) >= 0)
                return (MathF.Max(0, s.RemainingTime), s.Param);
        return (0, 0);
    }

    /// <summary>Un statut posé par moi sur ma cible (DoT, marque…) : (durée restante, piles).</summary>
    internal static (float left, int stacks) Debuff(GaugeContext ctx, params uint[] ids)
    {
        var me = Me(ctx);
        if (me?.TargetObject is not IBattleChara t) return (0, 0);
        foreach (var s in t.StatusList)
            if (s != null && s.StatusId != 0 && s.SourceId == me.EntityId && Array.IndexOf(ids, s.StatusId) >= 0)
                return (MathF.Max(0, s.RemainingTime), s.Param);
        return (0, 0);
    }

    // ---------- Animation d'aperçu ----------

    /// <summary>Dent de scie 0..1 de période « period » secondes.</summary>
    internal static float Saw(GaugeContext ctx, float period, float phase = 0) => ((ctx.Time + phase) / period) % 1f;
    /// <summary>Compteur qui monte de 0 à max (inclus) puis recommence.</summary>
    internal static int Count(GaugeContext ctx, int max, float stepSeconds = 1.2f, float phase = 0) =>
        (int)((ctx.Time + phase) / stepSeconds) % (max + 1);

    // ---------- Dessin ----------

    /// <summary>Taille du texte d'une barre de hauteur h (déjà à l'échelle).</summary>
    internal static float Fs(float h) => MathF.Max(15f, h * 1.05f);

    internal static string Sec(float left) => left >= 60 ? $"{(int)(left / 60)}m" : $"{(int)MathF.Ceiling(left)}";

    /// <summary>Barre à remplissage continu avec texte optionnel (h : 0 gauche, 0.5 centre, 1 droite).</summary>
    internal static void Fill(ImDrawListPtr dl, (Vector2 min, Vector2 max) r, float frac, uint col, string? text = null, float h = 0.5f, uint? bg = null)
    {
        Style.Bar(dl, r.min, r.max, frac, col, bg);
        if (!string.IsNullOrEmpty(text))
            Style.TextIn(dl, Fs(r.max.Y - r.min.Y), r.min, r.max, h, 0xFFFFFFFF, text, 3);
    }

    /// <summary>Barre de durée : remplie à left/total, texte = secondes restantes (rien si 0).</summary>
    internal static void Timer(ImDrawListPtr dl, (Vector2 min, Vector2 max) r, float left, float total, uint col, float h = 0.5f)
    {
        var frac = total > 0 ? Math.Clamp(left / total, 0, 1) : 0;
        Fill(dl, r, frac, col, left > 0.05f ? Sec(left) : "0", h);   // comme DelvUI : « 0 » quand c'est inactif
    }

    /// <summary>
    /// n cases séparées de « pad » px. « value » = nombre de cases pleines (fractionnaire : case en cours de remplissage, grise
    /// si « partial »). « colorOf » donne la couleur de la case i (0 = gauche).
    /// </summary>
    internal static void Chunks(ImDrawListPtr dl, (Vector2 min, Vector2 max) r, int n, float value, Func<int, uint> colorOf, bool partial = false, float pad = 2f, float k = 1f)
    {
        var gap = pad * k;
        var w = (r.max.X - r.min.X - gap * (n - 1)) / n;
        for (var i = 0; i < n; i++)
        {
            var a = new Vector2(r.min.X + i * (w + gap), r.min.Y);
            var b = new Vector2(a.X + w, r.max.Y);
            var on = value >= i + 1 - 0.0001f;
            Style.Chunk(dl, a, b, on, colorOf(i), partial && !on && value > i ? value - i : 0);
        }
    }

    internal static void Chunks(ImDrawListPtr dl, (Vector2 min, Vector2 max) r, int n, float value, uint col, bool partial = false, float pad = 2f, float k = 1f)
        => Chunks(dl, r, n, value, _ => col, partial, pad, k);

    /// <summary>n cases dont l'état et la couleur dépendent de la case.</summary>
    internal static void ChunksBy(ImDrawListPtr dl, (Vector2 min, Vector2 max) r, int n, Func<int, bool> on, Func<int, uint> colorOf, float pad = 2f, float k = 1f)
    {
        var gap = pad * k;
        var w = (r.max.X - r.min.X - gap * (n - 1)) / n;
        for (var i = 0; i < n; i++)
        {
            var a = new Vector2(r.min.X + i * (w + gap), r.min.Y);
            Style.Chunk(dl, a, new Vector2(a.X + w, r.max.Y), on(i), colorOf(i));
        }
    }

    /// <summary>Barre découpée en n cases égales (sans espace), remplie en continu : jauges « chunked » de DelvUI.</summary>
    internal static void Divided(ImDrawListPtr dl, (Vector2 min, Vector2 max) r, int n, float frac, uint col, string? text = null)
    {
        Style.Bar(dl, r.min, r.max, frac, col);
        var w = (r.max.X - r.min.X) / n;
        for (var i = 1; i < n; i++)
            dl.AddLine(new Vector2(r.min.X + i * w, r.min.Y), new Vector2(r.min.X + i * w, r.max.Y), Style.Black, 1f);
        if (!string.IsNullOrEmpty(text))
            Style.TextIn(dl, Fs(r.max.Y - r.min.Y), r.min, r.max, 0.5f, 0xFFFFFFFF, text, 3);
    }
}
