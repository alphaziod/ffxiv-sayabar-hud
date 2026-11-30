using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;

namespace SayaBar;

// Extras façon DelvUI : recharges du groupe (gros cooldowns des alliés), barre de Limite, compte à rebours du pull.
// À REMPLIR (phase 3). Contrat avec Plugin.cs : Draw(unlocked) chaque image, DrawMenu(cfg) dans le menu, Dispose().

[Serializable]
public sealed class ExtrasConfig
{
    public bool Enabled = true;
}

internal sealed class Extras : IDisposable
{
    internal static int MenuFrame = -10;
    private readonly Plugin plugin;
    private readonly IObjectTable objects;
    private readonly IPartyList party;
    private readonly IDataManager data;
    private readonly ITextureProvider textures;
    private readonly IGameGui gui;
    private readonly ICondition condition;
    private readonly IGameInteropProvider interop;
    private readonly IPluginLog log;

    public Extras(Plugin plugin, IObjectTable objects, IPartyList party, IDataManager data, ITextureProvider textures, IGameGui gui,
        ICondition condition, IGameInteropProvider interop, IPluginLog log)
    {
        this.plugin = plugin; this.objects = objects; this.party = party; this.data = data; this.textures = textures; this.gui = gui;
        this.condition = condition; this.interop = interop; this.log = log;
    }

    public void Draw(bool unlocked)
    {
        var cfg = plugin.Cfg.Extras;
        if (!cfg.Enabled) return;
    }

    internal static bool DrawMenu(ExtrasConfig cfg)
    {
        MenuFrame = ImGui.GetFrameCount();
        var changed = false;
        var en = cfg.Enabled;
        if (ImGui.Checkbox(Loc.T("Afficher les extras"), ref en)) { cfg.Enabled = en; changed = true; }
        return changed;
    }

    public void Dispose() { }
}

internal static partial class Loc
{
    private static readonly Dictionary<string, (string en, string ja, string de)> ExtrasTexts = new()
    {
        ["Extras (recharges, Limite, pull)"] = ("Extras (cooldowns, limit break, pull)", "その他（リキャスト・リミット・カウント）", "Extras (Abklingzeiten, Limitrausch, Pull)"),
        ["Afficher les extras"] = ("Show extras", "その他を表示", "Extras anzeigen"),
    };
}
