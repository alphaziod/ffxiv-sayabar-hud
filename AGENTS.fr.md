# AGENTS.md — maintenance de SayaBar

[English](AGENTS.md) · **Français**

Guide destiné à toute personne (humaine ou agent de code) qui modifie ce dépôt. À lire avant de toucher au code.

## Ce qu'est SayaBar

Un plugin Dalamud (FFXIV, API Dalamud 15, .NET 10, C# + ImGui) qui dessine un HUD plat dans le style de DelvUI :

- **Barres d'action** reflétées en direct depuis les barres d'action natives du jeu (raccourcis, recharges, charges, lueur de proc, actions améliorées).
- **Cadres d'unités** pour le joueur, la cible et la cible de la cible (PV, mana, bouclier, barre d'incantation, buffs/debuffs).
- **Jauges de job** pour les 21 jobs.
- **Cadres de groupe** pour 4, 8 et 24 joueurs (+ alliance), et une **barre de boss** (PV, incantations, vos DoT).
- **Extras**, optionnels : recharges des buffs de raid du groupe, limit break, compte à rebours de pull.

Il remplace DelvUI pour l'utilisateur : un seul plugin à partager avec des amis. Interface en français, anglais, allemand et japonais.

Règle d'or : **ne jamais inventer de règles du jeu.** Chaque icône, recharge, charge, statut et minuteur est lu depuis le jeu (ou
depuis ses feuilles Excel via Lumina). Si une valeur ne peut pas être lue, ne rien afficher plutôt que deviner.

## Plan du dépôt

| Fichier | Rôle |
|---|---|
| `Plugin.cs` | Point d'entrée (`Plugin : IDalamudPlugin`), `Config` (version 3, migrations dans `LoadConfig`), barres d'action, utilitaires partagés (`CoveredByGameWindow`, `ShouldHide`), commande `/sayabar`, `ConfigWindow` (le menu). |
| `Units.cs` | `UnitFrames` + `UnitsConfig` : cadres joueur / cible / cible de la cible, barres d'incantation, buffs, page de menu « Combat » (onglets : bloc entier, joueur, cible, ToT, jauge). |
| `Gauges.cs`, `Gauges/*.cs` | `JobGauges` : un fichier par job, dessin partagé dans `DpsCommon.cs` / `HealTankCommon.cs`. |
| `Party.cs` | Cadres de groupe et d'alliance. |
| `Boss.cs` | Barre de boss. |
| `Extras.cs` | Recharges des buffs de raid (hook en lecture seule sur `ActionEffectHandler.Receive`), limit break, compte à rebours de pull. |
| `Style.cs` | Tout le dessin dans le style DelvUI : couleurs (couleurs de job de DelvUI), barres, dégradés, texte, icônes de statut, et utilitaires de mise en page du menu (`Section`, `BeginForm`, `Row`, `CheckRow`, `PercentRow`, `PosControl`). |
| `Placement.cs` | Déplacement / mise à l'échelle de groupes d'éléments du HUD depuis le menu. |
| `Loc.cs` | Traductions (voir plus bas). |
| `Diag.cs` | Journal de diagnostic en lecture seule (toasts d'erreur du jeu + état des modificateurs) écrit dans le journal Dalamud. Mode léger par défaut. |
| `Jobs/` | Icônes de job livrées avec le plugin (copiées à côté de la DLL). |
| `SayaBar.json` / `repo.json` | Manifeste du plugin et entrée du dépôt Dalamud personnalisé. |
| `scripts/check_privacy.py` | Contrôle de confidentialité (CI et avant chaque push). |

## Compilation et tests

```sh
# Local build. DalamudPath defaults to the local XIVLauncher dev hooks (see SayaBar.csproj).
dotnet build SayaBar.csproj -c Release

# Build somewhere else while work is in progress:
dotnet build SayaBar.csproj -c Release -o <some/tmp/dir>

python3 scripts/check_privacy.py
```

- `bin/Release/net10.0-windows/` est chargé comme **plugin de développement avec rechargement à chaud** : compiler à cet endroit recharge le plugin dans un
  jeu en cours. Compiler vers un autre dossier (`-o`) tant qu'une modification n'est pas terminée, et ne jamais déployer pendant que le joueur est dans
  un donjon/une instance. Une ville ou le monde ouvert convient.
- Après un rechargement à chaud, le menu se rouvre tout seul s'il était ouvert (fichier marqueur `menu-ouvert` dans le dossier de config du plugin).
- Il n'y a pas de tests automatisés : la CI vérifie la compilation, la confidentialité, et que `SayaBar.json` et `repo.json` concordent. Le comportement
  doit être vérifié en jeu, idéalement côte à côte avec une capture de DelvUI quand la modification est visuelle.

## Publication

1. Incrémenter `AssemblyVersion` (`x.y.z.0`) dans **les deux** `SayaBar.json` et `repo.json`, ainsi que `<Version>` dans `SayaBar.csproj`.
2. Commit, push de `main`, puis push du tag `vX.Y.Z`. `.github/workflows/release.yml` vérifie que les versions correspondent
   au tag, compile et joint `SayaBar.zip` (DLL + manifeste + `Jobs/`).
3. `repo.json` pointe vers `releases/latest/download/SayaBar.zip` : c'est la release que les utilisateurs reçoivent réellement.
4. Les notes de version et les README restent neutres et factuels.

## Règles strictes

- **Confidentialité.** Le dépôt est public. `scripts/check_privacy.py` doit passer avant chaque push. Il rejette les chemins
  personnels (home), les adresses e-mail et tous les mots listés dans le fichier local non suivi `.prive` (nom de personnage, monde…).
  Ne jamais les committer, pas même dans des commentaires ou des exemples.
- **Indexer les fichiers explicitement** (`git add <fichier>`), jamais `git add -A` / `commit -a` : des modifications uniquement locales peuvent exister dans
  l'arbre de travail volontairement et ne doivent pas être publiées.
- **Licence de la police.** Expressway n'est **pas** distribuable (licence Typodermic). `LoadDelvUIFont` fait une copie locale privée depuis un
  DelvUI installé dans le dossier de config du plugin ; sinon la police du jeu (Axis) est utilisée. Ne jamais ajouter le fichier de
  police au dépôt ni au zip de release.
- **Config.** `Config.Version` vaut 3. Tout changement de sens exige une migration dans `LoadConfig` et un incrément de version ; les anciens
  réglages sont migrés, jamais abandonnés en silence. Exemple : le `HideWorldBuffs` propre à chaque cadre a été fusionné dans
  `UnitsConfig.HideWorldBuffs`.
- **Ne jamais mettre de valeurs par défaut dans les listes de config.** Dalamud charge les configs avec Newtonsoft, qui *ajoute* aux listes déjà
  initialisées, donc les valeurs par défaut seraient dupliquées à chaque chargement. Les listes démarrent vides et sont remplies après
  le chargement (voir `Bars` / `BarConfig.Default()`).
- **Tout se règle dans le menu** (`/sayabar`). Ne pas ajouter de glisser à la souris, de molette ni d'édition par clic droit sur le HUD.
  Les positions sont affichées et modifiées comme de vrais champs X/Y d'écran ; les tailles sont des pourcentages.
- **La taille du bloc est un zoom, pas une édition.** `UnitsConfig.BlockScale` zoome tout le bloc (cadres, jauge, incantations) autour d'un
  pivot fixe via `UnitFrames.ToScreen` / `ToBase`. Il ne doit jamais réécrire les réglages par élément, et 100 % doit
  restituer exactement la disposition d'origine.
- **La barre d'incantation du joueur est un élément à part** (`CastX` / `CastY` / `CastScale`). Elle reste là où l'utilisateur la place ; ne pas
  la lier aux changements de position de la barre de PV.
- **Se masquer derrière les fenêtres du jeu.** Chaque élément du HUD est ignoré quand une fenêtre du jeu le recouvre (`CoveredByGameWindow`) et
  quand le jeu masque son interface (`ShouldHide` : changement de zone, cinématiques, déconnexion).
- **Lecture seule envers le jeu**, avec les exceptions qu'offre aussi une interface native : le clic gauche cible, le clic droit ouvre le
  menu contextuel du jeu ou définit le focus, le clic droit sur l'un de *vos* buffs le retire (`StatusManager.ExecuteStatusOff`,
  comme le clic droit natif). Les hooks ne font que lire (`Extras` lit qui a lancé une action). Les éléments d'interface natifs masqués par
  SayaBar (barre d'incantation `_CastBar`, jauges de job) doivent être réaffichés quand l'option est désactivée ou que le plugin est déchargé.
- **Les identifiants de statuts et d'actions sont vérifiés dans les feuilles du jeu** (Status / Action via Lumina), et non copiés
  de mémoire ou d'un autre plugin.

## Traductions

`Loc.T("texte français")` : le **texte français est la clé** ; l'anglais, le japonais et l'allemand sont à côté. Chaque module ajoute
sa propre table avec `internal static partial class Loc { private static readonly Dictionary<string, (string en, string ja, string de)> XxxTexts = … }`,
récupérée par réflexion. Toute nouvelle chaîne visible exige les quatre langues. Le texte japonais utilise la police Dalamud
(Expressway n'a pas de kana). Les commentaires et identifiants du code sont en français ; conserver ce style.

## Style

Look DelvUI : angles droits, fine bordure noire, barres plates avec un léger dégradé vertical, texte Expressway gras
(18 px pour les barres, 24 px `frameFont` pour les cadres et jauges, tous deux chargés dans `Plugin`). Pas de panneaux arrondis, de boîtes ni de styles inventés. En cas de doute, reprendre la
disposition et les tailles par défaut de DelvUI.
