using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace SayaBar;

// Réglages « tout le bloc » du menu Combat : déplacer / agrandir plusieurs éléments d'un coup.
// Chaque élément se décrit par un Item (rectangle à l'écran, point rangé en config, comment l'agrandir).
internal static class Placement
{
    internal sealed class Item
    {
        public required string Key;
        public required string Label;
        public required string Group;               // clé française du bloc (traduite à l'affichage)
        public Vector2 Min, Max;                    // rectangle à l'écran
        public Vector2 Anchor;                      // le point que l'élément range dans sa config (coin, centre haut…)
        public required Action<Vector2> SetAnchor;  // écrit ce point dans la config (X/Y), même si X/Y valait -1
        public required Action<float> Resize;       // multiplie la taille de l'élément (bornes gérées par l'élément)
        public required Action Reset;               // remet la position par défaut (X/Y = -1)
        public required Func<string> SizeText;      // taille actuelle, pour l'étiquette
    }

    internal const string Combat = "Bloc combat";

    /// <summary>Déplace des éléments d'un coup (positions arrondies au pixel).</summary>
    internal static void MoveBy(IEnumerable<Item> set, Vector2 d)
    {
        foreach (var it in set) it.SetAnchor(new Vector2(MathF.Round(it.Anchor.X + d.X), MathF.Round(it.Anchor.Y + d.Y)));
    }

    /// <summary>Agrandit des éléments ; un bloc grandit autour de son centre et garde sa disposition.</summary>
    internal static void ScaleBy(IReadOnlyList<Item> set, float f)
    {
        if (set.Count == 0) return;
        var min = set.Aggregate(new Vector2(float.MaxValue), (m, i) => Vector2.Min(m, i.Min));
        var max = set.Aggregate(new Vector2(float.MinValue), (m, i) => Vector2.Max(m, i.Max));
        var pivot = (min + max) / 2;
        foreach (var it in set)
        {
            it.Resize(f);
            if (set.Count == 1) continue;
            var a = pivot + (it.Anchor - pivot) * f;
            it.SetAnchor(new Vector2(MathF.Round(a.X), MathF.Round(a.Y)));
        }
    }
}

internal static partial class Loc
{
    private static readonly Dictionary<string, (string en, string ja, string de)> PlacementTexts = new()
    {
        ["Jauge de job"] = ("Job gauge", "ジョブゲージ", "Jobleiste"),
        ["Cacher les buffs du monde (repas, CL, manuels, sanctuaire…)"] =
            ("Hide world buffs (food, FC, manuals, sanctuary…)", "ワールドバフを隠す（食事・FC・マニュアル・サンクチュアリ…）", "Weltbuffs ausblenden (Essen, FG, Handbücher, Refugium …)"),
        ["Combat (PV, cible, jauge)"] = ("Combat (HP, target, gauge)", "戦闘（HP・ターゲット・ゲージ）", "Kampf (LP, Ziel, Leiste)"),
        ["Tout le bloc d'un coup : PV, cible, cible de la cible, jauge"] =
            ("The whole block at once: HP, target, target of target, gauge", "ブロック全体：HP・ターゲット・ターゲットのターゲット・ゲージ", "Der ganze Block auf einmal: LP, Ziel, Ziel des Ziels, Leiste"),
        ["Bloc entier"] = ("Whole block", "ブロック全体", "Ganzer Block"),
        ["Taille et position du bloc"] = ("Block size and position", "ブロックのサイズと位置", "Größe und Position des Blocks"),
        ["PV, cible, cible de la cible, jauge et incantation bougent ensemble."] =
            ("HP, target, target of target, gauge and cast bar move together.", "HP・ターゲット・ターゲットのターゲット・ゲージ・キャストが一緒に動きます。", "LP, Ziel, Ziel des Ziels, Leiste und Zauberleiste bewegen sich zusammen."),
        ["Affichage"] = ("Display", "表示", "Anzeige"),
        ["Taille et position"] = ("Size and position", "サイズと位置", "Größe und Position"),
        ["Taille"] = ("Size", "サイズ", "Größe"),
        ["Afficher"] = ("Show", "表示", "Anzeigen"),
        ["Replacer l'incantation"] = ("Reset the cast bar", "キャストバーを戻す", "Zauberleiste zurücksetzen"),
        ["L'incantation a sa propre taille : agrandir le cadre ne l'agrandit pas."] =
            ("The cast bar has its own size: enlarging the frame does not enlarge it.", "キャストバーは独自のサイズです。枠を拡大しても変わりません。", "Die Zauberleiste hat ihre eigene Größe: Den Rahmen zu vergrößern ändert sie nicht."),
        ["Taille du bloc"] = ("Block size", "ブロックのサイズ", "Blockgröße"),
        ["Position du bloc (X, Y)"] = ("Block position (X, Y)", "ブロックの位置 (X, Y)", "Blockposition (X, Y)"),
        ["Remettre tout le bloc par défaut (place et taille)"] =
            ("Reset the whole block (place and size)", "ブロック全体を初期化（位置とサイズ）", "Ganzen Block zurücksetzen (Platz und Größe)"),
    };
}
