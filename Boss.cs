using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;

namespace SayaBar;

[Serializable]
public sealed class BossConfig
{
    public bool Enabled = true;
    public bool Preview;
    public float X = -1, Y = -1;          // centre haut de la barre ; -1 = valeur par défaut
    public float Width = 800;
    public float Scale = 1.4f;            // agrandit texte, barre, icônes et incantation
    public float Height = 36;
    public bool ShowCast = true;
    public bool ShowStatuses = true;
    public bool ShowHpNumbers = true;
    public bool HideBehindGameWindows = true;
}

// Barre de boss : en combat, l'ennemi engagé qui a le plus de PV max (donc le boss),
// même si tu cibles un allié pour le soigner.
internal sealed class BossBar
{
    // dernière image où la section « Boss » du menu était ouverte : on montre alors l'aperçu
    internal static int MenuFrame = -10;

    private readonly Plugin plugin;
    private readonly IObjectTable objects;
    private readonly IDataManager data;
    private readonly ICondition condition;
    private readonly ITextureProvider textures;

    public BossBar(Plugin plugin, IObjectTable objects, IDataManager data, ICondition condition, ITextureProvider textures)
    {
        this.textures = textures;
        this.plugin = plugin;
        this.objects = objects;
        this.data = data;
        this.condition = condition;
    }

    private IBattleNpc? FindBoss()
    {
        IBattleNpc? best = null;
        foreach (var o in objects)
        {
            if (o is not IBattleNpc npc || npc.BattleNpcKind != BattleNpcSubKind.Combatant) continue;
            if (npc.IsDead || npc.MaxHp == 0 || !npc.IsTargetable) continue;
            if (!npc.StatusFlags.HasFlag(StatusFlags.InCombat) || !npc.StatusFlags.HasFlag(StatusFlags.Hostile)) continue;
            if (best == null || npc.MaxHp > best.MaxHp) best = npc;
        }
        return best;
    }

    // texte avec contour noir épais (2 px) pour ressortir sans fond
    private static void Thick(ImDrawListPtr dl, float size, Vector2 pos, uint col, string txt)
    {
        var font = ImGui.GetFont();
        for (var dx = -2; dx <= 2; dx++)
        for (var dy = -2; dy <= 2; dy++)
            if (dx != 0 || dy != 0)
                dl.AddText(font, size, pos + new Vector2(dx, dy), 0xE0000000, txt);
        dl.AddText(font, size, pos, col, txt);
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s[1..];

    private static string Short(uint v) =>
        v >= 1_000_000 ? $"{v / 1_000_000f:0.0}M" : v >= 10_000 ? $"{v / 1000f:0.0}K" : v.ToString();

    public void Draw(bool unlocked)
    {
        var cfg = plugin.Cfg.Boss;
        if (!cfg.Enabled) return;

        string name, castName = "";
        uint hp = 0, maxHp = 0;
        var statuses = new List<(uint icon, float left, ushort stacks, bool mine)>();
        float hpPct, castPct = 0, castLeft = 0;
        bool casting, interruptible = false;
        var menuOpen = ImGui.GetFrameCount() - MenuFrame <= 2;
        if (cfg.Preview || unlocked || menuOpen || plugin.Cfg.ShowAll)
        {
            var t = (float)ImGui.GetTime();
            // boss du Répons final (Endwalker), nom et attaques lus dans les données du jeu (bonne langue)
            name = Capitalize(data.GetExcelSheet<Lumina.Excel.Sheets.BNpcName>().GetRowOrDefault(10448)?.Singular.ToString() ?? "Endsinger");
            hpPct = 0.35f + 0.3f * MathF.Sin(t * 0.25f);
            maxHp = 40_000_000; hp = (uint)(maxHp * hpPct);
            var st = data.GetExcelSheet<Lumina.Excel.Sheets.Status>();
            statuses.Add((st.GetRow(1871).Icon, 30 - t % 30, 0, true));      // ton Lumen
            statuses.Add((st.GetRow(1221).Icon, 20 - t % 20, 0, false));     // Stratagèmes entrelacés
            statuses.Add((st.GetRow(638).Icon, 8 - t % 8, 2, false));         // Vulnérabilité augmentée x2
            casting = MathF.Sin(t * 0.7f) > -0.2f;
            castPct = (t * 0.25f) % 1f;
            castLeft = (1 - castPct) * 4f;
            uint[] casts = [26156, 26206, 26190, 26194, 27481];   // Élégie, Télos, Némésis, Hubris, Ultime destin
            var ci = (int)(t * 0.25f) % casts.Length;
            castName = data.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(casts[ci])?.Name.ToString() ?? "";
            interruptible = ci == 3;
        }
        else
        {
            if (!condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat]) return;
            var boss = FindBoss();
            if (boss == null) return;
            name = boss.Name.TextValue;
            hpPct = Math.Clamp(boss.CurrentHp / (float)boss.MaxHp, 0f, 1f);
            hp = boss.CurrentHp; maxHp = boss.MaxHp;
            var myId = objects.LocalPlayer?.EntityId ?? 0;
            foreach (var s in boss.StatusList)
            {
                if (s == null || s.StatusId == 0) continue;
                var row = s.GameData.Value;
                if (row.Icon == 0) continue;
                statuses.Add((row.Icon, s.RemainingTime, row.MaxStacks > 1 ? s.Param : (ushort)0, s.SourceId == myId && myId != 0));
            }
            statuses = [.. statuses.OrderByDescending(x => x.mine)];
            casting = cfg.ShowCast && boss.IsCasting && boss.TotalCastTime > 0;
            if (casting)
            {
                castPct = Math.Clamp(boss.CurrentCastTime / boss.TotalCastTime, 0f, 1f);
                castLeft = Math.Max(0, boss.TotalCastTime - boss.CurrentCastTime);
                interruptible = boss.IsCastInterruptible;
                castName = boss.CastActionType == 1
                    ? data.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(boss.CastActionId)?.Name.ToString() ?? ""
                    : "";
            }
        }

        var vp = ImGui.GetMainViewport();
        var k = Math.Clamp(cfg.Scale, 0.6f, 3f);
        var fs = ImGui.GetFontSize() * k;
        var baseFs = ImGui.GetFontSize();
        var w = cfg.Width;
        var h = Math.Clamp(cfg.Height, 8f, 80f) * k;
        var labelFs = fs * 1.1f;
        const float pad = 4f;
        var castH = 24f * k;
        var stH = 30f * k;                               // icônes d'état carrées
        var showCast = cfg.ShowCast && casting;
        var showSt = cfg.ShowStatuses && statuses.Count > 0;
        var total = new Vector2(w + pad * 2,
            pad + labelFs + 2 + h + (showSt || showCast ? 4 + Math.Max(showSt ? stH : 0, showCast ? castH : 0) : 0) + pad);
        var centerTop = new Vector2(
            cfg.X < 0 ? vp.Pos.X + vp.Size.X / 2 : cfg.X,
            cfg.Y < 0 ? vp.Pos.Y + vp.Size.Y * 0.04f : cfg.Y);
        var pos = centerTop - new Vector2(total.X / 2, 0);

        if (cfg.HideBehindGameWindows && !unlocked && plugin.CoveredByGameWindow(pos, pos + total)) return;

        ImGui.SetNextWindowPos(pos, unlocked ? ImGuiCond.Appearing : ImGuiCond.Always);
        ImGui.SetNextWindowSize(total, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, unlocked ? 1f : 0f);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, unlocked ? 0x80603010u : 0u);
        ImGui.PushStyleColor(ImGuiCol.Border, 0xFF40C8FFu);
        var flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar
                    | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings
                    | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoNav;
        if (!unlocked) flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoBackground;

        if (ImGui.Begin("###SayaBoss", flags))
        {
            var origin = ImGui.GetWindowPos();
            var ct = origin + new Vector2(total.X / 2, 0);
            if (unlocked && Plugin.Moved(ct, centerTop) && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
            {
                cfg.X = ct.X;
                cfg.Y = ct.Y;
                plugin.Save();
            }
            var dl = ImGui.GetWindowDrawList();
            if (unlocked)
                Plugin.Outlined(dl, fs, origin + new Vector2(pad, -fs - 2), 0xFF40C8FF, Loc.T("Boss"));

            var x0 = origin.X + pad;
            var x1 = x0 + w;
            var y = origin.Y + pad;

            // Au-dessus de la barre, comme tes cadres DelvUI : nom à gauche, « PV | % » à droite
            Plugin.Outlined(dl, labelFs, new Vector2(x0 + 2, y), 0xFFFFFFFF, name);
            var right = cfg.ShowHpNumbers && maxHp > 0 ? $"{Short(hp)} | {hpPct * 100:0.0}" : $"{hpPct * 100:0.0} %";
            var rs = ImGui.CalcTextSize(right) * (labelFs / baseFs);
            Plugin.Outlined(dl, labelFs, new Vector2(x1 - rs.X - 2, y), hpPct < 0.1f ? 0xFF5050FF : 0xFFFFFFFF, right);
            y += labelFs + 2;

            // Barre plate, angles droits, bordure noire fine (style DelvUI)
            var b0 = new Vector2(x0, y);
            var b1 = new Vector2(x1, y + h);
            dl.AddRectFilled(b0, b1, 0x99000000);
            if (hpPct > 0.002f)
                dl.AddRectFilled(b0, new Vector2(b0.X + w * hpPct, b1.Y), 0xFF2E30B8);
            dl.AddRect(b0, b1, 0xFF000000, 0f, ImDrawFlags.None, 1f);
            y += h;

            // Bonus / malus du boss : durée sur l'icône (style DelvUI), les tiens d'abord en doré
            var rowY = y + 4;
            var rowH = Math.Max(showSt ? stH : 0, showCast ? castH : 0);
            var stEnd = x0;
            if (showSt)
            {
                y = rowY + (rowH - stH) / 2;
                var iw = stH;                                   // carré, comme DelvUI
                var x = x0;
                var limit = showCast ? x1 - w * 0.3f : x1;    // l'incantation garde au moins 30 % de la largeur
                foreach (var (icon, left, stacks, mine) in statuses)
                {
                    if (x + iw > limit) break;
                    if (textures.TryGetFromGameIcon(new GameIconLookup(icon + (stacks > 1 ? (uint)stacks - 1 : 0)), out var tex))
                        dl.AddImage(tex.GetWrapOrEmpty().Handle, new Vector2(x, y), new Vector2(x + iw, y + stH), Plugin.StatusUv0, Plugin.StatusUv1);
                    dl.AddRect(new Vector2(x, y), new Vector2(x + iw, y + stH), mine ? 0xFF40C8FFu : 0xFF000000u, 0f, ImDrawFlags.None, mine ? 2f : 1f);
                    if (left > 0.5f)
                    {
                        var lt = left >= 60 ? $"{(int)(left / 60)}m" : $"{(int)Math.Ceiling(left)}";
                        var ls = ImGui.CalcTextSize(lt) * (fs / baseFs);
                        Plugin.Outlined(dl, fs, new Vector2(x + iw / 2 - ls.X / 2, y + stH - ls.Y + 1), mine ? 0xFF40C8FF : 0xFFFFFFFF, lt);
                    }
                    x += iw + 4;
                }
                stEnd = x;
            }
            // Incantation façon barre d'incantation DelvUI, sous les états, seulement pendant une incantation
            if (showCast)
            {
                var cy = rowY + (rowH - castH) / 2;
                var cx = showSt ? stEnd + 6 : x0;               // juste après la dernière icône
                var c0 = new Vector2(cx, cy);
                var c1 = new Vector2(x1, cy + castH);
                var cw = c1.X - c0.X;
                dl.AddRectFilled(c0, c1, 0x99000000);
                dl.AddRectFilled(c0, new Vector2(c0.X + cw * castPct, c1.Y), interruptible ? 0xFFD060C8u : 0xFFDB9A29u);
                dl.AddRect(c0, c1, 0xFF000000, 0f, ImDrawFlags.None, 1f);
                var ns = ImGui.CalcTextSize(castName) * (fs / baseFs);
                Plugin.Outlined(dl, fs, new Vector2(c0.X + 6, c0.Y + (castH - ns.Y) / 2), 0xFFFFFFFF, castName);
                var lt = $"{castLeft:0.0}";
                var ls = ImGui.CalcTextSize(lt) * (fs / baseFs);
                Plugin.Outlined(dl, fs, new Vector2(c1.X - ls.X - 6, c0.Y + (castH - ls.Y) / 2), 0xFFFFFFFF, lt);
            }
        }
        ImGui.End();
        ImGui.PopStyleColor(2);
        ImGui.PopStyleVar(2);
    }
}
