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
}

[Serializable]
public sealed class UnitsConfig
{
    public bool Enabled = true;
    public bool HideNativeCast = true;    // cache la barre d'incantation du jeu (« _CastBar »)
    public UnitFrameConfig Player = new();
    public UnitFrameConfig Target = new();
    public UnitFrameConfig TargetOfTarget = new() { ShowBuffs = false, ShowDebuffs = false, ShowCast = false };
}

internal sealed class UnitFrames : IDisposable
{
    // dernière image où la section du menu était ouverte : on montre alors l'aperçu animé
    internal static int MenuFrame = -10;

    private enum Slot { Player, Target, TargetOfTarget }

    private readonly record struct Aura(uint Icon, float Left, int Stacks, bool Mine, bool Debuff, bool Dispel);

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

    private bool nativeHidden;
    private readonly float[] smooth = new float[3];
    private readonly uint[] smoothId = new uint[3];
    private ulong? pendingTarget, pendingFocus;   // clics sur un cadre, appliqués sur le thread du jeu (Update)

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
        if (pendingFocus is { } f) { pendingFocus = null; if (objects.SearchById(f) is { } o) targets.FocusTarget = o; }
    }

    public void Dispose()
    {
        if (nativeHidden) { Style.SetNativeVisible(gui, "_CastBar", true); nativeHidden = false; }
    }

    // ---------------------------------------------------------------- données

    private static bool IsHostile(IGameObject o) =>
        o is IBattleNpc npc && npc.StatusFlags.HasFlag(StatusFlags.Hostile);

    private View? Read(IGameObject? o, uint myId, bool withAuras)
    {
        if (o is not IBattleChara c) return null;
        var v = new View
        {
            Id = c.EntityId, Name = c.Name.TextValue, Hp = c.CurrentHp, MaxHp = c.MaxHp, Mp = c.CurrentMp, MaxMp = c.MaxMp,
            Shield = Math.Clamp(c.ShieldPercentage / 100f, 0f, 1f), Dead = c.IsDead, IsPlayer = c is IPlayerCharacter,
        };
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
                var stacks = row.MaxStacks > 1 ? s.Param : (ushort)0;
                v.Auras.Add(new Aura(row.Icon + (stacks > 1 ? (uint)stacks - 1 : 0), s.RemainingTime > 0.05f ? s.RemainingTime : 0, stacks,
                    myId != 0 && s.SourceId == myId, row.StatusCategory == 2, row.CanDispel));
            }
        }
        return v;
    }

    private View Fake(Slot slot, float t)
    {
        var st = data.GetExcelSheet<Lumina.Excel.Sheets.Status>();
        uint Icon(uint id) => st.GetRowOrDefault(id)?.Icon ?? 0;
        uint[] casts = [26156, 26206, 26190, 26194, 27481];
        var actions = data.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        var v = new View();
        float hp;
        var castPhase = (t * 0.25f + (int)slot * 0.37f) % 1f;
        var ci = (int)(t * 0.25f + (int)slot) % casts.Length;
        var casting = MathF.Sin(t * 0.7f + (int)slot) > -0.2f;
        var me = objects.LocalPlayer;
        switch (slot)
        {
            case Slot.Player:
                v.Name = me?.Name.TextValue ?? "Saya";
                v.Fill = Style.JobColor(me?.ClassJob.RowId ?? 21);
                v.IsPlayer = true; v.MaxHp = 62_000; v.MaxMp = 10_000; v.Mp = (uint)(10_000 * (0.7f + 0.3f * MathF.Sin(t * 0.4f)));
                hp = 0.7f + 0.3f * MathF.Sin(t * 0.3f);
                v.Shield = 0.15f + 0.1f * MathF.Sin(t * 0.5f);
                v.Auras.Add(new Aura(Icon(48), 0, 0, false, false, false));
                v.Auras.Add(new Aura(Icon(1871), 30 - t % 30, 0, true, false, false));
                v.Auras.Add(new Aura(Icon(1221), 20 - t % 20, 0, false, false, false));
                v.Auras.Add(new Aura(Icon(2674), 12 - t % 12, 3, true, false, false));
                v.Auras.Add(new Aura(Icon(1195), 0, 0, false, false, false));
                v.Auras.Add(new Aura(Icon(638), 8 - t % 8, 2, false, true, true));
                v.Auras.Add(new Aura(Icon(43), 45 - t % 45, 0, false, true, false));
                break;
            case Slot.Target:
                v.Name = Capitalize(data.GetExcelSheet<Lumina.Excel.Sheets.BNpcName>().GetRowOrDefault(10448)?.Singular.ToString() ?? "Endsinger");
                v.Fill = Style.NpcHostile; v.Hostile = true; v.MaxHp = 40_000_000;
                hp = 0.35f + 0.3f * MathF.Sin(t * 0.25f);
                v.Auras.Add(new Aura(Icon(1871), 30 - t % 30, 0, true, false, false));
                v.Auras.Add(new Aura(Icon(1221), 0, 0, false, false, false));
                v.Auras.Add(new Aura(Icon(638), 8 - t % 8, 2, false, true, false));
                v.Auras.Add(new Aura(Icon(2674), 24 - t % 24, 0, true, true, false));
                v.Auras.Add(new Aura(Icon(43), 15 - t % 15, 0, true, true, false));
                v.Auras.Add(new Aura(Icon(1195), 0, 0, false, true, false));
                v.Auras.Add(new Aura(Icon(1871), 18 - t % 18, 0, false, true, false));
                v.Auras.Add(new Aura(Icon(1221), 9 - t % 9, 0, false, true, false));
                break;
            default:
                v.Name = Loc.Npc("Thancred"); v.Fill = Style.JobColor(21); v.IsPlayer = true;
                v.MaxHp = 58_000; v.MaxMp = 10_000; v.Mp = (uint)(10_000 * (0.5f + 0.4f * MathF.Sin(t * 0.6f)));
                hp = 0.8f + 0.2f * MathF.Sin(t * 0.35f);
                break;
        }
        v.Hp = (uint)(v.MaxHp * Math.Clamp(hp, 0.02f, 1f));
        if (casting && actions.GetRowOrDefault(casts[ci]) is { } a)
        {
            v.Cast = new CastInfo
            {
                Name = a.Name.ToString(), Icon = a.Icon, Pct = castPhase, Total = 4f, Left = (1 - castPhase) * 4f,
                Interruptible = ci == 3, AttackType = a.AttackType.RowId,
            };
        }
        return v;
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s[1..];

    // ---------------------------------------------------------------- dessin

    public void Draw(bool unlocked)
    {
        var cfg = plugin.Cfg.Units;
        var wantHidden = cfg.Enabled && cfg.HideNativeCast && cfg.Player.Enabled && cfg.Player.ShowCast;
        if (wantHidden) { Style.SetNativeVisible(gui, "_CastBar", false); nativeHidden = true; }
        else if (nativeHidden) { Style.SetNativeVisible(gui, "_CastBar", true); nativeHidden = false; }
        if (!cfg.Enabled) return;

        var preview = unlocked || ImGui.GetFrameCount() - MenuFrame <= 2 || plugin.Cfg.ShowAll;
        var t = (float)ImGui.GetTime();
        var me = objects.LocalPlayer;
        var myId = me?.EntityId ?? 0;
        var target = targets.Target;

        View? pv = null, tv = null, tt = null;
        if (cfg.Player.Enabled) pv = preview ? Fake(Slot.Player, t) : Read(me, myId, cfg.Player.ShowBuffs || cfg.Player.ShowDebuffs);
        if (cfg.Target.Enabled) tv = preview ? Fake(Slot.Target, t) : Read(target, myId, cfg.Target.ShowBuffs || cfg.Target.ShowDebuffs);
        if (cfg.TargetOfTarget.Enabled) tt = preview ? Fake(Slot.TargetOfTarget, t) : Read(target?.TargetObject, myId, false);

        if (pv != null) DrawFrame(Slot.Player, cfg.Player, pv, unlocked);
        if (tv != null) DrawFrame(Slot.Target, cfg.Target, tv, unlocked);
        if (tt != null) DrawFrame(Slot.TargetOfTarget, cfg.TargetOfTarget, tt, unlocked);
    }

    private void DrawFrame(Slot slot, UnitFrameConfig cfg, View v, bool unlocked)
    {
        var vp = ImGui.GetMainViewport();
        var screenC = vp.Pos + vp.Size / 2;
        var k = Math.Clamp(cfg.Scale, 0.5f, 3f);
        var size = FrameSize[(int)slot] * k;
        var defTl = screenC + FramePos[(int)slot] - size / 2;
        var tl = cfg.X < 0 ? defTl : new Vector2(cfg.X, cfg.Y);
        var disp = tl - defTl;                       // déplacement par rapport à DelvUI : les éléments non ancrés suivent

        if (!unlocked && v.Id != 0)
        {
            // Zone cliquable invisible sur le cadre : clic gauche = cibler, clic droit = cible focus (comme le groupe).
            // Au-dessus d'une fenêtre du jeu, elle laisse passer la souris.
            if (Style.Canvas($"###SayaUnitClick{(int)slot}", tl, size, false, plugin.MouseOverGameWindow, out _, out _)
                && !plugin.MouseOverGameWindow && ImGui.IsWindowHovered())
            {
                if (ImGui.IsMouseClicked(ImGuiMouseButton.Left)) pendingTarget = v.Id;
                else if (ImGui.IsMouseClicked(ImGuiMouseButton.Right)) pendingFocus = v.Id;
            }
            ImGui.End();
        }
        if (unlocked)
        {
            if (Style.Canvas($"###SayaUnit{(int)slot}", tl, size, true, false, out _, out var moved))
            {
                if (Plugin.Moved(moved, tl) && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
                {
                    cfg.X = moved.X; cfg.Y = moved.Y; plugin.Save();
                    tl = moved; disp = tl - defTl;
                }
            }
            ImGui.End();
        }

        var dl = ImGui.GetBackgroundDrawList();
        var min = tl;
        var max = tl + size;
        var fs = ImGui.GetFontSize() * k * 1.1f;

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
            Style.TextIn(dl, Math.Max(8, fs * 0.7f), m0, max, 0.5f, 0xFFFFFFFF, v.Mp.ToString(CultureInfo.InvariantCulture), 0);
        }

        // ----- textes au-dessus du cadre : nom et PV | %
        var pct = (int)Math.Round(hpPct * 100, MidpointRounding.AwayFromZero);
        var hpTxt = ShortHp(v.Hp);   // « 167K », « 24,6M », comme DelvUI ([health:current-short])
        var hpLabel = v.Dead ? Loc.T("MORT") : $"{hpTxt} | {pct}%";
        var textY = min.Y - Style.TextSize(fs, "Ag").Y;
        switch (slot)
        {
            case Slot.Player:
                Style.Text(dl, fs, new Vector2(min.X + 5 * k, textY), 0xFFFFFFFF, v.Name);
                Style.Text(dl, fs, new Vector2(max.X - 5 * k - Style.TextSize(fs, hpLabel).X, textY), 0xFFFFFFFF, hpLabel);
                break;
            case Slot.Target:
                Style.Text(dl, fs, new Vector2(min.X + 5 * k, textY), 0xFFFFFFFF, hpLabel);
                Style.Text(dl, fs, new Vector2(max.X - 5 * k - Style.TextSize(fs, v.Name).X, textY), 0xFFFFFFFF, v.Name);
                break;
            default:
                Style.Text(dl, fs, new Vector2((min.X + max.X) / 2 - Style.TextSize(fs, v.Name).X / 2, textY), 0xFFFFFFFF, v.Name);
                break;
        }

        // ----- incantation
        if (cfg.ShowCast && v.Cast is { } cast && !v.Dead)
        {
            Vector2 c0, c1;
            var ch = 24 * k;
            if (slot == Slot.TargetOfTarget)
            {
                var w = 120 * k;
                c0 = new Vector2((min.X + max.X) / 2 - w / 2, max.Y - 1);   // ancré sous le cadre (haut-centre au bas du cadre, -1)
                c1 = c0 + new Vector2(w, ch);
            }
            else
            {
                var cc = screenC + (slot == Slot.Player ? new Vector2(56, 372) : new Vector2(352, 360)) + disp;
                var half = new Vector2(254 * k / 2, ch / 2);
                c0 = cc - half; c1 = cc + half;
            }
            DrawCast(dl, slot, cast, c0, c1, k, fs);
        }

        // ----- buffs / débuffs
        if (!v.Dead && v.Auras.Count > 0)
        {
            switch (slot)
            {
                case Slot.Player:
                    // Une seule zone collée au cadre, juste au-dessus du nom : débuffs d'abord (bordure si dissipable), puis buffs.
                    DrawAuras(dl, v.Auras.Where(a => (a.Debuff && cfg.ShowDebuffs) || (!a.Debuff && cfg.ShowBuffs)).OrderByDescending(a => a.Debuff),
                        min + new Vector2(0, -24) * k, new Vector2(270, 82), true, k, true, false);
                    break;
                case Slot.Target:
                    if (cfg.ShowBuffs)
                        DrawAuras(dl, v.Auras.Where(a => !a.Debuff), min + new Vector2(278, 4) * k, new Vector2(120, 82), true, k, false, true);
                    if (cfg.ShowDebuffs)
                        DrawAuras(dl, v.Auras.Where(a => a.Debuff), min + new Vector2(0, -24) * k, new Vector2(270, 82), true, k, false, true);   // collés au-dessus du nom
                    break;
            }
        }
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
            if (progX > bar0.X) dl.AddRectFilled(bar0, new Vector2(MathF.Min(progX, zoneX), c1.Y), col);
            if (progX > zoneX) dl.AddRectFilled(new Vector2(zoneX, bar0.Y), new Vector2(progX, c1.Y), SlideCast);
            dl.AddRect(bar0, c1, Style.Black, 0f, ImDrawFlags.None, 1f);
        }
        else Style.Bar(dl, bar0, c1, cast.Pct, col);
        if (hasIcon && textures.TryGetFromGameIcon(new GameIconLookup(cast.Icon), out var tex) && tex.TryGetWrap(out var wrap, out _) && wrap != null)
        {
            var i1 = new Vector2(c0.X + h, c1.Y);
            dl.AddImage(wrap.Handle, c0, i1);
            dl.AddRect(c0, i1, Style.Black, 0f, ImDrawFlags.None, 1f);
        }
        var tfs = fs * 0.9f;
        if (slot == Slot.TargetOfTarget)
            Style.TextIn(dl, tfs, bar0, c1, 0.5f, 0xFFFFFFFF, cast.Name, 5 * k);
        else
        {
            Style.TextIn(dl, tfs, bar0, c1, 0f, 0xFFFFFFFF, cast.Name, 5 * k);
            Style.TextIn(dl, tfs, bar0, c1, 1f, 0xFFFFFFFF, cast.Left.ToString("0.0", CultureInfo.InvariantCulture), 5 * k);
        }
    }

    /// <summary>
    /// Liste d'icônes 40 px, écart 2 px, dans une zone ; origine = coin où commence la liste
    /// (haut-gauche si ça pousse vers le bas, bas-gauche si ça pousse vers le haut). Mes statuts d'abord si mineFirst.
    /// </summary>
    private void DrawAuras(ImDrawListPtr dl, IEnumerable<Aura> list, Vector2 origin, Vector2 area, bool up, float k, bool dispelBorder, bool mineFirst)
    {
        var icon = 40 * k;
        var pad = 2 * k;
        var perRow = Math.Max(1, (int)((area.X * k + pad) / (icon + pad)));
        var rows = Math.Max(1, (int)((area.Y * k + pad) / (icon + pad)));
        var items = mineFirst ? list.OrderByDescending(a => a.Mine).ToList() : list.ToList();
        var fs = ImGui.GetFontSize() * k;
        for (var i = 0; i < items.Count && i < perRow * rows; i++)
        {
            var a = items[i];
            var col = i % perRow;
            var row = i / perRow;
            var x = origin.X + col * (icon + pad);
            var y = up ? origin.Y - icon - row * (icon + pad) : origin.Y + row * (icon + pad);
            var p0 = new Vector2(x, y);
            var p1 = p0 + new Vector2(icon);
            if (!textures.TryGetFromGameIcon(new GameIconLookup(a.Icon), out var tex) || !tex.TryGetWrap(out var wrap, out _) || wrap == null) continue;
            dl.AddImage(wrap.Handle, p0, p1, Plugin.StatusUv0, Plugin.StatusUv1);
            if (dispelBorder && a.Debuff && a.Dispel) dl.AddRect(p0, p1, DispelBorder, 0f, ImDrawFlags.None, 2f);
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

    private static bool DrawFrameMenu(string title, string sfx, UnitFrameConfig c, bool mana, bool cast, bool auras)
    {
        var changed = false;
        if (!ImGui.CollapsingHeader($"{Loc.T(title)}###hdr{sfx}", ImGuiTreeNodeFlags.DefaultOpen)) return false;
        var en = c.Enabled;
        if (ImGui.Checkbox(Loc.T("Afficher ce cadre") + "##en" + sfx, ref en)) { c.Enabled = en; changed = true; }
        var k = c.Scale;
        if (ImGui.SliderFloat(Loc.T("Échelle du cadre") + "##k" + sfx, ref k, 0.5f, 3f, "%.2f")) { c.Scale = k; changed = true; }
        if (mana) { var b = c.ShowMana; if (ImGui.Checkbox(Loc.T("Barre de mana") + "##mp" + sfx, ref b)) { c.ShowMana = b; changed = true; } }
        if (cast) { var b = c.ShowCast; if (ImGui.Checkbox(Loc.T("Barre d'incantation") + "##cast" + sfx, ref b)) { c.ShowCast = b; changed = true; } }
        if (auras)
        {
            var b = c.ShowBuffs; if (ImGui.Checkbox(Loc.T("Buffs") + "##buf" + sfx, ref b)) { c.ShowBuffs = b; changed = true; }
            var d = c.ShowDebuffs; if (ImGui.Checkbox(Loc.T("Débuffs") + "##deb" + sfx, ref d)) { c.ShowDebuffs = d; changed = true; }
        }
        if (ImGui.Button(Loc.T("Replacer ce cadre par défaut") + "##rst" + sfx)) { c.X = c.Y = -1; changed = true; }
        ImGui.Spacing();
        return changed;
    }

    /// <summary>Section du menu ; renvoie true si un réglage a changé (le plugin sauvegarde).</summary>
    internal static bool DrawMenu(UnitsConfig cfg)
    {
        MenuFrame = ImGui.GetFrameCount();
        var changed = false;
        var en = cfg.Enabled;
        if (ImGui.Checkbox(Loc.T("Afficher les cadres joueur / cible"), ref en)) { cfg.Enabled = en; changed = true; }
        var hn = cfg.HideNativeCast;
        if (ImGui.Checkbox(Loc.T("Cacher la barre d'incantation du jeu"), ref hn)) { cfg.HideNativeCast = hn; changed = true; }
        ImGui.TextDisabled(Loc.T("Déverrouille la barre pour déplacer les cadres à la souris."));
        ImGui.Spacing();
        changed |= DrawFrameMenu("Joueur", "p", cfg.Player, true, true, true);
        changed |= DrawFrameMenu("Cible", "t", cfg.Target, true, true, true);
        changed |= DrawFrameMenu("Cible de la cible", "tt", cfg.TargetOfTarget, true, true, false);
        return changed;
    }
}

internal static partial class Loc
{
    private static readonly Dictionary<string, (string en, string ja, string de)> UnitsTexts = new()
    {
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
