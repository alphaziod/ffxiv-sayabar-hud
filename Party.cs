using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace SayaBar;

[Serializable]
public sealed class PartyLayout
{
    public float X = -1, Y = -1;          // coin bas-droit du bloc ; -1 = valeur par défaut
    public float Width = 240;
    public float RowHeight = 40;
}

public enum PartyMode { Light4, Full8, Raid24 }

[Serializable]
public sealed class PartyConfig
{
    public PartyLayout Light = new() { Width = 290, RowHeight = 56 };   // donjons (4)
    public PartyLayout Full = new() { Width = 240, RowHeight = 40 };    // raids (8)
    public PartyLayout Raid = new() { Width = 240, RowHeight = 36 };    // alliance (ton groupe de 8)
    public PartyLayout For(PartyMode m) => m switch { PartyMode.Light4 => Light, PartyMode.Raid24 => Raid, _ => Full };
    public bool Enabled = true;
    public float Spacing = 3;
    public int Preview;                   // 0 = non, 4, 8 ou 24 = faux groupe
    // Alliance (raids à 24) : les 16 autres, petits, dans un coin
    public bool AllianceEnabled = true;
    public float AX = -1, AY = -1;        // -1 = coin bas-gauche, au-dessus du chat
    public float AllianceWidth = 150;
    public float AllianceRowHeight = 18;
    public bool SortByRole = true;
    public bool ShowWhenSolo;
    public bool ShowMyBuffs = true;
    public bool ShowDebuffs = true;
    public float Range = 30;
    public bool HideBehindGameWindows = true;
}

internal sealed class PartyFrames
{
    internal static Vector2 LastAnchor, LastAlliance;   // positions réelles (pour le menu)
    private readonly Plugin plugin;
    private readonly IPartyList party;
    private readonly IObjectTable objects;
    private readonly ITargetManager targets;
    private readonly ITextureProvider textures;
    private readonly IDataManager data;
    private readonly string jobIconDir;
    // aperçu effectif : celui du profil, sinon « Tout afficher » = raid complet (groupe + alliance)
    private int Prev => plugin.Cfg.Party.Preview != 0 ? plugin.Cfg.Party.Preview : plugin.Cfg.ShowAll ? 24 : 0;
    // identifiants seulement : l'objet est re-cherché au moment de cibler (il peut avoir disparu entre-temps)
    private ulong? pendingTarget;
    private ulong? pendingFocus;
    private readonly Dictionary<uint, string?> jobIconCache = [];

    private struct Member
    {
        public string Name;
        public uint Job;
        public byte Role;                 // 1 tank, 4 soigneur, sinon DPS
        public uint Hp, MaxHp, Mp, MaxMp;
        public float Shield;              // 0..1 des PV max
        public bool Dead, Far, IsTarget;
        public IGameObject? Obj;
        public List<(uint icon, float left, bool dispel)> Debuffs;
        public List<(uint icon, float left)> MyBuffs;
        public bool HasDispel => Debuffs.Any(d => d.dispel);
    }

    private List<(int group, Member m)> CollectAlliance(PartyConfig cfg)
    {
        var res = new List<(int, Member)>();
        var me = objects.LocalPlayer;
        var jobs = data.GetExcelSheet<ClassJob>();
        var currentTarget = targets.Target?.GameObjectId;
        if (Prev == 24)
        {
            uint[] pj = [21, 33, 20, 31, 22, 25, 38, 27, 32, 40, 39, 23, 41, 35, 30, 34];
            var t = (float)ImGui.GetTime();
            for (var i = 0; i < pj.Length; i++)
            {
                var hp = Math.Clamp(0.6f + 0.4f * MathF.Sin(t * 0.5f + i), 0.05f, 1f);
                res.Add((i / 8, new Member
                {
                    Name = Loc.F("Allié {0}", i + 1), Job = pj[i], Role = jobs.GetRow(pj[i]).Role, MaxHp = 150000, Hp = (uint)(150000 * hp),
                    Dead = i == 6, Far = i is 3 or 12, Debuffs = i == 9 ? [(0, 0, true)] : [], MyBuffs = [],
                }));
            }
            return res;
        }
        if (!party.IsAlliance) return res;
        var n = 0;
        for (var i = 0; i < 20; i++)
        {
            var addr = party.GetAllianceMemberAddress(i);
            if (addr == IntPtr.Zero) continue;
            var pm = party.CreateAllianceMemberReference(addr);
            if (pm == null || pm.EntityId is 0 or 0xE0000000 || pm.MaxHP == 0) continue;
            var obj = pm.GameObject;
            var m = new Member
            {
                Name = pm.Name.TextValue, Job = pm.ClassJob.RowId, Role = jobs.GetRow(pm.ClassJob.RowId).Role,
                Hp = pm.CurrentHP, MaxHp = pm.MaxHP, Obj = obj, Dead = pm.CurrentHP == 0,
                Far = obj == null || (me != null && Vector3.Distance(me.Position, pm.Position) > cfg.Range),
                IsTarget = obj != null && obj.GameObjectId == currentTarget, Debuffs = [], MyBuffs = [],
            };
            FillStatuses(ref m, pm.Statuses, me?.EntityId ?? 0);
            res.Add((i / 8, m));
            n++;
        }
        return res;
    }

    public PartyFrames(Plugin plugin, IPartyList party, IObjectTable objects, ITargetManager targets,
        ITextureProvider textures, IDataManager data)
    {
        this.plugin = plugin;
        this.party = party;
        this.objects = objects;
        this.targets = targets;
        this.textures = textures;
        this.data = data;
        jobIconDir = Path.Combine(plugin.Pi.AssemblyLocation.DirectoryName ?? "", "Jobs");
    }

    // Changement de cible sur le thread du jeu.
    public void Update()
    {
        if (pendingTarget is { } t) { pendingTarget = null; if (objects.SearchById(t) is { } o) targets.Target = o; }
        if (pendingFocus is { } f) { pendingFocus = null; if (objects.SearchById(f) is { } o) targets.FocusTarget = o; }
    }

    private static readonly (uint r, uint g, uint b) Tank = (70, 120, 200), Healer = (70, 170, 110), Dps = (200, 75, 75);

    private static (uint r, uint g, uint b) RoleColor(byte role) => role switch { 1 => Tank, 4 => Healer, _ => Dps };

    private static uint Rgba((uint r, uint g, uint b) c, float a = 1f) =>
        ((uint)(Math.Clamp(a, 0f, 1f) * 255) << 24) | (c.b << 16) | (c.g << 8) | c.r;

    private static (uint, uint, uint) Lerp((uint r, uint g, uint b) a, (uint r, uint g, uint b) b, float t) =>
        ((uint)(a.r + (b.r - (float)a.r) * t), (uint)(a.g + (b.g - (float)a.g) * t), (uint)(a.b + (b.b - (float)a.b) * t));

    private List<Member> Collect(PartyConfig cfg)
    {
        var list = new List<Member>();
        var me = objects.LocalPlayer;
        var jobs = data.GetExcelSheet<ClassJob>();
        var currentTarget = targets.Target?.GameObjectId;

        if (Prev is 4 or 8 or 24)
        {
            var t = (float)ImGui.GetTime();
            var st = data.GetExcelSheet<Lumina.Excel.Sheets.Status>();
            uint regen = st.GetRow(158).Icon, para = st.GetRow(17).Icon;

            // Composition : 4 = T,S,D,D ; 8 et 24 = T,T,S,S,D,D,D,D. Tu prends la place de ton rôle.
            static int RoleKey(byte r) => r == 1 ? 0 : r == 4 ? 1 : 2;   // 0 tank, 1 soigneur, 2 DPS
            var need = Prev == 4 ? new[] { 1, 1, 2 } : new[] { 2, 2, 4 };
            var myRole = me != null ? RoleKey(jobs.GetRow(me.ClassJob.RowId).Role) : -1;
            if (myRole >= 0) need[myRole]--;

            // (nom, job dans son rôle, job de repli en DPS)
            var pool = new List<(string name, uint job, uint dpsJob)>
            {
                ("Emet-Selch", 32, 27), ("G'raha Tia", 24, 25), ("Sphène", 42, 42),
            };
            if (Prev != 4)
                pool.AddRange([("Thancred", 37, 37), ("Y'shtola", 28, 25), ("Estinien", 22, 22), ("Alisaie", 35, 35)]);

            var npcs = new List<(string name, uint job)>();
            var leftovers = new List<(string name, uint dpsJob)>();
            foreach (var (name, job, dpsJob) in pool)
            {
                var r = RoleKey(jobs.GetRow(job).Role);
                if (need[r] > 0) { need[r]--; npcs.Add((name, job)); }
                else leftovers.Add((name, dpsJob));
            }
            foreach (var (name, dpsJob) in leftovers)        // ex. G'raha Tia passe DPS si tu es soigneuse
                if (need[2] > 0) { need[2]--; npcs.Add((name, dpsJob)); }

            if (me != null) list.Add(FromCharacter(me, me, currentTarget, cfg));   // toi, pour de vrai : clic = te cibler
            for (var i = 0; i < npcs.Count; i++)
            {
                var (name, job) = npcs[i];
                var hpPct = 0.55f + 0.45f * MathF.Sin(t * 0.6f + i * 1.3f);
                list.Add(new Member
                {
                    Name = Loc.Npc(name), Job = job, Role = jobs.GetRow(job).Role, MaxHp = 160000, Hp = (uint)(160000 * Math.Clamp(hpPct, 0.08f, 1f)),
                    MaxMp = 10000, Mp = 7000, Shield = i == 0 ? 0.18f : 0, Dead = Prev != 4 && i == 4, Far = i == 2,
                    Debuffs = i == 1 ? [(para, 12, true)] : [], MyBuffs = i == 0 ? [(regen, 14)] : [],
                });
            }
        }
        else
        {
            if (party.Length == 0)
            {
                if (!cfg.ShowWhenSolo || me == null) return list;
                list.Add(FromCharacter(me, me, currentTarget, cfg));
            }
            else
            {
                for (var i = 0; i < party.Length; i++)
                {
                    var pm = party[i];
                    if (pm == null) continue;
                    var obj = pm.GameObject;
                    var m = new Member
                    {
                        Name = pm.Name.TextValue, Job = pm.ClassJob.RowId, Role = jobs.GetRow(pm.ClassJob.RowId).Role,
                        Hp = pm.CurrentHP, MaxHp = pm.MaxHP, Mp = pm.CurrentMP, MaxMp = pm.MaxMP, Obj = obj,
                        Dead = pm.CurrentHP == 0 && pm.MaxHP > 0,
                        Far = obj == null || (me != null && Vector3.Distance(me.Position, pm.Position) > cfg.Range),
                        IsTarget = obj != null && obj.GameObjectId == currentTarget,
                        Debuffs = [], MyBuffs = [],
                    };
                    if (obj is ICharacter ch) m.Shield = ch.ShieldPercentage / 100f;
                    FillStatuses(ref m, pm.Statuses, me?.EntityId ?? 0);
                    list.Add(m);
                }
            }
        }

        if (cfg.SortByRole)
            list = [.. list.OrderBy(m => m.Role switch { 1 => 0, 4 => 1, _ => 2 })];
        return list;
    }

    private Member FromCharacter(ICharacter c, IGameObject me, ulong? currentTarget, PartyConfig cfg)
    {
        var jobs = data.GetExcelSheet<ClassJob>();
        var m = new Member
        {
            Name = c.Name.TextValue, Job = c.ClassJob.RowId, Role = jobs.GetRow(c.ClassJob.RowId).Role,
            Hp = c.CurrentHp, MaxHp = c.MaxHp, Mp = c.CurrentMp, MaxMp = c.MaxMp, Obj = c, Dead = c.IsDead,
            Shield = c.ShieldPercentage / 100f, IsTarget = c.GameObjectId == currentTarget, Debuffs = [], MyBuffs = [],
        };
        if (c is IBattleChara bc) FillStatuses(ref m, bc.StatusList, me.EntityId);
        return m;
    }

    private static void FillStatuses(ref Member m, Dalamud.Game.ClientState.Statuses.StatusList statuses, uint myId)
    {
        foreach (var s in statuses)
        {
            if (s == null || s.StatusId == 0) continue;
            var row = s.GameData.Value;
            if (row.Icon == 0) continue;
            if (row.StatusCategory == 2 && m.Debuffs.Count < 4)
                m.Debuffs.Add((row.Icon, s.RemainingTime, row.CanDispel));
            else if (row.StatusCategory == 1 && s.SourceId == myId && myId != 0 && m.MyBuffs.Count < 4)
                m.MyBuffs.Add((row.Icon, s.RemainingTime));
        }
    }

    public void Draw(bool unlocked)
    {
        var cfg = plugin.Cfg.Party;
        if (!cfg.Enabled) return;
        DrawAlliance(cfg, unlocked);
        var members = Collect(cfg);
        if (members.Count == 0 && !unlocked) return;
        var mode = Prev switch
        {
            4 => PartyMode.Light4, 8 => PartyMode.Full8, 24 => PartyMode.Raid24,
            _ => party.IsAlliance ? PartyMode.Raid24 : members.Count <= 4 ? PartyMode.Light4 : PartyMode.Full8,
        };
        var lay = cfg.For(mode);
        var shown = Math.Max(members.Count, unlocked ? 4 : 0);

        var h = lay.RowHeight * Style.Global;
        var w = lay.Width * Style.Global;
        var slots = mode == PartyMode.Light4 ? 4 : 8;
        const float pad = 6f;
        var rows = unlocked ? slots : Math.Max(1, shown);                 // taille exacte : pas de zone vide qui avale les clics
        var blockH = rows * h + (rows - 1) * cfg.Spacing + pad * 2;       // ancré en bas : grandit vers le haut
        var total = new Vector2(w + pad * 2, blockH);
        var vp = ImGui.GetMainViewport();
        // ancrage : coin bas-droit du bloc (juste à gauche de la grille de sorts), quelle que soit la taille
        var anchor = new Vector2(
            lay.X < 0 ? vp.Pos.X + vp.Size.X * 0.3445f : lay.X,
            lay.Y < 0 ? vp.Pos.Y + vp.Size.Y * 0.975f : lay.Y);
        LastAnchor = anchor;
        var pos = anchor - total;

        ImGui.SetNextWindowPos(pos, unlocked ? ImGuiCond.Appearing : ImGuiCond.Always);
        ImGui.SetNextWindowSize(total, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, unlocked ? 1f : 0f);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, unlocked ? 0x80603010u : 0u);
        ImGui.PushStyleColor(ImGuiCol.Border, 0xFF40C8FFu);
        var flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar
                    | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings
                    | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoNav;
        if (!unlocked) flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBackground;
        if (plugin.MouseOverGameWindow) flags |= ImGuiWindowFlags.NoInputs;

        if (ImGui.Begin("###SayaParty", flags))
        {
            var origin = ImGui.GetWindowPos();
            var br = origin + total;
            if (unlocked && Plugin.Moved(br, anchor) && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
            {
                lay.X = br.X;
                lay.Y = br.Y;
                plugin.Save();
            }
            var dl = ImGui.GetWindowDrawList();
            if (unlocked)
                Plugin.Outlined(dl, ImGui.GetFontSize(), origin + new Vector2(pad, -ImGui.GetFontSize() - 2), 0xFF40C8FF, Loc.T("Groupe"));
            var startY = origin.Y + blockH - pad - (shown * h + (shown - 1) * cfg.Spacing);
            for (var i = 0; i < members.Count; i++)
            {
                var p0 = new Vector2(origin.X + pad, startY + i * (h + cfg.Spacing));
                DrawMember(dl, cfg, members[i], p0, w, h, i, unlocked);
            }
        }
        ImGui.End();
        ImGui.PopStyleColor(2);
        ImGui.PopStyleVar(2);
    }

    private void DrawMember(ImDrawListPtr dl, PartyConfig cfg, Member m, Vector2 p0, float w, float h, int idx, bool unlocked)
    {
        var alpha = m.Far ? 0.45f : 1f;
        var role = RoleColor(m.Role);
        var p1 = p0 + new Vector2(w, h);
        var debuffZone = cfg.ShowDebuffs ? m.Debuffs.Count * (h * 0.75f + 3) + 4 : 0;
        if (cfg.HideBehindGameWindows && plugin.CoveredByGameWindow(p0 - new Vector2(debuffZone + 2, 2), p1 + new Vector2(2)))
            return;
        var fs = ImGui.GetFontSize();

        // Fond de ligne
        dl.AddRectFilled(p0, p1, Rgba((0, 0, 0), 0.6f * alpha));

        // Pastille de job, teintée selon le rôle
        var pill1 = p0 + new Vector2(h, h);
        dl.AddRectFilled(p0, pill1, Rgba(m.Dead ? (80, 80, 80) : role, alpha));
        dl.AddRect(p0, pill1, Rgba((0, 0, 0), alpha), 0f, ImDrawFlags.None, 1f);
        if (JobIcon(m.Job) is { } iconPath)
        {
            var tex = textures.GetFromFile(iconPath).GetWrapOrEmpty();
            var inset = h * 0.16f;
            dl.AddImage(tex.Handle, p0 + new Vector2(inset), pill1 - new Vector2(inset), Vector2.Zero, Vector2.One, Rgba((255, 255, 255), alpha));
        }

        // Barre de PV
        var b0 = new Vector2(pill1.X + 2, p0.Y + 2);
        var b1 = new Vector2(p1.X - 2, p1.Y - 5);
        var bw = b1.X - b0.X;
        var hpPct = m.MaxHp == 0 ? 0f : Math.Clamp(m.Hp / (float)m.MaxHp, 0f, 1f);
        dl.AddRectFilled(b0, b1, Rgba((0, 0, 0), 0.6f * alpha));
        if (!m.Dead)
        {
            var muted = Lerp(role, (60, 60, 64), 0.15f);
            var fill = hpPct < 0.5f ? Lerp(muted, (215, 60, 45), Math.Clamp((0.5f - hpPct) / 0.35f, 0f, 1f)) : muted;
            Style.Gradient(dl, b0, new Vector2(b0.X + bw * hpPct, b1.Y), Rgba(fill, alpha));
            if (m.Shield > 0.001f)
            {
                var s0 = b0.X + bw * hpPct;
                var s1 = Math.Min(b1.X, s0 + bw * m.Shield);
                if (s1 - s0 < 2) { s0 = b1.X - bw * m.Shield; s1 = b1.X; }   // PV pleins : bouclier en bout de barre
                dl.AddRectFilled(new Vector2(s0, b0.Y), new Vector2(s1, b1.Y), Rgba((199, 209, 255), 0.7f * alpha));   // bouclier façon DelvUI
            }
        }
        // PM (fine ligne sous la barre)
        if (m.MaxMp > 0 && !m.Dead)
        {
            var mpPct = Math.Clamp(m.Mp / (float)m.MaxMp, 0f, 1f);
            dl.AddRectFilled(new Vector2(b0.X, p1.Y - 4), new Vector2(b0.X + bw * mpPct, p1.Y - 2), Rgba((80, 150, 230), 0.9f * alpha));
        }

        dl.AddRect(p0, p1, Rgba((0, 0, 0), alpha), 0f, ImDrawFlags.None, 1f);   // bordure fine façon DelvUI

        // Textes : nom en haut à gauche, PV à droite
        var nameCol = m.Dead ? Rgba((150, 150, 150), alpha) : Rgba((255, 255, 255), alpha);
        Plugin.Outlined(dl, fs, new Vector2(b0.X + 6, b0.Y + 2), nameCol, Shorten(m.Name, bw * 0.62f));
        var hpTxt = m.Dead ? Loc.T("MORT") : FormatHp(m.Hp);
        var hs = ImGui.CalcTextSize(hpTxt);
        Plugin.Outlined(dl, fs, new Vector2(b1.X - hs.X - 6, b0.Y + 2), nameCol, hpTxt);

        // Mes soins sur la durée : petites icônes en bas à gauche
        if (cfg.ShowMyBuffs)
        {
            var isz = Math.Max(12f, h * 0.38f);
            var x = b0.X + 6;
            foreach (var (icon, _) in m.MyBuffs)
            {
                DrawStatusIcon(dl, icon, new Vector2(x, b1.Y - isz - 1), isz, alpha, 0);
                x += isz + 2;
            }
        }

        // Debuffs : à gauche de la ligne, cadre violet si Guérison peut les retirer
        if (cfg.ShowDebuffs && m.Debuffs.Count > 0)
        {
            var isz = h * 0.75f;
            var x = p0.X - isz - 4;
            foreach (var (icon, _, dispel) in m.Debuffs)
            {
                DrawStatusIcon(dl, icon, new Vector2(x, p0.Y + (h - isz) / 2), isz, alpha, dispel ? 0xFFE060D0u : 0);
                x -= isz + 3;
            }
        }

        // Cadre : blanc si ciblé, clair au survol
        ImGui.SetCursorScreenPos(p0);
        var hovered = false;
        if (!unlocked)
        {
            if (ImGui.InvisibleButton($"##pm{idx}", new Vector2(w, h)) && m.Obj != null)
                pendingTarget = m.Obj.GameObjectId;
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right) && m.Obj != null)
                pendingFocus = m.Obj.GameObjectId;
            hovered = ImGui.IsItemHovered();
        }
        if (m.IsTarget)
            dl.AddRect(p0 - Vector2.One, p1 + Vector2.One, 0xFFFFFFFF, 0f, ImDrawFlags.None, 2f);
        else if (hovered)
            dl.AddRect(p0, p1, 0x90FFFFFF, 0f, ImDrawFlags.None, 1f);
    }

    private void DrawAlliance(PartyConfig cfg, bool unlocked)
    {
        if (!cfg.AllianceEnabled) return;
        var all = CollectAlliance(cfg);
        if (all.Count == 0 && !(unlocked && Prev == 24)) return;
        var h = cfg.AllianceRowHeight * Style.Global;
        var w = cfg.AllianceWidth * Style.Global;
        const float pad = 4f, gap = 6f;
        var total = new Vector2(2 * w + gap + pad * 2, 8 * h + 7 * 2 + pad * 2);
        var vp = ImGui.GetMainViewport();
        var pos = new Vector2(                                                     // défaut : au-dessus du chat
            cfg.AX < 0 ? vp.Pos.X + 8 : cfg.AX,
            cfg.AY < 0 ? vp.Pos.Y + vp.Size.Y * 0.815f - total.Y : cfg.AY);
        LastAlliance = pos;
        ImGui.SetNextWindowPos(pos, unlocked ? ImGuiCond.Appearing : ImGuiCond.Always);
        ImGui.SetNextWindowSize(total, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, unlocked ? 1f : 0f);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, unlocked ? 0x80603010u : 0u);
        ImGui.PushStyleColor(ImGuiCol.Border, 0xFF40C8FFu);
        var flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar
                    | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings
                    | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoNav;
        if (!unlocked) flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBackground;
        if (plugin.MouseOverGameWindow) flags |= ImGuiWindowFlags.NoInputs;
        if (ImGui.Begin("###SayaAlliance", flags))
        {
            var origin = ImGui.GetWindowPos();
            if (unlocked && Plugin.Moved(origin, new Vector2(cfg.AX, cfg.AY)) && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
            {
                cfg.AX = origin.X;
                cfg.AY = origin.Y;
                plugin.Save();
            }
            var dl = ImGui.GetWindowDrawList();
            var fs = ImGui.GetFontSize() * 0.8f;
            if (unlocked)
                Plugin.Outlined(dl, ImGui.GetFontSize(), origin + new Vector2(pad, -ImGui.GetFontSize() - 2), 0xFF40C8FF, Loc.T("Alliance"));
            var rowInGroup = new int[3];
            foreach (var (group, m) in all)
            {
                var g = Math.Clamp(group, 0, 1);
                var r = rowInGroup[g]++;
                if (r >= 8) continue;
                var p0 = origin + new Vector2(pad + g * (w + gap), pad + r * (h + 2));
                var p1 = p0 + new Vector2(w, h);
                if (cfg.HideBehindGameWindows && plugin.CoveredByGameWindow(p0 - new Vector2(2), p1 + new Vector2(2))) continue;
                var alpha = m.Far ? 0.4f : 0.85f;
                var role = RoleColor(m.Role);
                dl.AddRectFilled(p0, p1, Rgba((0, 0, 0), 0.6f * alpha));
                dl.AddRectFilled(p0, p0 + new Vector2(h, h), Rgba(m.Dead ? (80, 80, 80) : role, alpha));
                if (JobIcon(m.Job) is { } iconPath)
                {
                    var tex = textures.GetFromFile(iconPath).GetWrapOrEmpty();
                    dl.AddImage(tex.Handle, p0 + new Vector2(2), p0 + new Vector2(h - 2), Vector2.Zero, Vector2.One, Rgba((255, 255, 255), alpha));
                }
                var b0 = p0 + new Vector2(h + 1, 1);
                var b1 = p1 - new Vector2(1, 1);
                var hpPct = m.MaxHp == 0 ? 0f : Math.Clamp(m.Hp / (float)m.MaxHp, 0f, 1f);
                if (!m.Dead)
                {
                    var muted = Lerp(role, (60, 60, 64), 0.25f);
                    var fill = hpPct < 0.5f ? Lerp(muted, (215, 60, 45), Math.Clamp((0.5f - hpPct) / 0.35f, 0f, 1f)) : muted;
                    dl.AddRectFilled(b0, new Vector2(b0.X + (b1.X - b0.X) * hpPct, b1.Y), Rgba(fill, alpha));
                }
                dl.AddRect(p0, p1, Rgba((0, 0, 0), alpha), 0f, ImDrawFlags.None, 1f);
                var name = m.Name.Split(' ')[0];
                Plugin.Outlined(dl, fs, new Vector2(b0.X + 3, b0.Y + (h - fs) / 2 - 1), (m.Dead ? Rgba((150, 150, 150), alpha) : Rgba((235, 235, 235), alpha)), name);
                if (m.HasDispel)
                    dl.AddCircleFilled(new Vector2(b1.X - h / 2, (b0.Y + b1.Y) / 2), h * 0.28f, 0xFFE060D0u);
                ImGui.SetCursorScreenPos(p0);
                if (!unlocked)
                {
                    if (ImGui.InvisibleButton($"##al{g}_{r}", new Vector2(w, h)) && m.Obj != null)
                        pendingTarget = m.Obj.GameObjectId;
                    if (ImGui.IsItemClicked(ImGuiMouseButton.Right) && m.Obj != null)
                        pendingFocus = m.Obj.GameObjectId;
                }
                if (m.IsTarget)
                    dl.AddRect(p0 - Vector2.One, p1 + Vector2.One, 0xFFFFFFFF, 0f, ImDrawFlags.None, 1.5f);
            }
        }
        ImGui.End();
        ImGui.PopStyleColor(2);
        ImGui.PopStyleVar(2);
    }

    private void DrawStatusIcon(ImDrawListPtr dl, uint icon, Vector2 p0, float size, float alpha, uint border)
    {
        if (!textures.TryGetFromGameIcon(new GameIconLookup(icon), out var tex)) return;
        var wrap = tex.GetWrapOrEmpty();
        // carré recadré + bordure noire fine, comme DelvUI ; cadre coloré si demandé (Guérison possible...)
        var q1 = p0 + new Vector2(size);
        dl.AddImage(wrap.Handle, p0, q1, Plugin.StatusUv0, Plugin.StatusUv1, ((uint)(alpha * 255) << 24) | 0xFFFFFF);
        dl.AddRect(p0, q1, ((uint)(alpha * 255) << 24), 0f, ImDrawFlags.None, 1f);
        if (border != 0)
            dl.AddRect(p0 - Vector2.One, q1 + Vector2.One, border, 0f, ImDrawFlags.None, 2f);
    }

    // chemin de l'icône de job, vérifié une seule fois (pas d'accès disque à chaque image)
    private string? JobIcon(uint job)
    {
        if (!jobIconCache.TryGetValue(job, out var p))
        {
            p = Path.Combine(jobIconDir, $"{job}.png");
            if (!File.Exists(p)) p = null;
            jobIconCache[job] = p;
        }
        return p;
    }

    private static string FormatHp(uint hp) =>
        hp >= 1_000_000 ? $"{hp / 1_000_000f:0.0}M" : hp >= 10_000 ? $"{hp / 1000f:0.0}K" : hp.ToString();

    private static string Shorten(string name, float maxWidth)
    {
        if (ImGui.CalcTextSize(name).X <= maxWidth) return name;
        var parts = name.Split(' ');
        if (parts.Length > 1)
        {
            var s = parts[1].Length > 0 ? $"{parts[0]} {parts[1][0]}." : parts[0];
            if (ImGui.CalcTextSize(s).X <= maxWidth) return s;
            name = parts[0];
        }
        while (name.Length > 3 && ImGui.CalcTextSize(name + "…").X > maxWidth) name = name[..^1];
        return name + "…";
    }
}
