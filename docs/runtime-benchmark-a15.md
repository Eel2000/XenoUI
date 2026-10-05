# Benchmark sur Samsung Galaxy A15 — 5 octobre 2026

[Index](README.md) · [Runtime](architecture/runtime.md) · [Comparaison PC](runtime-benchmark.md)

Ces mesures ont été exécutées **sur le téléphone**, pas extrapolées depuis le PC. Elles constituent la référence mobile de ce checkpoint non commité, sur `codex/runtime-critical-stabilization`. Les sections 1 et 2 conservent la baseline initiale ; la section 6 donne la nouvelle série après correction des allocations.

## Conditions

- Samsung SM-A155F, Android 16/API 36, ARM64, 8 processeurs logiques visibles à .NET.
- .NET 10.0.12, APK de benchmark Release, sans AOT ni trimming, sans debugger attaché. Ce n’est pas une mesure d’un packaging de production AOT/trimmé.
- Écran physique 1080 × 2340, densité 2,8125 ; mode observé 90 Hz (modes disponibles : 60/90 Hz, pas 120 Hz).
- Téléphone connecté et en charge USB. État thermique Android 1 avant les mesures, 2 après ; température AP relevée après le run : 44,8 °C. Les résultats ne décrivent pas un téléphone refroidi en laboratoire.
- Aucun réglage thermique, CPU ou fréquence d’affichage n’a été forcé.

## 1. Scénarios CPU identiques au PC

Skia bitmap CPU 360 × 800, densité 1, exécuté sur un worker du téléphone. Trois séries de 500 opérations après 200 opérations de warm-up par série.

| Scénario | Moyenne ms/op | p50 | p95 | p99 | Maximum | Octets managés/op |
|---|---:|---:|---:|---:|---:|---:|
| Rendu stable, 100 textes | 0,400 | 0,388 | 0,462 | 0,507 | 1,008 | 0 |
| Navigation à mi-parcours, deux scènes de 100 textes | 2,775 | 2,549 | 3,418 | 3,936 | 6,170 | 0 |
| Lazy 10 000 items, fenêtre immobile | 0,114 | 0,105 | 0,135 | 0,384 | 0,688 | 0 |
| Scroll progressif, 16 dp/op | 0,203 | 0,149 | 0,319 | 0,886 | 2,109 | 146,67 |
| Grand saut vers une fenêtre disjointe | 0,738 | 0,674 | 0,924 | 1,041 | 12,392 | 11 365,94 |
| 1 000 évaluations de transition compilée | 0,283 | 0,282 | 0,292 | 0,299 | 0,330 | 0 |

Les frames stables n’ont construit aucun item/scène pendant les mesures. Le scroll progressif a construit 500 items sur 1 500 opérations, les sauts 76 466. Les sauts ont déclenché **3 collections Gen0**, aucune Gen1/Gen2 ; les autres scénarios n’ont enregistré aucune collection dans leur fenêtre de mesure. Le maximum de 12,392 ms n’est pas attribué à un GC spécifique sans trace corrélée.

La simulation numérique d’une seconde de scroll à pas 60/120 Hz reproduit un écart de 0,001953125 dp sur l’A15. Il s’agit d’une simulation : l’écran de cet appareil ne propose pas de mode 120 Hz.

## 2. Frames sur la surface OpenGL réelle

Rendu sur le thread GL du téléphone, surface 1080 × 2340 à densité 2,8125. Par scénario : 120 frames de warm-up puis 300 frames mesurées, une seule série. Les chiffres ci-dessous sont le temps CPU autour de `XenoEngine.Refresh`, pas un timer GPU.

| Scénario | Moyenne CPU ms | p50 | p95 | p99 | Maximum | Octets managés/Refresh |
|---|---:|---:|---:|---:|---:|---:|
| Rendu stable, 100 textes | 1,174 | 1,013 | 2,177 | 2,695 | 3,336 | 0 |
| Navigation à mi-parcours, deux scènes de 100 textes | 6,484 | 6,411 | 8,351 | 8,760 | 9,326 | 0 |
| Lazy 10 000 items, fenêtre immobile | 0,447 | 0,377 | 0,829 | 0,930 | 1,038 | 0 |
| Lazy progressif, 16 dp/frame | 0,636 | 0,460 | 1,369 | 1,622 | 2,417 | 146,67 |

Aucune construction dans les scénarios stables ; 100 items créés sur 300 frames de scroll progressif. Aucune collection GC dans ces quatre fenêtres courtes.

| Scénario | Intervalle moyen entre callbacks GL | p95 | Maximum |
|---|---:|---:|---:|
| Stable | 11,108 ms | 13,517 ms | 14,860 ms |
| Navigation | 11,108 ms | 13,597 ms | 15,228 ms |
| Lazy immobile | 11,097 ms | 13,573 ms | 15,021 ms |
| Lazy progressif | 11,092 ms | 13,690 ms | 15,356 ms |

Les intervalles sont cohérents avec une cadence de callbacks proche de 90 Hz, mais **ne sont pas des timestamps de présentation SurfaceFlinger**. Ils ne prouvent ni 90 FPS affichés sans jank ni un coût GPU inférieur au budget. À 90 Hz, le budget théorique est 11,11 ms ; une transition à 8,35 ms CPU au p95 laisse peu de marge pour les autres coûts.

## 3. Démarrage de la SampleApp

La série de mesures utilise `am start -W` : arrêt du processus avant chaque lancement froid, retour Home puis reprise pour le mode hot. `TotalTime` est la mesure de lancement Android ; `WaitTime` est conservé séparément dans les données brutes.

Cette mesure ne remplace pas `reportFullyDrawn`/TTFD et n’instrumente pas le premier buffer Skia présenté. [Définitions officielles Android](https://developer.android.com/topic/performance/vitals/launch-time).

SampleApp installée en Release, sans AOT ni trimming, sans debugger. Dix lancements, tous confirmés `COLD` par Android :

| Mesure | Moyenne | p50 | p95 | Minimum | Maximum |
|---|---:|---:|---:|---:|---:|
| Lancement froid `TotalTime`, 10 essais | 1 268,3 ms | 1 259 ms | 1 339 ms | 1 237 ms | 1 339 ms |

Échantillons dans l'ordre : 1339, 1260, 1241, 1254, 1276, 1259, 1274, 1237, 1258, 1285 ms. Les percentiles utilisent le rang supérieur (`ceil(n × p)`), sans interpolation ; avec seulement dix essais, le p95 est le maximum observé.

Les dix reprises depuis Home ont ramené la tâche au premier plan, avec `LaunchState: UNKNOWN (0)` et **sans champ `TotalTime`**. Leur temps de démarrage hot est donc **indisponible**, pas zéro. `WaitTime` ne sert pas de substitut. Le collecteur conserve ces valeurs manquantes à `null` et les exclut des statistiques.

Le banc précédent a été arrêté avant cette série. Le téléphone restait en charge et chaud : état thermique Android 2, AP 52,0 °C et peau 43,2 °C relevés pendant la série. Ces chiffres sont une référence dans ces conditions, pas un démarrage à appareil refroidi ni une validation d'une version AOT de production.

## 4. Mémoire après le benchmark

Instantané `dumpsys meminfo` du processus de benchmark après les scénarios :

- PSS total : 199 932 Ko Android (environ 195,2 Mio).
- RSS total : 281 563 Ko (environ 275,0 Mio).
- PSS Native Heap : 41 033 Ko ; taille du heap : 48 820 Ko, allocation : 46 590 Ko.
- Graphics : 57 131 Ko, dont EGL mtrack 28 775 Ko et GL mtrack 28 356 Ko.
- Swap PSS total : 451 Ko.

Cet instantané inclut runtime, JIT, surfaces, caches et ressources du banc. Ce n’est ni la mémoire de la SampleApp, ni le high-water mark, ni une preuve d’absence de fuite. Les octets/op des tableaux mesurent uniquement les allocations managées du thread exécutant `Refresh`.

## 5. Reproduction

Depuis la racine du dépôt :

```powershell
dotnet build tests/XenoUI.Android.Benchmarks -c Release -t:Rebuild -p:NuGetAudit=false
android run --device=R58X70F8NPN --apks=tests/XenoUI.Android.Benchmarks/bin/Release/net10.0-android/android-arm64/com.xenoui.benchmarks-Signed.apk --install-options=-r,-g
```

Attendre le log `XenoBenchmark: GL_COMPLETE`. Le banc écrit `runtime-benchmark.json` et `gl-benchmark.json` dans `/sdcard/Android/data/com.xenoui.benchmarks/files/`, récupérables par `adb pull`. Les résultats du run sont également conservés localement dans `artifacts/a15-runtime-benchmark.json` et `artifacts/a15-gl-benchmark.json` (fichiers ignorés par Git).

Pour le démarrage :

```powershell
dotnet build samples/SampleApp/SampleApp.csproj -c Release -f net10.0-android -t:Rebuild -p:RunAOTCompilation=false -p:AndroidEnableProfiledAot=false -p:PublishTrimmed=false -p:AndroidPackageFormats=apk
android run --device=R58X70F8NPN --apks=samples/SampleApp/bin/Release/net10.0-android/com.xenoui.sample-Signed.apk --install-options=-r,-g
./tools/benchmarks/Measure-AndroidStartup.ps1 -Adb '<chemin absolu vers adb.exe>' -Device R58X70F8NPN -Samples 10
```

Résultat brut : `artifacts/a15-startup.json`. `-Reprocess` recalcule ses statistiques à partir des sorties Android conservées sans solliciter le téléphone.

## 6. Correction des allocations — nouvelle série A15

Deux allocations récurrentes du moteur ont été supprimées : journal de rollback Lazy réutilisé avec sa capacité conservée, et police de mesure réutilisée par engine. La taille de police reste exacte ; le typeface est explicitement remis à jour pour ne pas contaminer le mesurage du texte suivant. Le rollback des builders défaillants reste testé.

Même appareil, packaging Release JIT, dimensions et protocoles de mesure. Téléphone toujours en charge : état thermique 2 avant, 3 après la série ; relevés finaux AP 47,3 °C et SKIN 43,7 °C. La variation thermique interdit d'attribuer toute différence de temps au correctif seul. Les compteurs d'allocation ne sont pas remplacés par une comparaison de FPS.

| Scénario | Avant B/op | Après B/op | p95 CPU après | GC Gen0 après |
|---|---:|---:|---:|---:|
| CPU, scroll progressif avec nouveaux textes | 146,67 | 80 | 0,230 ms | 0 |
| CPU, sauts aléatoires avec nouveaux textes | 11 365,94 | 4 880,30 | 0,578 ms | 0 |
| GL, scroll progressif avec nouveaux textes | 146,67 | 80 | 0,920 ms | 0 |
| CPU, scroll progressif avec libellé constant préparé | non mesuré | 0 | 0,238 ms | 0 |
| CPU, sauts aléatoires avec libellé constant préparé | non mesuré | 0,73 | 0,474 ms | 0 |
| GL, scroll progressif avec libellé constant préparé | non mesuré | 0 | 0,924 ms | 0 |
| GL, sauts alternés avec libellé constant préparé | non mesuré | 0 | 1,836 ms | 0 |

Le scénario initial reste inchangé : formatage et concaténation du texte dans le builder, puis premiers rendus de textes distincts avec cache Skia borné. Ses allocations baissent de 45,5 % en scroll progressif et de 57,1 % pour les sauts CPU, mais ne disparaissent pas. Les chaînes du builder et les créations de blobs sur cache miss restent des chemins allouants ; cette comparaison n'est pas un profiling attribuant chaque octet à une pile d'appel.

Le diagnostic préparé utilise un seul libellé constant, déjà rendu pendant le warm-up, sans précharger les 10 000 items ni agrandir le cache de 512 blobs. Il isole la matérialisation : 100 items construits sur 300 frames GL progressives, 15 900 sur 300 sauts alternés entre les indices 1000/5000, avec zéro octet managé mesuré. Le résidu de 0,73 B/op des sauts **aléatoires CPU** n'est pas expliqué par une trace d'allocation : il reste ouvert, et ne doit pas être arrondi à zéro.

Sur la nouvelle série GL : rendu stable p95 1,626 ms, navigation p95 8,602 ms, Lazy immobile p95 0,731 ms ; zéro octet managé dans ces trois scénarios. Aucune collection Gen0/1/2 n'a été observée dans les fenêtres mesurées de cette série ; cela ne prouve pas l'absence de GC lors d'une session soutenue.

La suite Core passe **100/100** tests Release, avec nouveaux tests de mesure de texte répétée et de matérialisation de fenêtres disjointes à libellé constant. Builds Android du benchmark et de SampleApp : zéro warning, zéro erreur. Un premier packaging incrémental du benchmark a échoué en JNI avant d'exécuter le moteur ; une reconstruction complète a permis le run retenu. Aucun chiffre de cette tentative échouée n'est retenu.

Données locales conservées séparément : `artifacts/a15-runtime-after-allocation-fix.json` et `artifacts/a15-gl-after-allocation-fix.json`. La baseline précédente n'est pas écrasée.

SampleApp corrigée reconstruite intégralement et réinstallée sur l'A15 : Home → Runtime Lab, liste verticale passée aux batches 6–9 et liste horizontale aux chips 6–9, affichage vérifié par captures. Le PID testé est resté vivant sans erreur AndroidRuntime dans son log filtré. Son premier package incrémental avait aussi échoué en JNI avant `OnCreate` ; le run fonctionnel utilise le package reconstruit, pas ce package défaillant. Ce smoke test n'est pas une mesure d'allocation des items complexes de SampleApp.

Les prochains correctifs exigent un profiling attribué des misses Skia, du résidu des sauts aléatoires, des arbres d'items complexes (collections enfants, callbacks, abonnements) et une politique de recyclage bornée. Le contrat zéro-allocation ne peut pas inclure arbitrairement un builder développeur créant des chaînes ou closures à chaque entrée d'item. Les allocations natives restent à mesurer séparément.

## Conclusion

Le zéro-allocation est confirmé sur les frames stabilisées **testées**, et après correction sur la matérialisation GL à libellé constant préparé. Le scénario avec nouveaux textes reste allouant ; les grands sauts avaient provoqué trois GC Gen0 dans la baseline, aucun dans la nouvelle fenêtre courte. Le résidu des sauts aléatoires, les traces de présentation/jank, TTFD, mémoire native soutenue et packaging de production restent ouverts.
