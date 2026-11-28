# Questionario della versione di prova

Domande per gli amici che provano la v0.5.0-anteprima. Il modulo si crea da solo con lo script [`tools/questionario/crea_modulo.gs`](../tools/questionario/crea_modulo.gs): nuovo progetto su [script.google.com](https://script.google.com), si incolla lo script, si esegue `creaModulo` e si danno i permessi; il registro di esecuzione stampa il link per gli amici e quello per modificarlo. In alternativa si copiano a mano le domande qui sotto su [Google Moduli](https://forms.google.com), col tipo indicato fra parentesi. Se si cambia una domanda, si cambiano tutti e due. Il link del modulo va in `QuestionnaireUrl` (`godot/scripts/ui/panels/HomePanel.cs`): il pulsante **Questionario** della Home lo apre nel browser.

Impostazioni del modulo: niente raccolta delle email, nessun accesso obbligatorio, una risposta per persona non obbligatoria (si può tornare a compilarlo dopo un'altra partita).

**Titolo:** tIndustry, versione di prova

**Descrizione:** Grazie per aver provato tIndustry! Bastano 5 minuti. Le domande con l'asterisco sono obbligatorie, le altre puoi saltarle.

## 1 · Chi sei come giocatore

1. **Quanto giochi ai gestionali o ai giochi di fabbriche (Mindustry, Factorio, Satisfactory, Shapez…)?** * (scelta multipla)
   - Mai o quasi mai
   - Ogni tanto
   - Spesso
   - Sono il mio genere preferito
2. **Su che sistema hai giocato?** * (scelta multipla)
   - Windows
   - Linux
   - Altro
3. **Quanto hai giocato in tutto?** * (scelta multipla)
   - Meno di 15 minuti
   - 15–60 minuti
   - 1–3 ore
   - Più di 3 ore

## 2 · Primi passi

4. **Avvio e installazione: è andato tutto liscio?** * (scelta multipla)
   - Sì, l'ho estratto e avviato subito
   - Ci ho messo un po', ma ci sono riuscito
   - No, ho avuto problemi (raccontali nella domanda 14)
5. **Quanto è stato chiaro il tutorial (o il primo livello della campagna)?** * (scala lineare 1–5: 1 = non ci ho capito niente, 5 = chiarissimo)
6. **C'è stato un momento in cui non sapevi cosa fare?** (paragrafo)

## 3 · Il gioco

7. **Quanto ti sei divertito?** * (scala lineare 1–5: 1 = per niente, 5 = tantissimo)
8. **Come ti sono sembrati questi aspetti?** (griglia a scelta multipla; righe: Costruire col drone · Nastri e logistica · Energia e rete di corrente · Mercato e vendite (borsa, jackpot) · Ricerca e potenziamenti · Campagna e obiettivi · Grafica · Velocità del gioco; colonne: Ottimo · Buono · Così così · Da rifare · Non l'ho provato)
9. **Cosa ti è piaciuto di più?** (paragrafo)
10. **Cosa ti ha dato più fastidio o ti è sembrato più confuso?** (paragrafo)
11. **Il mercato che si muove come una borsa: ti è sembrato interessante o una distrazione?** (scelta multipla)
    - Interessante, è la parte che lo rende diverso
    - Carino, ma non ci ho fatto molto caso
    - Una distrazione dalla fabbrica
    - Non ci sono arrivato

## 4 · Problemi e idee

12. **Hai trovato bug, blocchi o crash?** * (scelta multipla)
    - No
    - Sì, piccoli
    - Sì, gravi (il gioco si è chiuso o non potevo andare avanti)
13. **Se sì: cosa stavi facendo e cosa è successo?** (paragrafo) — *Se il gioco si è chiuso, il log è in `%APPDATA%\Godot\app_userdata\tIndustry\logs` su Windows o in `~/.local/share/godot/app_userdata/tIndustry/logs` su Linux: puoi incollarne le ultime righe.*
14. **Problemi con avvio, prestazioni o schermo (lentezza, scatti, testi tagliati)?** (paragrafo)
15. **Rigiocheresti a una versione successiva?** * (scelta multipla)
    - Sì, sicuramente
    - Forse
    - No
16. **Un'idea, un blocco o una funzione che aggiungeresti?** (paragrafo)
17. **Altro da dire?** (paragrafo)
