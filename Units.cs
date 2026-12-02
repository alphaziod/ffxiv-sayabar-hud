using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;

namespace SayaBar;

// Cadres d'unité façon DelvUI : joueur, cible, cible de la cible (PV, mana, bouclier, incantation, buffs/débuffs).
// Positions et tailles : celles de la config DelvUI de l'utilisatrice (écran 2560x1440, relatives au centre de l'écran).

[Serializable]
public sealed class UnitFrameConfig
{
    public bool Enabled = true;
    public float X = -1, Y = -1;          // coin haut-gauche du cadre ; -1 = position DelvUI
    public float Scale = 1f;
    public bool ShowMana = true;
    public bool ShowCast = true;
    public bool ShowBuffs = true;
    public bool ShowDebuffs = true;
    public bool HideWorldBuffs = false;   // ancien réglage par cadre : repris une fois dans UnitsConfig.HideWorldBuffs
    // Barre d'incantation : un élément à part, avec SA taille et SA place (indépendantes de celles du cadre).
    public float CastX = -1, CastY = -1;  // coin haut-gauche ; -1 = place DelvUI (suit le cadre quand on le déplace)
    public float CastScale = 1f;
}

[Serializable]
public sealed class UnitsConfig
{
    public bool Enabled = true;
    public bool HideNativeCast = true;    // cache la barre d'incantation du jeu (« _CastBar »)
    public bool HideWorldBuffs = false;   // UNE option pour tous les cadres : repas, buffs de CL, manuels, sanctuaire…
    public float BlockScale = 1f;         // taille du bloc entier (cadres, jauge, incantations), appliquée PAR-DESSUS les réglages
    public UnitFrameConfig Player = new();
    // La barre de boss montre déjà son incantation, ses buffs et ses débuffs : pas en double sur le cadre cible.
    public UnitFrameConfig Target = new() { ShowCast = false, ShowBuffs = false, ShowDebuffs = false };
    public UnitFrameConfig TargetOfTarget = new() { ShowBuffs = false, ShowDebuffs = false, ShowCast = false };
}

internal sealed class UnitFrames : IDisposable
{
    // dernière image où la section du menu était ouverte : on montre alors l'aperçu animé
    internal static int MenuFrame = -10;

    private enum Slot { Player, Target, TargetOfTarget }

    // Id/Source/Category : pour l'infobulle (nom, description) et le clic droit (retirer un buff), comme DelvUI.
    private readonly record struct Aura(uint Icon, float Left, int Stacks, bool Mine, bool Debuff, bool Dispel,
        uint Id = 0, uint Source = 0, byte Category = 0);

    private sealed class CastInfo
    {
        public string Name = "";
        public uint Icon;
        public float Pct, Left, Total;
        public bool Interruptible;
        public uint AttackType;
    }

    private sealed class View
    {
        public uint Id;
        public string Name = "";
        public uint Hp, MaxHp, Mp, MaxMp;
        public float Shield;             // 0..1 des PV max
        public uint Fill;
        public bool IsPlayer, Dead, Hostile;
        public CastInfo? Cast;
        public List<Aura> Auras = [];
    }

    // positions DelvUI : centre du cadre relatif au centre de l'écran, taille, etc.
    private static readonly Vector2[] FrameSize = [new(270, 50), new(270, 50), new(120, 20)];
    private static readonly Vector2[] FramePos = [new(-241, 425), new(352, 425), new(555, 440)];

    // couleurs de la config DelvUI
    private static readonly uint ManaFill = Style.Col(0f, 0.635f, 0.988f);
    private static readonly uint CastNormal = Style.Col(0f, 0.635f, 0.988f);
    private static readonly uint CastInterrupt = Style.Col(1f, 0.341f, 0.443f);
    private static readonly uint CastPhysical = Style.Col(0.745f, 0.110f, 0.224f);
    private static readonly uint CastMagical = Style.Col(0f, 0.282f, 0.702f);
    private static readonly uint CastDarkness = Style.Col(0.737f, 0.075f, 0.996f);
    private static readonly uint SlideCast = Style.Col(0.745f, 0.110f, 0.224f);
    private static readonly uint ShieldCol = Style.Col(0.776f, 0.824f, 1f, 0.7f);
    private static readonly uint OwnedBorder = Style.Col(0.137f, 0.702f, 0.271f);
    private static readonly uint DispelBorder = Style.Col(0.553f, 0.808f, 0.898f);
    private static readonly uint FrameBg = Style.Col(0, 0, 0, 1f);

    private readonly Plugin plugin;
    private readonly IObjectTable objects;
    private readonly ITargetManager targets;
    private readonly IDataManager data;
    private readonly ITextureProvider textures;
    private readonly IGameGui gui;
    private readonly ICondition condition;

    private readonly View[] liveFrames = [new(), new(), new()];
    private readonly View?[] examples = new View?[3];
    private string exampleLanguage = "";
    private uint exampleJob;
    private bool nativeHidden;
    private readonly float[] smooth = new float[3];
    private readonly uint[] smoothId = new uint[3];
    private ulong? pendingTarget, pendingMenu;
    private int menuLift;   // images restantes pour remonter le menu natif qui vient de s'ouvrir   // clic gauche = cibler ; clic droit = menu natif du jeu (examiner, carte d'aventurier…)
    private (uint id, uint source)? pendingStatusOff;   // clic droit sur un de tes buffs
    private bool editing;                                // mode édition : pas d'interaction avec les icônes   // clics sur un cadre, appliqués sur le thread du jeu (Update)

    public UnitFrames(Plugin plugin, IObjectTable objects, ITargetManager targets, IDataManager data, ITextureProvider textures,
        IGameGui gui, ICondition condition)
    {
        this.plugin = plugin; this.objects = objects; this.targets = targets; this.data = data; this.textures = textures;
        this.gui = gui; this.condition = condition;
    }

    // Changement de cible sur le thread du jeu (appelé par Plugin.OnUpdate).
    public void Update()
    {
        if (pendingTarget is { } t) { pendingTarget = null; if (objects.SearchById(t) is { } o) targets.Target = o; }
        if (pendingMenu is { } m)
        {
            pendingMenu = null;
            if (objects.SearchById(m) is { } o)
            {
                unsafe { FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentHUD.Instance()->OpenContextMenuFromTarget((FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)o.Address); }
                menuLift = 30;
            }
        }
        if (menuLift > 0) LiftMenu();
        if (pendingStatusOff is { } so)
        {
            pendingStatusOff = null;
            unsafe { FFXIVClientStructs.FFXIV.Client.Game.StatusManager.ExecuteStatusOff(so.id, so.source); }   // comme le clic droit natif
        }
    }

    // Le menu s'ouvre sous la souris, souvent collé au bas de l'écran : on le remonte d'environ 4,5 cm (190 px en 1440p)
    // une seule fois, dès qu'il apparaît (il lui faut 1 ou 2 images).
    private unsafe void LiftMenu()
    {
        menuLift--;
        foreach (var name in new[] { "ContextMenu", "AddonContextMenuTitle" })
        {
            var a = (FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase*)gui.GetAddonByName(name).Address;
            if (a == null || !a->IsVisible) continue;
            var lift = (short)MathF.Round(190f * ImGui.GetMainViewport().Size.Y / 1440f);
            a->SetPosition(a->X, (short)Math.Max(0, a->Y - lift));
            menuLift = 0;
            return;
        }
    }

    public void Dispose()
    {
        if (nativeHidden) { Style.SetNativeVisible(gui, "_CastBar", true); nativeHidden = false; }
    }

    // ---------------------------------------------------------------- données

    private static bool IsHostile(IGameObject o) =>
        o is IBattleNpc npc && npc.StatusFlags.HasFlag(StatusFlags.Hostile);

    private View? Read(Slot slot, IGameObject? o, uint myId, bool withAuras, bool hideWorld = false)
    {
        if (o is not IBattleChara c) return null;
        var v = liveFrames[(int)slot];
        v.Id = c.EntityId;
        v.Name = c.Name.TextValue;
        v.Hp = c.CurrentHp;
        v.MaxHp = c.MaxHp;
        v.Mp = c.CurrentMp;
        v.MaxMp = c.MaxMp;
        v.Dead = c.IsDead;
        v.IsPlayer = c is IPlayerCharacter;
        v.Shield = Math.Clamp(c.ShieldPercentage / 100f, 0f, 1f);
        v.Cast = null;
        v.Auras.Clear();
        if (c is IPlayerCharacter) v.Fill = Style.JobColor(c.ClassJob.RowId);
        else if (c is IBattleNpc npc)
        {
            var flags = npc.StatusFlags;
            v.Hostile = flags.HasFlag(StatusFlags.Hostile);
            v.Fill = v.Hostile ? (flags.HasFlag(StatusFlags.InCombat) ? Style.NpcHostile : Style.NpcNeutral) : Style.NpcFriendly;
        }
        else v.Fill = Style.NpcFriendly;

        if (c.IsCasting && c.TotalCastTime > 0)
        {
            var ci = new CastInfo
            {
                Pct = Math.Clamp(c.CurrentCastTime / c.TotalCastTime, 0f, 1f),
                Left = Math.Max(0, c.TotalCastTime - c.CurrentCastTime), Total = c.TotalCastTime, Interruptible = c.IsCastInterruptible,
            };
            if (c.CastActionType == 1 && data.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(c.CastActionId) is { } a)
            {
                ci.Name = a.Name.ToString(); ci.Icon = a.Icon; ci.AttackType = a.AttackType.RowId;
            }
            v.Cast = ci;
        }

        if (withAuras)
        {
            foreach (var s in c.StatusList)
            {
                if (s == null || s.StatusId == 0) continue;
                var row = s.GameData.Value;
                if (row.Icon == 0) continue;
                if (hideWorld && row.StatusCategory != 2 && IsWorldBuff(row, s.RemainingTime)) continue;
                var stacks = row.MaxStacks > 1 ? s.Param : (ushort)0;
                v.Auras.Add(new Aura(row.Icon + (stacks > 1 ? (uint)stacks - 1 : 0), !row.IsPermanent && !row.IsFcBuff && s.RemainingTime > 0.05f ? s.RemainingTime : 0, stacks,
                    myId != 0 && s.SourceId == myId, row.StatusCategory == 2, row.CanDispel, s.StatusId, s.SourceId, row.StatusCategory));
            }
        }
        return v;
    }

    /// <summary>
    /// Buff « du monde » : rien à voir avec le combat. Buffs de CL, nourriture / manuels (récompenses), et tout buff
    /// commun à toutes les classes sans minuterie ou de plus de 2 min (sanctuaire, repos…). Les buffs de job
    /// (posture de tank, Kardia…) et les courts communs (Sprint, potion) restent.
    /// </summary>
    private static bool IsWorldBuff(Lumina.Excel.Sheets.Status row, float left) =>
        row.IsFcBuff || row.CanIncreaseRewards != 0
        || (row.ClassJobCategory.RowId <= 1 && (row.IsPermanent || left <= 0.05f || left > 120f));

    private View Example(Slot slot)
    {
        var job = objects.LocalPlayer?.ClassJob.RowId ?? 24u;
        if (exampleLanguage != Loc.Lang || exampleJob != job)
        {
            Array.Clear(examples);
            exampleLanguage = Loc.Lang;
            exampleJob = job;
        }
        if (examples[(int)slot] is { } cached) return cached;
        var st = data.GetExcelSheet<Lumina.Excel.Sheets.Status>();
        uint Icon(uint id) => st.GetRowOrDefault(id)?.Icon ?? 0;
        var v = new View();
        switch (slot)
        {
            case Slot.Target:
                v.Name = Capitalize(data.GetExcelSheet<Lumina.Excel.Sheets.BNpcName>().GetRowOrDefault(10448)?.Singular.ToString() ?? "Endsinger");
                v.Fill = Style.NpcHostile;
                v.Hp = 24_000_000;
                v.MaxHp = 40_000_000;
                v.Auras.Add(new Aura(Icon(1221), 0, 0, false, false, false));
                v.Auras.Add(new Aura(Icon(2674), 12, 0, true, true, false));
                break;
            default:
                v.IsPlayer = true;
                v.Name = slot == Slot.Player ? "Saya" : Loc.Npc("Thancred");
                v.Fill = Style.JobColor(slot == Slot.Player ? job : 21u);
                v.Hp = 48_000;
                v.MaxHp = 60_000;
                v.Mp = 7500;
                v.MaxMp = 10_000;
                break;
        }
        // Exemple d'incantation : seulement pour le joueur, et un VRAI sort de son job (Extra Soin en Mage blanc,
        // Brasier IV en Mage noir…). Job sans sort à incanter : Téléportation.
        if (slot == Slot.Player && data.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(JobCastAction(job)) is { } a)
            v.Cast = new CastInfo { Name = a.Name.ToString(), Icon = a.Icon, Pct = 0.625f,
                Total = 4f, Left = 1.5f, AttackType = a.AttackType.RowId };
        examples[(int)slot] = v;
        return v;
    }

    private readonly Dictionary<uint, uint> jobCast = [];

    /// <summary>Le sort à incanter le plus haut niveau du job (ou de sa classe de base) ; Téléportation sinon.</summary>
    private uint JobCastAction(uint job)
    {
        if (jobCast.TryGetValue(job, out var id)) return id;
        var cj = data.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>().GetRowOrDefault(job);
        var parent = cj?.ClassJobParent.RowId ?? job;
        var best = data.GetExcelSheet<Lumina.Excel.Sheets.Action>()
            .Where(x => x.IsPlayerAction && !x.IsPvP && x.Cast100ms > 0 && x.Icon != 0 && !x.Name.IsEmpty
                        && (x.ClassJob.RowId == job || x.ClassJob.RowId == parent) && x.ClassJobLevel > 0)
            .OrderByDescending(x => x.ClassJobLevel)
            .Select(x => x.RowId)
            .FirstOrDefault();
        id = best != 0 ? best : 5u;   // 5 = Téléportation
        jobCast[job] = id;
        return id;
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s[1..];

    // ---------------------------------------------------------------- dessin

    public void Draw(bool unlocked)
    {
        auraZone = 0;
        var cfg = plugin.Cfg.Units;
        var wantHidden = cfg.Enabled && cfg.HideNativeCast && cfg.Player.Enabled && cfg.Player.ShowCast;
        if (wantHidden) { Style.SetNativeVisible(gui, "_CastBar", false); nativeHidden = true; }
        else if (nativeHidden) { Style.SetNativeVisible(gui, "_CastBar", true); nativeHidden = false; }
        var vp0 = ImGui.GetMainViewport();
        UpdateBlock(cfg, vp0.Pos + vp0.Size / 2);   // avant le test : la jauge s'en sert même sans les cadres
        if (!cfg.Enabled) return;
        if (cfg.Player.HideWorldBuffs || cfg.Target.HideWorldBuffs)   // ancien réglage par cadre → option unique
        {
            cfg.HideWorldBuffs = true;
            cfg.Player.HideWorldBuffs = cfg.Target.HideWorldBuffs = false;
            plugin.Save();
        }

        var preview = unlocked || ImGui.GetFrameCount() - MenuFrame <= 2 || plugin.Cfg.ShowAll;
        var me = objects.LocalPlayer;
        var myId = me?.EntityId ?? 0;
        var target = targets.Target;

        DrawUnit(Slot.Player, cfg.Player, me);
        DrawUnit(Slot.Target, cfg.Target, target);
        DrawUnit(Slot.TargetOfTarget, cfg.TargetOfTarget, target?.TargetObject);

        void DrawUnit(Slot slot, UnitFrameConfig frame, IGameObject? actor)
        {
            if (!frame.Enabled) return;
            var view = Read(slot, actor, myId, slot != Slot.TargetOfTarget && (frame.ShowBuffs || frame.ShowDebuffs), cfg.HideWorldBuffs);
            if (actor == null && preview && (slot == Slot.Player || target == null)) view = Example(slot);
            if (view == null) return;
            // Aperçu (menu ouvert, « Aperçu de placement » ou barres déverrouillées) : incantation d'exemple
            // au repos, pour voir où elle tombe et tester le slidecast.
            if (slot == Slot.Player && frame.ShowCast && !view.Dead && view.Cast == null
                && preview && Example(slot).Cast is { } sample)
            {
                var elapsed = (float)(ImGui.GetTime() % sample.Total);
                sample.Pct = elapsed / sample.Total;
                sample.Left = sample.Total - elapsed;
                view.Cast = sample;
            }
            DrawFrame(slot, frame, view, unlocked);
        }
    }

    private void DrawFrame(Slot slot, UnitFrameConfig cfg, View v, bool unlocked)
    {
        editing = unlocked;
        var vp = ImGui.GetMainViewport();
        var screenC = vp.Pos + vp.Size / 2;
        var k = Math.Clamp(cfg.Scale, 0.5f, 3f) * Style.Global;
        var baseSize = FrameSize[(int)slot] * k;
        var defTl = screenC + FramePos[(int)slot] - baseSize / 2;
        var baseTl = cfg.X < 0 ? defTl : new Vector2(cfg.X, cfg.Y);
        LastTl[(int)slot] = baseTl;                  // place et taille RÉGLÉES (à 100 %) : ce que montre le menu
        LastSize[(int)slot] = baseSize;
        k *= BlockK;                                 // puis la taille du bloc par-dessus
        var size = baseSize * BlockK;
        var tl = ToScreen(baseTl);
        // L'interface du jeu passe devant : une fenêtre du jeu (menu, journal…) sur le cadre ou ses textes → on ne dessine pas.
        if (!unlocked && plugin.CoveredByGameWindow(tl - new Vector2(0, 30 * k), tl + size)) return;
        var disp = tl - defTl;                       // déplacement par rapport à DelvUI : les éléments non ancrés suivent

        if (!unlocked && v.Id != 0)
        {
            // Zone cliquable invisible sur le cadre : clic gauche = cibler, clic droit = menu natif du jeu (comme DelvUI).
            // Au-dessus d'une fenêtre du jeu, elle laisse passer la souris.
            if (Style.Canvas($"###SayaUnitClick{(int)slot}", tl, size, false, plugin.MouseOverGameWindow, out _, out _)
                && !plugin.MouseOverGameWindow && ImGui.IsWindowHovered())
            {
                if (ImGui.IsMouseClicked(ImGuiMouseButton.Left)) pendingTarget = v.Id;
                else if (ImGui.IsMouseClicked(ImGuiMouseButton.Right)) pendingMenu = v.Id;
            }
            ImGui.End();
        }
        if (unlocked)
        {
            if (Style.Canvas($"###SayaUnit{(int)slot}", tl, size, true, false, out _, out var moved))
            {
                if (Plugin.Moved(moved, tl) && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
                {
                    var b = ToBase(moved);
                    cfg.X = b.X; cfg.Y = b.Y; plugin.Save();
                    tl = moved; disp = tl - defTl;
                }
            }
            ImGui.End();
        }

        var dl = ImGui.GetBackgroundDrawList();
        var min = tl;
        var max = tl + size;
        var fs = 24f * k;

        // ----- PV (lissés comme « Smooth health » de DelvUI)
        var hpPct = v.Dead || v.MaxHp == 0 ? 0f : Math.Clamp(v.Hp / (float)v.MaxHp, 0f, 1f);
        var s = (int)slot;
        if (smoothId[s] != v.Id || !float.IsFinite(smooth[s])) { smoothId[s] = v.Id; smooth[s] = hpPct; }
        smooth[s] += (hpPct - smooth[s]) * Math.Min(1f, ImGui.GetIO().DeltaTime * 12f);
        Style.Bar(dl, min, max, smooth[s], v.Fill, FrameBg);

        // ----- bouclier : bande de 26 % de la hauteur, collée sous les PV, dans la place restante
        var manaOn = cfg.ShowMana && v.MaxMp > 0 && (v.IsPlayer || slot == Slot.Player) && !v.Dead;
        if (v.Shield > 0.001f && v.MaxHp > 0)
        {
            var sh = size.Y * 0.26f;
            var bottom = max.Y - (manaOn ? 10 * k : 0);
            var x0 = min.X + size.X * smooth[s];
            var x1 = Math.Min(max.X, x0 + size.X * v.Shield);
            if (x1 <= x0) { x1 = max.X; x0 = Math.Max(min.X, max.X - size.X * v.Shield); }   // PV pleins : bouclier calé à droite
            dl.AddRectFilled(new Vector2(x0, bottom - sh), new Vector2(x1, bottom), ShieldCol);
        }
        dl.AddRect(min, max, Style.Black, 0f, ImDrawFlags.None, 1f);

        // ----- mana : bande de 10 px en bas du cadre (ancrage « Bas » de DelvUI)
        if (manaOn)
        {
            var mh = 10 * k;
            var m0 = new Vector2(min.X, max.Y - mh);
            Style.Bar(dl, m0, max, v.Mp / (float)v.MaxMp, ManaFill);
            Style.TextIn(dl, fs, m0, max, 0.5f, 0xFFFFFFFF, v.Mp.ToString(CultureInfo.InvariantCulture), 0);   // gros chiffres qui débordent la fine barre, comme DelvUI
        }

        // ----- textes au-dessus du cadre : nom et PV | %
        var pct = (int)Math.Round(hpPct * 100, MidpointRounding.AwayFromZero);
        var hpTxt = ShortHp(v.Hp);   // « 167K », « 24,6M », comme DelvUI ([health:current-short])
        var hpLabel = v.Dead ? Loc.T("MORT") : $"{hpTxt} | {pct}";
        var textY = min.Y - Style.TextSize(fs, "Ag").Y;
        var hpWidth = Style.TextSize(fs, hpLabel).X;
        var inset = 5 * k;
        var name = FitName(v.Name, fs, slot == Slot.TargetOfTarget ? size.X : size.X - hpWidth - 3 * inset);
        var nameWidth = Style.TextSize(fs, name).X;
        var nameX = slot switch
        {
            Slot.Player => min.X + inset,
            Slot.Target => max.X - inset - nameWidth,
            _ => (min.X + max.X - nameWidth) / 2,
        };
        Style.Text(dl, fs, new Vector2(nameX, textY), 0xFFFFFFFF, name);
        if (slot != Slot.TargetOfTarget)
        {
            var hpX = slot == Slot.Player ? max.X - inset - hpWidth : min.X + inset;
            Style.Text(dl, fs, new Vector2(hpX, textY), 0xFFFFFFFF, hpLabel);
        }

        // ----- incantation
        if (cfg.ShowCast && v.Cast is { } cast && !v.Dead)
        {
            Vector2 c0, c1;
            // taille propre à l'incantation (le cadre peut grandir sans elle) ; la cible de la cible garde la sienne
            var ck = slot == Slot.TargetOfTarget ? k : Math.Clamp(cfg.CastScale, 0.5f, 3f) * Style.Global;
            var ch = 24 * ck;
            if (slot == Slot.TargetOfTarget)
            {
                var w = 120 * k;
                c0 = new Vector2((min.X + max.X) / 2 - w / 2, max.Y - 1);   // ancré sous le cadre (haut-centre au bas du cadre, -1)
                c1 = c0 + new Vector2(w, ch);
            }
            else
            {
                var half = new Vector2(254 * ck / 2, ch / 2);
                // (0, 0) = valeur posée par erreur depuis le menu avant qu'une incantation ait été vue : place par défaut
                if (cfg.CastX == 0 && cfg.CastY == 0) { cfg.CastX = cfg.CastY = -1; plugin.Save(); }
                if (cfg.CastX < 0)
                {
                    // Place DelvUI fixe à l'écran : la barre de PV peut bouger ou grandir, l'incantation ne bouge pas.
                    var cc = screenC + (slot == Slot.Player ? new Vector2(56, 372) : new Vector2(352, 360));
                    c0 = cc - half; c1 = cc + half;
                }
                else
                {
                    c0 = new Vector2(cfg.CastX, cfg.CastY);
                    c1 = c0 + half * 2;
                }
                LastCastTl[(int)slot] = c0;                  // réglage à 100 %
                LastCastSize[(int)slot] = c1 - c0;
                c0 = ToScreen(c0);                           // puis la taille du bloc
                c1 = c0 + (c1 - LastCastTl[(int)slot]) * BlockK;
                ck *= BlockK;
            }
            if (slot == Slot.Target && cfg.ShowDebuffs)
            {
                var debuffs = v.Auras.Count(a => a.Debuff);
                var rows = Math.Min(2, (debuffs + 5) / 6);
                if (rows > 0)
                {
                    var shift = MathF.Max(0, c1.Y - (textY - rows * 42 * k));
                    c0.Y -= shift;
                    c1.Y -= shift;
                }
            }
            DrawCast(dl, slot, cast, c0, c1, ck, 24f * ck);
        }

        // ----- buffs / débuffs
        if (!v.Dead && v.Auras.Count > 0)
        {
            switch (slot)
            {
                case Slot.Player:
                    // Une seule zone collée au cadre, juste au-dessus du nom : débuffs d'abord (bordure si dissipable), puis buffs.
                    DrawAuras(dl, v.Auras, cfg.ShowBuffs, cfg.ShowDebuffs,
                        min + new Vector2(0, -24) * k, new Vector2(270, 82), k, true);
                    break;
                case Slot.Target:
                    if (cfg.ShowBuffs)
                        DrawAuras(dl, v.Auras, true, false, min + new Vector2(278, 4) * k, new Vector2(120, 82), k, false);
                    if (cfg.ShowDebuffs)
                        DrawAuras(dl, v.Auras, false, true, new Vector2(min.X, textY), new Vector2(270, 82), k, false);
                    break;
            }
        }
    }

    private static string FitName(string name, float size, float available)
    {
        if (name.Length == 0 || Style.TextSize(size, name).X <= available) return name;
        var remaining = available - Style.TextSize(size, "…").X;
        if (remaining < 0) return "";
        var ends = StringInfo.ParseCombiningCharacters(name);
        var lo = 0;
        var hi = ends.Length;
        while (lo + 1 < hi)
        {
            var mid = (lo + hi) / 2;
            if (Style.TextSize(size, name[..ends[mid]]).X <= remaining) lo = mid;
            else hi = mid;
        }
        return name[..ends[lo]] + "…";
    }

    private static string ShortHp(uint v) =>
        v >= 1_000_000 ? (v / 1_000_000f).ToString("0.0", CultureInfo.CurrentCulture) + "M"
        : v >= 10_000 ? $"{(int)MathF.Round(v / 1000f)}K" : v.ToString(CultureInfo.InvariantCulture);

    private void DrawCast(ImDrawListPtr dl, Slot slot, CastInfo cast, Vector2 c0, Vector2 c1, float k, float fs)
    {
        var h = c1.Y - c0.Y;
        var hasIcon = slot != Slot.TargetOfTarget && cast.Icon != 0;
        var bar0 = new Vector2(c0.X + (hasIcon ? h : 0), c0.Y);
        var col = CastNormal;
        if (slot != Slot.Player)
        {
            if (cast.Interruptible) col = CastInterrupt;
            else col = cast.AttackType switch
            {
                >= 1 and <= 4 => CastPhysical,
                5 => CastMagical,
                6 => CastDarkness,
                _ => CastNormal,
            };
        }
        if (slot == Slot.Player && cast.Total > 0.6f)    // slide-cast : dernières 500 ms
        {
            // Zone de fin (on peut bouger sans couper le sort) : rouge sombre tant que la progression n'y est pas,
            // puis la progression la REMPLIT en rouge vif, à la suite du bleu.
            var w = c1.X - bar0.X;
            var zoneX = c1.X - w * Math.Min(0.5f / cast.Total, 1f);
            var progX = bar0.X + w * Math.Clamp(cast.Pct, 0f, 1f);
            dl.AddRectFilled(bar0, c1, Style.Empty);
            dl.AddRectFilled(new Vector2(zoneX, bar0.Y), c1, Style.WithAlpha(SlideCast, 0.35f));
            if (progX > bar0.X) Style.Gradient(dl, bar0, new Vector2(MathF.Min(progX, zoneX), c1.Y), col);
            if (progX > zoneX) Style.Gradient(dl, new Vector2(zoneX, bar0.Y), new Vector2(progX, c1.Y), SlideCast);
            dl.AddRect(bar0, c1, Style.Black, 0f, ImDrawFlags.None, 1f);
        }
        else Style.Bar(dl, bar0, c1, cast.Pct, col);
        if (hasIcon && textures.TryGetFromGameIcon(new GameIconLookup(cast.Icon), out var tex) && tex.TryGetWrap(out var wrap, out _) && wrap != null)
        {
            var i1 = new Vector2(c0.X + h, c1.Y);
            dl.AddImage(wrap.Handle, c0, i1);
            dl.AddRect(c0, i1, Style.Black, 0f, ImDrawFlags.None, 1f);
        }
        if (slot == Slot.TargetOfTarget)
            Style.TextIn(dl, fs, bar0, c1, 0.5f, 0xFFFFFFFF, cast.Name, 5 * k);
        else
        {
            var time = cast.Left.ToString("0.0", CultureInfo.InvariantCulture);
            var name = FitName(cast.Name, fs, c1.X - bar0.X - Style.TextSize(fs, time).X - 15 * k);
            Style.TextIn(dl, fs, bar0, c1, 0f, 0xFFFFFFFF, name, 5 * k);
            Style.TextIn(dl, fs, bar0, c1, 1f, 0xFFFFFFFF, time, 5 * k);
        }
    }

    // Joueur : débuffs en premier. Cible : mes effets en premier. Chaque catégorie conserve l'ordre du jeu.
    private void DrawAuras(ImDrawListPtr dl, List<Aura> auras, bool buffs, bool debuffs, Vector2 origin,
        Vector2 area, float k, bool player)
    {
        var icon = 40 * k;
        var pad = 2 * k;
        var perRow = Math.Max(1, (int)((area.X + 2) / 42));
        var capacity = perRow * Math.Max(1, (int)((area.Y + 2) / 42));
        var fs = 24f * k;
        var i = 0;
        var drawn = new List<(Vector2 p0, Vector2 p1, Aura a)>();
        for (var pass = 0; pass < 2 && i < capacity; pass++)
        foreach (var a in auras)
        {
            if (i == capacity) break;
            if ((a.Debuff ? !debuffs : !buffs) || (player ? a.Debuff : a.Mine) != (pass == 0)) continue;
            var col = i % perRow;
            var row = i / perRow;
            var x = origin.X + col * (icon + pad);
            var y = origin.Y - icon - row * (icon + pad);
            i++;
            var p0 = new Vector2(x, y);
            var p1 = p0 + new Vector2(icon);
            drawn.Add((p0, p1, a));
            if (!textures.TryGetFromGameIcon(new GameIconLookup(a.Icon), out var tex) || !tex.TryGetWrap(out var wrap, out _) || wrap == null) continue;
            dl.AddImage(wrap.Handle, p0, p1, Plugin.StatusUv0, Plugin.StatusUv1);
            if (player && a.Debuff && a.Dispel) dl.AddRect(p0, p1, DispelBorder, 0f, ImDrawFlags.None, 2f);
            else dl.AddRect(p0, p1, a.Mine ? OwnedBorder : Style.Black, 0f, ImDrawFlags.None, 1f);
            if (a.Left > 0)
            {
                var txt = a.Left >= 60 ? $"{(int)(a.Left / 60)}m" : $"{(int)MathF.Ceiling(a.Left)}";
                var ts = Style.TextSize(fs, txt);
                Style.Text(dl, fs, p0 + (new Vector2(icon) - ts) / 2, 0xFFFFFFFF, txt);
            }
            if (a.Stacks > 1)
            {
                var txt = a.Stacks.ToString();
                var ts = Style.TextSize(fs, txt);
                var pos = (p0 + p1) / 2 + new Vector2(16, -11) * k - ts / 2;
                WhiteOutline(dl, fs, pos, txt);
            }
        }
        AuraMouse(drawn, player);
    }

    private int auraZone;   // remis à 0 à chaque image (Draw) : noms de fenêtre stables, pas de fenêtres qui s'accumulent

    // Souris sur les icônes, comme DelvUI : une fenêtre invisible par liste (qui garde le clic pour elle), survol = infobulle
    // (nom + description du statut), clic droit sur un buff dont tu es la source = le retirer. Au-dessus d'une fenêtre du jeu
    // ou en mode édition : aucune interaction, le clic passe.
    private void AuraMouse(List<(Vector2 p0, Vector2 p1, Aura a)> drawn, bool player)
    {
        var zone = auraZone++;
        if (drawn.Count == 0 || editing || plugin.MouseOverGameWindow) return;
        var min = new Vector2(drawn.Min(d => d.p0.X), drawn.Min(d => d.p0.Y));
        var max = new Vector2(drawn.Max(d => d.p1.X), drawn.Max(d => d.p1.Y));
        var mouse = ImGui.GetMousePos();
        if (mouse.X < min.X || mouse.Y < min.Y || mouse.X > max.X || mouse.Y > max.Y) return;   // rien à faire hors de la liste
        if (!Style.Canvas($"###SayaAuras{zone}", min, max - min, false, false, out _, out _)) { ImGui.End(); return; }
        foreach (var (p0, p1, a) in drawn)
        {
            if (!ImGui.IsMouseHoveringRect(p0, p1) || a.Id == 0) continue;
            if (data.GetExcelSheet<Lumina.Excel.Sheets.Status>().GetRowOrDefault(a.Id) is { } r)
            {
                var title = r.Name.ExtractText();
                var desc = r.Description.ExtractText();
                ImGui.BeginTooltip();
                ImGui.PushTextWrapPos(300f * Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale);
                ImGui.TextColored(a.Debuff ? new Vector4(1f, 0.55f, 0.55f, 1f) : new Vector4(0.55f, 0.9f, 1f, 1f), title);
                if (desc.Length > 0) ImGui.TextUnformatted(desc);
                if (player && a.Category == 1 && a.Mine) ImGui.TextDisabled(Loc.T("Clic droit : retirer"));
                ImGui.PopTextWrapPos();
                ImGui.EndTooltip();
            }
            // Retirer : buffs seulement (catégorie 1), dont tu es la source, sur ton propre cadre ; appliqué sur le thread du jeu.
            if (player && a.Category == 1 && a.Mine && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
                pendingStatusOff = (a.Id, a.Source);
            break;
        }
        ImGui.End();
    }

    // texte noir à contour blanc (les piles de DelvUI)
    private static void WhiteOutline(ImDrawListPtr dl, float size, Vector2 pos, string txt)
    {
        var font = ImGui.GetFont();
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
            if (dx != 0 || dy != 0) dl.AddText(font, size, pos + new Vector2(dx, dy), 0xFFFFFFFF, txt);
        dl.AddText(font, size, pos, 0xFF000000, txt);
    }

    // ---------------------------------------------------------------- menu

    // ----- Taille du bloc : un zoom autour d'un point fixe (milieu du bas des cadres à 100 %).
    // Chaque élément garde SA place et SA taille réglées ; le bloc grandit d'un bloc, sans rien déplacer l'un par rapport à l'autre.
    internal static float BlockK = 1f;
    internal static Vector2 BlockPivot;
    internal static Vector2 ToScreen(Vector2 p) => BlockPivot + (p - BlockPivot) * BlockK;
    internal static Vector2 ToBase(Vector2 p) => BlockPivot + (p - BlockPivot) / BlockK;

    private static void UpdateBlock(UnitsConfig cfg, Vector2 screenC)
    {
        BlockK = Math.Clamp(float.IsFinite(cfg.BlockScale) ? cfg.BlockScale : 1f, 0.5f, 3f);
        UnitFrameConfig[] frames = [cfg.Player, cfg.Target, cfg.TargetOfTarget];
        var lo = new Vector2(float.MaxValue);
        var hi = new Vector2(float.MinValue);
        for (var i = 0; i < 3; i++)
        {
            if (!frames[i].Enabled) continue;
            var size = FrameSize[i] * Math.Clamp(frames[i].Scale, 0.5f, 3f) * Style.Global;
            var tl = frames[i].X < 0 ? screenC + FramePos[i] - size / 2 : new Vector2(frames[i].X, frames[i].Y);
            lo = Vector2.Min(lo, tl);
            hi = Vector2.Max(hi, tl + size);
        }
        BlockPivot = lo.X <= hi.X ? new Vector2((lo.X + hi.X) / 2, hi.Y) : screenC;
    }

    internal static readonly Vector2[] LastTl = new Vector2[3];   // position réelle de chaque cadre (pour le menu)
    internal static readonly Vector2[] LastSize = new Vector2[3];
    internal static readonly Vector2[] LastCastTl = new Vector2[3];
    internal static readonly Vector2[] LastCastSize = new Vector2[3];   // zéro tant qu'aucune incantation n'a été dessinée

    /// <summary>Place par défaut (DelvUI) de l'incantation, même si elle n'a encore jamais été dessinée.</summary>
    private static Vector2 DefaultCastTl(int slot, float scale)
    {
        var vp = ImGui.GetMainViewport();
        var ck = Math.Clamp(scale, 0.5f, 3f) * Style.Global;
        var c = vp.Pos + vp.Size / 2 + (slot == 0 ? new Vector2(56, 372) : new Vector2(352, 360));
        return c - new Vector2(254 * ck, 24 * ck) / 2;
    }

    /// <summary>La barre d'incantation d'un cadre, vue par les réglages « tout le bloc ».</summary>
    internal static Placement.Item CastItemFor(int slot, UnitFrameConfig c) => new()
    {
        Key = "cast" + slot, Label = Loc.T("Barre d'incantation"), Group = Placement.Combat,
        Min = LastCastTl[slot], Max = LastCastTl[slot] + LastCastSize[slot], Anchor = LastCastTl[slot],
        SetAnchor = p => { c.CastX = p.X; c.CastY = p.Y; },
        Resize = f => c.CastScale = Math.Clamp(c.CastScale * f, 0.5f, 3f),
        Reset = () => { c.CastX = c.CastY = -1; },
        SizeText = () => $"{c.CastScale * 100:0} %",
    };
    private static readonly string[] SlotNames = ["Joueur", "Cible", "Cible de la cible"];

    /// <summary>Le cadre vu par le mode placement et par les réglages « tout le bloc ».</summary>
    internal static Placement.Item ItemFor(int slot, UnitFrameConfig c) => new()
    {
        Key = "unit" + slot, Label = Loc.T(SlotNames[slot]), Group = Placement.Combat,
        Min = LastTl[slot], Max = LastTl[slot] + LastSize[slot], Anchor = LastTl[slot],
        SetAnchor = p => { c.X = p.X; c.Y = p.Y; },
        Resize = f => c.Scale = Math.Clamp(c.Scale * f, 0.5f, 3f),
        Reset = () => { c.X = c.Y = -1; },
        SizeText = () => $"{c.Scale * 100:0} %",
    };

    /// <summary>Cadres + jauge affichés, tels que vus par le mode placement (pour « tout le bloc »).</summary>
    internal static List<Placement.Item> BlockItems(Config all)
    {
        var list = new List<Placement.Item>();
        UnitFrameConfig[] frames = [all.Units.Player, all.Units.Target, all.Units.TargetOfTarget];
        for (var i = 0; all.Units.Enabled && i < 3; i++)
        {
            if (frames[i].Enabled && LastSize[i] != Vector2.Zero) list.Add(ItemFor(i, frames[i]));
            if (i < 2 && frames[i].Enabled && frames[i].ShowCast && LastCastSize[i] != Vector2.Zero) list.Add(CastItemFor(i, frames[i]));
        }
        if (all.Gauges.Enabled && JobGauges.LastSize != Vector2.Zero) list.Add(JobGauges.Item(all.Gauges));
        return list;
    }

    /// <summary>
    /// Page « Combat » du menu : onglets Bloc entier / Joueur / Cible / Cible de la cible / Jauge de job.
    /// Chaque onglet : des sections titrées, libellé à gauche, réglage à droite.
    /// </summary>
    internal static bool DrawCombatMenu(Config all)
    {
        MenuFrame = ImGui.GetFrameCount();
        JobGauges.MenuFrame = MenuFrame;          // aperçu de la jauge tant que la page est ouverte
        var changed = false;
        if (!ImGui.BeginTabBar("##combatTabs")) return false;
        if (ImGui.BeginTabItem(Loc.T("Bloc entier"))) { changed |= BlockTab(all); ImGui.EndTabItem(); }
        if (ImGui.BeginTabItem(Loc.T("Joueur"))) { changed |= FrameTab("p", all.Units, all.Units.Player, 0, true, true); ImGui.EndTabItem(); }
        if (ImGui.BeginTabItem(Loc.T("Cible"))) { changed |= FrameTab("t", all.Units, all.Units.Target, 1, true, true); ImGui.EndTabItem(); }
        if (ImGui.BeginTabItem(Loc.T("Cible de la cible"))) { changed |= FrameTab("tt", all.Units, all.Units.TargetOfTarget, 2, false, false); ImGui.EndTabItem(); }
        if (ImGui.BeginTabItem(Loc.T("Jauge de job"))) { changed |= GaugeTab(all.Gauges); ImGui.EndTabItem(); }
        if (ImGui.BeginTabItem(Loc.T("Transcendance"))) { changed |= Extras.DrawLimitTab(all.Extras); ImGui.EndTabItem(); }
        ImGui.EndTabBar();
        return changed;
    }

    private static bool BlockTab(Config all)
    {
        var changed = false;
        var set = BlockItems(all);
        Style.Section(Loc.T("Taille et position du bloc"));
        ImGui.TextDisabled(Loc.T("PV, cible, cible de la cible, jauge et incantation bougent ensemble."));
        ImGui.Spacing();
        if (Style.BeginForm("##block"))
        {
            changed |= Style.PercentRow(Loc.T("Taille du bloc"), "##blockSize", ref all.Units.BlockScale, 0.5f, 3f);
            if (set.Count > 0)
            {
                var min = set.Aggregate(new Vector2(float.MaxValue), (m, i) => Vector2.Min(m, i.Min));
                var p = min;
                Style.Row(Loc.T("Position du bloc (X, Y)"));
                if (ImGui.DragFloat2("##blockPos", ref p, 1f, 0f, 8000f, "%.0f"))
                {
                    Placement.MoveBy(set, p - min);
                    changed = true;
                }
            }
            Style.Row("");
            if (ImGui.Button(Loc.T("Remettre tout le bloc par défaut (place et taille)")))
            {
                foreach (var f in new[] { all.Units.Player, all.Units.Target, all.Units.TargetOfTarget })
                {
                    f.X = f.Y = -1; f.Scale = 1f; f.CastX = f.CastY = -1; f.CastScale = 1f;
                }
                all.Gauges.X = all.Gauges.Y = -1;
                all.Gauges.Scale = 1f;
                all.Units.BlockScale = 1f;
                changed = true;
            }
            ImGui.EndTable();
        }

        Style.Section(Loc.T("Affichage"));
        if (Style.BeginForm("##blockShow"))
        {
            changed |= Style.CheckRow(Loc.T("Afficher les cadres joueur / cible"), "##unitsOn", ref all.Units.Enabled);
            changed |= Style.CheckRow(Loc.T("Afficher la jauge de job"), "##gaugeOn", ref all.Gauges.Enabled);
            changed |= Style.CheckRow(Loc.T("Cacher la barre d'incantation du jeu"), "##hideCast", ref all.Units.HideNativeCast);
            changed |= Style.CheckRow(Loc.T("Cacher la jauge du jeu"), "##hideGauge", ref all.Gauges.HideNative);
            changed |= Style.CheckRow(Loc.T("Cacher les buffs du monde (repas, CL, manuels, sanctuaire…)"), "##worldAll", ref all.Units.HideWorldBuffs);
            ImGui.EndTable();
        }
        return changed;
    }

    private static bool FrameTab(string sfx, UnitsConfig units, UnitFrameConfig c, int slot, bool auras, bool castMovable)
    {
        var changed = false;
        Style.Section(Loc.T("Affichage"));
        if (Style.BeginForm("##show" + sfx))
        {
            changed |= Style.CheckRow(Loc.T("Afficher ce cadre"), "##en" + sfx, ref c.Enabled);
            changed |= Style.CheckRow(Loc.T("Barre de mana"), "##mp" + sfx, ref c.ShowMana);
            if (auras)
            {
                changed |= Style.CheckRow(Loc.T("Buffs"), "##buf" + sfx, ref c.ShowBuffs);
                changed |= Style.CheckRow(Loc.T("Débuffs"), "##deb" + sfx, ref c.ShowDebuffs);
                changed |= Style.CheckRow(Loc.T("Cacher les buffs du monde (repas, CL, manuels, sanctuaire…)"), "##world" + sfx, ref units.HideWorldBuffs);
            }
            ImGui.EndTable();
        }

        Style.Section(Loc.T("Taille et position"));
        if (Style.BeginForm("##place" + sfx))
        {
            changed |= Style.PercentRow(Loc.T("Taille"), "##k" + sfx, ref c.Scale, 0.5f, 3f);
            Style.Row(Loc.T("Position (X, Y)"));
            if (Style.PosControl("##pos" + sfx, ref c.X, ref c.Y, LastTl[slot], false)) changed = true;
            Style.Row("");
            if (ImGui.Button(Loc.T("Replacer ce cadre par défaut") + "##rst" + sfx)) { c.X = c.Y = -1; changed = true; }
            ImGui.EndTable();
        }

        Style.Section(Loc.T("Barre d'incantation"));
        if (Style.BeginForm("##cast" + sfx))
        {
            changed |= Style.CheckRow(Loc.T("Afficher"), "##castOn" + sfx, ref c.ShowCast);
            if (castMovable)
            {
                changed |= Style.PercentRow(Loc.T("Taille"), "##castK" + sfx, ref c.CastScale, 0.5f, 3f);
                Style.Row(Loc.T("Position (X, Y)"));
                var castNow = c.CastX >= 0 ? new Vector2(c.CastX, c.CastY)
                    : LastCastSize[slot] != Vector2.Zero ? LastCastTl[slot] : DefaultCastTl(slot, c.CastScale);
                if (Style.PosControl("##castPos" + sfx, ref c.CastX, ref c.CastY, castNow, false)) changed = true;
                Style.Row("");
                if (ImGui.Button(Loc.T("Replacer l'incantation") + "##castRst" + sfx)) { c.CastX = c.CastY = -1; c.CastScale = 1f; changed = true; }
            }
            ImGui.EndTable();
        }
        ImGui.TextDisabled(Loc.T("L'incantation a sa propre taille : agrandir le cadre ne l'agrandit pas."));
        return changed;
    }

    private static bool GaugeTab(GaugesConfig g)
    {
        var changed = false;
        Style.Section(Loc.T("Affichage"));
        if (Style.BeginForm("##gShow"))
        {
            changed |= Style.CheckRow(Loc.T("Afficher la jauge de job"), "##gOn", ref g.Enabled);
            changed |= Style.CheckRow(Loc.T("Cacher la jauge du jeu"), "##gHide", ref g.HideNative);
            ImGui.EndTable();
        }
        Style.Section(Loc.T("Taille et position"));
        if (Style.BeginForm("##gPlace"))
        {
            changed |= Style.PercentRow(Loc.T("Taille"), "##gK", ref g.Scale, 0.5f, 3f);
            Style.Row(Loc.T("Position (X, Y)"));
            if (Style.PosControl("##gPos", ref g.X, ref g.Y, JobGauges.LastPos, false)) changed = true;
            Style.Row("");
            if (ImGui.Button(Loc.T("Remettre à la place par défaut##jauge"))) { g.X = g.Y = -1; changed = true; }
            ImGui.EndTable();
        }
        return changed;
    }
}

internal static partial class Loc
{
    private static readonly Dictionary<string, (string en, string ja, string de)> UnitsTexts = new()
    {
        ["Clic droit : retirer"] = ("Right-click: remove", "右クリック：解除", "Rechtsklick: entfernen"),
        ["Cadres joueur / cible"] = ("Player / target frames", "プレイヤー／ターゲット", "Spieler / Ziel"),
        ["Afficher les cadres joueur / cible"] = ("Show player / target frames", "プレイヤー／ターゲット枠を表示", "Spieler-/Zielrahmen anzeigen"),
        ["Cacher la barre d'incantation du jeu"] = ("Hide the game's cast bar", "ゲームのキャストバーを隠す", "Spieleigene Zauberleiste ausblenden"),
        ["Déverrouille la barre pour déplacer les cadres à la souris."] = ("Unlock the bar to drag the frames with the mouse.", "バーのロックを解除すると、枠をマウスで動かせます。", "Leiste entsperren, um die Rahmen mit der Maus zu verschieben."),
        ["Joueur"] = ("Player", "プレイヤー", "Spieler"),
        ["Cible"] = ("Target", "ターゲット", "Ziel"),
        ["Cible de la cible"] = ("Target of target", "ターゲットのターゲット", "Ziel des Ziels"),
        ["Afficher ce cadre"] = ("Show this frame", "この枠を表示", "Diesen Rahmen anzeigen"),
        ["Échelle du cadre"] = ("Frame scale", "枠の拡大率", "Rahmengröße"),
        ["Barre de mana"] = ("Mana bar", "MPバー", "Manaleiste"),
        ["Barre d'incantation"] = ("Cast bar", "キャストバー", "Zauberleiste"),
        ["Buffs"] = ("Buffs", "強化", "Stärkungen"),
        ["Débuffs"] = ("Debuffs", "弱体", "Schwächungen"),
        ["Replacer ce cadre par défaut"] = ("Reset this frame to its default position", "この枠を初期位置に戻す", "Diesen Rahmen auf Standardposition zurücksetzen"),
    };
}
