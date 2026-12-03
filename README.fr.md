# SayaBar

[English](README.md) · **Français**

Un plugin [Dalamud](https://github.com/goatcorp/Dalamud) (API 15) pour **Final Fantasy XIV** qui te donne une
interface plate et propre, dans le style de DelvUI : barres de sorts, cadres de groupe et barre de boss. Il n'invente
aucune règle du jeu : chaque icône, temps de recharge, proc et action améliorée est lu en direct dans le jeu. Il marche
donc pour tous les jobs, artisans et récolteurs compris, et reste juste après chaque patch.

L'interface existe dans les quatre langues du jeu : **français, anglais, allemand et japonais** (elle suit la langue de Dalamud).

## Ce que ça fait

### Barres de sorts
- Recopie tes **barres natives** (que tu peux cacher) dans des grilles plates que tu disposes librement :
  `3:1-12`, `1:1-6, 2:1-6`…
- Affiche la **touche** sur chaque icône (Ctrl en bleu, Alt en orange, Maj en vert), les **temps de recharge** avec
  balayage et chiffre, les **charges**, et un **halo doré** qui pulse sur les procs et les étapes de combo (exactement
  ceux que le jeu met en valeur).
- Les **actions améliorées** suivent le jeu (Giga Chatoiement sous Vue sacrée, Tintinnabule, Caresse divine…).
- Cliquer une icône lance la case comme sa touche native, avec la file d'attente des actions du jeu.
- Autant de barres que tu veux, chacune avec sa taille, son espacement, son opacité et sa visibilité (toujours / en
  combat / hors combat).

### Cadres de groupe
- **Trois profils**, choisis tout seuls : groupe de **4** (grandes lignes), groupe de **8** (lignes compactes) et
  **raids d'alliance à 24** (ton groupe en normal, les 16 autres en petit dans un coin, car tes soins de groupe ne les
  touchent pas).
- Chaque ligne : **icône de job** teintée selon le rôle (bleu tank, vert soigneur, rouge DPS), nom, PV qui passent à
  l'orange puis au rouge sous 50 %, **bouclier**, PM, **tes soins sur la durée**, et **debuffs** avec un cadre violet
  quand Guérison peut les retirer.
- Les membres hors de portée s'estompent, les morts passent en gris. **Clic gauche** = cibler, **clic droit** = cible
  focus.

### Barre de boss
- En combat, elle suit **l'ennemi engagé qui a le plus de PV** (le boss), même quand tu cibles un allié pour le soigner.
- Nom, PV et pourcentage, **bonus et malus** du boss (les tiens d'abord, cadre doré) et son **incantation** avec le nom
  de l'attaque et le temps restant (violet si elle est interruptible).

### Joueur, cible et jauges de job (plus besoin de DelvUI)
- **Cadres** pour toi, ta cible et la cible de ta cible : PV aux couleurs du job, mana, bouclier, barres d'incantation, buffs et débuffs.
- **Jauges des 21 jobs** (lys, cartes, Éthéroflux, jauge de Bête, cartouches, chakras, Kenki, Chaleur, Polyglotte…) avec les durées de DoT et de buffs. La jauge et la barre d'incantation du jeu sont cachées pendant que SayaBar les dessine.
- **Recharges des buffs de raid** du groupe (Divination, Final technique, Litanie du dragon…), la barre de **Limite** et le **compte à rebours** du pull.
- Même disposition et mêmes couleurs que DelvUI par défaut ; chaque élément se coupe, se déplace et se redimensionne.

### Confort
- Tout **passe sous les fenêtres du jeu** (Journal, Personnage, Outil de mission…), et le clic va à la fenêtre.
- **Aperçu de placement** : faux groupe, faux boss et fausse cible pour tout placer d'un coup ; il s'éteint tout seul en fermant le menu.
- **Configs par job** : un clic copie ta config générale pour le job joué ; tout le menu règle alors la config de ce job, et SayaBar la reprend tout seul quand tu changes de job. Un job sans config prend la config générale.
- Utilise la police **Expressway** de DelvUI quand DelvUI est installé (copie privée dans ton dossier de config, jamais distribuée) ; sinon la police du jeu.

## Prérequis

| Quoi | Obligatoire ? | Pourquoi |
|---|---|---|
| [XIVLauncher](https://goatcorp.github.io/) avec [Dalamud](https://github.com/goatcorp/Dalamud) (API 15) | **Oui** | SayaBar est un plugin Dalamud. |
| [DelvUI](https://github.com/DelvUI/DelvUI) | Non | Seulement pour la police Expressway. Sans lui, la police du jeu est utilisée. SayaBar remplace l'interface de DelvUI : tu peux désactiver DelvUI après le premier lancement. |

## Installation

1. En jeu, ouvre `/xlsettings` → **Expérimental** → **Dépôts de plugins personnalisés** et ajoute :
   ```
   https://raw.githubusercontent.com/alphaziod/ffxiv-sayabar-hud/main/repo.json
   ```
2. Enregistre, puis installe **SayaBar** depuis `/xlplugins`.
3. Tape `/sayabar` pour ouvrir les réglages. Cache tes barres natives avec `/hotbar display 1 off` (puis 2, 3…) :
   leurs touches continuent de marcher.

## Réglages (`/sayabar`)

| Section | Ce que tu règles |
| --- | --- |
| Haut de la fenêtre | Verrouiller / déverrouiller (tout glisser à la souris), **Aperçu de placement**, **Config éditée** (générale ou un job : + Copier pour le job joué, Supprimer) |
| Une barre | Nom, taille, espacement, opacité, visibilité, taille et coin des touches, rangées et modèles |
| Groupe | Profil (4 / 8 / raid 24) : largeur, hauteur des lignes, position ; taille et position de l'alliance ; portée, tri par rôle, soins sur la durée, debuffs |
| Boss | Échelle, largeur, hauteur de barre, incantation, bonus / malus, PV en chiffres, position |

## Compiler

Maintenance : lire d'abord [AGENTS.md](AGENTS.md) (en anglais : architecture, règles, release).

```
dotnet build SayaBar.csproj -c Release -p:DalamudPath=/chemin/vers/Dalamud
```
Le dossier de sortie contient `SayaBar.dll`, `SayaBar.json` et les icônes `Jobs/`. Pour le charger en plugin de
développement, ajoute le chemin de la DLL dans `/xlsettings` → **Expérimental** → **Emplacements des plugins de
développement**.

## Crédits

- Icônes de job : [xivapi/classjob-icons](https://github.com/xivapi/classjob-icons) (MIT, voir
  `Jobs/LICENSE-xivapi-classjob-icons.txt`). Les dessins appartiennent à SQUARE ENIX.
- Style inspiré de [DelvUI](https://github.com/DelvUI/DelvUI).
- FINAL FANTASY XIV © SQUARE ENIX. SayaBar est un projet de fan, sans lien avec SQUARE ENIX.
