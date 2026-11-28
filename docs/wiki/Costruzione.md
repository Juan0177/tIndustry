# Costruzione

Come nascono e spariscono i blocchi, come in Mindustry: piani, drone, cantieri, costi presi man mano e rimborsi allo smontaggio.

![Rettangolo di smontaggio col tasto destro](https://raw.githubusercontent.com/Juan0177/tIndustry/pr-media/pr-nastri-9/ui-smontaggio-rettangolo.png)

## Piani

Piazzare un blocco non lo crea subito: diventa un **piano**, una sagoma semitrasparente col contorno giallo. I piani si mettono in coda e le risorse **non** servono per pianificare: servono dopo, mentre il drone costruisce. Un piano viene rifiutato solo se il blocco non è sbloccato o la cella non è libera o non è costruibile.

| Terreno | Si costruisce? |
|---|---|
| Suolo normale | Sì |
| Acqua bassa (vicino alle rive) | Sì |
| Acqua profonda (blu scuro) | No ("Acqua profonda"); il ponte la scavalca |
| Parete | No ("C'è una parete") |
| CORE | No ("Non puoi costruire sul CORE"); solo i blocchi di potenziamento si piazzano sopra il CORE |

L'anteprima rifiutata è rossa con una X e in basso compare il motivo.

## Il drone

Il drone lo guidi tu con `WASD` e non si muove mai da solo, nemmeno verso i cantieri. Dipende dal livello del CORE (vedi [Economia e Ricerca](Economia-e-Ricerca)): l'**alpha** dello shard vola a 22,5 celle al secondo e costruisce a velocità 0,5, il **beta** del foundation a 24,75 e 0,75, il **gamma** del nucleus a 26,6 e 1,0. Il raggio di costruzione è 27,5 celle per tutti, misurato dal centro del drone al cantiere: non deve stare sopra il piano, gli basta essere abbastanza vicino. I potenziamenti del drone in Ricerca (costruzione, stiva, raggio, scavo e il Drone potenziato) alzano questi numeri per tutti e tre: fino a +50% di velocità di costruzione e +10 celle di raggio (vedi [I potenziamenti](Economia-e-Ricerca#i-potenziamenti)).

**Si costruisce e si smonta solo nel raggio.** A ogni istante il drone lavora sul primo piano della coda *che è nel suo raggio*. I piani fuori raggio restano in coda, si vedono semitrasparenti con un contorno che dice «fuori raggio», e partono da soli appena ti avvicini. Si possono sempre cancellare con il clic destro. Se ti allontani da un cantiere già aperto, il cantiere resta com'è (con quanto ha già speso) e il suo piano resta in coda; riparte quando torni. Mentre il drone costruisce, il suo scavo a mano si ferma e poi riprende.

Quando il drone apre un **cantiere**, lo sprite si disegna dal basso mentre il raggio parte dal drone.

Se quando il piano entra nel raggio non si può più costruire (cella occupata, blocco non più sbloccato) lo scarta e un avviso dice il motivo.

## Costi presi man mano

Il costo esce dal magazzino del CORE un pezzo alla volta, mentre il cantiere avanza. Anche il **potenziamento del CORE** è un cantiere: si piazza solo sopra il CORE, con le celle nuove libere (vedi [Economia e Ricerca](Economia-e-Ricerca#i-tre-livelli)), e il vecchio CORE lavora finché non finisce. Se manca un materiale il cantiere si **ferma** esattamente lì e, passando col mouse, dice cosa manca ("Mancano: 3 Ferro grezzo"). Riparte da solo quando il materiale arriva.

Se un cantiere resta fermo per un secondo e c'è un altro piano nel raggio, il drone lo lascia com'è (con quanto ha già speso) e passa avanti: il piano va in fondo alla coda e il cantiere riprende quando ritocca a lui.

## Coda nell'HUD

In alto a sinistra, sotto le risorse del CORE, un riquadro mostra il blocco in lavorazione con la sua barra (rossa se si smonta, ambra con "Manca: …" se è fermo per le risorse) e "+N" piani in attesa. Un clic porta la visuale sul cantiere. Sparisce quando la coda è vuota.

## Tempi di costruzione

Come in Mindustry il tempo dipende dal costo: *(20 + somma di quantità × peso del materiale) ÷ 0,5* passi di simulazione, che sono 60 al secondo. Pesi: Ferro grezzo 0,5, Rame grezzo 0,5, Filo di rame 0,5, Lastra di ferro 0,7, Piombo grezzo 0,7, Silicio 0,8, Titanio grezzo 1, Grafite 1; ogni altro oggetto (Lastra di piombo, Lastra di titanio, Plastica…) pesa 1. I tempi qui sotto sono quelli del drone alpha senza potenziamenti.

| Blocco | Tempo con il drone |
|---|---|
| Nastro T1 | 0,68 s |
| Nastro T2 | 0,74 s |
| Nastro T3 | 0,76 s |
| Nastro rinforzato | 0,81 s |
| Nastro a pacchi | 0,76 s |
| Incrocio, Router | 0,72 s |
| Selezionatore | 0,75 s |
| Selezionatore invertito | 0,75 s |
| Overflow gate, Underflow gate | 0,83 s |
| Nastro ponte (due estremi) | 1,15 s |
| Ponte lungo (due estremi) | 1,57 s |
| Minatore T1 | 0,73 s |
| Minatore T2 | 0,97 s |
| Trapano a impatto | 3,20 s |
| Forno | 0,77 s |
| Assemblatore | 0,89 s |
| Fonderia avanzata | 2,03 s |
| Pressa grande | 1,47 s |
| Separatore | 1,63 s |
| Plastificatore | 2,27 s |
| Estrattore | 0,71 s |
| Generatore | 0,85 s |
| Generatore a combustione | 1,57 s |
| Pannello solare | 0,87 s |
| Pannello solare grande | 2,67 s |
| Batteria | 1,07 s |
| Batteria grande | 2,93 s |
| Nodo T1 | 0,70 s |
| Nodo T2 | 0,87 s |
| Lampada | 0,73 s |
| Contenitore | 2,27 s |
| Deposito | 3,60 s |
| Schermo di borsa | 2,82 s |

Il tempo non comprende il volo: lo fai tu portando il drone nel raggio. Lo smontaggio va alla stessa velocità.

## Smontare

Col **tasto destro** (vedi [Comandi](Comandi)):

| Su cosa | Effetto |
|---|---|
| Un piano non ancora iniziato | Lo cancella |
| Un cantiere in costruzione | Lo annulla: il drone lo smonta e restituisce man mano **tutto** quello già speso |
| Un blocco o un nastro | Lo segna in rosso: il drone lo smonta e rimborsa man mano; gli oggetti dentro vanno persi |
| Un blocco già segnato | Toglie il segno (solo con un clic singolo) |

Il rettangolo del destro segna tutti i blocchi che tocca, cancella i piani e annulla i cantieri, una volta per blocco, ma non toglie mai un segno. Sopra un cantiere di sostituzione (sotto), in attesa o già iniziato, lo annulla, rimette i blocchi vecchi e li segna da smontare: il rettangolo vuole togliere, non tornare indietro.

## Rimborsi

| Partita | Rimborso allo smontaggio |
|---|---|
| Partita libera | 100% |
| Campagna, livelli 1–3 | 100% |
| Campagna, livelli 4–10 | 50% |
| Cantiere annullato (sempre) | 100% di quanto speso |

Il rimborso si calcola per ogni materiale e si arrotonda per eccesso: al 50% un Nastro T1, che costa 1 Ferro grezzo, restituisce 1 Ferro grezzo.

## Sostituire piazzando sopra

Come in Mindustry non serve smontare per potenziare: si piazza il blocco nuovo **sopra** quello vecchio. Il fantasma che sostituisce è **verde con un doppio contorno** (rosso con la X se rifiutato).

| Cosa piazzi | Sopra cosa | Quando vale |
|---|---|---|
| Un blocco logistico 1×1: nastri di ogni tier (anche rinforzato e a pacchi), incrocio, router, selezionatori, overflow e underflow gate | Un altro blocco logistico 1×1 di **tipo diverso** | Sempre; il ponte e il ponte lungo non sostituiscono e non si sostituiscono (vedi [Logistica](Logistica#sostituire-un-blocco-logistico)) |
| Un minatore: Minatore T1, Minatore T2, trapano a impatto | Minatori | Gli edifici tolti stanno **tutti dentro** l'impronta nuova e le altre celle sono libere |
| Un forno: forno, fonderia avanzata | Forni | Come sopra |
| Un generatore: generatore, generatore a combustione | Generatori | Come sopra |
| Una batteria: batteria, batteria grande | Batterie | Come sopra |

Per esempio il Minatore T2 sopra il T1 nella stessa impronta, il trapano a impatto 3×3 sopra un minatore 2×2 che ci sta dentro, la batteria grande sopra fino a nove batterie. Un edificio che sporge dall'impronta, una famiglia diversa (una lampada dentro l'impronta di una batteria grande, per esempio) o una cella occupata da altro rifiutano il piazzamento. Il nuovo blocco deve anche poter lavorare lì: il Minatore T1 sopra un T2 su un giacimento di titanio è rifiutato.

- **Il drone apre un cantiere di sostituzione**, senza smontare prima; i blocchi vecchi lavorano finché il cantiere non parte. Con la costruzione istantanea (test e dev) la sostituzione è immediata.
- **Si paga la differenza.** Per ogni materiale il costo nuovo meno quanto i blocchi tolti erano già costati (sommato su tutti); se i blocchi vecchi costavano di più, l'eccesso torna al CORE con la quota di rimborso della partita.
- **Gli oggetti restano dove possono.** Il blocco nuovo tiene quello che accetta: un nastro fino alla sua capacità, un router un oggetto, un incrocio nella coda della loro direzione, la prima cella di un nastro a pacchi li impacchetta; un forno prende gli ingressi, i pezzi finiti che sa fare e il carbone, un generatore il combustibile che brucia, una batteria la **carica sommata** delle batterie tolte fino alla sua capacità. Il resto va al CORE; nessun pezzo si perde (un pacco che non ci sta va al CORE intero). La lavorazione o la combustione in corso ricominciano.
- **I laser dei nodi** verso gli edifici tolti si perdono.
- **Lo stesso blocco sopra se stesso non fa nulla**, anche con un'altra ricetta o un altro filtro. Un nastro dello stesso tipo girato lo gira subito e gratis.
- **Annullare il cantiere** (destro) rimette tutti i blocchi tolti com'erano, gratis, con oggetti, filtro, turni, buffer, combustibile e carica; i laser dei nodi verso di loro no, vanno rifatti.
- Il salvataggio a metà di un cantiere di sostituzione lo riprende com'era (salvataggi v23).

## Casi particolari

- **Nastro accanto al CORE**: l'ultimo nastro di una linea (o di un clic) accanto al CORE è pianificato già rivolto verso il CORE.
- **Nastro sopra nastro**: girarlo è gratis e immediato; cambiare tier è una sostituzione (sopra). Un **doppio clic** su un nastro cambia tutto il suo percorso in un colpo (vedi [Logistica](Logistica#doppio-clic-su-un-nastro)).
- **Trascinare una linea di nastri** sostituisce router, selezionatori e gate che attraversa, ma lascia gli incroci (vedi [Logistica](Logistica#sostituire-un-blocco-logistico)).
- **Incrocio automatico**: il drone smonta il nastro e poi costruisce l'incrocio.

## Vedi anche

- [Comandi](Comandi)
- [Logistica](Logistica)
- [Economia e Ricerca](Economia-e-Ricerca)

<!-- navigazione: generata da tools/dev/wiki_navigazione.py -->

---

[← Pagina precedente: Energia](Energia) · [Torna alla Home](Home) · [Pagina successiva: Economia e Ricerca →](Economia-e-Ricerca)

<!-- /navigazione -->
