using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;

namespace SayaBar;

// Cadres d'unité façon DelvUI : joueur, cible, cible de la cible (PV, mana, incantation, buffs/débuffs).
// À REMPLIR (phase 1). Contrat avec Plugin.cs : Draw(unlocked) chaque image, DrawMenu(cfg) dans le menu, Dispose().

[Serializable]
public sealed class UnitsConfig
{
    public bool Enabled = true;
}

internal sealed class UnitFrames : IDisposable
{
    private readonly Plugin plugin;
    private readonly IObjectTable objects;
    private readonly ITargetManager targets;
    private readonly IDataManager data;
    private readonly ITextureProvider textures;
    private readonly IGameGui gui;
    private readonly ICondition condition;

    public UnitFrames(Plugin plugin, IObjectTable objects, ITargetManager targets, IDataManager data, ITextureProvider textures,
        IGameGui gui, ICondition condition)
    {
        this.plugin = plugin; this.objects = objects; this.targets = targets; this.data = data; this.textures = textures;
        this.gui = gui; this.condition = condition;
    }

    public void Draw(bool unlocked)
    {
        var cfg = plugin.Cfg.Units;
        if (!cfg.Enabled) return;
    }

    /// <summary>Section du menu ; renvoie true si un réglage a changé (le plugin sauvegarde).</summary>
    internal static bool DrawMenu(UnitsConfig cfg)
    {
        var changed = false;
        var en = cfg.Enabled;
        if (ImGui.Checkbox(Loc.T("Afficher les cadres joueur / cible"), ref en)) { cfg.Enabled = en; changed = true; }
        return changed;
    }

    public void Dispose() { }
}

internal static partial class Loc
{
    private static readonly Dictionary<string, (string en, string ja, string de)> UnitsTexts = new()
    {
        ["Cadres joueur / cible"] = ("Player / target frames", "プレイヤー／ターゲット", "Spieler / Ziel"),
        ["Afficher les cadres joueur / cible"] = ("Show player / target frames", "プレイヤー／ターゲット枠を表示", "Spieler-/Zielrahmen anzeigen"),
    };
}
