using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.JobGauge.Enums;
using Dalamud.Game.ClientState.JobGauge.Types;

namespace SayaBar;

// Barde (Archer 5, Barde 23). Barres : Chant (durée), Voix de l'âme, Piles de répertoire, Caustic Bite / Stormbite (DoT cible), Coda.
// Statuts : Venomous Bite 124 / Caustic Bite 1200 ; Windbite 129 / Stormbite 1201 (DoT, 45 s).
internal sealed class BardGauge : IJobGauge
{
    private static readonly Slot Song = new(0, -22, 254, 20), Voice = new(0, -5, 254, 10), Stacks = new(0, -39, 254, 10),
        Caustic = new(-64, -51, 126, 10), Storm = new(64, -51, 126, 10), Coda = new(0, -63, 254, 10);
    private static readonly DpsLayout L = new(Song, Voice, Stacks, Caustic, Storm, Coda);
    private static readonly uint WM = Style.Col(0.62f, 0.62f, 0.14f), MB = Style.Col(0.56f, 0.35f, 0.56f), AP = Style.Col(0.81f, 0.80f, 0.20f),
        Warn = Style.Col(0.90f, 0.13f, 0.13f), VoiceCol = Style.Col(0.97f, 0.89f, 0f),
        WMStack = Style.Col(0.59f, 0.84f, 0.91f), MBProc = Style.Col(0.78f, 0.18f, 0.18f), APStack = Style.Col(0f, 0.87f, 0.69f),
        CausticCol = Style.Col(0.71f, 0.27f, 0.92f), StormCol = Style.Col(0.28f, 0.46f, 0.79f),
        WMCoda = Style.Col(0.57f, 0.73f, 0.37f);

    public uint[] Jobs => [5, 23];
    public string[] NativeAddons => ["JobHudBRD0"];
    public Vector2 Size => L.Size;

    // Song : 1 Ballade, 2 Paeon, 3 Menuet ; la valeur peut porter des bits « dernier chant » / coda
    private static int SongIndex(Song s) => (int)s switch { 1 or 16 => 1, 2 or 32 => 2, 3 or 64 => 3, _ => 0 };

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k)
    {
        int song, rep, voice; float songLeft, caustic, storm; int[] coda = new int[3];
        if (ctx.Preview)
        {
            song = 1 + (int)(ctx.Time / 8) % 3; songLeft = (1 - Dps.Saw(ctx, 8)) * 45;
            rep = Dps.Count(ctx, song == 2 ? 4 : song == 3 ? 3 : 1); voice = Dps.Count(ctx, 100, 0.05f);
            caustic = (1 - Dps.Saw(ctx, 45)) * 45; storm = (1 - Dps.Saw(ctx, 45, 15)) * 45;
            for (var i = 0; i < Dps.Count(ctx, 3, 1.5f); i++) coda[i] = 1 + i;
        }
        else
        {
            var g = ctx.Gauges.Get<BRDGauge>();
            song = SongIndex(g.Song); songLeft = g.SongTimer / 1000f; rep = g.Repertoire; voice = g.SoulVoice;
            caustic = Dps.Debuff(ctx, 1200, 124).left; storm = Dps.Debuff(ctx, 1201, 129).left;
            var c = g.Coda;
            for (var i = 0; i < 3 && c != null && i < c.Length; i++) coda[i] = SongIndex(c[i]) is var x && x != 0 ? x : (c[i] != 0 ? 3 : 0);
        }

        // 1 Ballade (MB), 2 Paeon (AP), 3 Menuet (WM)
        var songCol = song == 1 ? MB : song == 2 ? AP : WM;
        var sr = L.Rect(origin, k, Song);
        var warnAt = song == 1 ? 14f : 3f;
        Dps.Fill(dl, sr, song == 0 ? 0 : Math.Clamp(songLeft / 45f, 0, 1), song != 0 && songLeft < warnAt ? Warn : songCol, song != 0 && songLeft > 0.05f ? Dps.Sec(songLeft) : null);

        Dps.Fill(dl, L.Rect(origin, k, Voice), voice / 100f, VoiceCol);

        var st = L.Rect(origin, k, Stacks);
        if (song == 3) Dps.Chunks(dl, st, 3, rep, WMStack, k: k);
        else if (song == 2) Dps.Chunks(dl, st, 4, rep, APStack, k: k);
        else if (song == 1) Dps.Chunks(dl, st, 1, rep, MBProc, k: k);
        else Dps.Chunks(dl, st, 3, 0, WMStack, k: k);

        Dps.Timer(dl, L.Rect(origin, k, Caustic), caustic, 45, CausticCol, 0.4f);
        Dps.Timer(dl, L.Rect(origin, k, Storm), storm, 45, StormCol, 0.6f);

        Dps.ChunksBy(dl, L.Rect(origin, k, Coda), 3, i => coda[i] != 0, i => coda[i] == 1 ? MB : coda[i] == 2 ? AP : WMCoda, k: k);
    }
}
