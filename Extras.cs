using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using ActionSheet = Lumina.Excel.Sheets.Action;

namespace SayaBar;

// Extras façon DelvUI : recharges du groupe (gros cooldowns des alliés), barre de Limite, compte à rebours du pull.
// Contrat avec Plugin.cs : Draw(unlocked) chaque image, DrawMenu(cfg) dans le menu, Dispose().

[Serializable]
public sealed class ExtrasConfig
{
    public bool Enabled = true;

    public bool PartyCooldowns;          // coupé par défaut (demande de l utilisatrice : infos inutiles)
    public float PartyX = -1, PartyY = -1;     // coin haut-gauche ; -1 = position DelvUI
    public float PartyScale = 1f;

    public bool LimitBreak;              // barre de Transcendance (page Combat), indépendante de « Afficher les extras »
    public bool HideNativeLimit = true;  // cache la jauge de Transcendance du jeu (« _LimitBreak ») quand la nôtre est active
    public float LimitX = -1, LimitY = -1;
    public float LimitScale = 1f;

    public bool PullTimer;
    public float PullX = -1, PullY = -1;
    public float PullScale = 1f;
}

internal sealed unsafe class Extras : IDisposable
{
    internal static int MenuFrame = -10;

    // Actions suivies : celles que la config DelvUI de l'utilisatrice affiche dans ses recharges du groupe
    // (Party Cooldowns/Cooldowns Tracked.json, EnabledV2 = 0 ou 1) : les buffs de raid, un par job.
    private sealed record Tracked(uint Action, uint Job, int Level, int Cooldown, int Effect, int Priority);

    private static readonly Tracked[] TrackedList =
    [
        new(16552, 33, 50, 120, 20, 30),   // Divination (AST)
        new(7436, 28, 66, 120, 20, 30),    // Stratagème (SCH)
        new(36957, 30, 68, 120, 20, 30),   // Dokumori (NIN)
        new(3557, 22, 52, 120, 20, 30),    // Litanie du dragon (DRG)
        new(7396, 20, 70, 120, 20, 90),    // Fraternité (MNK)
        new(24405, 39, 72, 120, 20, 30),   // Arcane Circle (RPR)
        new(118, 23, 50, 120, 20, 30),     // Voix de bataille (BRD)
        new(25785, 23, 90, 110, 20, 30),   // Final radieux (BRD)
        new(16004, 38, 70, 120, 20, 30),   // Danse technique (DNC)
        new(25857, 35, 86, 120, 10, 70),   // Barrière magique (RDM)
        new(7520, 35, 58, 120, 20, 30),    // Embolden (RDM)
        new(25801, 27, 66, 120, 20, 30),   // Searing Light (SMN)
        new(35349, 42, 70, 120, 20, 30),   // Starry Muse (PCT)
    ];

    private static readonly Dictionary<uint, Tracked[]> ByAction = TrackedList.GroupBy(t => t.Action).ToDictionary(g => g.Key, g => g.ToArray());

    private unsafe delegate void ReceiveDelegate(uint casterEntityId, Character* caster, Vector3* targetPos,
        ActionEffectHandler.Header* header, ActionEffectHandler.TargetEffects* effects, GameObjectId* targetIds);

    private readonly Plugin plugin;
    private readonly IObjectTable objects;
    private readonly IPartyList party;
    private readonly IDataManager data;
    private readonly ITextureProvider textures;
    private readonly IGameGui gui;
    private readonly ICondition condition;
    private readonly IGameInteropProvider interop;
    private readonly IPluginLog log;

    private readonly Hook<ReceiveDelegate>? hook;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly object gate = new();
    private readonly Dictionary<(uint entity, uint action), double> used = [];
    private readonly Dictionary<uint, (string name, uint icon)> actionInfo = [];
    private float pullTotal;
    private bool nativeLimitHidden;

    public Extras(Plugin plugin, IObjectTable objects, IPartyList party, IDataManager data, ITextureProvider textures, IGameGui gui,
        ICondition condition, IGameInteropProvider interop, IPluginLog log)
    {
        this.plugin = plugin; this.objects = objects; this.party = party; this.data = data; this.textures = textures; this.gui = gui;
        this.condition = condition; this.interop = interop; this.log = log;
        try
        {
            // ActionEffectHandler.Receive : le jeu applique les effets d'une action ; on lit seulement qui l'a lancée.
            hook = interop.HookFromAddress<ReceiveDelegate>((nint)ActionEffectHandler.MemberFunctionPointers.Receive, Detour);
            hook.Enable();
        }
        catch (Exception ex)
        {
            log.Error(ex, "Extras : accroche ActionEffectHandler.Receive impossible, recharges du groupe désactivées");
            hook?.Dispose();
            hook = null;
        }
    }

    private void Detour(uint casterEntityId, Character* caster, Vector3* targetPos, ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects, GameObjectId* targetIds)
    {
        try
        {
            if (header != null && header->ActionType == 1 && ByAction.ContainsKey(header->ActionId))
                lock (gate) used[(casterEntityId, header->ActionId)] = clock.Elapsed.TotalSeconds;
        }
        catch (Exception ex) { log.Error(ex, "Extras : lecture de l'action"); }
        hook!.Original(casterEntityId, caster, targetPos, header, effects, targetIds);
    }

    private double Now => clock.Elapsed.TotalSeconds;

    // ---------- Aides ----------

    private (string name, uint icon) Info(uint action)
    {
        if (actionInfo.TryGetValue(action, out var v)) return v;
        v = ("?", 0);
        try
        {
            var row = data.GetExcelSheet<ActionSheet>()?.GetRowOrDefault(action);
            if (row != null) v = (row.Value.Name.ExtractText(), row.Value.Icon);
        }
        catch (Exception ex) { log.Error(ex, "Extras : feuille Action"); }
        actionInfo[action] = v;
        return v;
    }

    private bool Preview => ImGui.GetFrameCount() - MenuFrame <= 2 || plugin.Cfg.ShowAll;

    private void Icon(ImDrawListPtr dl, uint icon, Vector2 min, Vector2 max)
    {
        if (icon != 0 && textures.TryGetFromGameIcon(new GameIconLookup(icon), out var tex) && tex.TryGetWrap(out var wrap, out _) && wrap != null)
            dl.AddImage(wrap.Handle, min, max, Vector2.Zero, Vector2.One);
        else dl.AddRectFilled(min, max, Style.Empty);
        dl.AddRect(min, max, Style.Black, 0f, ImDrawFlags.None, 1f);
    }

    private static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "" : string.Join("", parts.Select(p => p[..1].ToUpperInvariant() + ".")).TrimEnd('.');
    }

    private static string Clock(float s) => s >= 60 ? $"{(int)(s / 60)}:{(int)(s % 60):00}" : $"{(int)MathF.Ceiling(s)}";

    private static Vector2 Center()
    {
        var vp = ImGui.GetMainViewport();
        return vp.Pos + vp.Size / 2;
    }

    internal static readonly Dictionary<string, Vector2> Last = [];   // position réelle de chaque élément (pour le menu)

    private bool Place(string id, ref float cx, ref float cy, Vector2 defTopLeft, Vector2 size, bool unlocked, out ImDrawListPtr dl, out Vector2 origin)
    {
        var pos = cx < 0 ? defTopLeft : new Vector2(cx, cy);
        origin = pos;
        Last[id] = pos;
        var open = Style.Canvas(id, pos, size, unlocked, true, out dl, out var moved);
        if (open)
        {
            origin = ImGui.GetWindowPos();
            if (unlocked && Plugin.Moved(moved, pos)) { cx = moved.X; cy = moved.Y; plugin.Save(); }
        }
        return open;
    }

    // ---------- Dessin ----------

    public void Draw(bool unlocked)
    {
        var cfg = plugin.Cfg.Extras;
        var preview = Preview;
        // Transcendance : réglée dans la page Combat, donc dessinée même quand les autres extras sont coupés.
        var wantHidden = cfg.LimitBreak && cfg.HideNativeLimit;
        if (wantHidden) { Style.SetNativeVisible(gui, "_LimitBreak", false); nativeLimitHidden = true; }
        else if (nativeLimitHidden) { Style.SetNativeVisible(gui, "_LimitBreak", true); nativeLimitHidden = false; }
        if (cfg.LimitBreak) DrawLimit(cfg, unlocked, preview || LimitPreview);
        if (!cfg.Enabled) return;
        if (cfg.PartyCooldowns) DrawPartyCooldowns(cfg, unlocked, preview);
        if (cfg.PullTimer) DrawPull(cfg, unlocked, preview);
    }

    private readonly record struct Row(string Name, uint Icon, int Cooldown, int Effect, float Elapsed, uint Job, int Priority);

    private List<Row> RealRows()
    {
        var rows = new List<Row>();
        if (party.Length < 2) return rows;
        var inDuty = condition[ConditionFlag.BoundByDuty] || condition[ConditionFlag.BoundByDuty56] || condition[ConditionFlag.BoundByDuty95];
        if (!inDuty) return rows;
        var now = Now;
        lock (gate)
        {
            foreach (var m in party)
            {
                var job = m.ClassJob.RowId;
                var name = m.Name.TextValue;
                foreach (var t in TrackedList)
                {
                    if (t.Job != job || m.Level < t.Level) continue;
                    var elapsed = used.TryGetValue((m.EntityId, t.Action), out var at) ? (float)(now - at) : float.MaxValue;
                    rows.Add(new Row(name, Info(t.Action).icon, t.Cooldown, t.Effect, elapsed, job, t.Priority));
                }
            }
        }
        return rows;
    }

    private List<Row> PreviewRows(float time)
    {
        var rows = new List<Row>();
        (string, uint, uint)[] demo = [("Thancred", 7396, 20), ("Y'shtola", 16552, 33), ("Alisaie", 25801, 27), ("Estinien", 3557, 22)];
        var i = 0;
        foreach (var (n, a, job) in demo)
        {
            var t = Tracked_For(a);
            var phase = (time * 6f + i++ * 37f) % (t.Cooldown + 10);
            rows.Add(new Row(Loc.Npc(n), Info(a).icon, t.Cooldown, t.Effect, phase > t.Cooldown ? float.MaxValue : phase, job, t.Priority));
        }
        return rows;
    }

    private static Tracked Tracked_For(uint action) => ByAction[action][0];

    private void DrawPartyCooldowns(ExtrasConfig cfg, bool unlocked, bool preview)
    {
        var k = Math.Clamp(cfg.PartyScale, 0.5f, 3f) * Style.Global;
        var rows = preview || unlocked ? PreviewRows((float)ImGui.GetTime()) : RealRows();
        if (rows.Count == 0) return;
        rows = rows.OrderByDescending(r => r.Priority).ToList();
        const float rowH = 24, pad = -1, width = 150;
        var size = new Vector2(width * k, (rowH * rows.Count + pad * (rows.Count - 1)) * k);
        var def = Center() + new Vector2(-1180, -620);
        if (!Place("###SayaPartyCd", ref cfg.PartyX, ref cfg.PartyY, def, size, unlocked, out var dl, out var o)) { ImGui.End(); return; }
        var fs = 15f * k;
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            var y = o.Y + i * (rowH + pad) * k;
            var imin = new Vector2(o.X, y);
            var imax = new Vector2(o.X + rowH * k, y + rowH * k);
            Icon(dl, r.Icon, imin, imax);
            var bmin = new Vector2(imax.X - 1, y);
            var bmax = new Vector2(o.X + width * k, y + rowH * k);
            string label;
            if (r.Elapsed >= r.Cooldown)
            {
                Style.Bar(dl, bmin, bmax, 1f, Style.Col(0, 0.588f, 0), Style.Col(0, 0.588f, 0, 0.25f));
                label = "";
            }
            else
            {
                var left = r.Cooldown - r.Elapsed;
                Style.Bar(dl, bmin, bmax, left / r.Cooldown, Style.Col(0.588f, 0, 0), Style.Col(0.588f, 0, 0, 0.25f));
                label = r.Elapsed < r.Effect ? Clock(r.Effect - r.Elapsed) : Clock(left);
            }
            Style.TextIn(dl, fs, bmin, bmax, 0f, 0xFFFFFFFF, Initials(r.Name), 5 * k);
            if (label.Length > 0) Style.TextIn(dl, fs, bmin, bmax, 1f, 0xFFFFFFFF, label, 5 * k);
        }
        ImGui.End();
    }

    private void DrawLimit(ExtrasConfig cfg, bool unlocked, bool preview)
    {
        var k = Math.Clamp(cfg.LimitScale, 0.5f, 3f) * Style.Global;
        int bars, units, perBar;
        if (preview || unlocked)
        {
            bars = 3; perBar = 10000;
            units = (int)((ImGui.GetTime() % 12) / 12 * bars * perBar);
        }
        else
        {
            var lb = &UIState.Instance()->LimitBreakController;
            bars = lb->BarCount; perBar = lb->BarUnits; units = lb->CurrentUnits;
            if (bars <= 0 || perBar <= 0 || units <= 0) return;   // DelvUI : masquée quand inactive
        }
        var size = new Vector2(500, 10) * k;
        var def = Center() + new Vector2(0, -576) - size / 2;
        var at = cfg.LimitX < 0 ? def : new Vector2(cfg.LimitX, cfg.LimitY);
        if (!unlocked && plugin.CoveredByGameWindow(at, at + size)) return;   // une fenêtre du jeu la touche : barre entière cachée
        if (!Place("###SayaLimit", ref cfg.LimitX, ref cfg.LimitY, def, size, unlocked, out var dl, out var o)) { ImGui.End(); return; }
        var gap = 2 * k;
        var w = (size.X - gap * (bars - 1)) / bars;
        var partialCol = Style.Col(0, 0.710f, 1f);
        for (var i = 0; i < bars; i++)
        {
            var min = new Vector2(o.X + i * (w + gap), o.Y);
            var max = new Vector2(min.X + w, o.Y + size.Y);
            var full = units >= (i + 1) * perBar;
            var part = full ? 0 : Math.Clamp((units - i * perBar) / (float)perBar, 0f, 1f);
            Style.Chunk(dl, min, max, full, Style.Col(1, 1, 0));
            if (!full && part > 0)
            {
                dl.AddRectFilled(min + Vector2.One, new Vector2(min.X + (max.X - min.X) * part, max.Y - 1), partialCol);
                dl.AddRect(min, max, Style.Black, 0f, ImDrawFlags.None, 1f);
            }
        }
        ImGui.End();
    }

    private void DrawPull(ExtrasConfig cfg, bool unlocked, bool preview)
    {
        var k = Math.Clamp(cfg.PullScale, 0.5f, 3f) * Style.Global;
        float left, total;
        if (preview || unlocked)
        {
            total = 15; left = 15 - (float)(ImGui.GetTime() % 15);
        }
        else
        {
            var a = AgentModule.Instance() == null ? null : (AgentCountDownSettingDialog*)AgentModule.Instance()->GetAgentByInternalId(AgentId.CountDownSettingDialog);
            if (a == null || !(a->Active || a->ShowingCountdown) || a->TimeRemaining <= 0.01f) { pullTotal = 0; return; }
            left = a->TimeRemaining;
            pullTotal = MathF.Max(pullTotal, left);
            total = pullTotal;
        }
        var size = new Vector2(254, 20) * k;
        var def = Center() + new Vector2(0, -35) - size / 2;
        if (!Place("###SayaPull", ref cfg.PullX, ref cfg.PullY, def, size, unlocked, out var dl, out var o)) { ImGui.End(); return; }
        Style.Bar(dl, o, o + size, left / MathF.Max(total, 0.01f), Style.Col(0.914f, 0.016f, 0.016f));
        Style.TextIn(dl, 15f * k, o, o + size, 0.5f, 0xFFFFFFFF, left.ToString("0.0"));
        ImGui.End();
    }

    // ---------- Menu ----------

    internal static bool DrawMenu(ExtrasConfig cfg)
    {
        MenuFrame = ImGui.GetFrameCount();
        var changed = false;
        var en = cfg.Enabled;
        if (ImGui.Checkbox(Loc.T("Afficher les extras"), ref en)) { cfg.Enabled = en; changed = true; }

        ImGui.Separator();
        var p = cfg.PartyCooldowns;
        if (ImGui.Checkbox(Loc.T("Recharges du groupe##xp"), ref p)) { cfg.PartyCooldowns = p; changed = true; }
        ImGui.TextDisabled(Loc.T("Buffs de raid des alliés (Divination, Fraternité…), dans une instance en groupe."));
        var ps = cfg.PartyScale;
        if (ImGui.SliderFloat(Loc.T("Échelle##xp"), ref ps, 0.5f, 3f, "%.2f")) { cfg.PartyScale = ps; changed = true; }
        if (Style.PosControl("##xp", ref cfg.PartyX, ref cfg.PartyY, Last.GetValueOrDefault("###SayaPartyCd"))) changed = true;
        if (ImGui.Button(Loc.T("Remettre à la place par défaut##xp"))) { cfg.PartyX = cfg.PartyY = -1; changed = true; }

        ImGui.TextDisabled(Loc.T("La barre de Transcendance se règle dans la page Combat."));

        ImGui.Separator();
        var u = cfg.PullTimer;
        if (ImGui.Checkbox(Loc.T("Compte à rebours du pull##xu"), ref u)) { cfg.PullTimer = u; changed = true; }
        var us = cfg.PullScale;
        if (ImGui.SliderFloat(Loc.T("Échelle##xu"), ref us, 0.5f, 3f, "%.2f")) { cfg.PullScale = us; changed = true; }
        if (Style.PosControl("##xu", ref cfg.PullX, ref cfg.PullY, Last.GetValueOrDefault("###SayaPull"))) changed = true;
        if (ImGui.Button(Loc.T("Remettre à la place par défaut##xu"))) { cfg.PullX = cfg.PullY = -1; changed = true; }

        ImGui.Separator();
        ImGui.TextDisabled(Loc.T("Déverrouille la barre pour déplacer chaque élément."));
        return changed;
    }

    public void Dispose()
    {
        hook?.Dispose();
        if (nativeLimitHidden) Style.SetNativeVisible(gui, "_LimitBreak", true);
    }

    // Aperçu de la barre de Transcendance pendant que son onglet est ouvert (sinon invisible tant que la jauge est vide).
    internal static int LimitTabFrame = -10;
    private static bool LimitPreview => ImGui.GetFrameCount() - LimitTabFrame < 3;

    internal static bool DrawLimitTab(ExtrasConfig cfg)
    {
        LimitTabFrame = ImGui.GetFrameCount();
        var changed = false;
        Style.Section(Loc.T("Affichage"));
        if (Style.BeginForm("##lbShow"))
        {
            changed |= Style.CheckRow(Loc.T("Afficher la barre de Transcendance"), "##lbOn", ref cfg.LimitBreak);
            changed |= Style.CheckRow(Loc.T("Cacher la jauge de Transcendance du jeu"), "##lbHide", ref cfg.HideNativeLimit);
            ImGui.EndTable();
        }
        ImGui.TextDisabled(Loc.T("Visible seulement quand la jauge se remplit (en groupe), et cachée dès qu'une fenêtre du jeu la touche."));
        Style.Section(Loc.T("Taille et position"));
        if (Style.BeginForm("##lbPlace"))
        {
            changed |= Style.PercentRow(Loc.T("Taille"), "##lbK", ref cfg.LimitScale, 0.5f, 3f);
            Style.Row(Loc.T("Position (X, Y)"));
            if (Style.PosControl("##lbPos", ref cfg.LimitX, ref cfg.LimitY, Last.GetValueOrDefault("###SayaLimit"), false)) changed = true;
            Style.Row("");
            if (ImGui.Button(Loc.T("Remettre à la place par défaut##lb"))) { cfg.LimitX = cfg.LimitY = -1; changed = true; }
            ImGui.EndTable();
        }
        return changed;
    }
}

internal static partial class Loc
{
    private static readonly Dictionary<string, (string en, string ja, string de)> ExtrasTexts = new()
    {
        ["Extras (recharges, pull)"] = ("Extras (cooldowns, pull)", "その他（リキャスト・カウント）", "Extras (Abklingzeiten, Pull)"),
        ["Afficher les extras"] = ("Show extras", "その他を表示", "Extras anzeigen"),
        ["Recharges du groupe"] = ("Party cooldowns", "パーティのリキャスト", "Gruppen-Abklingzeiten"),
        ["Buffs de raid des alliés (Divination, Fraternité…), dans une instance en groupe."] =
            ("Allies' raid buffs (Divination, Brotherhood…), in a duty with a party.", "味方のレイドバフ（ディヴィネーション、桃園結義など）。パーティでのコンテンツ内。", "Raid-Buffs der Verbündeten (Divination, Bruderschaft …), in einer Instanz in der Gruppe."),
        ["Transcendance"] = ("Limit Break", "リミットブレイク", "Limitrausch"),
        ["Afficher la barre de Transcendance"] = ("Show the Limit Break bar", "リミットブレイクゲージを表示", "Limitrausch-Leiste anzeigen"),
        ["Cacher la jauge de Transcendance du jeu"] = ("Hide the game's Limit Break gauge", "ゲームのリミットブレイクゲージを隠す", "Spieleigene Limitrausch-Leiste ausblenden"),
        ["Visible seulement quand la jauge se remplit (en groupe), et cachée dès qu'une fenêtre du jeu la touche."] =
            ("Only visible while the gauge fills (in a party), and hidden as soon as a game window touches it.", "ゲージが溜まっている時（パーティ中）のみ表示。ゲームのウィンドウが重なると隠れます。", "Nur sichtbar, solange sich die Leiste füllt (in der Gruppe), und ausgeblendet, sobald ein Spielfenster sie berührt."),
        ["La barre de Transcendance se règle dans la page Combat."] =
            ("The Limit Break bar is set in the Combat page.", "リミットブレイクゲージは「戦闘」ページで設定します。", "Die Limitrausch-Leiste wird auf der Seite „Kampf“ eingestellt."),
        ["Compte à rebours du pull"] = ("Pull countdown", "カウントダウン", "Pull-Countdown"),
        ["Déverrouille la barre pour déplacer chaque élément."] =
            ("Unlock the bar to move each element.", "各要素を動かすにはバーのロックを解除してください。", "Leiste entsperren, um jedes Element zu verschieben."),
    };
}
