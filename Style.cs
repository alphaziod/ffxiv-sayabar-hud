using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace SayaBar;

// Style commun « façon DelvUI » : barres plates, bordure noire fine, texte gras avec contour noir.
// Les couleurs de job sont celles de DelvUI (sa config par défaut), pour que l'œil ne voie pas la différence.
internal static class Style
{
    // ---------- Couleurs (ImGui : 0xAABBGGRR) ----------

    internal static uint Col(float r, float g, float b, float a = 1f) =>
        ((uint)(Math.Clamp(a, 0, 1) * 255) << 24) | ((uint)(Math.Clamp(b, 0, 1) * 255) << 16)
        | ((uint)(Math.Clamp(g, 0, 1) * 255) << 8) | (uint)(Math.Clamp(r, 0, 1) * 255);

    internal static uint WithAlpha(uint col, float a) => (col & 0x00FFFFFF) | ((uint)(Math.Clamp(a, 0, 1) * 255) << 24);

    internal static readonly uint Black = 0xFF000000;
    internal static readonly uint Empty = Col(0, 0, 0, 0.5f);            // fond d'une barre vide (DelvUI EmptyColor)
    internal static readonly uint EmptyFrame = Col(0, 0, 0, 0.95f);      // fond d'un cadre d'unité (DelvUI EmptyUnitFrameColor)
    internal static readonly uint PartialFill = Col(0.706f, 0.706f, 0.706f);
    internal static readonly uint NpcHostile = Col(0.914f, 0.016f, 0.016f);
    internal static readonly uint NpcNeutral = Col(0.855f, 0.616f, 0.180f);
    internal static readonly uint NpcFriendly = Col(0.388f, 0.675f, 0.055f);
    internal static readonly uint Mana = Col(0.282f, 0.565f, 0.902f);
    internal static readonly uint Shield = Col(1f, 1f, 0f, 0.6f);
    internal static readonly uint CastFill = Col(0.271f, 0.706f, 0.976f);
    internal static readonly uint CastInterruptible = Col(1f, 0.341f, 0.788f);

    // Couleur de job façon DelvUI, par id de ClassJob ; classes de base = couleur du job.
    internal static uint JobColor(uint job) => job switch
    {
        1 or 19 => Col(0.659f, 0.824f, 0.902f),   // GLA PLD
        3 or 21 => Col(0.812f, 0.149f, 0.129f),   // MRD WAR
        32 => Col(0.820f, 0.149f, 0.800f),        // DRK
        37 => Col(0.475f, 0.427f, 0.188f),        // GNB
        6 or 24 => Col(1f, 0.941f, 0.863f),       // CNJ WHM
        28 => Col(0.525f, 0.341f, 1f),            // SCH
        33 => Col(1f, 0.906f, 0.290f),            // AST
        40 => Col(0.565f, 0.690f, 1f),            // SGE
        2 or 20 => Col(0.839f, 0.612f, 0f),       // PGL MNK
        4 or 22 => Col(0.255f, 0.392f, 0.804f),   // LNC DRG
        29 or 30 => Col(0.686f, 0.098f, 0.392f),  // ROG NIN
        34 => Col(0.894f, 0.427f, 0.016f),        // SAM
        39 => Col(0.588f, 0.353f, 0.565f),        // RPR
        41 => Col(0.063f, 0.510f, 0.063f),        // VPR
        5 or 23 => Col(0.569f, 0.729f, 0.369f),   // ARC BRD
        31 => Col(0.431f, 0.882f, 0.839f),        // MCH
        38 => Col(0.886f, 0.690f, 0.686f),        // DNC
        7 or 25 => Col(0.647f, 0.475f, 0.839f),   // THM BLM
        26 or 27 => Col(0.176f, 0.608f, 0.471f),  // ACN SMN
        35 => Col(0.910f, 0.482f, 0.482f),        // RDM
        42 => Col(0.988f, 0.573f, 0.882f),        // PCT
        36 => Col(0f, 0.725f, 0.969f),            // BLU
        _ => NpcFriendly,
    };

    /// <summary>Échelle globale de tout SayaBar (Config.GlobalScale), mise à jour par Plugin à chaque image.</summary>
    internal static float Global = 1f;

    // ---------- Mise en page du menu : sections titrées, libellé à gauche, réglage à droite ----------

    private static readonly System.Numerics.Vector4 Accent = new(0.40f, 0.78f, 1f, 1f);

    internal static void Section(string title)
    {
        ImGui.Spacing();
        ImGui.Spacing();
        ImGui.TextColored(Accent, title.ToUpperInvariant());
        ImGui.Separator();
        ImGui.Spacing();
    }

    internal static bool BeginForm(string id)
    {
        if (!ImGui.BeginTable(id, 2, ImGuiTableFlags.SizingStretchProp)) return false;
        ImGui.TableSetupColumn("##l", ImGuiTableColumnFlags.WidthFixed, 280f * Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("##r", ImGuiTableColumnFlags.WidthStretch);
        return true;
    }

    /// <summary>Nouvelle ligne : libellé à gauche, puis le réglage qui suit prend toute la largeur de droite.</summary>
    internal static void Row(string label)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        ImGui.TableNextColumn();
        ImGui.SetNextItemWidth(-1);
    }

    internal static bool CheckRow(string label, string id, ref bool value)
    {
        Row(label);
        return ImGui.Checkbox(id, ref value);
    }

    /// <summary>Taille affichée en % (1.00 = 100 %).</summary>
    internal static bool PercentRow(string label, string id, ref float value, float min, float max)
    {
        Row(label);
        var pct = value * 100f;
        if (!ImGui.SliderFloat(id, ref pct, min * 100f, max * 100f, "%.0f %%")) return false;
        value = pct / 100f;
        return true;
    }

    /// <summary>Position X / Y à la main (glisser ou taper). Affiche la position réelle à l'écran même quand X/Y = -1 (défaut).</summary>
    internal static bool PosControl(string id, ref float x, ref float y, Vector2 current, bool label = true)
    {
        var p = x < 0 ? current : new Vector2(x, y);
        if (!ImGui.DragFloat2((label ? Loc.T("Position (X, Y)") : "") + id, ref p, 1f, 0f, 8000f, "%.0f")) return false;
        x = p.X; y = p.Y;
        return true;
    }

    // ---------- Dessin ----------

    private static readonly Vector2[] Outline8 =
        [new(-1, -1), new(0, -1), new(1, -1), new(-1, 0), new(1, 0), new(-1, 1), new(0, 1), new(1, 1)];

    /// <summary>Texte gras avec contour noir 1 px (le texte DelvUI).</summary>
    internal static void Text(ImDrawListPtr dl, float size, Vector2 pos, uint col, string txt)
    {
        var font = ImGui.GetFont();
        var shadow = WithAlpha(Black, ((col >> 24) & 0xFF) / 255f);
        foreach (var o in Outline8)
            dl.AddText(font, size, pos + o, shadow, txt);
        dl.AddText(font, size, pos, col, txt);
    }

    // Même police (Expressway) à une autre taille : les largeurs sont proportionnelles, on mesure avec la police courante.
    internal static Vector2 TextSize(float size, string txt) => ImGui.CalcTextSize(txt) * (size / ImGui.GetFontSize());

    /// <summary>Texte aligné dans un rectangle : h = 0 gauche, 0.5 centre, 1 droite (vertical toujours centré).</summary>
    internal static void TextIn(ImDrawListPtr dl, float size, Vector2 min, Vector2 max, float h, uint col, string txt, float pad = 4)
    {
        var ts = TextSize(size, txt);
        var x = min.X + pad + (max.X - min.X - 2 * pad - ts.X) * h;
        Text(dl, size, new Vector2(MathF.Round(x), MathF.Round(min.Y + (max.Y - min.Y - ts.Y) / 2)), col, txt);
    }

    /// <summary>Barre plate : fond, remplissage (0..1, de gauche à droite), bordure noire 1 px.</summary>
    internal static void Bar(ImDrawListPtr dl, Vector2 min, Vector2 max, float fill, uint fillCol, uint? bg = null, bool border = true)
    {
        dl.AddRectFilled(min, max, bg ?? Empty);
        fill = Math.Clamp(float.IsFinite(fill) ? fill : 0, 0, 1);
        if (fill > 0) Gradient(dl, min, new Vector2(min.X + (max.X - min.X) * fill, max.Y), fillCol);
        if (border) dl.AddRect(min, max, Black, 0f, ImDrawFlags.None, 1f);
    }

    /// <summary>Remplissage avec un léger dégradé vertical (plus sombre en haut), comme les barres de DelvUI.</summary>
    internal static void Gradient(ImDrawListPtr dl, Vector2 min, Vector2 max, uint col)
    {
        var a = col & 0xFF000000;
        uint Tone(int shift, float scale, float offset) =>
            (uint)MathF.Round(((col >> shift) & 255) * scale + offset) << shift;
        var top = a | Tone(16, .70f, 0) | Tone(8, .70f, 0) | Tone(0, .70f, 0);
        var bottom = a | Tone(16, .90f, 25.5f) | Tone(8, .90f, 25.5f) | Tone(0, .90f, 25.5f);
        dl.AddRectFilledMultiColor(min, max, top, top, bottom, bottom);
    }

    /// <summary>Petite case pleine/vide (charges, piles) façon DelvUI.</summary>
    internal static void Chunk(ImDrawListPtr dl, Vector2 min, Vector2 max, bool on, uint col, float partial = 0)
    {
        dl.AddRectFilled(min, max, Empty);
        if (on) Gradient(dl, min, max, col);
        else if (partial > 0) Gradient(dl, min, new Vector2(min.X + (max.X - min.X) * Math.Clamp(partial, 0, 1), max.Y), PartialFill);
        dl.AddRect(min, max, Black, 0f, ImDrawFlags.None, 1f);
    }

    /// <summary>Icône de statut (buff/débuff) : image du jeu, bordure, durée en bas, piles en haut à droite.</summary>
    internal static void StatusIcon(ImDrawListPtr dl, ITextureProvider textures, uint icon, Vector2 pos, Vector2 size,
        float secondsLeft, int stacks, uint border = 0xFF000000, float fontSize = 0)
    {
        if (icon == 0 || !textures.TryGetFromGameIcon(new GameIconLookup(icon), out var tex)) return;
        if (!tex.TryGetWrap(out var wrap, out _) || wrap == null) return;
        var max = pos + size;
        dl.AddImage(wrap.Handle, pos, max, Plugin.StatusUv0, Plugin.StatusUv1);
        dl.AddRect(pos, max, border, 0f, ImDrawFlags.None, 1f);
        var fs = fontSize > 0 ? fontSize : MathF.Max(10, size.Y * 0.55f);
        if (secondsLeft > 0.05f)
        {
            var t = secondsLeft >= 60 ? $"{(int)(secondsLeft / 60)}m" : $"{(int)MathF.Ceiling(secondsLeft)}";
            var ts = TextSize(fs, t);
            Text(dl, fs, new Vector2(pos.X + (size.X - ts.X) / 2, max.Y - ts.Y * 0.75f), 0xFFFFFFFF, t);
        }
        if (stacks > 1)
        {
            var t = stacks.ToString();
            var ts = TextSize(fs * 0.85f, t);
            Text(dl, fs * 0.85f, new Vector2(max.X - ts.X - 1, pos.Y - 1), 0xFFFFFFFF, t);
        }
    }

    internal static string Short(uint v) =>
        v >= 1_000_000 ? $"{v / 1_000_000f:0.0}M" : v >= 10_000 ? $"{v / 1000f:0.0}K" : v.ToString();

    /// <summary>
    /// Fenêtre ImGui transparente qui sert de toile (sans fond, sans titre, sans voler le focus) ; renvoie sa liste de dessin.
    /// Hors édition, elle laisse passer les clics. En édition (unlocked), elle est déplaçable et renvoie sa nouvelle position.
    /// </summary>
    internal static bool Canvas(string id, Vector2 pos, Vector2 size, bool unlocked, bool clickThrough, out ImDrawListPtr dl, out Vector2 newPos)
    {
        ImGui.SetNextWindowPos(pos, unlocked ? ImGuiCond.Appearing : ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, unlocked ? 1f : 0f);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, unlocked ? 0x80603010u : 0u);
        ImGui.PushStyleColor(ImGuiCol.Border, 0xFF40C8FFu);
        var flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar
                    | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings
                    | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoNav;
        if (!unlocked) flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBackground;
        if (!unlocked && clickThrough) flags |= ImGuiWindowFlags.NoInputs;
        var open = ImGui.Begin(id, flags);
        ImGui.PopStyleColor(2);
        ImGui.PopStyleVar(2);
        dl = ImGui.GetWindowDrawList();
        newPos = ImGui.GetWindowPos();
        return open;
    }

    // ---------- Masquer un élément du HUD natif (comme l'option de DelvUI) ----------

    /// <summary>Cache (ou réaffiche) un élément du HUD du jeu, par nom d'addon (ex. « _CastBar », « JobHudWHM0 »).</summary>
    internal static unsafe void SetNativeVisible(IGameGui gui, string addon, bool visible)
    {
        var a = (AtkUnitBase*)gui.GetAddonByName(addon).Address;
        if (a == null || a->IsVisible == visible) return;
        a->IsVisible = visible;
    }
}
