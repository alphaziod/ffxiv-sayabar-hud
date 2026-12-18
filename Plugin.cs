using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Configuration;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace SayaBar;

public enum Visibility { Toujours, EnCombat, HorsCombat }
public enum LabelCorner { HautGauche, HautDroite, BasGauche, BasDroite }

[Serializable]
public sealed class BarConfig
{
    public string Name = "Principale";
    public bool Enabled = true;
    public float X = -1, Y = -1;              // -1 = centré, en bas
    public float IconSize = 56;
    public float Spacing = 3;
    public float BackgroundAlpha = 0.70f;
    public bool ShowKeybinds = true;
    public float KeybindScale = 0.85f;
    public LabelCorner KeybindCorner = LabelCorner.HautGauche;
    public bool ShowCooldownNumbers = true;
    public bool ShowTooltips = true;
    public bool HideBehindGameWindows = true;
    public Visibility Visibility = Visibility.Toujours;
    // Une ligne par rangée : "1:1-6, 2:1-6", "3:1-12", "_" = case vide.
    // Pas de valeur par défaut ici : Newtonsoft AJOUTERAIT les rangées du fichier à celles-ci.
    public List<string> Rows = [];

    internal static readonly string[] NativeLayout = ["3:1-12", "1:1-6, 2:1-6", "1:7-12, 2:7-12"];
    internal static BarConfig Default() => new() { Rows = [.. NativeLayout] };
}

[Serializable]
public sealed class Config : IPluginConfiguration
{
    public int Version { get; set; } = 3;
    public bool Locked = true;           // un seul verrou pour toutes les configs (lu et écrit dans la générale)
    [Newtonsoft.Json.JsonIgnore]
    public bool ShowAll;                 // « Aperçu de placement » : jamais enregistré, donc jamais allumé au démarrage
    public List<BarConfig> Bars = [];   // rempli après chargement (même raison que Rows)
    public PartyConfig Party = new();
    public BossConfig Boss = new();
    public UnitsConfig Units = new();
    public float GlobalScale = 1f;       // agrandit / rétrécit tout SayaBar d'un coup
    public GaugesConfig Gauges = new();
    public ExtrasConfig Extras = new();
}

internal readonly record struct Cell(uint Bar, uint Slot, bool Empty);

public sealed unsafe partial class Plugin : IDalamudPlugin
{
    private const string Cmd = "/sayabar";
    internal readonly IDalamudPluginInterface Pi;
    private readonly ITextureProvider textures;
    private readonly IFramework framework;
    private readonly ICommandManager commands;
    private readonly ICondition condition;
    private readonly IGameGui gameGui;
    private readonly IClientState clientState;
    private readonly IPluginLog log;
    /// <summary>Config utilisée maintenant : la générale, ou celle du job joué s'il en a une (voir JobProfiles).</summary>
    internal Config Cfg { get; private set; }
    private readonly Config general;
    internal readonly JobProfiles Jobs;
    private readonly IObjectTable objects;
    private readonly WindowSystem windows = new("SayaBar");
    private readonly ConfigWindow configWindow;
    internal readonly PartyFrames Party;
    internal readonly BossBar Boss;
    internal readonly UnitFrames Units;
    internal readonly JobGauges Gauges;
    internal readonly Extras Extras;
    private readonly IFontHandle? frameFont;
    private readonly IFontHandle? font;   // Expressway (copie privée), sinon la police du jeu
    private readonly Diag diag;
    private (uint bar, uint slot)? pendingClick;
    private readonly HashSet<string> loggedHints = [];
    private readonly Dictionary<string, List<List<Cell>>> layoutCache = [];
    private readonly List<(Vector2 min, Vector2 max)> gameWindows = [];
    // vrai quand la souris survole une fenêtre du jeu : nos fenêtres laissent alors passer le clic
    internal bool MouseOverGameWindow { get; private set; }

    public Plugin(IDalamudPluginInterface pluginInterface, ITextureProvider textureProvider, IFramework framework,
        ICommandManager commandManager, ICondition condition, IGameGui gameGui, IClientState clientState, IPluginLog log,
        IPartyList partyList, IObjectTable objectTable, ITargetManager targetManager, IDataManager dataManager,
        IToastGui toastGui, IKeyState keyState, IJobGauges jobGauges, IGameInteropProvider interop)
    {
        Pi = pluginInterface;
        textures = textureProvider;
        this.framework = framework;
        commands = commandManager;
        this.condition = condition;
        this.gameGui = gameGui;
        this.clientState = clientState;
        this.log = log;
        Loc.Lang = Pi.UiLanguage;
        Pi.LanguageChanged += OnLanguageChanged;
        Cfg = general = LoadConfig();
        objects = objectTable;
        Jobs = new JobProfiles(Path.Combine(Pi.GetPluginConfigDirectory(), "jobs"), dataManager, log);
        Party = new PartyFrames(this, partyList, objectTable, targetManager, textureProvider, dataManager);
        Boss = new BossBar(this, objectTable, dataManager, condition, textureProvider);
        Units = new UnitFrames(this, objectTable, targetManager, dataManager, textureProvider, gameGui, condition);
        Gauges = new JobGauges(this, jobGauges, objectTable, dataManager, textureProvider, gameGui);
        Extras = new Extras(this, objectTable, partyList, dataManager, textureProvider, gameGui, condition, interop, log);
        font = LoadDelvUIFont(18);
        frameFont = LoadDelvUIFont(24);   // textes des cadres et jauges : net en grand, comme DelvUI
        diag = new Diag(toastGui, keyState, targetManager, log, condition, clientState,
            Path.Combine(Pi.ConfigDirectory.Parent!.FullName, "SayaBar.etat.json"));

        configWindow = new ConfigWindow(this);
        windows.AddWindow(configWindow);
        Pi.UiBuilder.Draw += Draw;
        Pi.UiBuilder.OpenConfigUi += ToggleConfig;
        Pi.UiBuilder.OpenMainUi += ToggleConfig;
        framework.Update += OnUpdate;
        commands.AddHandler(Cmd, new CommandInfo((_, _) => ToggleConfig()) { HelpMessage = "Ouvre le menu de SayaBar." });

        // Rechargement à chaud (nouvelle version) : le menu se rouvre s'il était ouvert avant.
        var reopen = ReopenMarker;
        if (File.Exists(reopen)) { configWindow.IsOpen = true; File.Delete(reopen); }
    }

    private string ReopenMarker => Path.Combine(Pi.GetPluginConfigDirectory(), "menu-ouvert");

    private static float Clamp(float v, float min, float max, float fallback) =>
        float.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;

    // Police de DelvUI, lue directement dans son dossier (pas de copie). Absente : police normale.
    private IFontHandle? LoadDelvUIFont(float sizePx)
    {
        try
        {
            // Expressway n'est PAS distribuée avec SayaBar (licence Typodermic : pas d'inclusion dans un logiciel).
            // Si DelvUI est installé, on en garde une copie privée dans le dossier de config (jamais publiée),
            // pour la garder après la désinstallation de DelvUI. Sinon : la police du jeu (Axis), via Dalamud.
            var cache = Path.Combine(Pi.GetPluginConfigDirectory(), "Expressway.ttf");
            var root = Path.GetFullPath(Path.Combine(Pi.ConfigDirectory.Parent!.Parent!.FullName, "installedPlugins", "DelvUI"));
            var found = Directory.Exists(root)
                ? Directory.GetFiles(root, "Expressway.ttf", SearchOption.AllDirectories).OrderByDescending(f => f).FirstOrDefault()
                : null;
            if (found != null && !File.Exists(cache))
            {
                try { File.Copy(found, cache); } catch (Exception e) { log.Warning(e, "[SayaBar] copie privée de la police impossible"); }
            }
            var path = File.Exists(cache) ? cache : found;
            if (path == null)
            {
                log.Info("[SayaBar] Expressway absente : police du jeu (Axis).");
                return Pi.UiBuilder.FontAtlas.NewGameFontHandle(new Dalamud.Interface.GameFonts.GameFontStyle(
                    Dalamud.Interface.GameFonts.GameFontFamily.Axis, sizePx));
            }
            log.Info($"[SayaBar] police : {path}");
            return Pi.UiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(tk =>
                tk.AddFontFromFile(path, new SafeFontConfig
                {
                    SizePx = sizePx,
                    // latin + accents + Latin étendu A (œ…) + ponctuation (… « »), terminé par 0
                    GlyphRanges = [0x0020, 0x00FF, 0x0100, 0x017F, 0x2000, 0x206F, 0],
                })));
        }
        catch (Exception e)
        {
            log.Warning(e, "[SayaBar] police DelvUI non chargée");
            return null;
        }
    }

    private Config LoadConfig()
    {
        try
        {
            if (Pi.GetPluginConfig() is Config c && c.Version >= 2 && c.Bars.Count > 0)
            {
                Sanitize(c);
                if (c.Version < 3)
                {
                    // v3 : une seule case « Tout afficher » remplace les aperçus séparés
                    c.ShowAll = c.Boss.Preview || c.Party.Preview != 0;
                    c.Boss.Preview = false;
                    c.Party.Preview = 0;
                    c.Version = 3;
                    Pi.SavePluginConfig(c);
                }
                return c;
            }
        }
        catch (Exception e)
        {
            log.Warning(e, "SayaBar : config illisible, valeurs par défaut.");
        }
        return new Config { Bars = [BarConfig.Default()] };
    }

    /// <summary>Valeurs hors bornes ramenées dans les bornes (config générale et configs de job).</summary>
    internal static void Sanitize(Config c)
    {
        foreach (var b in c.Bars)
            if (b.Rows.Count == 0) b.Rows = [.. BarConfig.NativeLayout];
        foreach (var b in c.Bars)
        {
            b.IconSize = Clamp(b.IconSize, 16, 160, 56);
            b.Spacing = Clamp(b.Spacing, 0, 40, 3);
            b.BackgroundAlpha = Clamp(b.BackgroundAlpha, 0, 1, 0.7f);
            b.KeybindScale = Clamp(b.KeybindScale, 0.3f, 3, 0.85f);
        }
        c.Boss.Scale = Clamp(c.Boss.Scale, 0.6f, 3, 1.4f);
        c.Boss.Width = Clamp(c.Boss.Width, 200, 4000, 800);
        c.Boss.Height = Clamp(c.Boss.Height, 4, 80, 36);
        foreach (var l in new[] { c.Party.Light, c.Party.Full, c.Party.Raid })
        {
            l.Width = Clamp(l.Width, 100, 800, 240);
            l.RowHeight = Clamp(l.RowHeight, 16, 120, 40);
        }
    }

    // Vrai quand le menu a choisi la config éditée : le changement de job ne la remplace pas avant la fermeture.
    private bool editing;

    /// <summary>Changement de job : sa config s'il en a une, sinon la générale (config de base).</summary>
    private void FollowJob()
    {
        var job = objects.LocalPlayer?.ClassJob.RowId ?? 0;
        if (job == 0 || job == Jobs.CurrentJob) return;   // 0 = écran de chargement : on garde la config en place
        Jobs.CurrentJob = job;
        if (!editing) UseConfigOf(job);
    }

    /// <summary>Met en place la config du job (0 = générale) ; un job sans config prend la générale.</summary>
    private void UseConfigOf(uint job)
    {
        var own = job != 0 ? Jobs.Get(job) : null;
        var next = own ?? general;
        var id = own != null ? job : 0u;
        if (ReferenceEquals(next, Cfg) && id == Jobs.ActiveJob) return;
        next.Locked = general.Locked; // verrou commun à toutes les configs
        // l'aperçu reste dans le même état en changeant de config
        next.ShowAll = Cfg.ShowAll;
        Cfg = next;
        Jobs.ActiveJob = id;
        layoutCache.Clear();
        log.Information("[SayaBar] config utilisée : {0}", id != 0 ? Jobs.Name(id) : "générale");
    }

    /// <summary>Verrou commun à toutes les configs : enregistré dans la générale, recopié dans celle utilisée.</summary>
    internal void SetLocked(bool locked)
    {
        Cfg.Locked = general.Locked = locked;
        Save();
        if (!ReferenceEquals(Cfg, general)) Pi.SavePluginConfig(general);
    }

    /// <summary>Menu : éditer (et voir à l'écran) la config de ce job, ou la générale (0).</summary>
    internal void EditConfigOf(uint job)
    {
        editing = true;
        UseConfigOf(job);
    }

    /// <summary>Menu fermé : retour à la config du job joué.</summary>
    internal void StopEditing()
    {
        editing = false;
        UseConfigOf(Jobs.CurrentJob);
    }

    /// <summary>Copie de la config générale pour ce job, puis on l'édite.</summary>
    internal void AddJobConfig(uint job)
    {
        if (job == 0 || Jobs.Has(job)) return;
        Jobs.Add(job, general);
        EditConfigOf(job);
    }

    internal void RemoveJobConfig(uint job)
    {
        Jobs.Remove(job);
        EditConfigOf(0);
    }

    public void Dispose()
    {
        try { if (configWindow.IsOpen) File.WriteAllText(ReopenMarker, ""); } catch { /* pas grave : le menu restera fermé */ }
        commands.RemoveHandler(Cmd);
        framework.Update -= OnUpdate;
        Pi.UiBuilder.OpenMainUi -= ToggleConfig;
        Pi.UiBuilder.OpenConfigUi -= ToggleConfig;
        Pi.UiBuilder.Draw -= Draw;
        Pi.LanguageChanged -= OnLanguageChanged;
        windows.RemoveAllWindows();
        font?.Dispose();
        frameFont?.Dispose();
        diag.Dispose();
        Units.Dispose();
        Gauges.Dispose();
        Extras.Dispose();
    }

    internal void Save()
    {
        layoutCache.Clear();
        if (Jobs.ActiveJob != 0) Jobs.Save(Jobs.ActiveJob, Cfg);
        else Pi.SavePluginConfig(Cfg);
    }

    private void ToggleConfig() => configWindow.Toggle();

    private static void OnLanguageChanged(string lang) => Loc.Lang = lang;

    // Les actions se lancent sur le thread du jeu, comme une touche de barre native.
    private void OnUpdate(IFramework _)
    {
        FollowJob();
        Party.Update();
        Units.Update();
        UpdateHotbarEdits();
        if (pendingClick is not { } c) return;
        pendingClick = null;
        if (ShouldHide()) return;                       // déconnexion, zone, cinématique : clic jeté
        var hb = RaptureHotbarModule.Instance();
        if (hb != null && hb->ModuleReady) hb->ExecuteSlotById(c.bar, c.slot);
    }

    private bool ShouldHide() =>
        !clientState.IsLoggedIn || gameGui.GameUiHidden
        || condition[ConditionFlag.OccupiedInCutSceneEvent] || condition[ConditionFlag.WatchingCutscene]
        || condition[ConditionFlag.WatchingCutscene78] || condition[ConditionFlag.BetweenAreas]
        || condition[ConditionFlag.BetweenAreas51] || condition[ConditionFlag.CreatingCharacter];

    // ---------- Grille ----------

    internal static List<List<Cell>> ParseRows(IEnumerable<string> rows, List<string>? errors = null)
    {
        var result = new List<List<Cell>>();
        var n = 0;
        foreach (var row in rows)
        {
            n++;
            var cells = new List<Cell>();
            foreach (var raw in row.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries))
            {
                var tok = raw.Trim();
                if (tok is "_" or "-") { cells.Add(new Cell(0, 0, true)); continue; }
                var p = tok.Split(':');
                if (p.Length == 2 && uint.TryParse(p[0], out var bar) && bar is >= 1 and <= 10)
                {
                    var range = p[1].Split('-');
                    if (range.Length is 1 or 2 && uint.TryParse(range[0], out var a) && a is >= 1 and <= 12)
                    {
                        var b = a;
                        if (range.Length == 2 && !(uint.TryParse(range[1], out b) && b is >= 1 and <= 12)) b = 0;
                        if (b != 0)
                        {
                            var step = b >= a ? 1 : -1;
                            for (var s = (int)a; ; s += step)
                            {
                                cells.Add(new Cell(bar - 1, (uint)s - 1, false));
                                if (s == (int)b) break;
                            }
                            continue;
                        }
                    }
                }
                errors?.Add(Loc.F("rangée {0} : « {1} » n'est pas compris", n, tok));
            }
            result.Add(cells);
        }
        return result;
    }

    private List<List<Cell>> Layout(BarConfig bar)
    {
        var key = bar.Name + "\n" + string.Join("\n", bar.Rows);
        if (!layoutCache.TryGetValue(key, out var l)) layoutCache[key] = l = ParseRows(bar.Rows);
        return l;
    }

    // ---------- Dessin ----------

    private void Draw()
    {
        windows.Draw();
        diag.Sample();
        var japanese = Loc.Lang == "ja" || clientState.ClientLanguage == Dalamud.Game.ClientLanguage.Japanese;
        Style.Global = float.IsFinite(Cfg.GlobalScale) ? Math.Clamp(Cfg.GlobalScale, 0.5f, 2f) : 1f;
        using var pushed = font is { Available: true } && !japanese ? font.Push() : null;
        BeginHotbarFrame();
        if (ShouldHide()) { slotDrag = null; return; }
        var hb = RaptureHotbarModule.Instance();
        var am = ActionManager.Instance();
        var barsReady = hb != null && am != null && hb->ModuleReady;   // le groupe et le boss n'en dépendent pas
        var inCombat = condition[ConditionFlag.InCombat];
        Guard("fenêtres", CollectGameWindows);
        for (var i = 0; barsReady && i < Cfg.Bars.Count; i++)
        {
            var bar = Cfg.Bars[i];
            if (!bar.Enabled) continue;
            var editing = !Cfg.Locked || configWindow.IsOpen;
            if (!editing && bar.Visibility == Visibility.EnCombat && !inCombat) continue;
            if (!editing && bar.Visibility == Visibility.HorsCombat && inCombat) continue;
            var idx = i;
            Guard("barre", () => DrawBar(idx, bar, hb, am));
        }
        if (!barsReady) slotDrag = null;
        Guard("glisser", EndHotbarFrame);
        Guard("groupe", () => Party.Draw(!Cfg.Locked));
        Guard("boss", () => Boss.Draw(!Cfg.Locked));
        using (frameFont is { Available: true } && !japanese ? frameFont.Push() : null)
        {
            Guard("cadres", () => Units.Draw(!Cfg.Locked));
            Guard("jauges", () => Gauges.Draw(!Cfg.Locked));
        }
        Guard("extras", () => Extras.Draw(!Cfg.Locked));
    }

    private void DrawBar(int index, BarConfig bar, RaptureHotbarModule* hb, ActionManager* am)
    {
        var rows = Layout(bar);
        var cols = rows.Count == 0 ? 0 : rows.Max(r => r.Count);
        if (cols == 0) return;
        var size = bar.IconSize * ImGuiHelpers.GlobalScale * Style.Global;
        var spacing = bar.Spacing * Style.Global;
        var step = size + spacing;
        const float pad = 10f;
        var total = new Vector2(cols * step - spacing + pad * 2, rows.Count * step - spacing + pad * 2);

        var vp = ImGui.GetMainViewport();
        var pos = new Vector2(
            bar.X < 0 ? vp.Pos.X + (vp.Size.X - total.X) / 2 : bar.X,
            bar.Y < 0 ? vp.Pos.Y + vp.Size.Y * 0.78f : bar.Y);
        var unlocked = !Cfg.Locked;
        // Une fenêtre du jeu (dialogue, Journal…) touche la barre : toute la barre disparaît, pas seulement les boutons
        // recouverts (sinon 2-3 boutons restent visibles à côté). Pas de fenêtre ImGui non plus : rien ne bloque les clics.
        var covered = bar.HideBehindGameWindows && CoveredByGameWindow(pos, pos + total);
        if (covered && !unlocked) return;
        barRects.Add((pos, pos + total));
        ImGui.SetNextWindowPos(pos, unlocked ? ImGuiCond.Appearing : ImGuiCond.Always);
        ImGui.SetNextWindowSize(total, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, unlocked ? 1f : 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 5f);
        var alpha = covered ? 0u : (uint)(Math.Clamp(bar.BackgroundAlpha, 0f, 1f) * 255) << 24;
        ImGui.PushStyleColor(ImGuiCol.WindowBg, unlocked ? 0xC0603010u : alpha | 0x00101010u);
        ImGui.PushStyleColor(ImGuiCol.Border, 0xFF40C8FFu);

        var flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar
                    | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings
                    | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoNav;
        if (!unlocked) flags |= ImGuiWindowFlags.NoMove;
        if (MouseOverGameWindow) flags |= ImGuiWindowFlags.NoInputs;

        if (ImGui.Begin($"###SayaBar{index}", flags))
        {
            var origin = ImGui.GetWindowPos();
            if (unlocked && Moved(origin, new Vector2(bar.X, bar.Y)) && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
            {
                bar.X = origin.X;
                bar.Y = origin.Y;
                Save();
            }
            var dl = ImGui.GetWindowDrawList();
            if (unlocked)
                Outlined(dl, ImGui.GetFontSize(), origin + new Vector2(pad, -ImGui.GetFontSize() - 2), 0xFF40C8FF, bar.Name);
            for (var r = 0; r < rows.Count; r++)
            for (var c = 0; c < rows[r].Count; c++)
            {
                var cell = rows[r][c];
                if (cell.Empty) continue;
                var p0 = origin + new Vector2(pad + c * step, pad + r * step);
                DrawSlot(dl, bar, hb, am, cell.Bar, cell.Slot, p0, size, $"{index}_{r}_{c}", unlocked);
            }
        }
        ImGui.End();
        ImGui.PopStyleColor(2);
        ImGui.PopStyleVar(3);
    }

    private void DrawSlot(ImDrawListPtr dl, BarConfig bar, RaptureHotbarModule* hb, ActionManager* am, uint barIdx,
        uint slotIdx, Vector2 p0, float size, string id, bool unlocked)
    {
        var slot = hb->GetSlotById(barIdx, slotIdx);
        var p1 = p0 + new Vector2(size);
        if (bar.HideBehindGameWindows && CoveredByGameWindow(p0 - new Vector2(4), p1 + new Vector2(4))) return;
        if (slot == null || slot->CommandType == RaptureHotbarModule.HotbarSlotType.Empty)
        {
            if (unlocked) dl.AddRect(p0, p1, 0x60FFFFFF, 4f, ImDrawFlags.None, 1f);
            TrackSlot(dl, barIdx, slotIdx, p0, p1, unlocked, false, 0, id);
            return;
        }

        var type = slot->CommandType;
        var actionId = slot->CommandId;
        ushort modeParam = 0;
        RaptureHotbarModule.GetSlotAppearance(&type, &actionId, &modeParam, hb, slot);
        var iconId = (uint)slot->GetIconIdForSlot(type, actionId);

        if (iconId != 0 && textures.TryGetFromGameIcon(new GameIconLookup(iconId, false, true), out var tex))
        {
            // recadrage léger : on retire le liseré intégré aux icônes du jeu
            var uv0 = new Vector2(0.04f);
            dl.AddImageRounded(tex.GetWrapOrEmpty().Handle, p0, p1, uv0, Vector2.One - uv0, 0xFFFFFFFF, 4f);
        }

        TrackSlot(dl, barIdx, slotIdx, p0, p1, unlocked, true, iconId, id);
        var hovered = false;
        if (!unlocked)
        {
            ImGui.SetCursorScreenPos(p0);
            if (ImGui.InvisibleButton($"##s{id}", new Vector2(size)))
                pendingClick = (barIdx, slotIdx);
            hovered = ImGui.IsItemHovered();
        }

        var usable = slot->IsSlotUsable(type, actionId);
        var actionType = slot->GetActionTypeForSlotType(type);

        float remaining = 0, recast = 0;
        int maxCharges = 0, charges = 0;
        if (actionType is ActionType.Action or ActionType.GeneralAction or ActionType.Item or ActionType.CraftAction
            or ActionType.PetAction)
        {
            var adj = actionType == ActionType.Action ? am->GetAdjustedActionId(actionId) : actionId;
            recast = am->GetRecastTime(actionType, adj);
            var elapsed = am->GetRecastTimeElapsed(actionType, adj);
            if (actionType == ActionType.Action)
            {
                maxCharges = ActionManager.GetMaxCharges(adj, 0);
                charges = (int)am->GetCurrentCharges(adj);
            }
            if (recast > 0 && elapsed > 0)
            {
                if (maxCharges > 1)
                {
                    var per = recast / maxCharges;
                    remaining = charges >= maxCharges ? 0 : per - elapsed % per;
                }
                else
                {
                    remaining = recast - elapsed;
                }
            }
        }

        var blocked = remaining > 0.05f && (maxCharges <= 1 || charges == 0);
        if (!usable || blocked)
            dl.AddRectFilled(p0, p1, 0x99000000, 4f);

        if (remaining > 0.05f && recast > 0)
        {
            var totalCd = maxCharges > 1 ? recast / maxCharges : recast;
            var frac = Math.Clamp(remaining / totalCd, 0f, 1f);
            var center = (p0 + p1) / 2;
            var start = -MathF.PI / 2;
            dl.PushClipRect(p0, p1, true);
            var segs = Math.Max(2, (int)(48 * frac));
            var rad = size * 0.72f;
            var sweep = frac * MathF.PI * 2;
            for (var i = 0; i < segs; i++)
            {
                var a0 = start + sweep * i / segs;
                var a1 = start + sweep * (i + 1) / segs;
                dl.AddTriangleFilled(center,
                    center + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * rad,
                    center + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * rad, 0x70000000);
            }
            dl.PopClipRect();
        }

        if (slot->IsActionHighlighted(type, actionId))
        {
            // halo doré qui pulse : plusieurs contours de plus en plus larges et transparents
            var pulse = 0.5f + 0.5f * MathF.Sin((float)ImGui.GetTime() * 5f);
            for (var g = 0; g < 4; g++)
            {
                var grow = 1 + g * 2 + pulse * 2;
                var alpha = (uint)(Math.Clamp((0.85f - g * 0.2f) * (0.6f + 0.4f * pulse), 0f, 1f) * 255) << 24;
                dl.AddRect(p0 - new Vector2(grow), p1 + new Vector2(grow), alpha | 0x0040D8FFu, 5f + g, ImDrawFlags.None, 2.5f);
            }
            dl.AddRectFilled(p0, p1, ((uint)(40 + 40 * pulse) << 24) | 0x0060E0FFu, 4f);
        }
        else
        {
            dl.AddRect(p0, p1, hovered ? 0xD0FFFFFF : 0xFF000000, 4f, ImDrawFlags.None, 1f);
        }

        var fs = ImGui.GetFontSize();

        if (bar.ShowCooldownNumbers && remaining > 0.05f && recast > 2.6f && (maxCharges <= 1 || charges == 0))
        {
            var txt = remaining >= 60 ? $"{(int)Math.Ceiling(remaining / 60)}m" : $"{(int)Math.Ceiling(remaining)}";
            var big = fs * Math.Clamp(size / 38f, 1f, 1.9f);
            var ts = ImGui.CalcTextSize(txt) * (big / fs);
            Outlined(dl, big, (p0 + p1) / 2 - ts / 2, 0xFFFFFFFF, txt);
        }

        if (maxCharges > 1)
        {
            var txt = charges.ToString();
            var ts = ImGui.CalcTextSize(txt);
            Outlined(dl, fs, p1 - ts - new Vector2(4, 2), charges > 0 ? 0xFFFFFFFF : 0xFF6060FF, txt);
        }

        // Objets (potions, sacs, objets clés…) : quantité possédée en bas à droite, rouge à 0, comme la barre native.
        // Sur la barre, un objet HQ porte l'id + 1 000 000.
        if (type is RaptureHotbarModule.HotbarSlotType.Item or RaptureHotbarModule.HotbarSlotType.EventItem)
        {
            var inv = InventoryManager.Instance();
            if (inv != null)
            {
                var hq = actionId >= 1_000_000 && actionId < 2_000_000;
                var count = inv->GetInventoryItemCount(hq ? actionId - 1_000_000 : actionId, hq);
                var txt = count.ToString();
                var ts = ImGui.CalcTextSize(txt);
                Outlined(dl, fs, p1 - ts - new Vector2(4, 2), count > 0 ? 0xFFFFFFFF : 0xFF6060FF, txt);
            }
        }

        if (bar.ShowKeybinds)
        {
            var hint = slot->KeybindHintString;
            if (!string.IsNullOrEmpty(hint))
            {
                LogHintOnce(hint);
                DrawKeybind(dl, bar, hint, p0, p1, fs);
            }
        }

        if (hovered && bar.ShowTooltips)
        {
            // Texte du jeu = SeString : ExtractText retire les codes (couleur de rareté...) et garde les espaces insécables.
            var name = new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(slot->PopUpHelp.AsSpan()).ExtractText().Replace('\u00A0', ' ');
            if (!string.IsNullOrEmpty(name)) ImGui.SetTooltip(name);
        }
    }

    // ---------- Fenêtres du jeu (Journal, Personnage, Inventaire...) ----------

    // Fenêtres = addons visibles avec un cadre de fenêtre ; les éléments du HUD commencent par « _ ».
    private void CollectGameWindows()
    {
        gameWindows.Clear();
        MouseOverGameWindow = false;
        var seen = new StringBuilder();
        var mgr = RaptureAtkUnitManager.Instance();
        if (mgr == null) return;
        ref var list = ref mgr->AtkUnitManager.AllLoadedUnitsList;
        var entries = list.Entries;
        for (var i = 0; i < list.Count && i < entries.Length; i++)
        {
            var u = entries[i].Value;
            if (u == null || !u->IsVisible || u->WindowNode == null || u->RootNode == null) continue;
            var name = u->NameString;
            if (name.Length == 0 || name[0] == '_') continue;
            var min = new Vector2(u->X, u->Y);
            // taille réelle à l'écran ; le nœud racine vaut 0x0 sur certaines fenêtres (Outil de mission...)
            var size = new Vector2(u->GetScaledWidth(true), u->GetScaledHeight(true));
            if (size.X < 8 || size.Y < 8)
                size = new Vector2(u->WindowNode->AtkResNode.Width, u->WindowNode->AtkResNode.Height) * u->Scale;
            if (size.X < 8 || size.Y < 8) continue;
            gameWindows.Add((min, min + size));
            seen.Append(name).Append(' ').Append((int)min.X).Append(',').Append((int)min.Y).Append(' ')
                .Append((int)size.X).Append('x').Append((int)size.Y).Append(" | ");
        }
        var mouse = ImGui.GetMousePos();
        MouseOverGameWindow = gameWindows.Any(r => mouse.X >= r.min.X && mouse.X <= r.max.X && mouse.Y >= r.min.Y && mouse.Y <= r.max.Y);
        if (gameWindows.Count != lastWindowCount)          // journal seulement quand la liste change de taille
        {
            lastWindowCount = gameWindows.Count;
            log.Info($"[SayaBar] fenêtres du jeu : {seen}");
        }
    }

    private int lastWindowCount = -1;

    // Une erreur dans un module ne doit ni bloquer les autres ni inonder le journal (1 message / 10 s).
    private readonly Dictionary<string, DateTime> lastError = [];
    private void Guard(string what, System.Action draw)
    {
        try { draw(); }
        catch (Exception e)
        {
            if (!lastError.TryGetValue(what, out var t) || (DateTime.Now - t).TotalSeconds > 10)
            {
                lastError[what] = DateTime.Now;
                log.Error(e, $"[SayaBar] erreur dans « {what} »");
            }
        }
    }

    internal static bool Moved(Vector2 a, Vector2 b) => MathF.Abs(a.X - b.X) > 0.5f || MathF.Abs(a.Y - b.Y) > 0.5f;

    internal bool CoveredByGameWindow(Vector2 min, Vector2 max)
    {
        foreach (var (a, b) in gameWindows)
            if (min.X < b.X && max.X > a.X && min.Y < b.Y && max.Y > a.Y) return true;
        return false;
    }

    // ---------- Touches ----------

    private void LogHintOnce(string hint)
    {
        if (!loggedHints.Add(hint)) return;
        var sb = new StringBuilder();
        foreach (var r in hint.EnumerateRunes()) sb.Append($"U+{r.Value:X4} ");
        log.Info($"[SayaBar] touche « {hint} » = {sb}");
    }

    private static readonly Dictionary<string, (string mods, string key)> KeybindCache = [];

    // Le jeu écrit les modificateurs avec des glyphes spéciaux ; on les remplace par des lettres colorées.
    internal static (string mods, string key) SplitKeybind(string hint)
    {
        var mods = new StringBuilder();
        var key = new StringBuilder();
        foreach (var r in hint.EnumerateRunes())
        {
            var m = r.Value switch
            {
                0x00A2 => 'C',                                   // ¢ → Ctrl (relevé en jeu)
                0x00AA => 'A',                                   // ª → Alt  (relevé en jeu)
                >= 0x00A1 and <= 0x00BF => 'S',                  // autre glyphe de ce bloc → Maj
                >= 0xE000 and <= 0xF8FF => '?',                  // glyphe privé du jeu
                _ => '\0',
            };
            if (m == '?') continue;
            if (m != '\0') mods.Append(m);
            else key.Append(r.ToString());
        }
        return (mods.ToString(), key.ToString());
    }

    private static void DrawKeybind(ImDrawListPtr dl, BarConfig bar, string hint, Vector2 p0, Vector2 p1, float fs)
    {
        if (!KeybindCache.TryGetValue(hint, out var mk)) KeybindCache[hint] = mk = SplitKeybind(hint);
        var (mods, key) = mk;
        if (key.Length == 0 && mods.Length == 0) return;
        var tsz = fs * bar.KeybindScale;
        var k = tsz / fs;
        var modW = mods.Length == 0 ? 0 : ImGui.CalcTextSize(mods).X * k + 1;
        var keyW = ImGui.CalcTextSize(key).X * k;
        var box = new Vector2(modW + keyW + 6, tsz + 2);
        var at = bar.KeybindCorner switch
        {
            LabelCorner.HautDroite => new Vector2(p1.X - box.X - 2, p0.Y + 2),
            LabelCorner.BasGauche => new Vector2(p0.X + 2, p1.Y - box.Y - 2),
            LabelCorner.BasDroite => p1 - box - new Vector2(2),
            _ => p0 + new Vector2(2),
        };
        dl.AddRectFilled(at, at + box, 0xB0000000, 3f);
        var tp = at + new Vector2(3, 1);
        if (mods.Length > 0)
        {
            var col = mods.Contains('C') ? 0xFFFFC060u : mods.Contains('A') ? 0xFF40D0FFu : 0xFF80FF80u;
            dl.AddText(ImGui.GetFont(), tsz, tp, col, mods);
            tp.X += modW;
        }
        dl.AddText(ImGui.GetFont(), tsz, tp, 0xFFFFFFFF, key);
    }

    // Icônes d'état recadrées en carré, comme DelvUI (l'icône du jeu fait 24x32 avec un décor en haut)
    internal static readonly Vector2 StatusUv0 = new(0.10f, 0.15f), StatusUv1 = new(0.90f, 0.75f);

    private static readonly Vector2[] Outline8 =
        [new(-1, -1), new(0, -1), new(1, -1), new(-1, 0), new(1, 0), new(-1, 1), new(0, 1), new(1, 1)];

    internal static void Outlined(ImDrawListPtr dl, float size, Vector2 pos, uint col, string txt)
    {
        var font = ImGui.GetFont();
        foreach (var o in Outline8)
            dl.AddText(font, size, pos + o, 0xFF000000, txt);
        dl.AddText(font, size, pos, col, txt);
    }
}

// ---------- Menu ----------

internal sealed class ConfigWindow : Window
{
    private readonly Plugin plugin;
    private int selected;
    private readonly List<string> errors = [];

    public ConfigWindow(Plugin plugin) : base("SayaBar###SayaBarConfig")
    {
        this.plugin = plugin;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(620, 420), MaximumSize = new Vector2(1400, 1200) };
        Size = new Vector2(760, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void OnClose()
    {
        // Le verrou ne bouge pas : il ne change qu'avec sa case (déverrouiller, fermer le menu, revenir le cocher).
        plugin.Cfg.ShowAll = false;   // l'aperçu (faux groupe, faux boss…) ne reste jamais affiché en jeu
        plugin.Save();
        plugin.StopEditing();         // la config du job joué reprend sa place
    }

    public override void Draw()
    {
        var cfg = plugin.Cfg;
        var locked = cfg.Locked;
        if (ImGui.Checkbox(Loc.T("Verrouiller les barres"), ref locked)) plugin.SetLocked(locked);
        ImGui.SameLine();
        var all = cfg.ShowAll;
        if (ImGui.Checkbox(Loc.T("Aperçu de placement (faux exemples, s'éteint en fermant le menu)"), ref all))
        {
            cfg.ShowAll = all;
            if (!all) { cfg.Boss.Preview = false; cfg.Party.Preview = 0; }   // une case éteint tout
            plugin.Save();
        }
        ImGui.SameLine();
        ImGui.TextDisabled(locked ? "(déverrouille pour les glisser à la souris)" : "Glisse les barres à la souris, puis reverrouille.");
        var gs = cfg.GlobalScale * 100f;
        ImGui.SetNextItemWidth(260);
        if (ImGui.SliderFloat(Loc.T("Taille de tout SayaBar"), ref gs, 50f, 200f, "%.0f %%")) { cfg.GlobalScale = gs / 100f; plugin.Save(); }
        ImGui.SameLine();
        if (ImGui.Button(Loc.T("100 %##global"))) { cfg.GlobalScale = 1f; plugin.Save(); }
        var (edit, add, remove) = plugin.Jobs.DrawSelector();
        if (add != 0) { plugin.AddJobConfig(add); return; }
        if (remove != 0) { plugin.RemoveJobConfig(remove); return; }
        if (edit is { } toEdit) { plugin.EditConfigOf(toEdit); return; }   // image suivante : le menu montre la config choisie
        ImGui.Separator();

        // Liste des barres à gauche
        ImGui.BeginChild("##bars", new Vector2(170, 0), true);
        for (var i = 0; i < cfg.Bars.Count; i++)
        {
            var b = cfg.Bars[i];
            if (ImGui.Selectable($"{(b.Enabled ? "● " : "○ ")}{b.Name}##bar{i}", selected == i)) selected = i;
        }
        ImGui.Separator();
        if (ImGui.Selectable($"{(cfg.Party.Enabled ? "● " : "○ ")}{Loc.T("Groupe")}##party", selected == -1)) selected = -1;
        if (ImGui.Selectable($"{(cfg.Boss.Enabled ? "● " : "○ ")}{Loc.T("Boss")}##boss", selected == -2)) selected = -2;
        if (ImGui.Selectable($"{(cfg.Units.Enabled || cfg.Gauges.Enabled ? "● " : "○ ")}{Loc.T("Combat (PV, cible, jauge)")}##combat", selected is -3 or -4)) selected = -3;
        if (ImGui.Selectable($"{(cfg.Extras.Enabled ? "● " : "○ ")}{Loc.T("Extras (recharges, pull)")}##extras", selected == -5)) selected = -5;
        ImGui.Spacing();
        if (ImGui.Button(Loc.T("+ Nouvelle barre"), new Vector2(-1, 0)))
        {
            cfg.Bars.Add(new BarConfig { Name = $"Barre {cfg.Bars.Count + 1}", Rows = ["4:1-12"] });
            selected = cfg.Bars.Count - 1;
            plugin.Save();
        }
        ImGui.EndChild();
        ImGui.SameLine();

        if (selected is -3 or -4)
        {
            ImGui.BeginChild("##combat", Vector2.Zero, false);
            if (UnitFrames.DrawCombatMenu(cfg)) plugin.Save();
            ImGui.EndChild();
            return;
        }
        if (selected == -5)
        {
            ImGui.BeginChild("##extras", Vector2.Zero, false);
            if (Extras.DrawMenu(cfg.Extras)) plugin.Save();
            ImGui.EndChild();
            return;
        }
        if (selected == -2)
        {
            ImGui.BeginChild("##boss", Vector2.Zero, false);
            if (DrawBoss(cfg.Boss)) plugin.Save();
            ImGui.EndChild();
            return;
        }
        if (selected == -1)
        {
            ImGui.BeginChild("##party", Vector2.Zero, false);
            if (DrawParty(cfg.Party)) plugin.Save();
            ImGui.EndChild();
            return;
        }
        selected = Math.Clamp(selected, 0, cfg.Bars.Count - 1);
        var bar = cfg.Bars[selected];
        ImGui.BeginChild("##edit", Vector2.Zero, false);
        var changed = false;

        if (ImGui.BeginTabBar("##tabs"))
        {
            if (ImGui.BeginTabItem(Loc.T("Général")))
            {
                var name = bar.Name;
                if (ImGui.InputText(Loc.T("Nom"), ref name, 32)) { bar.Name = name; changed = true; }
                var en = bar.Enabled;
                if (ImGui.Checkbox(Loc.T("Afficher cette barre"), ref en)) { bar.Enabled = en; changed = true; }
                ImGui.Text(Loc.T("Visible :"));
                foreach (var v in Enum.GetValues<Visibility>())
                {
                    ImGui.SameLine();
                    var label = v switch { Visibility.EnCombat => "En combat", Visibility.HorsCombat => "Hors combat", _ => "Toujours" };
                    if (ImGui.RadioButton($"{Loc.T(label)}##vis{(int)v}", bar.Visibility == v)) { bar.Visibility = v; changed = true; }
                }
                ImGui.Spacing();
                var sz = bar.IconSize;
                if (ImGui.SliderFloat(Loc.T("Taille des icônes"), ref sz, 24, 112, "%.0f px")) { bar.IconSize = sz; changed = true; }
                var sp = bar.Spacing;
                if (ImGui.SliderFloat(Loc.T("Espacement"), ref sp, 0, 16, "%.0f px")) { bar.Spacing = sp; changed = true; }
                var bg = bar.BackgroundAlpha;
                if (ImGui.SliderFloat(Loc.T("Opacité du fond"), ref bg, 0, 1, "%.2f")) { bar.BackgroundAlpha = bg; changed = true; }
                ImGui.Spacing();
                var x = bar.X;
                var y = bar.Y;
                if (ImGui.DragFloat(Loc.T("Position X"), ref x, 1, -1, 7680, "%.0f")) { bar.X = x; changed = true; }
                if (ImGui.DragFloat(Loc.T("Position Y"), ref y, 1, -1, 4320, "%.0f")) { bar.Y = y; changed = true; }
                if (ImGui.Button(Loc.T("Centrer en bas"))) { bar.X = bar.Y = -1; changed = true; }
                ImGui.Spacing();
                var hide = bar.HideBehindGameWindows;
                if (ImGui.Checkbox(Loc.T("Passer sous les fenêtres du jeu (Journal, Personnage…)"), ref hide)) { bar.HideBehindGameWindows = hide; changed = true; }
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(Loc.T("Touches et textes")))
            {
                var kb = bar.ShowKeybinds;
                if (ImGui.Checkbox(Loc.T("Afficher les touches"), ref kb)) { bar.ShowKeybinds = kb; changed = true; }
                var ks = bar.KeybindScale;
                if (ImGui.SliderFloat(Loc.T("Taille du texte des touches"), ref ks, 0.5f, 1.6f, "%.2f")) { bar.KeybindScale = ks; changed = true; }
                ImGui.Text(Loc.T("Coin :"));
                foreach (var c in Enum.GetValues<LabelCorner>())
                {
                    ImGui.SameLine();
                    var label = c switch
                    {
                        LabelCorner.HautDroite => "Haut droite", LabelCorner.BasGauche => "Bas gauche",
                        LabelCorner.BasDroite => "Bas droite", _ => "Haut gauche",
                    };
                    if (ImGui.RadioButton($"{Loc.T(label)}##corner{(int)c}", bar.KeybindCorner == c)) { bar.KeybindCorner = c; changed = true; }
                }
                ImGui.TextDisabled(Loc.T("Modificateurs : C = Ctrl (bleu), A = Alt (orange), S = Maj (vert)."));
                ImGui.Spacing();
                var cd = bar.ShowCooldownNumbers;
                if (ImGui.Checkbox(Loc.T("Chiffres des temps de recharge"), ref cd)) { bar.ShowCooldownNumbers = cd; changed = true; }
                var tt = bar.ShowTooltips;
                if (ImGui.Checkbox(Loc.T("Nom du sort au survol"), ref tt)) { bar.ShowTooltips = tt; changed = true; }
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(Loc.T("Disposition")))
            {
                ImGui.TextWrapped(Loc.T("Une ligne par rangée. « 1:1-6 » = barre native 1, cases 1 à 6. « _ » = case vide. Séparer par des virgules."));
                ImGui.Spacing();
                for (var r = 0; r < bar.Rows.Count; r++)
                {
                    var row = bar.Rows[r];
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 120);
                    if (ImGui.InputText($"##row{r}", ref row, 128)) { bar.Rows[r] = row; changed = true; }
                    ImGui.SameLine();
                    if (ImGui.Button($"↑##up{r}") && r > 0) { (bar.Rows[r - 1], bar.Rows[r]) = (bar.Rows[r], bar.Rows[r - 1]); changed = true; }
                    ImGui.SameLine();
                    if (ImGui.Button($"↓##dn{r}") && r < bar.Rows.Count - 1) { (bar.Rows[r + 1], bar.Rows[r]) = (bar.Rows[r], bar.Rows[r + 1]); changed = true; }
                    ImGui.SameLine();
                    if (ImGui.Button($"X##del{r}")) { bar.Rows.RemoveAt(r); changed = true; break; }
                }
                if (ImGui.Button(Loc.T("+ Rangée"))) { bar.Rows.Add("1:1-12"); changed = true; }
                ImGui.Spacing();
                ImGui.Text(Loc.T("Modèles :"));
                ImGui.SameLine();
                if (ImGui.Button(Loc.T("Comme le jeu (12×3)"))) { bar.Rows = ["3:1-12", "1:1-6, 2:1-6", "1:7-12, 2:7-12"]; changed = true; }
                ImGui.SameLine();
                if (ImGui.Button(Loc.T("2 barres (12×2)"))) { bar.Rows = ["1:1-12", "2:1-12"]; changed = true; }
                ImGui.SameLine();
                if (ImGui.Button(Loc.T("1 barre"))) { bar.Rows = ["1:1-12"]; changed = true; }

                errors.Clear();
                Plugin.ParseRows(bar.Rows, errors);
                foreach (var e in errors) ImGui.TextColored(new Vector4(1, 0.45f, 0.45f, 1), e);
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(Loc.T("Barre")))
            {
                ImGui.TextWrapped(Loc.T("Supprimer cette barre ne touche pas aux barres natives du jeu."));
                if (cfg.Bars.Count > 1 && ImGui.Button(Loc.F("Supprimer « {0} »", bar.Name)))
                {
                    cfg.Bars.RemoveAt(selected);
                    selected = Math.Max(0, selected - 1);
                    changed = true;
                }
                if (cfg.Bars.Count == 1) ImGui.TextDisabled(Loc.T("C'est la seule barre : elle ne peut pas être supprimée."));
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
        }
        ImGui.EndChild();
        if (changed) plugin.Save();
    }

    private static bool DrawBoss(BossConfig b)
    {
        var changed = false;
        BossBar.MenuFrame = ImGui.GetFrameCount();
        var en = b.Enabled;
        if (ImGui.Checkbox(Loc.T("Afficher la barre de boss"), ref en)) { b.Enabled = en; changed = true; }
        ImGui.TextColored(new Vector4(0.25f, 0.8f, 1f, 1f), Loc.T("Aperçu affiché tant que cette section est ouverte."));
        var pv = b.Preview;
        if (ImGui.Checkbox(Loc.T("Garder l'aperçu menu fermé"), ref pv)) { b.Preview = pv; changed = true; }
        ImGui.TextWrapped(Loc.T("En combat : l'ennemi engagé qui a le plus de PV, même si tu cibles un allié. Hors combat : cachée."));
        ImGui.Spacing();
        var k = b.Scale;
        if (ImGui.SliderFloat(Loc.T("Échelle (texte, barre, icônes)##boss"), ref k, 0.6f, 3f, "%.2f")) { b.Scale = k; changed = true; }
        var w = b.Width;
        if (ImGui.SliderFloat(Loc.T("Largeur##boss"), ref w, 300, 1800, "%.0f px")) { b.Width = w; changed = true; }
        var h = b.Height;
        if (ImGui.SliderFloat(Loc.T("Hauteur de la barre##boss"), ref h, 8, 80, "%.0f px")) { b.Height = h; changed = true; }
        var c = b.ShowCast;
        if (ImGui.Checkbox(Loc.T("Incantation du boss (violet = interruptible)"), ref c)) { b.ShowCast = c; changed = true; }
        var st = b.ShowStatuses;
        if (ImGui.Checkbox(Loc.T("Bonus / malus du boss (les tiens en doré)"), ref st)) { b.ShowStatuses = st; changed = true; }
        var hn = b.ShowHpNumbers;
        if (ImGui.Checkbox(Loc.T("PV en chiffres"), ref hn)) { b.ShowHpNumbers = hn; changed = true; }
        var hide = b.HideBehindGameWindows;
        if (ImGui.Checkbox(Loc.T("Passer sous les fenêtres du jeu##boss"), ref hide)) { b.HideBehindGameWindows = hide; changed = true; }
        ImGui.Spacing();
        if (Style.PosControl("##boss", ref b.X, ref b.Y, BossBar.LastCenterTop)) changed = true;   // milieu du haut de la barre
        if (ImGui.Button(Loc.T("Position par défaut##boss"))) { b.X = b.Y = -1; changed = true; }
        ImGui.TextDisabled(Loc.T("Décoche « Verrouiller » en haut pour la glisser à la souris."));
        return changed;
    }

    private static PartyMode editMode = PartyMode.Light4;

    private static bool DrawParty(PartyConfig p)
    {
        var changed = false;
        var en = p.Enabled;
        if (ImGui.Checkbox(Loc.T("Afficher le groupe SayaBar"), ref en)) { p.Enabled = en; changed = true; }
        // le profil réglé suit toujours l'aperçu affiché (sinon on règle un profil invisible)
        if (p.Preview != 0)
            editMode = p.Preview switch { 4 => PartyMode.Light4, 24 => PartyMode.Raid24, _ => PartyMode.Full8 };
        ImGui.Spacing();
        ImGui.Text(Loc.T("Profil à régler :"));
        foreach (var (label, m, prev) in new[] { ("Groupe de 4", PartyMode.Light4, 4), ("Groupe de 8", PartyMode.Full8, 8), ("Raid 24", PartyMode.Raid24, 24) })
        {
            ImGui.SameLine();
            if (ImGui.RadioButton($"{Loc.T(label)}##mode{(int)m}", editMode == m)) { editMode = m; p.Preview = prev; changed = true; }
        }
        var pv = p.Preview != 0;
        if (ImGui.Checkbox(Loc.T("Aperçu de ce profil (faux groupe)"), ref pv))
        {
            p.Preview = pv ? editMode switch { PartyMode.Light4 => 4, PartyMode.Raid24 => 24, _ => 8 } : 0;
            changed = true;
        }
        ImGui.TextDisabled(Loc.T("En vrai, SayaBar choisit le profil selon ton groupe : 4, 8, ou alliance."));
        ImGui.Separator();

        var lay = p.For(editMode);
        var w = lay.Width;
        if (ImGui.SliderFloat(Loc.T("Largeur"), ref w, 140, 480, "%.0f px")) { lay.Width = w; changed = true; }
        var h = lay.RowHeight;
        if (ImGui.SliderFloat(Loc.T("Hauteur d'une ligne"), ref h, 20, 96, "%.0f px")) { lay.RowHeight = h; changed = true; }
        if (Style.PosControl("##party", ref lay.X, ref lay.Y, PartyFrames.LastAnchor)) changed = true;   // coin bas-droit du bloc
        if (ImGui.Button(Loc.T("Position par défaut"))) { lay.X = lay.Y = -1; changed = true; }
        ImGui.TextDisabled(Loc.T("-1 = position par défaut. Tu peux aussi décocher « Verrouiller » en haut et glisser le bloc."));

        if (editMode == PartyMode.Raid24)
        {
            ImGui.Separator();
            ImGui.Text(Loc.T("Les 16 autres de l'alliance :"));
            var ae = p.AllianceEnabled;
            if (ImGui.Checkbox(Loc.T("Afficher l'alliance"), ref ae)) { p.AllianceEnabled = ae; changed = true; }
            var aw = p.AllianceWidth;
            if (ImGui.SliderFloat(Loc.T("Largeur##alli"), ref aw, 80, 260, "%.0f px")) { p.AllianceWidth = aw; changed = true; }
            var ah = p.AllianceRowHeight;
            if (ImGui.SliderFloat(Loc.T("Hauteur d'une ligne##alli"), ref ah, 12, 32, "%.0f px")) { p.AllianceRowHeight = ah; changed = true; }
            if (Style.PosControl("##alli", ref p.AX, ref p.AY, PartyFrames.LastAlliance)) changed = true;
            if (ImGui.Button(Loc.T("Position par défaut##alli"))) { p.AX = p.AY = -1; changed = true; }
        }

        ImGui.Separator();
        ImGui.Text(Loc.T("Commun aux 3 profils :"));
        var sp = p.Spacing;
        if (ImGui.SliderFloat(Loc.T("Espacement##party"), ref sp, 0, 12, "%.0f px")) { p.Spacing = sp; changed = true; }
        var r = p.Range;
        if (ImGui.SliderFloat(Loc.T("Portée (estomper au-delà)"), ref r, 10, 50, "%.0f m")) { p.Range = r; changed = true; }
        var sort = p.SortByRole;
        if (ImGui.Checkbox(Loc.T("Trier par rôle (tanks, soigneurs, DPS)"), ref sort)) { p.SortByRole = sort; changed = true; }
        var solo = p.ShowWhenSolo;
        if (ImGui.Checkbox(Loc.T("Afficher quand je suis seule"), ref solo)) { p.ShowWhenSolo = solo; changed = true; }
        var mb = p.ShowMyBuffs;
        if (ImGui.Checkbox(Loc.T("Mes soins sur la durée (Récup…)"), ref mb)) { p.ShowMyBuffs = mb; changed = true; }
        var db = p.ShowDebuffs;
        if (ImGui.Checkbox(Loc.T("Debuffs (cadre violet = Guérison possible)"), ref db)) { p.ShowDebuffs = db; changed = true; }
        var hide = p.HideBehindGameWindows;
        if (ImGui.Checkbox(Loc.T("Passer sous les fenêtres du jeu##party"), ref hide)) { p.HideBehindGameWindows = hide; changed = true; }
        ImGui.TextDisabled(Loc.T("Clic gauche = cibler, clic droit = cible focus."));
        return changed;
    }
}
