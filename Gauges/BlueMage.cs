using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace SayaBar;

// Mage bleu (36). Pas de jauge du jeu : tout vient des statuts. Barres : Saignement (Song of Torment), Brûlure de vent, Surpanakha (4 charges),
// Garde ouverte (cible), Flûte de lune, Amplificateur de sorts (Bristle / Whistle), Frisson.
// Statuts (AUCUN vérifié hors jeu : pas de données du jeu ici, à confirmer en jeu) :
//   Bleeding 1714 (cible, 60 s) ; Windburn 1723 (cible, 24 s ; vérifié : 1736 = Dropsy) ; Surpanakha's Fury 2130 (moi, 4 piles) ; Off-guard 1717 (cible, 15 s) ;
//   Waxing Nocturne 1718 / Waning Nocturne 1727 (moi, 15 s ; vérifié : 1719 = Mighty Guard) ; Bristle 1716 / Whistle 2118 (moi, 30 s) ; Tingle 2492 (moi, 15 s).
internal sealed class BlueMageGauge : IJobGauge
{
    private static readonly Slot Bleed = new(-64, -55, 126, 14), Wind = new(64, -55, 126, 14), Surp = new(0, -39, 254, 14), Off = new(0, -23, 254, 14),
        Moon = new(0, -7, 84, 14), Amp = new(-86, -7, 82, 14), Tingle = new(86, -7, 82, 14);
    private static readonly DpsLayout L = new(Bleed, Wind, Surp, Off, Moon, Amp, Tingle);
    private static readonly uint BleedCol = Style.Col(0.42f, 0.93f, 0.95f), WindCol = Style.Col(0.20f, 0.36f, 0.15f), SurpCol = Style.Col(0.79f, 0.89f, 1f),
        MoonDefault = Style.Col(0.5f, 1f, 1f), Green = Style.Col(0f, 1f, 0f), Red = Style.Col(1f, 0f, 0f);

    public uint[] Jobs => [36];
    public string[] NativeAddons => [];
    public Vector2 Size => L.Size;

    public void Draw(GaugeContext ctx, ImDrawListPtr dl, Vector2 origin, float k)
    {
        float bleed, wind, off, moon, amp, tingle; int surp; bool waxing, bristle;
        if (ctx.Preview)
        {
            bleed = (1 - Dps.Saw(ctx, 60)) * 60; wind = (1 - Dps.Saw(ctx, 24, 5)) * 24; off = (1 - Dps.Saw(ctx, 15, 2)) * 15;
            moon = (1 - Dps.Saw(ctx, 15, 6)) * 15; waxing = (int)(ctx.Time / 15) % 2 == 0; amp = (1 - Dps.Saw(ctx, 30, 9)) * 30; bristle = waxing;
            tingle = (1 - Dps.Saw(ctx, 15, 11)) * 15; surp = Dps.Count(ctx, 4);
        }
        else
        {
            bleed = Dps.Debuff(ctx, 1714).left; wind = Dps.Debuff(ctx, 1723).left; off = Dps.Debuff(ctx, 1717).left;
            var wax = Dps.Buff(ctx, 1718).left; var wan = Dps.Buff(ctx, 1727).left;
            waxing = wax > 0; moon = Math.Max(wax, wan);
            var bri = Dps.Buff(ctx, 1716).left; var whi = Dps.Buff(ctx, 2118).left;
            bristle = bri > 0; amp = Math.Max(bri, whi);
            tingle = Dps.Buff(ctx, 2492).left; surp = Dps.Buff(ctx, 2130).stacks;
        }
        Dps.Timer(dl, L.Rect(origin, k, Bleed), bleed, 60, BleedCol);
        Dps.Timer(dl, L.Rect(origin, k, Wind), wind, 24, WindCol);
        Dps.Chunks(dl, L.Rect(origin, k, Surp), 4, surp, SurpCol, k: k);
        Dps.Timer(dl, L.Rect(origin, k, Off), off, 15, SurpCol);
        Dps.Timer(dl, L.Rect(origin, k, Moon), moon, 15, moon > 0 ? (waxing ? Green : Red) : MoonDefault);
        Dps.Timer(dl, L.Rect(origin, k, Amp), amp, 30, amp > 0 ? (bristle ? Green : Red) : MoonDefault);
        Dps.Timer(dl, L.Rect(origin, k, Tingle), tingle, 15, MoonDefault);
    }
}
