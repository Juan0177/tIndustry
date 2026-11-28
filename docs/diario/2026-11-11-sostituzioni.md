# Sostituzioni come Mindustry, percorso dei nastri e nastri simmetrici

- **Specifica**: [2026-11-11-sostituzioni-design](../superpowers/specs/2026-11-11-sostituzioni-design.md)
- **Piano**: [2026-11-11-sostituzioni](../superpowers/plans/2026-11-11-sostituzioni.md)
- **Periodo**: dal 2026-11-11 al 2026-11-27 (con una pausa chiesta dall'utente prima del Task 3)
- **Esito**: tutto sul ramo `claude/loving-planck-vjf9sv`, senza PR al momento della scrittura. Simulazione, agenti e test verdi; il client è compilato ma non provato a schermo (manca Godot in cloud, vedi «Per il PC di casa»).

> Riscritto dal registro dell'agente (`.superpowers/sdd/2026-11-11-sostituzioni/progress.md`) e dai rapporti dei task. Dove il registro non dice qualcosa qui non è inventato.

## Obiettivo

Tre richieste dell'utente dell'11 novembre: i nastri coi colori simmetrici (girando a destra le piastre non combaciavano); potenziare piazzando sopra come in Mindustry (ogni nastro sopra un altro, il Minatore T2 sopra il T1); un doppio clic su un nastro che seleziona tutto il percorso e apre un pannellino per sostituirlo con un clic.

## Task e commit

Base del piano: `d952e29`. Il Task 1 è andato in parallelo con la revisione finale del piano 3 della Ricerca allargata, che sul ramo ha aggiunto `b3147b0` e `12fce20` (non fanno parte di questo piano).

| Task | Contenuto | Commit |
|---|---|---|
| 1 | Nastri simmetrici: le righe delle piastre (`RIGHE` in `tools/art/blocchi/logistica.py`) sono ora 5-9 sopra e 22-26 sotto, uguali e specchiate (il nastro è largo un pixel in più); rivetti del rinforzato sulle righe 7 e 24; tutti i tier e i pezzi, incrocio invariato; `test_nastri_simmetrici` (fallisce sullo script di prima) e test delle misure aggiornati; 33 PNG `conveyor-*` rigenerati | `ef2b773` |
| 2 | Logistica sopra logistica: ogni blocco logistico 1×1 sopra uno di id diverso lo sostituisce (`Factory.IsReplaceableLogistics`, `BeltOverBeltAt`; ponti esclusi), con `PlaceBelt` e `PlaceBuilding`, subito con `InstantBuild` o col cantiere del drone; `ConstructSite.Replaced` diventa un elenco di `ReplacedBlock` con lo stato (`ReplacedLogisticsState`); credito sommato per riga di costo; oggetti tenuti dove ci stanno, il resto al CORE; annullamento che rimette filtro, turni e stato del router; salvataggi **v23**; `piazza` degli agenti risponde `sostituisce`; 46 test in `LogisticsReplaceTests` | `b22e5ce` |
| 4 | Percorso di un nastro: `BeltPath.Walk` (`Grid/BeltPath.cs`, puro), avanti finché la cella dopo è un nastro, indietro finché un solo nastro porta nella cella, ogni cella una volta; 13 test in `BeltPathTests` | `e686e13` |
| 3 | Edifici della stessa famiglia: tabella `Families` e `BuildSpec.FamilyOf` (minatori, forni, generatori, batterie); `BuildingOver` (i vecchi tutti dentro l'impronta, le altre celle libere, `NeedsAdvancedMiner` per un T1 sopra un T2 sul titanio); `IGameView.ReplacedBy`; stati di forno, generatore e batteria nel cantiere e nel salvataggio (`Crafter`, `Generator`, `Charge`); carica sommata fino alla capacità; laser verso i tolti persi; 39 test in `BuildingReplaceTests` | `68e0896` |
| 5 | Client: doppio clic su un nastro (`World.TryOpenBeltPath`), percorso evidenziato (`UiColors.SelezioneNastro`), scheda `BeltPathPanel` con un pulsante per nastro sbloccato (icona, nome, costo della differenza da `Construction.ReplacementDifference`) che manda un `PlaceBelt` per cella; fantasma verde col doppio contorno sopra i blocchi sostituibili (`UiColors.FantasmaSostituzione` nelle tre varianti); testi `percorso.*` in italiano e inglese | `e2c7dac` |
| 6 | Documenti, guide, stato e diario | commit `docs: sostituzioni, percorso dei nastri e nastri simmetrici` |

Il Task 4 è stato fatto prima del Task 3 (vedi le decisioni). Il Task 3 è stato fermato dall'utente («metti in pausa») prima di ogni modifica e ripreso più tardi con lo stesso brief.

## Giri di revisione

- **Prima dei task**: un controllo incrociato del piano non ha trovato conflitti (`ConstructSite.Replaced` generalizzato dal Task 2 e riusato dal Task 3 senza un secondo cambio di versione; `BeltPath.Walk` del Task 4 usato dal client del Task 5).
- **Task 1, 2, 3, 4**: una revisione ciascuno, pulita; solo rilievi minori, rinviati o mandati all'ondata finale di correzioni (sotto).
- **Revisioni in parallelo**: la revisione del Task 2 in parallelo col Task 4, quella del Task 3 col Task 5, quella del Task 5 con questo Task 6; sempre revisori in sola lettura su file diversi.
- **Riporti fra task**: dal Task 2 al Task 3 `IsReplaceable` allargato a più blocchi e l'avviso di non riusare `Replaced` dopo `SettleReplacement` (fatto); dal Task 3 al Task 5 `IGameView.ReplacedBy` per il fantasma (fatto); dal Task 5 all'ondata finale il doppio clic su un selezionatore, che apre il filtro e lo richiude subito (corretto nella revisione finale, `7002397`).

## Decisioni prese in autonomia

Decisione: il Task 1 (solo arte) va in parallelo con la revisione finale in sola lettura del piano 3 — file diversi — costo se sbagliata: nessuno.
Decisione: «batterie che si uniscono» nel test del Task 3 vuol dire che la carica delle batterie tolte si somma nella batteria nuova fino alla sua capacità — è il modo che non butta corrente senza crearne — costo se sbagliata: un po' di carica.
Decisione: il Task 2 parte in parallelo con la rilettura in sola lettura delle correzioni del piano 3 — file diversi — costo se sbagliata: una correzione del piano 3 arriva dopo il Task 2.
Decisione: una linea di nastri trascinata tiene gli incroci che attraversa (un nastro piazzato da solo sopra un incrocio lo sostituisce) — ripassare col T2 una linea T1 con gli incroci, il modo normale di potenziare, non deve distruggerli, ed è il comportamento dell'incrocio automatico — costo se sbagliata: una condizione nel percorso del trascinamento.
Decisione: un pacco (più di un pezzo) su un blocco che diventa un nastro, un incrocio o un router va intero al CORE, mai spezzato — i nastri normali tengono un pezzo per oggetto — costo se sbagliata: nessuno, nessun pezzo perso.
Decisione: il Task 4 (`BeltPath`, puro, file nuovi) si fa prima del Task 3 e in parallelo con la revisione del Task 2 — nessuna dipendenza dai Task 2 e 3 — costo se sbagliata: nessuno.
Decisione: in un anello il percorso elenca ogni cella una volta partendo dalla cella a cui la camminata torna e finendo sulla cella cliccata, invece di cominciare da quella — al pannello serve solo l'insieme delle celle — costo se sbagliata: nessuno.
Decisione: il rettangolo del destro sopra un cantiere di sostituzione lo annulla, rimette i blocchi vecchi e poi li segna da smontare, per la logistica e per gli edifici — il rettangolo vuole togliere — costo se sbagliata: una regola in `Construction` che vale per i due task.
Decisione: il Task 5 (client) va in parallelo con la revisione del Task 3 — solo file del client — costo se sbagliata: una correzione della simulazione dopo il Task 5.
Decisione: il Task 6 (documenti, guide e sito, chiesti dall'utente prima di provare a casa) va in parallelo con la revisione del Task 5 — file diversi — costo se sbagliata: una riga di documento da correggere dopo una correzione del client.
Decisione (Task 3): `sostituisce` degli agenti resta una stringa per la logistica (come nel Task 2) ed è un elenco per gli edifici — per non cambiare il formato già scritto — costo se sbagliata: un formato da unificare (rilievo dell'ondata finale).
Decisione (Task 3): lo stesso edificio sulla stessa origine non fa nulla, anche con un'altra ricetta o direzione; un blocco rimesso dall'annullamento ha un id nuovo e nessun laser; i minatori non portano stato — come la specifica — costo se sbagliata: l'avanzamento di uno scavo perso all'annullamento.
Decisione (Task 6): nelle guide la riga del README «`C` cambia il filtro del selezionatore» (il tasto non c'è più: il filtro si apre col clic) e la riga «Previsto» della sequenza del jackpot (fatta il 2026-11-04) sono state corrette insieme ai documenti di questo piano, come l'elenco dei blocchi della palette in Comandi e la tabella dei tempi di costruzione, ricalcolati dalla formula per i blocchi della Ricerca allargata — l'utente ha chiesto guide e sito allineati a tutto il ramo — costo se sbagliata: nessuno.

## Comportamenti nuovi da sapere

- Trascinando una linea di nastri, router, selezionatori (il filtro si perde) e gate sulla linea vengono sostituiti; prima la linea li segnava in rosso. Gli incroci restano.
- Una linea di nastri normali trascinata attraverso una linea a pacchi la taglia: la cella attraversata diventa un nastro normale.
- Lo stesso selezionatore piazzato sopra con un altro filtro non fa nulla (il filtro si cambia col clic).

## Problemi rinviati

All'ondata finale di correzioni di questo piano:

- Task 1: il test di simmetria non copre il pezzo di unione da entrambi i lati né l'arco interno della curva; le righe della variante C in `proposte_nastri_stretti.py` (tavola storica) sono quelle vecchie; il docstring di `logistica.py` sulla larghezza della banda.
- Task 2: in `SimHost` il ramo che tiene l'incrocio non controllava che il blocco piazzato fosse un nastro (`PlaceBelt(conveyor-stack, Crossing)` degli agenti sopra un incrocio non faceva nulla; lo stesso in `AgentGame`: corretto nella revisione finale, `7002397`); un `Replaced` malformato al caricamento fa sparire il cantiere senza dirlo; `Replaced: []` letto come cantiere normale; gli oggetti dell'incrocio limitati solo nel totale.
- Task 3: un `null` dentro `Generator.Fuels` di un salvataggio scritto a mano dà `NullReferenceException` invece di `InvalidDataException`; `IsReplaceableBuilding` non controlla che il minatore vecchio sappia scavare il suo giacimento; `sostituisce` stringa o elenco; il fantasma non deve suggerire un cambio di ricetta (lo stesso edificio la ignora); un rettangolo che tocca una sola cella segna tutti i blocchi vecchi di un cantiere; i contatori `ItemsCrafted` e `FuelConsumed` si perdono a cantiere finito.
- Task 5: un doppio clic su un selezionatore o un estrattore apre il filtro e il secondo clic lo richiude; il secondo clic di un doppio clic non deve chiuderlo (corretto nella revisione finale, `7002397`).

Rinviati oltre il piano:

- Task 4: la divisione di un anello con una coda non è stretta; un commento sull'ordine di `feeder!.Value`; nessun test esplicito di un inizio a monte di una T.
- Task 5: la scheda segue la cella cliccata, non tutto il percorso, e si chiude quando quella cella esce dallo schermo; le opzioni si ricalcolano solo quando cambiano i nastri del percorso o quelli sbloccati (un piano apparso su una cella non aggiorna conto e costo); `ReplacedBy` chiamato per ogni cella del fantasma a ogni frame, senza cache; gli agenti non hanno uno strumento per il doppio clic (solo un doppio clic vero in `apri_gioco`).
- `BeltPathPanel.cs.uid` è scritto a mano e i PNG rigenerati dei nastri non hanno `.import` nuovi qui (li fa Godot a casa).

## Per il PC di casa

- Importare il progetto (`--import`) per il `.uid` di `BeltPathPanel.cs` (`uid://bhhyy406og3o5`, scritto a mano: controllare che Godot lo accetti) e i 33 PNG dei nastri rigenerati. Poi `--build-solutions`, ripristino dei `.import` che cambiano solo per fine riga e commit di quello che Godot crea.
- `python tools/art/genera.py --controlla` byte per byte: in cloud vale solo `--pixel` (Pillow diverso).
- Playtest `ui`, `tutorial` e `agenti` (PLAYTEST OK, 0 ERROR). Le catture con i nastri cambiano (il nastro è largo un pixel in più): confrontarle con `compare_shots.py` e rifare i riferimenti.
- A mano:
  1. i nastri simmetrici in ogni tier (T1, T2, T3, rinforzato coi rivetti sui due lati, a pacchi): dritti, curve a destra e a sinistra, T e unioni, che combaciano;
  2. un nastro sopra un altro tier, un router o un selezionatore sopra un nastro e il contrario: costo della differenza, oggetti tenuti, il resto al CORE; l'annullamento col destro e il rettangolo del destro;
  3. una linea trascinata sopra incroci (restano) e sopra router, selezionatori e gate (sostituiti);
  4. il Minatore T2 sopra il T1, il trapano a impatto sopra un minatore, la fonderia avanzata sopra il forno, il generatore a combustione sopra il generatore, la batteria grande sopra più batterie (carica sommata nella barra);
  5. il fantasma verde col doppio contorno nelle tre varianti di **Colori**;
  6. il doppio clic su un nastro: percorso evidenziato, scheda con icona, nome e costo per ogni nastro, sostituzione di tutto il percorso con un clic, Esc e clic altrove che la chiudono; alla Scala UI al 150% e al 200%;
  7. un doppio clic su un selezionatore o un estrattore lascia aperto il filtro (corretto nella revisione finale);
  8. una linea di nastri trascinata sopra un incrocio: il fantasma mostra l'incrocio senza il doppio contorno verde (corretto nella revisione finale); il suggerimento al singolare «Sostituisce 1 cella» nella scheda del percorso.

## Verifiche dei task

Ultimo stato riportato dai task: build Release 0 errori e 0 avvisi (progetto Godot compreso); `TIndustry.Shared.Tests` 1538 superati e 2 saltati (Task 5); `TIndustry.AgentPlay.Tests` 29 superati e 10 saltati (le prove del gioco vero, senza Godot); `test_genera.py` 52 OK e `genera.py --controlla --pixel` pulito (Task 1); test del sito 71 OK e `node --test` 25 superati. Task 6: build 0 errori e 0 avvisi, `TIndustry.Shared.Tests` 1538 superati e 2 saltati, test del sito 71 OK e `node --test` 25 superati, `controlla_wiki.py` OK, mappa del progetto e barre rigenerate (avanzamento 73%, 64 passi su 88). Nessun playtest (manca Godot in cloud).

## Revisione finale

Esito: **pronto dopo le correzioni**. Un rilievo importante e cinque minori, tutti corretti in un'ondata sola (`7002397`, `fix: correzioni della revisione finale delle sostituzioni`):

- importante: il fantasma di una linea di nastri sopra un incrocio mostrava una sostituzione (verde col doppio contorno) anche se la linea tiene l'incrocio; ora disegna l'incrocio tenuto, senza contorno di sostituzione, come `SimHost` e la risposta `piazza` degli agenti;
- `SimHost` e `AgentGame`: solo un nastro normale (`LogisticsKind.Belt`) tiene l'incrocio che attraversa; un nastro a pacchi con `Crossing` lo sostituisce con la regola normale (test `AStackConveyorCrossingAJunctionReplacesIt`, con e senza costruzione istantanea);
- il secondo clic di un doppio clic su un selezionatore, un estrattore o lo schermo di borsa non richiude più il filtro;
- suggerimento al singolare «Sostituisce 1 cella del percorso con …» (`percorso.sostituisci.suggerimento.uno`, italiano e inglese);
- README degli agenti: un rettangolo del destro su una sostituzione rimette e segna i blocchi vecchi, logistici o di una famiglia di edifici, non solo «il nastro vecchio»;
- la scheda del percorso non ricostruisce più a ogni frame una stringa con LINQ: confronta con cicli semplici i nastri del percorso e quelli sbloccati e ricalcola le opzioni solo quando cambiano.

Documenti: STATO.md (il doppio clic sul selezionatore non è più «in corso») e la Wiki (Logistica: un doppio clic su un ramo laterale prende anche la linea principale a valle dell'unione).

Rinviati:

- Task 1: il test di simmetria non copre il pezzo di unione da entrambi i lati né l'arco interno della curva; la tavola storica `proposte_nastri_stretti.py` ha ancora le righe vecchie;
- Task 2: casi limite dei salvataggi malformati (un `Replaced` malformato fa sparire il cantiere senza dirlo, `Replaced: []` letto come cantiere normale);
- Task 3: `NullReferenceException` per un `null` in `Generator.Fuels` di un salvataggio scritto a mano; nessun controllo al caricamento che il minatore vecchio sappia scavare il suo giacimento; i contatori `ItemsCrafted` e `FuelConsumed` persi a cantiere finito; il fantasma dello stesso edificio con un'altra ricetta sembra valido ma non fa nulla;
- Task 4: la divisione di un anello con una coda; il commento sull'ordine di `feeder!.Value`;
- Task 5: `ReplacedBy` chiamato per ogni cella del fantasma senza cache; i margini di `Fit` della scheda;
- l'incrocio automatico fa pagare l'incrocio intero, mentre un incrocio piazzato a mano sopra un nastro è una sostituzione (si pagherà la differenza): da unificare più avanti;
- `BeltPath`: la camminata in avanti entra in una linea a cui il percorso si unisce di lato (come da specifica; detto nella Wiki). Cambiato con la revisione della PR, sotto.

Verifiche dopo le correzioni: build Release 0 errori e 0 avvisi (progetto Godot compreso); `TIndustry.Shared.Tests` 1540 superati e 2 saltati; `TIndustry.AgentPlay.Tests` 29 superati e 10 saltati; test del sito 71 OK; `node --test` 25 superati; `controlla_wiki.py` OK; mappa del progetto e barre rigenerate (avanzamento 73%, 64 passi su 88, invariato).

## Revisione della PR

Esito della revisione della PR #299 (2026-11-28), tre rilievi, tutti corretti:

- importante: lo stesso edificio piazzato sopra se stesso con un'altra ricetta (un forno su `smelt-iron`, poi un forno con `smelt-lead`) non faceva nulla e non rifiutava; ora `SimHost.OverLogistics` lo manda al rifiuto «occupato» di prima (test `TheSameSmelterWithAnotherRecipeIsOccupied`, con e senza costruzione istantanea); con la stessa ricetta resta «niente da fare»;
- `BeltPath`: in avanti il percorso si ferma dove entra di lato in una cella in cui porta anche un altro nastro, così un doppio clic su un ramo non prende la linea principale (test aggiornato e `A_lone_belt_turning_into_a_line_from_the_side_goes_on_along_it`); specifica, Wiki (Logistica) e README del gioco aggiornati;
- un commento doppio in `World.Panels.cs`.
