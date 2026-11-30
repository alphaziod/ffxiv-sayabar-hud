namespace SayaBar;

// Traductions : le texte français sert de clé ; anglais, japonais et allemand à côté.
// La langue suit celle de Dalamud : fr, de, ja, sinon anglais (les 4 langues du jeu).
internal static partial class Loc
{
    public static string Lang { get; set; } = "en";

    private static readonly Dictionary<string, (string en, string ja, string de)> Texts = new()
    {
        // --- Haut du menu ---
        ["Verrouiller les barres"] = ("Lock bars", "バーを固定", "Leisten fixieren"),
        ["Aperçu de placement (faux exemples, s'éteint en fermant le menu)"] = ("Placement preview (fake examples, turns off when the menu closes)", "配置プレビュー（ダミー表示・メニューを閉じると解除）", "Platzierungsvorschau (Beispiele, endet beim Schließen des Menüs)"),
        ["(déverrouille pour les glisser à la souris)"] = ("(unlock to drag them with the mouse)", "（固定を外すとマウスで移動できます）", "(lösen, um sie mit der Maus zu ziehen)"),
        ["Glisse les barres à la souris, puis reverrouille."] = ("Drag the bars with the mouse, then lock again.", "マウスでバーを動かしてから、再び固定してください。", "Ziehe die Leisten mit der Maus und fixiere sie danach wieder."),
        ["Groupe"] = ("Party", "パーティ", "Gruppe"),
        ["Taille de tout SayaBar"] = ("Size of all SayaBar", "SayaBar全体のサイズ", "Größe von ganz SayaBar"),
        ["100 %"] = ("100 %", "100 %", "100 %"),
        ["Boss"] = ("Boss", "ボス", "Boss"),
        ["Alliance"] = ("Alliance", "アライアンス", "Allianz"),
        ["+ Nouvelle barre"] = ("+ New bar", "+ 新しいバー", "+ Neue Leiste"),
        ["Barre"] = ("Bar", "バー", "Leiste"),
        // --- Onglet Général ---
        ["Général"] = ("General", "一般", "Allgemein"),
        ["Nom"] = ("Name", "名前", "Name"),
        ["Afficher cette barre"] = ("Show this bar", "このバーを表示", "Diese Leiste anzeigen"),
        ["Visible :"] = ("Visible:", "表示:", "Sichtbar:"),
        ["Toujours"] = ("Always", "常に", "Immer"),
        ["En combat"] = ("In combat", "戦闘中", "Im Kampf"),
        ["Hors combat"] = ("Out of combat", "非戦闘時", "Außerhalb des Kampfes"),
        ["Taille des icônes"] = ("Icon size", "アイコンサイズ", "Symbolgröße"),
        ["Espacement"] = ("Spacing", "間隔", "Abstand"),
        ["Opacité du fond"] = ("Background opacity", "背景の不透明度", "Hintergrunddeckkraft"),
        ["Position X"] = ("Position X", "位置 X", "Position X"),
        ["Position Y"] = ("Position Y", "位置 Y", "Position Y"),
        ["Centrer en bas"] = ("Center at the bottom", "下部中央に配置", "Unten zentrieren"),
        ["Passer sous les fenêtres du jeu (Journal, Personnage…)"] = ("Go under game windows (Journal, Character…)", "ゲームのウィンドウ（ジャーナル、キャラクターなど）の下に隠す", "Unter Spielfenstern ausblenden (Tagebuch, Charakter …)"),
        // --- Onglet Touches ---
        ["Touches et textes"] = ("Keys and text", "キーと文字", "Tasten und Text"),
        ["Afficher les touches"] = ("Show keybinds", "キー表示", "Tastenbelegung anzeigen"),
        ["Taille du texte des touches"] = ("Keybind text size", "キー表示の文字サイズ", "Textgröße der Tasten"),
        ["Coin :"] = ("Corner:", "位置:", "Ecke:"),
        ["Haut gauche"] = ("Top left", "左上", "Oben links"),
        ["Haut droite"] = ("Top right", "右上", "Oben rechts"),
        ["Bas gauche"] = ("Bottom left", "左下", "Unten links"),
        ["Bas droite"] = ("Bottom right", "右下", "Unten rechts"),
        ["Modificateurs : C = Ctrl (bleu), A = Alt (orange), S = Maj (vert)."] = ("Modifiers: C = Ctrl (blue), A = Alt (orange), S = Shift (green).", "修飾キー: C = Ctrl（青）、A = Alt（橙）、S = Shift（緑）。", "Modifikatoren: C = Strg (blau), A = Alt (orange), S = Umschalt (grün)."),
        ["Chiffres des temps de recharge"] = ("Cooldown numbers", "リキャスト時間の数字", "Abklingzeit-Zahlen"),
        ["Nom du sort au survol"] = ("Action name on hover", "マウスオーバーでアクション名", "Aktionsname beim Überfahren"),
        // --- Onglet Disposition ---
        ["Disposition"] = ("Layout", "レイアウト", "Anordnung"),
        ["Une ligne par rangée. « 1:1-6 » = barre native 1, cases 1 à 6. « _ » = case vide. Séparer par des virgules."] =
            ("One line per row. \"1:1-6\" = native hotbar 1, slots 1 to 6. \"_\" = empty slot. Separate with commas.",
             "1行につき1列。「1:1-6」= ホットバー1のスロット1〜6。「_」= 空きスロット。カンマで区切ります。", "Eine Zeile pro Reihe. „1:1-6“ = Spielleiste 1, Felder 1 bis 6. „_“ = leeres Feld. Mit Kommas trennen."),
        ["+ Rangée"] = ("+ Row", "+ 行", "+ Reihe"),
        ["Modèles :"] = ("Presets:", "プリセット:", "Vorlagen:"),
        ["Comme le jeu (12×3)"] = ("Like the game (12×3)", "ゲームと同じ（12×3）", "Wie im Spiel (12×3)"),
        ["2 barres (12×2)"] = ("2 bars (12×2)", "2本（12×2）", "2 Leisten (12×2)"),
        ["1 barre"] = ("1 bar", "1本", "1 Leiste"),
        ["rangée {0} : « {1} » n'est pas compris"] = ("row {0}: \"{1}\" is not understood", "{0}行目:「{1}」は解釈できません", "Reihe {0}: „{1}“ wird nicht verstanden"),
        // --- Onglet Barre ---
        ["Supprimer cette barre ne touche pas aux barres natives du jeu."] = ("Deleting this bar does not touch the game's own hotbars.", "このバーを削除してもゲームのホットバーは変わりません。", "Das Löschen dieser Leiste ändert nichts an den Leisten des Spiels."),
        ["Supprimer « {0} »"] = ("Delete \"{0}\"", "「{0}」を削除", "„{0}“ löschen"),
        ["C'est la seule barre : elle ne peut pas être supprimée."] = ("This is the only bar: it cannot be deleted.", "唯一のバーなので削除できません。", "Das ist die einzige Leiste: Sie kann nicht gelöscht werden."),
        // --- Boss ---
        ["Afficher la barre de boss"] = ("Show the boss bar", "ボスバーを表示", "Bossleiste anzeigen"),
        ["Aperçu affiché tant que cette section est ouverte."] = ("Preview shown while this section is open.", "このセクションを開いている間はプレビューを表示します。", "Vorschau, solange dieser Abschnitt geöffnet ist."),
        ["Garder l'aperçu menu fermé"] = ("Keep the preview with the menu closed", "メニューを閉じてもプレビューを表示", "Vorschau auch bei geschlossenem Menü"),
        ["En combat : l'ennemi engagé qui a le plus de PV, même si tu cibles un allié. Hors combat : cachée."] =
            ("In combat: the engaged enemy with the most HP, even while you target an ally. Out of combat: hidden.",
             "戦闘中: 交戦中で最大HPが最も高い敵（味方をターゲットしていても表示）。非戦闘時: 非表示。", "Im Kampf: der beteiligte Gegner mit den meisten LP, auch wenn du einen Verbündeten anvisierst. Außerhalb des Kampfes: ausgeblendet."),
        ["Échelle (texte, barre, icônes)"] = ("Scale (text, bar, icons)", "拡大率（文字・バー・アイコン）", "Skalierung (Text, Leiste, Symbole)"),
        ["Largeur"] = ("Width", "幅", "Breite"),
        ["Hauteur de la barre"] = ("Bar height", "バーの高さ", "Leistenhöhe"),
        ["Incantation du boss (violet = interruptible)"] = ("Boss cast (purple = interruptible)", "ボスの詠唱（紫 = 中断可能）", "Wirken des Bosses (lila = unterbrechbar)"),
        ["Bonus / malus du boss (les tiens en doré)"] = ("Boss buffs / debuffs (yours in gold)", "ボスの強化・弱体（自分のものは金色）", "Stärkungen / Schwächungen des Bosses (deine in Gold)"),
        ["PV en chiffres"] = ("HP numbers", "HPを数値で表示", "LP als Zahlen"),
        ["Passer sous les fenêtres du jeu"] = ("Go under game windows", "ゲームのウィンドウの下に隠す", "Unter Spielfenstern ausblenden"),
        ["Position X (centre)"] = ("Position X (center)", "位置 X（中央）", "Position X (Mitte)"),
        ["Position Y (haut)"] = ("Position Y (top)", "位置 Y（上端）", "Position Y (oben)"),
        ["Position par défaut"] = ("Default position", "初期位置", "Standardposition"),
        ["Décoche « Verrouiller » en haut pour la glisser à la souris."] = ("Untick \"Lock bars\" at the top to drag it with the mouse.", "上の「バーを固定」を外すとマウスで動かせます。", "Deaktiviere oben „Leisten fixieren“, um sie mit der Maus zu ziehen."),
        // --- Groupe ---
        ["Afficher le groupe SayaBar"] = ("Show the SayaBar party frames", "SayaBarのパーティ表示", "SayaBar-Gruppenanzeige anzeigen"),
        ["Profil à régler :"] = ("Profile to edit:", "編集するプロファイル:", "Zu bearbeitendes Profil:"),
        ["Groupe de 4"] = ("Party of 4", "4人パーティ", "Gruppe zu viert"),
        ["Groupe de 8"] = ("Party of 8", "8人パーティ", "Gruppe zu acht"),
        ["Raid 24"] = ("Raid 24", "24人レイド", "Raid 24"),
        ["Aperçu de ce profil (faux groupe)"] = ("Preview this profile (fake party)", "このプロファイルをプレビュー（ダミーパーティ）", "Dieses Profil als Vorschau (Testgruppe)"),
        ["En vrai, SayaBar choisit le profil selon ton groupe : 4, 8, ou alliance."] = ("In game, SayaBar picks the profile from your party: 4, 8 or alliance.", "実際には、パーティの人数（4人・8人・アライアンス）に応じて自動で切り替わります。", "Im Spiel wählt SayaBar das Profil nach deiner Gruppe: 4, 8 oder Allianz."),
        ["Hauteur d'une ligne"] = ("Row height", "1行の高さ", "Zeilenhöhe"),
        ["Position X (bord droit)"] = ("Position X (right edge)", "位置 X（右端）", "Position X (rechter Rand)"),
        ["Position Y (bord bas)"] = ("Position Y (bottom edge)", "位置 Y（下端）", "Position Y (unterer Rand)"),
        ["-1 = position par défaut. Tu peux aussi décocher « Verrouiller » en haut et glisser le bloc."] =
            ("-1 = default position. You can also untick \"Lock bars\" at the top and drag the block.",
             "-1 = 初期位置。上の「バーを固定」を外してドラッグすることもできます。", "-1 = Standardposition. Du kannst auch oben „Leisten fixieren“ deaktivieren und den Block ziehen."),
        ["Les 16 autres de l'alliance :"] = ("The other 16 alliance members:", "アライアンスの他の16人:", "Die anderen 16 Allianzmitglieder:"),
        ["Afficher l'alliance"] = ("Show the alliance", "アライアンスを表示", "Allianz anzeigen"),
        ["Commun aux 3 profils :"] = ("Shared by the 3 profiles:", "3つのプロファイル共通:", "Für alle 3 Profile:"),
        ["Portée (estomper au-delà)"] = ("Range (fade beyond)", "距離（これより遠いと薄く表示）", "Reichweite (darüber hinaus blasser)"),
        ["Trier par rôle (tanks, soigneurs, DPS)"] = ("Sort by role (tanks, healers, DPS)", "ロール順に並べる（タンク・ヒーラー・DPS）", "Nach Rolle sortieren (Verteidiger, Heiler, Angreifer)"),
        ["Afficher quand je suis seule"] = ("Show when solo", "ソロでも表示", "Auch allein anzeigen"),
        ["Mes soins sur la durée (Récup…)"] = ("My heals over time (Regen…)", "自分の継続回復（リジェネなど）", "Meine Heilung über Zeit (Regena …)"),
        ["Debuffs (cadre violet = Guérison possible)"] = ("Debuffs (purple frame = Esuna can remove it)", "弱体（紫の枠 = エスナで解除可能）", "Schwächungen (lila Rahmen = mit Esuna entfernbar)"),
        ["Clic gauche = cibler, clic droit = cible focus."] = ("Left click = target, right click = focus target.", "左クリック = ターゲット、右クリック = フォーカスターゲット。", "Linksklick = anvisieren, Rechtsklick = Fokusziel."),
        ["MORT"] = ("DEAD", "戦闘不能", "BESIEGT"),
        ["Allié {0}"] = ("Ally {0}", "味方 {0}", "Verbündeter {0}"),
    };

    // Traduit un texte français ; garde le suffixe ImGui « ##… » intact.
    public static string T(string fr)
    {
        if (Lang == "fr") return fr;
        var cut = fr.IndexOf("##", StringComparison.Ordinal);
        var head = cut < 0 ? fr : fr[..cut];
        var tail = cut < 0 ? "" : fr[cut..];
        if (!Texts.TryGetValue(head, out var t) && !TryModule(head, out t)) return fr;
        return (Lang switch { "ja" => t.ja, "de" => t.de, _ => t.en }) + tail;
    }

    public static string F(string fr, params object[] args) => string.Format(T(fr), args);

    // Chaque module ajoute ses textes dans son propre fichier :
    //   internal static partial class Loc { private static readonly Dictionary<string, (string en, string ja, string de)> XxxTexts = new() { … }; }
    // Ils sont retrouvés ici une fois (tous les champs statiques de ce type, sauf Texts).
    private static Dictionary<string, (string en, string ja, string de)>[]? modules;
    private static bool TryModule(string fr, out (string en, string ja, string de) t)
    {
        modules ??= typeof(Loc).GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            .Where(f => f.Name != nameof(Texts) && f.FieldType == typeof(Dictionary<string, (string en, string ja, string de)>))
            .Select(f => (Dictionary<string, (string en, string ja, string de)>)f.GetValue(null)!).ToArray();
        foreach (var d in modules)
            if (d.TryGetValue(fr, out t)) return true;
        t = default;
        return false;
    }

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
