<p align="center">
  <img src="docs/img/readme/banner.png" alt="tIndustry — dal giacimento al mercato" width="100%">
</p>

<p align="center">
  <a href="https://github.com/Juan0177/tIndustry/releases/latest"><img alt="Ultima release" src="https://img.shields.io/github/v/release/Juan0177/tIndustry?label=release&color=ffd37f&labelColor=1b1f24"></a>
  <a href="https://github.com/Juan0177/tIndustry/actions/workflows/build-publish.yml"><img alt="Build" src="https://github.com/Juan0177/tIndustry/actions/workflows/build-publish.yml/badge.svg"></a>
  <img alt="Godot 4.4 .NET" src="https://img.shields.io/badge/Godot-4.4%20.NET-478cbf?labelColor=1b1f24&logo=godotengine&logoColor=white">
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8-512bd4?labelColor=1b1f24">
</p>

<p align="center">
  <b><a href="https://github.com/Juan0177/tIndustry/releases/latest">Scarica</a></b> ·
  <a href="#gioca">Gioca</a> ·
  <a href="#cosa-cè-nel-gioco">Contenuti</a> ·
  <a href="#stato-e-roadmap">Roadmap</a> ·
  <a href="#sviluppo">Sviluppo</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="https://juan0177.github.io/tIndustry/">Sito</a>
</p>

**Dal giacimento al mercato.** **tIndustry** è un gioco di logistica industriale come **Mindustry**, con un mercato che si muove come una borsa: estrai minerali, portali al CORE sui nastri, fondili in lastre e fili e vendili al momento giusto, quando il prezzo sale; con i guadagni sblocchi nuovi blocchi nella Ricerca.

```text
  minatore ──▶ nastro ──▶ forno ──▶ lastre / fili ──▶ CORE ──▶ Mercato
                            ▲                                    │
              carbone oppure corrente                            ▼
                 generatore ──▶ nodi                    $ ──▶ Ricerca ──▶ nuovi blocchi
```

<table>
  <tr>
    <td width="50%"><img src="docs/img/readme/gioco.png" alt="Minatore, nastro e Core"><br><sub><b>Fabbrica</b> · il minatore porta il minerale al CORE sul nastro</sub></td>
    <td width="50%"><img src="docs/img/readme/ricerca.png" alt="Albero della Ricerca"><br><sub><b>Ricerca</b> · albero a rami come in Mindustry</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/img/readme/mercato.png" alt="Mercato"><br><sub><b>Mercato</b> · rialzi, crolli e vendita automatica per oggetto</sub></td>
    <td width="50%"><img src="docs/img/readme/tutorial.png" alt="Tutorial della campagna"><br><sub><b>Campagna</b> · 10 livelli con tutorial non bloccante</sub></td>
  </tr>
</table>

### Interfaccia

Un solo tema in stile Mindustry per HUD, pannelli e menu: pannelli quasi neri col bordo giallo-arancio, carattere pixel nostro con le lettere accentate, icone pixel bianche, logo e caselle di spunta generati da `tools/art`. Testi in **italiano e inglese**, **Scala UI** dal 75% al 200% che ingrandisce solo l'interfaccia (il mondo resta 1:1), colori **per daltonici** e ad **alto contrasto**, e segni che non dipendono dal colore (X sull'anteprima rifiutata, tratteggio sullo smontaggio). Catture dai playtest.

<table>
  <tr>
    <td width="50%"><img src="docs/img/readme/interfaccia-hud.png" alt="HUD con fondi, energia, risorse, palette e pannello del blocco"><br><sub><b>HUD</b> · fondi, energia, risorse del CORE e palette con il pannello del blocco</sub></td>
    <td width="50%"><img src="docs/img/readme/interfaccia-palette.png" alt="Palette a griglia fissa con le categorie a icone"><br><sub><b>Palette</b> · griglia fissa come Mindustry, solo i blocchi sbloccati</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/img/readme/interfaccia-home.png" alt="Home con il logo pixel e la mappa dietro"><br><sub><b>Home</b> · logo pixel e la mappa che scorre dietro</sub></td>
    <td width="50%"><img src="docs/img/readme/interfaccia-en.png" alt="Albero della Ricerca in inglese"><br><sub><b>English</b> · tutti i testi anche in inglese</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/img/readme/interfaccia-daltonici.png" alt="Colori per daltonici: anteprima rifiutata con la X e smontaggio tratteggiato"><br><sub><b>Daltonici</b> · anteprima rifiutata con la X, smontaggio tratteggiato</sub></td>
    <td width="50%"><img src="docs/img/readme/interfaccia-altocontrasto.png" alt="Alto contrasto: pannelli neri, testo bianco, segni gialli e rossi col bordo nero"><br><sub><b>Alto contrasto</b> · pannelli neri, testo bianco, segni col bordo nero</sub></td>
  </tr>
</table>

### Grafica

Pixel-art originale in stile Mindustry, generata da script (`tools/art/genera.py`): edifici a strati con parti animate, nastri a tre tier, Core e drone, oggetti senza tinta e il terreno dei quattro biomi con bordi, pareti in rilievo, acqua e giacimenti a puntini. Sopra c'è uno strato di effetti: fumo, scintille e vapore dei blocchi al lavoro, neve, sabbia e foglie d'ambiente, ombre sotto gli edifici, bagliore e, a scelta, il ciclo di giorno e notte (o solo giorno, o solo notte) con la Lampada. Effetti, ombre, limite di FPS e scala di rendering si regolano dalle Impostazioni, per i PC meno potenti. Catture dal gioco.

<p align="center">
  <img src="docs/img/readme/blocchi.png" alt="Blocchi di produzione e potenza accesi: minatori, forno, assemblatore, generatore, nodi e Core" width="100%">
  <br><sub>Blocchi di produzione e potenza in funzione</sub>
</p>
<p align="center">
  <img src="docs/img/readme/oggetti.png" alt="Ogni oggetto sui tre tier di nastro" width="100%">
  <br><sub>Ogni oggetto sui tre tier di nastro</sub>
</p>
<p align="center">
  <img src="docs/img/readme/terreno-partenza.png" alt="Partenza di una partita: Core, minatori e nastri sul terreno" width="100%">
  <br><sub>Partenza di una partita sul terreno nuovo</sub>
</p>
<table>
  <tr>
    <td width="50%"><img src="docs/img/readme/terreno-biomi.png" alt="Biomi a zoom medio: rocce, sabbia, neve, prati, pareti e acqua"><br><sub><b>Biomi</b> · suoli, bordi, pareti in rilievo e acqua</sub></td>
    <td width="50%"><img src="docs/img/readme/terreno-minerali.png" alt="Giacimenti di ferro, rame, piombo, carbone e titanio a puntini"><br><sub><b>Giacimenti</b> · puntini che si leggono sul suolo</sub></td>
  </tr>
</table>

---

## Gioca

Scarica l'ultima [Release](https://github.com/Juan0177/tIndustry/releases/latest), estrai lo zip ed esegui:

| Sistema | File | Eseguibile |
| --- | --- | --- |
| Windows | `tIndustry-win-x64.zip` | `tIndustry.exe` |
| Linux | `tIndustry-linux-x64.zip` | `tIndustry.x86_64` |

L'ultima è la **versione di prova [0.5.0-anteprima](https://github.com/Juan0177/tIndustry/releases/tag/v0.5.0-anteprima)**: dopo qualche partita compila il [questionario](https://docs.google.com/forms/d/e/1FAIpQLSdkArHzTsyzqpFbjKD8VokZvBiHipfgIfg5P-_WxNAFXQ7wlg/viewform) (pulsante **Questionario** nella Home, 5 minuti, senza account). Su Windows, se compare «Windows ha protetto il PC», scegli **Ulteriori informazioni** e poi **Esegui comunque**.

### Prima partita

1. Dalla Home scegli **Continua**, **Campagna** o **Nuova partita**.
2. Piazza un **Minatore** (`2`) su un minerale e collegalo al CORE con i **nastri** (`1`, `R` per ruotare).
3. Apri il **Mercato** (`M`) e vendi quello che arriva al CORE.
4. Con i fondi apri la **Ricerca** (`T`) e sblocca forno, nastri veloci, energia…
5. La **Campagna** (`G`) ti guida con obiettivi; il tutorial avanza da solo mentre giochi.

| Tasto | Azione | Tasto | Azione |
| --- | --- | --- | --- |
| `1`–`9` | scegli il blocco | `R` | ruota |
| clic / trascina | pianifica (il drone costruisce nel suo raggio) | tasto destro | cancella o smonta; deseleziona |
| `WASD` | muove il drone (la visuale lo segue) | rotella | zoom (ruota un blocco orientabile) |
| clic tenuto su un giacimento | scava a mano | `Q` | sceglie il blocco sotto il cursore |
| `H` | visuale sul drone | `Esc` | deseleziona il blocco |
| `M` · `T` · `G` | Mercato · Ricerca · Campagna | clic su un blocco | lo seleziona; apre il filtro del selezionatore |
| blocco sopra un altro | lo sostituisce (fantasma verde) | doppio clic su un nastro | cambia tutto il percorso |

Controlli completi, salvataggi, Ricerca e Mercato: [`godot/README.md`](godot/README.md).

---

## Cosa c'è nel gioco

| Area | Contenuto |
| --- | --- |
| **Mondo** | Mappe generate dal seme in tre misure (Media 1000², Grande 1500², Enorme 2000²) con quattro biomi (rocce, sabbia, neve, prati), pareti, laghi e fiumi; acqua bassa costruibile, acqua profonda solo col ponte; CORE al centro con ferro, rame e carbone raggiungibili; minerali visibili (ferro, rame, piombo, carbone, titanio) |
| **Produzione** | Minatore T1/T2 (anche sulla sabbia), trapano a impatto 3×3, estrattore, forno multi-ricetta (carbone o corrente), assemblatore (circuiti dopo la Ricerca), fonderia avanzata, pressa grande, separatore, plastificatore; sabbia, vetro, plastica e circuiti |
| **Logistica** | Nastri T1/T2/T3, nastro rinforzato, nastro a pacchi (pacchi da 10 pezzi), incrocio, router, selezionatore con filtro, overflow e underflow gate, ponte (2–4 caselle) e ponte lungo con corrente (fino a 8); ogni blocco si sostituisce piazzandoci sopra, come in Mindustry, e un doppio clic cambia un intero percorso di nastri |
| **Energia** | Generatore e generatore a combustione (carbone o grafite), pannelli solari piccolo e grande che seguono la luce del giorno, nodi T1/T2 in rete con laser, Batteria e Batteria grande, Lampada |
| **Economia** | Fondi, costi e rimborsi, Mercato come una borsa (prezzi che si muovono, picchi fino al triplo, crolli se svendi, vendita automatica per oggetto al prezzo minimo, a ritmo), schermo di borsa attaccato al CORE col jackpot e i moduli della Finanza, magazzino del CORE con un massimo per oggetto, tre livelli del CORE, container e vault |
| **Ricerca** | Albero stile Mindustry dal CORE, a rami: Logistica, Produzione, Energia, Finanza; potenziamenti del drone, dei minatori, delle macchine e del magazzino; premi dei capitoli della campagna; costi pensati per circa 6 ore di partita |
| **Campagna** | 10 livelli su mappe prestabilite, da 200×200 (*Primi passi*) a 1000×1000 (*Espansione T2*), con tutorial non bloccante |
| **Interfaccia** | Tema unico in stile Mindustry, carattere pixel nostro, italiano e inglese, Scala UI 75–200% solo dell'interfaccia, colori normali, per daltonici e ad alto contrasto; schermo intero alla risoluzione dello schermo |
| **Salvataggi** | Continua (autosave con copia di riserva), slot, Salva come; formato versione 23 (le versioni precedenti non si aprono più) |

Il combattimento è fuori dal progetto per ora.

---

## Stato e roadmap

Il lavoro procede per sotto-progetti, ognuno con spec, piano, revisioni e un [diario](docs/diario/README.md). Le scelte di fondo sono raccolte in [`docs/decisioni.md`](docs/decisioni.md); le idee non ancora pianificate in [`docs/idee.md`](docs/idee.md). Chi usa Obsidian trova la mappa completa in [`docs/mappa-progetto.canvas`](docs/mappa-progetto.canvas); a che punto siamo e cosa manca oggi è in [`docs/STATO.md`](docs/STATO.md).
| Stato | Sotto-progetto | Cosa porta |
| --- | --- | --- |
| Fatto | **1 · Riordino** | Struttura del repo, documentazione, avvio di sviluppo in un comando |
| Fatto | **2 · Simulazione a comandi** | Tick fisso a 60/s, sistemi in ordine fisso, comandi validati, istantanea con checksum, base per il co-op |
| Fatto | **3 · Costruzione come Mindustry** | Piani in coda, drone che costruisce, cantieri con consumo e rimborso graduali ([ADR 0003](docs/decisioni/0003-costruzione-come-mindustry.md)) |
| Fatto | **G1 · Arte dei blocchi** | Pixel-art nostra generata da script: edifici a strati con parti animate, nastri a tre tier, oggetti, Core in 4 tier, droni alpha / beta / gamma ([ADR 0004](docs/decisioni/0004-arte-generata-da-script.md)) |
| Fatto | **G2a · Mappe e terreno** | Mappe a seme in 3 misure, 4 biomi, pareti, acqua bassa e profonda, mappe della campagna in file, schermata Nuova partita, salvataggi v12 ([ADR 0005](docs/decisioni/0005-mappe-seme-e-file.md)) |
| Fatto | **G2b · Arte del terreno** | Suoli con varianti e bordi, pareti in rilievo raccordate, acqua con increspature, giacimenti a puntini, decorazioni per bioma, due livelli di dettaglio ([ADR 0004](docs/decisioni/0004-arte-generata-da-script.md#terreno-g2b)) |
| Fatto, in attesa dell'ok | **G3 · Effetti e luci** | Particelle di lavoro, costruzione e ambiente, ombre, bagliore, notte opzionale con la Lampada, impostazioni grafiche per PC deboli ([spec](docs/superpowers/specs/2026-10-18-g3-effetti-luci-design.md)) |
| Fatto | **G4 · Interfaccia** | Tema unico in stile Mindustry, carattere pixel e icone generati, italiano e inglese, Scala UI solo dell'interfaccia, schermo intero, colori per daltonici e alto contrasto ([ADR 0006](docs/decisioni/0006-interfaccia-lingue-carattere.md)) |
| Fatto | **Sito web su GitHub Pages** | [Vetrina «fabbrica»](https://juan0177.github.io/tIndustry/) con le catene di produzione vere sui nastri del gioco, download, [sviluppo](https://juan0177.github.io/tIndustry/sviluppo/) (ADR, roadmap, diario) e [tutti gli asset](https://juan0177.github.io/tIndustry/asset/), generati da `tools/sito/costruisci.py`; il [racconto](https://juan0177.github.io/tIndustry/racconto/) guidato dallo scroll, «dal giacimento al CORE», è pubblicato in `racconto/` ma resta fuori dalla barra finché non è approvato ([spec](docs/superpowers/specs/2026-10-20-sito-scroll-narrativo.md)) |
| Fatto | **Mercato come una borsa (specifica 1 di 3)** | Prezzi per oggetto con picchi e crolli, vendite al prezzo del clic, vendita automatica per oggetto, jackpot e rete di sicurezza nella simulazione, salvataggi v14, panoramica del Mercato ([specifica](docs/superpowers/specs/2026-10-22-mercato-borsa-design.md), [diario](docs/diario/2026-10-22-mercato-borsa.md), [spiegazione](https://github.com/Juan0177/tIndustry/wiki/Mercato-come-una-borsa)) |
| Fatto, in attesa dell'ok | **Mercato 2a · Schermo di borsa e bilanciamento** | Schermo 2×2 attaccato al CORE che accende il jackpot in partita e mostra un oggetto, LED dell'esito del «Vendi tutto», ramo Finanza della Ricerca coi moduli previsione, percentuale e probabilità, costi della Ricerca riscalati per circa 6 ore di partita, salvataggi v20 ([specifica](docs/superpowers/specs/2026-11-04-schermo-borsa-design.md), [diario](docs/diario/2026-11-04-schermo-borsa.md)) |
| Fatto, in attesa dell'ok | **Mercato 2b · Sequenza del «Vendi tutto»** | Zoom senza HUD, bot della finanza in 2.5D, valigetta, «calcolo…», rulli, coriandoli e «JACKPOT» nel mondo, 12 secondi ([specifica](docs/superpowers/specs/2026-11-04-sequenza-jackpot-design.md), [diario](docs/diario/2026-11-04-sequenza-jackpot.md)) |
| Fatto | **Mercato 3 · Magazzino del CORE e livelli** | Massimo per oggetto, linee che si fermano a CORE pieno, CORE shard 3×3 → foundation 4×4 → nucleus 5×5 con droni alpha → beta → gamma, container e vault, vendita automatica a ritmo, salvataggi v15 ([specifica](docs/superpowers/specs/2026-10-23-magazzino-core-design.md)) |
| Fatto, in attesa dell'ok | **Ricerca allargata, piano 1 · Oggetti, ricette e macchine** | Sabbia dal pavimento, vetro, plastica e circuiti; fonderia avanzata, pressa grande, separatore, plastificatore e trapano a impatto 3×3; ricetta dei circuiti in Ricerca; salvataggi v21 ([specifica](docs/superpowers/specs/2026-11-09-ricerca-allargata-design.md), [diario](docs/diario/2026-11-11-ricerca-allargata-1.md)) |
| Fatto, in attesa dell'ok | **Ricerca allargata, piano 2 · Logistica ed energia** | Overflow e underflow gate, nastro a pacchi, ponte lungo con corrente; pannelli solari piccolo e grande, generatore a combustione, batteria grande; salvataggi v22 ([specifica](docs/superpowers/specs/2026-11-09-ricerca-allargata-design.md), [diario](docs/diario/2026-11-11-ricerca-allargata-2.md)) |
| Fatto, in attesa dell'ok | **Ricerca allargata, piano 3 · Potenziamenti, premi e bilanciamento** | Undici potenziamenti del drone, dei minatori, delle macchine e del magazzino (il livello 2 sostituisce il livello 1); premi dei quattro capitoli della campagna, comprabili al triplo nella partita libera; Ricerca riequilibrata a 6,00 ore senza jackpot ([specifica](docs/superpowers/specs/2026-11-09-ricerca-allargata-design.md), [diario](docs/diario/2026-11-11-ricerca-allargata-3.md)) |
| Fatto, in attesa dell'ok | **Sostituzioni come Mindustry e nastri simmetrici** | Ogni blocco logistico 1×1 sostituisce un altro piazzandoci sopra; Minatore T2 sopra il T1 e le altre famiglie (minatori, forni, generatori, batterie); si paga la differenza e gli oggetti restano; doppio clic su un nastro per cambiare tutto il percorso; nastri coi due bordi uguali; salvataggi v23 ([specifica](docs/superpowers/specs/2026-11-11-sostituzioni-design.md), [diario](docs/diario/2026-11-11-sostituzioni.md)) |
| Previsto | **Bilanciamento dei giacimenti (generatore biomi-2)** | Rarità per minerale, titanio più lontano dal Core, partenza garantita più ricca, macchie più fitte; generatore nuovo, `biomi-1` resta congelato |
| Fatto, in attesa dell'ok | **4 · Drone e tier** | Il drone lo comandi tu: WASD, costruzione nel raggio, scavo a mano con la stiva; CORE shard → foundation → nucleus e droni alpha → beta → gamma |
| Previsto | **Attacco e difesa** | Unità nemiche e difese. I nemici arrivano **solo di notte**: quando torna il giorno i superstiti scappano, se il CORE ha resistito; se lo distruggono è **Game Over**. Il drone si mette l'elmetto durante l'attacco |
| Previsto | **5 · Co-op** | Server C# e sincronizzazione ibrida ([ADR 0002](docs/decisioni/0002-sincronizzazione-ibrida.md)) |


A che punto siamo, aspetto per aspetto:

<!-- barra-stato:inizio -->
<img src="docs/img/stato/totale.svg" alt="Avanzamento del gioco: 73%, 64 passi fatti su 88" width="100%">

| # | Aspetto | Avanzamento | % |
| --- | --- | --- | --- |
| 1 | [Fondamenta tecniche](docs/ARCHITETTURA.md) | <img src="docs/img/stato/1.svg" alt="75%" width="160"> | 75% (6/8) |
| 2 | [Costruzione](https://github.com/Juan0177/tIndustry/wiki/Costruzione) | <img src="docs/img/stato/2.svg" alt="100%" width="160"> | 100% (4/4) |
| 3 | [Logistica](https://github.com/Juan0177/tIndustry/wiki/Logistica) | <img src="docs/img/stato/3.svg" alt="100%" width="160"> | 100% (9/9) |
| 4 | [Produzione](https://github.com/Juan0177/tIndustry/wiki/Produzione) | <img src="docs/img/stato/4.svg" alt="100%" width="160"> | 100% (2/2) |
| 5 | [Energia](https://github.com/Juan0177/tIndustry/wiki/Energia) | <img src="docs/img/stato/5.svg" alt="100%" width="160"> | 100% (5/5) |
| 6 | [Mercato ed economia](https://github.com/Juan0177/tIndustry/wiki/Mercato-come-una-borsa) | <img src="docs/img/stato/6.svg" alt="100%" width="160"> | 100% (7/7) |
| 7 | [Mappe e terreno](https://github.com/Juan0177/tIndustry/wiki/Mappe-e-terreno) | <img src="docs/img/stato/7.svg" alt="33%" width="160"> | 33% (2/6) |
| 8 | [Campagna](https://github.com/Juan0177/tIndustry/wiki/Campagna-e-mappe) | <img src="docs/img/stato/8.svg" alt="75%" width="160"> | 75% (6/8) |
| 9 | [Grafica ed effetti](https://github.com/Juan0177/tIndustry/wiki/Arte-generata) | <img src="docs/img/stato/9.svg" alt="67%" width="160"> | 67% (2/3) |
| 10 | [Interfaccia](https://github.com/Juan0177/tIndustry/wiki/Interfaccia-e-lingue) | <img src="docs/img/stato/10.svg" alt="80%" width="160"> | 80% (4/5) |
| 11 | [Drone e tier](https://github.com/Juan0177/tIndustry#stato-e-roadmap) | <img src="docs/img/stato/11.svg" alt="100%" width="160"> | 100% (4/4) |
| 12 | [Liquidi](https://github.com/Juan0177/tIndustry#stato-e-roadmap) | <img src="docs/img/stato/12.svg" alt="0%" width="160"> | 0% (0/4) |
| 13 | [Attacco e difesa](https://github.com/Juan0177/tIndustry#stato-e-roadmap) | <img src="docs/img/stato/13.svg" alt="33%" width="160"> | 33% (2/6) |
| 14 | [Co-op](docs/decisioni/0002-sincronizzazione-ibrida.md) | <img src="docs/img/stato/14.svg" alt="0%" width="160"> | 0% (0/4) |
| 15 | [Sito web](https://github.com/Juan0177/tIndustry/wiki/Sito-web) | <img src="docs/img/stato/15.svg" alt="86%" width="160"> | 86% (6/7) |
| 16 | [Wiki e README](https://github.com/Juan0177/tIndustry/wiki/) | <img src="docs/img/stato/16.svg" alt="83%" width="160"> | 83% (5/6) |

Passi di ogni aspetto in [docs/STATO.md](docs/STATO.md).
<!-- barra-stato:fine -->
---

## Sviluppo

Requisiti (su Windows `play.ps1` li controlla e li installa): [.NET 8 SDK](https://dotnet.microsoft.com/download) e [Godot 4.4 .NET (mono)](https://godotengine.org/download) come comando `godot4`.

Gli agenti AI giocano e cercano bug con il server MCP `tindustry` (`.mcp.json`, Claude Code lo avvia da solo): vedi [`tools/AgentPlay/README.md`](tools/AgentPlay/README.md).

### Avvio rapido

```bash
tools/dev/dev.sh                 # Linux/macOS (bash)
.\play.ps1                       # Windows (PowerShell), dalla radice del repo: chiede «utente o dev?»
.\play.ps1 -Utente               # Windows, gioca con il profilo reale
.\play.ps1 -Dev -ProfiloTemp     # Windows, con i comandi di sviluppo (F1-F4: velocità)
```

Il comando controlla gli strumenti (su Windows `play.ps1` installa con winget quelli che mancano, dopo aver chiesto), compila, importa gli asset se serve e avvia il gioco. Se la compilazione o l'importazione restano vecchie, `.\clean.ps1` (`-Prova` per vedere cosa toglie) cancella i file generati. Le opzioni sono le stesse (`--profilo-temp` in bash, `-ProfiloTemp` in PowerShell); in modalità utente `play.ps1` accetta solo `-ProfiloTemp` e `-Nuova`, le altre servono con `-Dev`:

| Opzione | Effetto |
| --- | --- |
| `--profilo-temp` | profilo dati temporaneo: non tocca impostazioni e salvataggi reali (**consigliato per le prove**) |
| `--profilo DIR` | usa `DIR` come profilo dati, che resta tra un avvio e l'altro |
| `--nuova` | salta la Home e apre una nuova partita |
| `--editor` | apre l'editor Godot |
| `--test` | esegue i test prima di avviare |
| `--playtest ui\|tutorial\|agenti` | playtest automatico con screenshot in `.dev/` |
| `--solo-build` | compila e basta |
| `--import` | forza la reimportazione degli asset Godot |
| `--help` | tutte le opzioni |

<details>
<summary><b>Passo per passo, test e playtest</b></summary>

```bash
dotnet build tIndustry.sln -c Release -nologo -v q              # 0 errori, 0 avvisi
dotnet test tests/TIndustry.Shared.Tests -c Release --no-build
godot4 --path godot                                             # legge i contenuti da data/
TINDUSTRY_FRESH=1 godot4 --path godot                           # ignora il salvataggio Continua
```

- **Test** (`tests/TIndustry.Shared.Tests`, xUnit): nastri, craft, energia, costruzione, salvataggi, Ricerca, Mercato, Campagna, determinismo della simulazione e validazione di `data/`. Usano sempre una cartella temporanea.
- **Playtest** (`tools/dev/playtest.sh ui|tutorial|agenti <cartella>`): giocano UI e tutorial con input simulati, `agenti` prova il canale di controllo usato dagli agenti, in un profilo dati isolato, cartella utente di Godot compresa, sempre in una finestra 1280×720 al 100%; `TINDUSTRY_PLAYTEST_LINGUA=en` li gioca in inglese. Producono un PNG per passo e l'esito `PLAYTEST OK`.
- **Confronto screenshot**: `python tools/dev/compare_shots.py <baseline> <nuovi>`.

Per provare senza toccare i tuoi dati, imposta `TINDUSTRY_DATA_DIR` su una cartella temporanea; gli script lo fanno da soli.

</details>

<details>
<summary><b>Struttura del repository</b></summary>

| Percorso | Ruolo |
| --- | --- |
| `godot/` | Client di gioco: mondo, HUD, pannelli, grafica, testi in `lingue/testi.csv` |
| `src/TIndustry.Shared/` | Simulazione indipendente da Godot: griglia, nastri, edifici, costruzione, energia, economia, ricerca, campagna, salvataggi |
| `data/` | Unica fonte dei contenuti: `content.json`, `campaign.json`, `maps/` (mappe della campagna) |
| `tests/` | Test xUnit: `TIndustry.Shared.Tests` (simulazione) e `TIndustry.AgentPlay.Tests` (server MCP degli agenti) |
| `tools/` | `dev/`: avvio, playtest, screenshot e mappa Obsidian · `MapTool/`: mappe della campagna · `art/`: sprite, icone e carattere · `sito/`: sito su GitHub Pages · `ci/`: export |
| `docs/` | [Architettura](docs/ARCHITETTURA.md), [decisioni](docs/decisioni.md), specifiche e piani, [diario di lavoro](docs/diario/README.md) |

La simulazione gira a tick fissi di 1/60 s, in modo deterministico. Per orientarti nel codice (ciclo di frame, dati, salvataggi, come aggiungere un blocco) parti da [`docs/ARCHITETTURA.md`](docs/ARCHITETTURA.md); per lavorare con agenti, [`CLAUDE.md`](CLAUDE.md).

</details>

<details>
<summary><b>Release</b></summary>

I workflow GitHub Actions non partono su push o PR:

- [`release.yml`](.github/workflows/release.yml): su tag `v*` o avvio manuale. Esegue i test e l'export Godot e mette gli zip nella Release.
- [`build-publish.yml`](.github/workflows/build-publish.yml): solo manuale. Build e test.
- [`pages.yml`](.github/workflows/pages.yml): su tag `v*` o avvio manuale da `main`. Costruisce il sito con `tools/sito/costruisci.py` e lo pubblica su GitHub Pages.
- [`wiki.yml`](.github/workflows/wiki.yml): solo manuale. Controlla `docs/wiki/` e la copia nella Wiki del repository.

Export in locale: `tools/ci/setup-godot.sh` (una tantum), poi `tools/ci/export-godot.sh` → `dist/tIndustry-*-x64.zip`.

Il vecchio client Raylib è stato rimosso dopo la 0.3.4: il codice resta nel tag `v0.3.4`, gli zip nelle Release fino alla v0.3.4.

</details>

---

## Crediti

Tutta la grafica, le icone e il carattere dell'interfaccia sono originali e generati da script (`tools/art`); nessun asset di terzi ([`godot/assets/ATTRIBUTION.md`](godot/assets/ATTRIBUTION.md)).

Storia delle versioni: [CHANGELOG.md](CHANGELOG.md).

<p align="center"><i>Buon layout. Che i nastri non si intasino.</i></p>
