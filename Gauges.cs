using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;

namespace SayaBar;

// Jauges de job façon DelvUI. Une classe par job dans Gauges/<Job>.cs, qui implémente IJobGauge ;
// JobGauges les trouve toutes seules (réflexion) et dessine celle du job actuel.

[Serializable]
public sealed class GaugesConfig
{
    public bool Enabled = true;
    public bool HideNative = true;          // cache la jauge du jeu (JobHud*) quand la nôtre est affichée
    public float X = -1, Y = -1;            // coin haut-gauche ; -1 = position par défaut (au-dessus du cadre joueur)
    public float Scale = 1f;
}

/// <summary>Ce qu'une jauge reçoit pour se dessiner.</summary>
internal sealed class GaugeContext
{
    public required IJobGauges Gauges { get; init; }
    public required IObjectTable Objects { get; init; }
    public required IDataManager Data { get; init; }
    public required ITextureProvider Textures { get; init; }
    public required bool Preview { get; init; }   // aperçu (menu ouvert / « Tout afficher ») : valeurs animées, pas de lecture du jeu
    public required float Time { get; init; }     // secondes, pour animer l'aperçu
}

internal interface IJobGauge
{
    /// <summary>Ids de ClassJob couverts (ex. [6, 24] pour Élémentaliste + Mage blanc).</summary>
    uint[] Jobs { get; }
    /// <summary>Addons natifs à cacher quand cette jauge est affichée (ex. ["JobHudWHM0"]).</summary>
    string[] NativeAddons { get; }
    /// <summary>Taille totale à l'échelle 1 (largeur, hauteur) : sert à placer la toile.</summary>
    Vector2 Size { get; }
    /// <summary>Dessine à partir de « origin » (coin haut-gauche), à l'échelle « k ».</summary>
    void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k);
}

internal sealed class JobGauges : IDisposable
{
    internal static int MenuFrame = -10;
    private readonly Plugin plugin;
    private readonly IJobGauges jobGauges;
    private readonly IObjectTable objects;
    private readonly IDataManager data;
    private readonly ITextureProvider textures;
    private readonly IGameGui gui;
    private readonly IJobGauge[] all;
    private readonly HashSet<string> hidden = [];

    public JobGauges(Plugin plugin, IJobGauges jobGauges, IObjectTable objects, IDataManager data, ITextureProvider textures, IGameGui gui)
    {
        this.plugin = plugin; this.jobGauges = jobGauges; this.objects = objects; this.data = data; this.textures = textures; this.gui = gui;
        all = typeof(JobGauges).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(IJobGauge).IsAssignableFrom(t))
            .Select(t => (IJobGauge)Activator.CreateInstance(t)!).ToArray();
    }

    private static readonly Vector2 DefaultAnchor = new(56, 450);
    internal static Vector2 LastPos;   // position réelle (pour le menu)
    internal static Vector2 LastSize;  // taille réelle ; zéro tant qu'aucune jauge n'a été dessinée

    /// <summary>La jauge vue par le mode placement et par les réglages « tout le bloc ».</summary>
    internal static Placement.Item Item(GaugesConfig c) => new()
    {
        Key = "gauge", Label = Loc.T("Jauge de job"), Group = Placement.Combat,
        Min = LastPos, Max = LastPos + LastSize, Anchor = LastPos,
        SetAnchor = p => { c.X = p.X; c.Y = p.Y; },
        Resize = f => c.Scale = Math.Clamp(c.Scale * f, 0.5f, 3f),
        Reset = () => { c.X = c.Y = -1; },
        SizeText = () => $"{c.Scale * 100:0} %",
    };

    internal IJobGauge? For(uint job) => all.FirstOrDefault(g => g.Jobs.Contains(job));

    public void Draw(bool unlocked)
    {
        var cfg = plugin.Cfg.Gauges;
        var job = objects.LocalPlayer?.ClassJob.RowId ?? 0;
        var gauge = cfg.Enabled ? For(job) : null;

        // jauge native : cachée seulement si la nôtre est dessinée, réaffichée sinon
        var want = gauge != null && cfg.HideNative ? gauge.NativeAddons : [];
        foreach (var a in hidden.Except(want).ToArray()) { Style.SetNativeVisible(gui, a, true); hidden.Remove(a); }
        foreach (var a in want) { Style.SetNativeVisible(gui, a, false); hidden.Add(a); }

        if (gauge == null) return;
        var k = Math.Clamp(cfg.Scale, 0.5f, 3f) * Style.Global;
        var baseSize = gauge.Size * k;
        var vp = ImGui.GetMainViewport();
        // Défaut = l'emplacement de la jauge dans le DelvUI de l'utilisatrice (White Mage.json : centre de l'écran + (56, 450)),
        // point qui sert de milieu du BAS de la jauge, pour tous les jobs : sous la barre d'incantation, à droite du cadre joueur.
        var basePos = cfg.X < 0 ? vp.Pos + vp.Size / 2 + DefaultAnchor - new Vector2(baseSize.X / 2, baseSize.Y) : new Vector2(cfg.X, cfg.Y);
        LastPos = basePos;                         // réglage à 100 % (menu)
        LastSize = baseSize;
        k *= UnitFrames.BlockK;                    // taille du bloc par-dessus
        var size = baseSize * UnitFrames.BlockK;
        var pos = UnitFrames.ToScreen(basePos);
        if (!unlocked && plugin.CoveredByGameWindow(pos, pos + size)) return;   // l'interface du jeu passe devant
        var preview = ImGui.GetFrameCount() - MenuFrame <= 2 || plugin.Cfg.ShowAll;
        if (Style.Canvas("###SayaGauge", pos, size, unlocked, true, out var dl, out var moved))
        {
            var ctx = new GaugeContext { Gauges = jobGauges, Objects = objects, Data = data, Textures = textures, Preview = preview, Time = (float)ImGui.GetTime() };
            gauge.Draw(ctx, dl, ImGui.GetWindowPos(), k);
            if (unlocked && Plugin.Moved(moved, pos)) { var b = UnitFrames.ToBase(moved); cfg.X = b.X; cfg.Y = b.Y; plugin.Save(); }
        }
        ImGui.End();
    }

    internal static bool DrawMenu(GaugesConfig cfg)
    {
        MenuFrame = ImGui.GetFrameCount();
        var changed = false;
        var en = cfg.Enabled;
        if (ImGui.Checkbox(Loc.T("Afficher la jauge de job"), ref en)) { cfg.Enabled = en; changed = true; }
        var hn = cfg.HideNative;
        if (ImGui.Checkbox(Loc.T("Cacher la jauge du jeu"), ref hn)) { cfg.HideNative = hn; changed = true; }
        var k = cfg.Scale;
        if (ImGui.SliderFloat(Loc.T("Échelle##jauge"), ref k, 0.5f, 3f, "%.2f")) { cfg.Scale = k; changed = true; }
        if (Style.PosControl("##jauge", ref cfg.X, ref cfg.Y, LastPos)) changed = true;
        if (ImGui.Button(Loc.T("Remettre à la place par défaut##jauge"))) { cfg.X = cfg.Y = -1; changed = true; }
        return changed;
    }

    public void Dispose()
    {
        foreach (var a in hidden) Style.SetNativeVisible(gui, a, true);
        hidden.Clear();
    }
}

internal static partial class Loc
{
    private static readonly Dictionary<string, (string en, string ja, string de)> GaugesTexts = new()
    {
        ["Jauges de job"] = ("Job gauges", "ジョブゲージ", "Jobleisten"),
        ["Afficher la jauge de job"] = ("Show the job gauge", "ジョブゲージを表示", "Jobleiste anzeigen"),
        ["Cacher la jauge du jeu"] = ("Hide the game's gauge", "ゲームのゲージを隠す", "Spieleigene Leiste ausblenden"),
        ["Échelle"] = ("Scale", "拡大率", "Skalierung"),
        ["Position (X, Y)"] = ("Position (X, Y)", "位置 (X, Y)", "Position (X, Y)"),
        ["Remettre à la place par défaut"] = ("Reset to the default position", "初期位置に戻す", "Auf Standardposition zurücksetzen"),
    };
}
