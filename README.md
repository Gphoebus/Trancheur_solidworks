# 🔪 Trancheur – complément SolidWorks

![SolidWorks](https://img.shields.io/badge/SolidWorks-2021--2025-red)
![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.8-blue)
![Langage](https://img.shields.io/badge/C%23-7.3-purple)
![Plateforme](https://img.shields.io/badge/Windows-x64-lightgrey)
![Licence](https://img.shields.io/badge/licence-MIT-green)

Complément (add-in) **SolidWorks 2021 à 2025** qui découpe une pièce en **tranches** à partir d'un plan de référence. Il utilise la fonction **Scinder** native, enregistre chaque tranche (`.sldprt` et `.stl`) et peut **panneliser** toutes les tranches, c'est-à-dire les poser à plat côte à côte dans une seule pièce. C'est utile pour la découpe laser, l'impression 3D ou les maquettes en strates.

Le projet a été conçu pour l'enseignement en **terminale STI2D et NSI**.

---

## 📸 Aperçu

![Trancheur dans SolidWorks](docs/images/defaut.PNG)

---

## ✨ Fonctionnalités

- **Onglet dédié dans le Manager Pane**, à gauche, à côté de l'arbre de création, pour chaque pièce ouverte.
- **Choix du plan de référence** dans l'arbre de création ou dans la zone graphique, avec un bouton **Inverser le sens**.
- **Deux modes de tranchage :**
  - **hauteur de tranche en mm** : les coupes sont calées sur le plan choisi, et la dernière tranche contient le reste ;
  - **nombre de tranches** : tranches d'épaisseur identique.
- **Aperçu** de l'étendue du modèle, du nombre de tranches et de leur épaisseur.
- **Modèle d'origine intact** : le travail se fait sur une copie.
- **Fonction Scinder native**, avec une méthode de secours par intersection booléenne.
- **Sauvegarde** dans un dossier au choix : une pièce `.sldprt` et un fichier `.stl` (en mm) par tranche, rangés dans un sous-dossier horodaté.
- **Pannelisation** : toutes les tranches sont posées à plat en grille, avec un espacement réglable.
- **Barre de progression**, interface en français et **journal de diagnostic**.
- **Une seule DLL**, compatible de SolidWorks 2021 à 2025.

---

## 🧰 Prérequis

| Élément | Version |
|---|---|
| Windows | 10 ou 11, 64 bits |
| SolidWorks | 2021, 2022, 2023, 2024 ou 2025 |
| Visual Studio | 2019 ou 2022, avec la charge de travail **Développement .NET Desktop** |
| .NET Framework | 4.8, avec le pack de ciblage |
| Droits | administrateur, pour l'installation |

---

## 🛠️ Compilation

Les DLL d'interopérabilité SolidWorks sont propriétaires. Elles **ne sont pas incluses** dans le dépôt. Il faut donc les récupérer sur votre poste.

1. Clonez le dépôt :
   ```bash
   git clone https://github.com/<votre-compte>/<votre-depot>.git
   ```
2. Lancez **`Trancheur_SolidWorks\src\copier_dll_solidworks.bat`**. Il trouve SolidWorks (dans le registre ou dans Program Files) et copie les 3 DLL dans `src\lib` :
   - `SolidWorks.Interop.sldworks.dll`
   - `SolidWorks.Interop.swconst.dll`
   - `SolidWorks.Interop.swpublished.dll`
3. Ouvrez **`Trancheur_SolidWorks\src\Trancheur.sln`** dans Visual Studio.
4. Choisissez la configuration **Release | x64**, puis lancez **Générer > Régénérer la solution**.
5. `Trancheur.dll` est créée dans **`Trancheur_SolidWorks\Deploy\`**.

> 💡 Si `src\lib` est vide, le projet cherche aussi les DLL dans le dossier d'installation de SolidWorks, lu dans le registre. Pour une compatibilité maximale, compilez sur le poste qui a la version de SolidWorks **la plus ancienne** du parc.

---

## 📦 Installation et désinstallation

### Installer
1. Fermez SolidWorks.
2. Clic droit sur **`Trancheur_SolidWorks\install.bat`** > **Exécuter en tant qu'administrateur**.
3. Démarrez SolidWorks. Dans **Outils > Compléments**, vérifiez que **Trancheur** est coché.
4. Ouvrez une pièce : l'onglet **Trancheur** (icône en lamelles bleues) apparaît dans le Manager Pane.

`install.bat` enregistre la DLL avec `RegAsm.exe /codebase` (64 bits). Pour un **déploiement en salle**, copiez le dossier dans un emplacement fixe sur chaque poste (par exemple `C:\Outils\Trancheur`) avant de lancer `install.bat`.

### Désinstaller
Fermez SolidWorks, puis lancez **`desinstall.bat`** en administrateur.

---

## ▶️ Utilisation

1. Ouvrez une **pièce** (`.sldprt`), puis cliquez sur l'onglet **Trancheur** du Manager Pane.
2. Cliquez sur un **plan de référence** dans l'arbre ou dans la zone graphique. Il est repris automatiquement.
3. Au besoin, cliquez sur **Inverser le sens**.
4. Choisissez le mode **hauteur (mm)** ou **nombre de tranches**, puis cliquez sur **Calculer l'aperçu**.
5. Choisissez le **dossier de sortie** et les options : `.sldprt`, STL, pannelisation et espacement.
6. Cliquez sur **TRANCHER**.

**Exemple :** pour un cube de 5 mm, une hauteur de 2 mm donne des tranches de 2 + 2 + 1 mm. Le mode « nombre de tranches = 3 » donne 3 × 1,667 mm.

### Fichiers produits
```
<dossier choisi>\NomPiece_Tranches_AAAAMMJJ_HHMMSS\
├── NomPiece_Tranchee.sldprt          ← copie avec plans + fonction Scinder
├── NomPiece_Tranche_01.sldprt / .stl
├── NomPiece_Tranche_02.sldprt / .stl
├── …
└── NomPiece_Pannelisation.sldprt / .stl
```

---

## 🩺 Journal et dépannage

- **Journal** : `%TEMP%\Trancheur_log.txt`. Il trace chaque étape : chargement, plans créés, essais de la fonction Scinder et tranches.
- **Diagnostic** : `Trancheur_SolidWorks\diagnostic.bat`, à lancer sans droits admin, crée `diagnostic.txt` avec le registre et le journal.

| Problème | Solution |
|---|---|
| `Le nom de type ou d'espace de noms 'SolidWorks' est introuvable` | Lancez `copier_dll_solidworks.bat`, puis rouvrez la solution. |
| Le complément n'est pas dans la liste | Relancez `install.bat` **en administrateur**. |
| L'onglet n'apparaît pas | L'onglet n'existe que pour les **pièces**. Consultez le journal. |
| « Modèle de pièce par défaut introuvable » | Réglez **Outils > Options > Emplacements des fichiers > Modèles de documents**. |
| Avertissement « intersection booléenne » | La fonction Scinder a été refusée : la méthode de secours a donné le même résultat géométrique. |
| Le plan n'est pas repris | Seuls les **plans de référence** sont acceptés, pas les faces. |

---

## 🗂️ Structure du dépôt

```
.
├── README.md                     ← cette page
├── .gitignore
├── LICENSE                       ← licence MIT
├── docs/images/defaut.PNG        ← image d'aperçu
└── Trancheur_SolidWorks/
    ├── README.md                 ← notice détaillée
    ├── install.bat               ← installation (administrateur)
    ├── desinstall.bat            ← désinstallation (administrateur)
    ├── diagnostic.bat            ← rapport de diagnostic
    ├── Deploy/                   ← sortie de compilation (non versionnée)
    └── src/
        ├── Trancheur.sln
        ├── copier_dll_solidworks.bat
        ├── lib/                  ← DLL SolidWorks (non versionnées)
        └── Trancheur/
            ├── Trancheur.csproj
            ├── SwAddin.cs          ← connexion à SolidWorks, onglets, registre
            ├── TaskPaneControl.cs  ← interface de l'onglet (WinForms)
            ├── SliceEngine.cs      ← plans, Scinder, sauvegarde, pannelisation
            ├── SliceOptions.cs     ← paramètres et plan de découpe
            ├── Vec3.cs             ← calcul vectoriel
            ├── Log.cs              ← journal de diagnostic
            └── IconFactory.cs      ← icône générée au démarrage
```

---

## 🎓 Pistes pédagogiques (NSI / STI2D)

- Géométrie dans l'espace : produit scalaire, projection sur une normale, changement de repère.
- Programmation orientée objet en C# et pilotage d'un logiciel par son API COM.
- Évolutions possibles : graver le numéro de chaque tranche, découper la pannelisation en plaques de taille maximale, exporter en DXF pour la découpe laser.

---

## 📄 Licence

Ce projet est distribué sous **licence MIT** : voir le fichier [LICENSE](LICENSE).
© 2026 Phoebus du F.L.A.L.

Les DLL `SolidWorks.Interop.*` restent la propriété de Dassault Systèmes et ne sont pas distribuées avec ce dépôt.

---

*Phoebus du F.L.A.L.*
