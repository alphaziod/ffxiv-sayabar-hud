namespace SayaBar;

// Traductions : le texte français sert de clé ; anglais et japonais à côté.
// La langue suit celle de Dalamud (fr, ja, sinon anglais).
internal static class Loc
{
    public static string Lang { get; set; } = "en";

    private static readonly Dictionary<string, (string en, string ja)> Texts = new()
    {
        // --- Haut du menu ---
        ["Verrouiller les barres"] = ("Lock bars", "バーを固定"),
        ["Tout afficher (aperçu boss + groupe + alliance)"] = ("Show everything (boss + party + alliance preview)", "すべて表示（ボス・パーティ・アライアンスのプレビュー）"),
        ["(déverrouille pour les glisser à la souris)"] = ("(unlock to drag them with the mouse)", "（固定を外すとマウスで移動できます）"),
        ["Glisse les barres à la souris, puis reverrouille."] = ("Drag the bars with the mouse, then lock again.", "マウスでバーを動かしてから、再び固定してください。"),
        ["Groupe"] = ("Party", "パーティ"),
        ["Boss"] = ("Boss", "ボス"),
        ["Alliance"] = ("Alliance", "アライアンス"),
        ["+ Nouvelle barre"] = ("+ New bar", "+ 新しいバー"),
        ["Barre"] = ("Bar", "バー"),
        // --- Onglet Général ---
        ["Général"] = ("General", "一般"),
        ["Nom"] = ("Name", "名前"),
        ["Afficher cette barre"] = ("Show this bar", "このバーを表示"),
        ["Visible :"] = ("Visible:", "表示:"),
        ["Toujours"] = ("Always", "常に"),
        ["En combat"] = ("In combat", "戦闘中"),
        ["Hors combat"] = ("Out of combat", "非戦闘時"),
        ["Taille des icônes"] = ("Icon size", "アイコンサイズ"),
        ["Espacement"] = ("Spacing", "間隔"),
        ["Opacité du fond"] = ("Background opacity", "背景の不透明度"),
        ["Position X"] = ("Position X", "位置 X"),
        ["Position Y"] = ("Position Y", "位置 Y"),
        ["Centrer en bas"] = ("Center at the bottom", "下部中央に配置"),
        ["Passer sous les fenêtres du jeu (Journal, Personnage…)"] = ("Go under game windows (Journal, Character…)", "ゲームのウィンドウ（ジャーナル、キャラクターなど）の下に隠す"),
        // --- Onglet Touches ---
        ["Touches et textes"] = ("Keys and text", "キーと文字"),
        ["Afficher les touches"] = ("Show keybinds", "キー表示"),
        ["Taille du texte des touches"] = ("Keybind text size", "キー表示の文字サイズ"),
        ["Coin :"] = ("Corner:", "位置:"),
        ["Haut gauche"] = ("Top left", "左上"),
        ["Haut droite"] = ("Top right", "右上"),
        ["Bas gauche"] = ("Bottom left", "左下"),
        ["Bas droite"] = ("Bottom right", "右下"),
        ["Modificateurs : C = Ctrl (bleu), A = Alt (orange), S = Maj (vert)."] = ("Modifiers: C = Ctrl (blue), A = Alt (orange), S = Shift (green).", "修飾キー: C = Ctrl（青）、A = Alt（橙）、S = Shift（緑）。"),
        ["Chiffres des temps de recharge"] = ("Cooldown numbers", "リキャスト時間の数字"),
        ["Nom du sort au survol"] = ("Action name on hover", "マウスオーバーでアクション名"),
        // --- Onglet Disposition ---
        ["Disposition"] = ("Layout", "レイアウト"),
        ["Une ligne par rangée. « 1:1-6 » = barre native 1, cases 1 à 6. « _ » = case vide. Séparer par des virgules."] =
            ("One line per row. \"1:1-6\" = native hotbar 1, slots 1 to 6. \"_\" = empty slot. Separate with commas.",
             "1行につき1列。「1:1-6」= ホットバー1のスロット1〜6。「_」= 空きスロット。カンマで区切ります。"),
        ["+ Rangée"] = ("+ Row", "+ 行"),
        ["Modèles :"] = ("Presets:", "プリセット:"),
        ["Comme le jeu (12×3)"] = ("Like the game (12×3)", "ゲームと同じ（12×3）"),
        ["2 barres (12×2)"] = ("2 bars (12×2)", "2本（12×2）"),
        ["1 barre"] = ("1 bar", "1本"),
        ["rangée {0} : « {1} » n'est pas compris"] = ("row {0}: \"{1}\" is not understood", "{0}行目:「{1}」は解釈できません"),
        // --- Onglet Barre ---
        ["Supprimer cette barre ne touche pas aux barres natives du jeu."] = ("Deleting this bar does not touch the game's own hotbars.", "このバーを削除してもゲームのホットバーは変わりません。"),
        ["Supprimer « {0} »"] = ("Delete \"{0}\"", "「{0}」を削除"),
        ["C'est la seule barre : elle ne peut pas être supprimée."] = ("This is the only bar: it cannot be deleted.", "唯一のバーなので削除できません。"),
        // --- Boss ---
        ["Afficher la barre de boss"] = ("Show the boss bar", "ボスバーを表示"),
        ["Aperçu affiché tant que cette section est ouverte."] = ("Preview shown while this section is open.", "このセクションを開いている間はプレビューを表示します。"),
        ["Garder l'aperçu menu fermé"] = ("Keep the preview with the menu closed", "メニューを閉じてもプレビューを表示"),
        ["En combat : l'ennemi engagé qui a le plus de PV, même si tu cibles un allié. Hors combat : cachée."] =
            ("In combat: the engaged enemy with the most HP, even while you target an ally. Out of combat: hidden.",
             "戦闘中: 交戦中で最大HPが最も高い敵（味方をターゲットしていても表示）。非戦闘時: 非表示。"),
        ["Échelle (texte, barre, icônes)"] = ("Scale (text, bar, icons)", "拡大率（文字・バー・アイコン）"),
        ["Largeur"] = ("Width", "幅"),
        ["Hauteur de la barre"] = ("Bar height", "バーの高さ"),
        ["Incantation du boss (violet = interruptible)"] = ("Boss cast (purple = interruptible)", "ボスの詠唱（紫 = 中断可能）"),
        ["Bonus / malus du boss (les tiens en doré)"] = ("Boss buffs / debuffs (yours in gold)", "ボスの強化・弱体（自分のものは金色）"),
        ["PV en chiffres"] = ("HP numbers", "HPを数値で表示"),
        ["Passer sous les fenêtres du jeu"] = ("Go under game windows", "ゲームのウィンドウの下に隠す"),
        ["Position X (centre)"] = ("Position X (center)", "位置 X（中央）"),
        ["Position Y (haut)"] = ("Position Y (top)", "位置 Y（上端）"),
        ["Position par défaut"] = ("Default position", "初期位置"),
        ["Décoche « Verrouiller » en haut pour la glisser à la souris."] = ("Untick \"Lock bars\" at the top to drag it with the mouse.", "上の「バーを固定」を外すとマウスで動かせます。"),
        // --- Groupe ---
        ["Afficher le groupe SayaBar"] = ("Show the SayaBar party frames", "SayaBarのパーティ表示"),
        ["Profil à régler :"] = ("Profile to edit:", "編集するプロファイル:"),
        ["Groupe de 4"] = ("Party of 4", "4人パーティ"),
        ["Groupe de 8"] = ("Party of 8", "8人パーティ"),
        ["Raid 24"] = ("Raid 24", "24人レイド"),
        ["Aperçu de ce profil (faux groupe)"] = ("Preview this profile (fake party)", "このプロファイルをプレビュー（ダミーパーティ）"),
        ["En vrai, SayaBar choisit le profil selon ton groupe : 4, 8, ou alliance."] = ("In game, SayaBar picks the profile from your party: 4, 8 or alliance.", "実際には、パーティの人数（4人・8人・アライアンス）に応じて自動で切り替わります。"),
        ["Hauteur d'une ligne"] = ("Row height", "1行の高さ"),
        ["Position X (bord droit)"] = ("Position X (right edge)", "位置 X（右端）"),
        ["Position Y (bord bas)"] = ("Position Y (bottom edge)", "位置 Y（下端）"),
        ["-1 = position par défaut. Tu peux aussi décocher « Verrouiller » en haut et glisser le bloc."] =
            ("-1 = default position. You can also untick \"Lock bars\" at the top and drag the block.",
             "-1 = 初期位置。上の「バーを固定」を外してドラッグすることもできます。"),
        ["Les 16 autres de l'alliance :"] = ("The other 16 alliance members:", "アライアンスの他の16人:"),
        ["Afficher l'alliance"] = ("Show the alliance", "アライアンスを表示"),
        ["Commun aux 3 profils :"] = ("Shared by the 3 profiles:", "3つのプロファイル共通:"),
        ["Portée (estomper au-delà)"] = ("Range (fade beyond)", "距離（これより遠いと薄く表示）"),
        ["Trier par rôle (tanks, soigneurs, DPS)"] = ("Sort by role (tanks, healers, DPS)", "ロール順に並べる（タンク・ヒーラー・DPS）"),
        ["Afficher quand je suis seule"] = ("Show when solo", "ソロでも表示"),
        ["Mes soins sur la durée (Récup…)"] = ("My heals over time (Regen…)", "自分の継続回復（リジェネなど）"),
        ["Debuffs (cadre violet = Guérison possible)"] = ("Debuffs (purple frame = Esuna can remove it)", "弱体（紫の枠 = エスナで解除可能）"),
        ["Clic gauche = cibler, clic droit = cible focus."] = ("Left click = target, right click = focus target.", "左クリック = ターゲット、右クリック = フォーカスターゲット。"),
        ["MORT"] = ("DEAD", "戦闘不能"),
        ["Allié {0}"] = ("Ally {0}", "味方 {0}"),
    };

    // Traduit un texte français ; garde le suffixe ImGui « ##… » intact.
    public static string T(string fr)
    {
        if (Lang == "fr") return fr;
        var cut = fr.IndexOf("##", StringComparison.Ordinal);
        var head = cut < 0 ? fr : fr[..cut];
        var tail = cut < 0 ? "" : fr[cut..];
        if (!Texts.TryGetValue(head, out var t)) return fr;
        return (Lang == "ja" ? t.ja : t.en) + tail;
    }

    public static string F(string fr, params object[] args) => string.Format(T(fr), args);

    // Noms du faux groupe de l'aperçu, par langue.
    public static string Npc(string fr) => Lang switch
    {
        "fr" => fr,
        "ja" => fr switch
        {
            "Emet-Selch" => "エメトセルク", "G'raha Tia" => "グ・ラハ・ティア", "Sphène" => "スフェーン",
            "Thancred" => "サンクレッド", "Y'shtola" => "ヤ・シュトラ", "Estinien" => "エスティニアン", "Alisaie" => "アリゼー", _ => fr,
        },
        _ => fr == "Sphène" ? "Sphene" : fr,
    };
}
