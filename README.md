# Trancheur_SolidWorks
# ============================================================
#  Trancheur - complément SolidWorks
#  .gitignore pour Visual Studio / C# / .NET Framework 4.8
#  Phoebus du F.L.A.L.
# ============================================================
 
# ---- Visual Studio ----
.vs/
*.suo
*.user
*.userosscache
*.sln.docstates
*.rsuser
 
# ---- Compilation ----
[Bb]in/
[Oo]bj/
[Dd]ebug/
[Rr]elease/
x64/
*.pdb
*.cache
 
# Dossier de sortie : la DLL compilée n'est pas versionnée,
# seul le fichier d'explication est conservé.
Trancheur_SolidWorks/Deploy/*
!Trancheur_SolidWorks/Deploy/LISEZMOI.txt
 
# ---- DLL d'interopérabilité SolidWorks (propriétaires, NE PAS publier) ----
**/src/lib/
SolidWorks.Interop.*.dll
 
# ---- Archives de déploiement ----
*.zip
 
# ---- Résultats de tests et fichiers temporaires SolidWorks ----
sortie_sld/
*_Tranches_*/
~$*
*.swp
diagnostic.txt
*.log
 
# ---- Système ----
Thumbs.db
desktop.ini
.DS_Store
 
