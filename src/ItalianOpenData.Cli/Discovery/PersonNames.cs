using System.Collections.Frozen;

namespace ItalianOpenData.Discovery;

/// <summary>
/// Whether a title, or the name of a file, is somebody's name: "ROSSI MARIO_003.pdf", "Rossi Mario - dotazione organica", "Osservazione
/// Rossi Mario". Once the words of offices are set aside, two or three words are left, and the first or the last is a first name.
/// It says yes in doubt, but not for places and bodies named after someone ("Scuola Giovanni Pascoli", "Via Mario Rossi", "Fano Adriano").
/// Tried on the 835,000 titles and file names of the index on 31 December 2026: about 750 were like that, in 174 municipalities.
/// </summary>
internal static class PersonNames
{
    /// <summary>A longer title says what the document is about.</summary>
    private const int Longest = 70;

    /// <summary>First names, without those that are above all words or places ("primo", "rosa", "marina", "romano", "Emilia").</summary>
    private static readonly FrozenSet<string> First = Words("""
        achille ada adelaide adele adelina adolfo adriana adriano agata agnese agostino albert alberta alberto albina alda aldo alessandra alessandro
        alessia alessio alfio alfonsina alfonso alfredo alice alida alina amalia ambra amedeo amelia amerigo anastasia andrea angela angelica angelina
        angelo angiolina anita anna annalisa annamaria annarita annunziata anselmo antonella antonello antonia antonietta antonino antonio arianna
        armando arnaldo arturo assunta attilio augusta augusto aurelia aurelio barbara bartolomeo battista beatrice benedetta benedetto beniamino
        benito bernardino bernardo berta biagio bianca brigida bruna brunella bruno calogero camilla camillo carla carlo carlotta carmela carmelo
        carmen carmine carolina caterina catia cecilia celestino cesare chiara cinzia clara claudia claudio clelia clemente concetta corinna corrado
        cosimo cristian cristiana cristiano cristina damiano daniel daniela daniele danilo dario davide debora deborah denis denise desiree diego dina
        dino domenica domenico donata donatella donato doriana edoardo elda elena eleonora elia eliana elio elisa elisabetta elsa elvira emanuela
        emanuele emiliano emilio emma enrica enrico enza enzo ercole erica erika ermanno ermes ernesta ernesto ester ettore eugenia eugenio eva
        evelina ezio fabia fabiana fabiano fabio fabiola fabrizia fabrizio fausta fausto federica federico felice ferdinando fernanda fernando filippa
        filippo filomena flavia flavio floriana francesca francesco franco fulvia fulvio gabriele gabriella gaetana gaetano gaspare gennaro gerardo
        germana germano giacinto giacoma giacomo giada giampaolo giampiero giancarlo gianfranco gianluca gianluigi gianmarco gianna gianni gianpaolo
        gianpiero gilberto gina gino gioacchino gioele giordano giorgia giorgio giosue giovanna giovanni girolamo gisella giulia giuliana giuliano
        giulio giuseppa giuseppe giuseppina giustino graziana graziano graziella gregorio guglielmo guido ida ignazio igor ilaria ilario ileana imma
        immacolata ines iolanda irene iris isabella isidoro ivan ivana ivano ivo jacopo jessica katia lara laura lea leandro leonardo leonello
        leopoldo lidia liliana lina lino lisa livia livio lodovico loredana lorella lorena lorenza lorenzo loretta loris luca lucia luciana luciano
        lucio lucrezia ludovica ludovico luigi luigia luigina luisa maddalena manuel manuela mara marcella marcello marco maria mariangela mariano
        mariella marika marilena mario marisa marta martina martino marzia marzio massimiliano massimo matilde matteo mattia maura maurizia maurizio
        mauro melissa micaela michela michelangelo michele milena mirco mirella mirko monia monica morena moreno nadia natalia natalino nello nicola
        nicolas nicole nicoletta nicolo nicolò nino noemi norma nunzia nunzio olga olimpia omar oreste orietta orlando ornella oscar osvaldo ottavio
        palmira pamela paola paolo pasquale pasqualina patrizia patrizio piera pierangelo piergiorgio pierluigi piero pierpaolo pietro pina priscilla
        raffaele raffaella ramona raul rebecca remo renata renato renzo riccardo rina rita roberta roberto rocco rodolfo romeo romina romolo rosalba
        rosalia rosanna rosaria rosario rosetta rossana rossella ruggero sabrina salvatore salvatrice samantha samuel samuele sandra sandro sara
        saverio savino sebastiano serafina serafino serena sergio severino silvana silvano silvia silvio simona simone sofia sonia stefania stefano
        susanna tamara tania tatiana teodoro teresa teresina tina tiziana tiziano tommaso tonino tullio ubaldo ugo umberto valentina valentino valeria
        valerio vanessa vera veronica vilma vincenza vincenzo virginia virginio vito vittorio viviana walter wanda yuri
        """);

    /// <summary>Words of offices, which say nothing about who is named next to them.</summary>
    private static readonly FrozenSet<string> Office = Words("""
        accessi accesso accettazione accordi accordo acqua acu acustica acustico adottata adottato adoz adozione affitto agente agg aggiornamento
        aggiornato agibilita agibilità ago agosto agronomo aia all allegati allegato alto ambulatorio amm amministrativi amministrativo
        amministrazione ampliamento anac anagrafica analisi anno annuale antenna anticorruzione approvata approvato approvazione apr aprile arch aree
        arr art articolo ass assenza assenze assessora assessore assessori asseverata attestato attestazione atti atto attuale attuativa attuativo
        attuazione aua aut autentica autorizzaz autorizzazione avv avvisi avviso bando basso beni bilancio bis bonifico bozza buoni cambio candidati
        candidato cap capitolato carico carta cartografia catastale catasto categoria cause cc ccd ccp cedolino cer certificato certificazione
        cessazione cig cila civico collaudo com commerciali commissione committente comparti compatibilita compatibilità compensi compenso completa
        completo componente componenti compressed computo comunale comunali comunicazione comunicazioni concessione concessioni condono cons
        consigliera consigliere consiglieri consiglio consuntivo contabile conti conto contrasto contratti contratto contributi contributo
        controdeduzione controdeduzioni convalida convenzione convocazione copia corruzione costi costo costruzione crediti creditrici csa cse ctr cup
        curriculum cv dati dato datore dcc debiti debito decreto def definitiva definitivo delibera deliberazione demaniale demografici demolizione
        depuratore depurazione destinazione det determina determinato determinazione dfb dgc dgr dia dic dicembre dich dichiaraz dichiarazione
        dichiarazioni dimissioni dipendente dipendenti distretto ditta doc documentale documentali documentazione documenti documento domanda dot
        dotazione dotazioni dott dottssa dup economo edilizia edilizie edilizio elaborati elaborato elenco elettorale elezioni emendamenti emergenza
        estratto europee fabbricati fabbricato fascicolo fase fatto fattura fatture feb febbraio ferie file finale finanziaria finanziario firma
        firmata firmato firme fogna fognario fognatura fondo fornitura forniture foto fotografica fotografico fuori gara gc gen generale generalizzato
        gennaio geol geologica geologico geologo geom gestione gettoni giornaliero giu giugno giunta governo grafici grafico griglia html idraulica
        idraulico idrica idriche idrogeologica idrogeologico ii iii image img immediata immobile immobili impianti impianto importi importo imprese
        incarichi incarico incompat inconf indeterminato indicatore indicatori informativa infra ing insediativo insussistenza integrazione
        integrazioni interpretazione interrato interv interventi intervento invarianza inventario inviata invio istanza istruttoria itp iv lavori
        lavoro legenda lettera limite linea linee link lista llpp locale locazione lott lotti lotto lug luglio luoghi mag maggio mail malattia mandati
        mappa mappatura mappe mar marcato marzo medi medico medio membro mensile mese missioni mitigazione mod modello modificata modificate
        modificati modificato modulistica modulo monitoraggio nera norme nota nov novembre nr nta num numero nuova nuovi nuovo obiettivi obiettivo obj
        offerta oiv ok opera opere orario ordinanza org organica organizzazione originale ortofoto osserv osservazione osservazioni ott ottobre p7m
        paesaggistica paesaggistico pagam pagamenti pagamento pagina parcheggi parcheggio parere pareri parte partecipate partecipazione
        partecipazioni particolari pass passo pasto patrimoniale patrimonio pcca pdc pdf pdfa pdl pdo pdr pec peep peg performance periodica perizia
        perizie permesso personale personali pgt pgtis pguap piani pianificazione piano pianta piao planimetria politiche polizia post posteggio
        potabile prelim preliminare pres presenza presenze presidente preventivo previsione prezzi prg prima primo privacy privati privato
        procedimenti procedimento procura profili profilo progetti progetto programmatico proposta proposte proprieta proprietario proprietà proroga
        prospetti prospetto prot protocollo provvedimenti provvedimento prse prsp prtn ptpc ptpct pubblica pubblico puc pug pup quadrimestre quadro
        quarto quota rag rapporto razionalizzazione recepimento recinzione reciproci redditi reddito reddituale referente registro registroaccessi
        regolam regolamenti regolamento rel relativa relativo relazione render rendicontazione rendiconto rep report residuo responsabile responsabili
        rete retribuzione rev revisore revoca ric ricevuta richiedente richiesta richieste riconoscimento riepilogativa riepilogativo riepilogo
        riesame rif riferimento rilascio rilevazione rilievo rimborsi rimborso rinnovo rischi rischio ristrutturazione rpct rsu rurale sal sanatoria
        scan scansione scarichi scarico scheda schede schema schemi scia seconda secondo segr segretario sem semestre semplice sensi ser serbatoio
        servizi servizio set settembre settimanale settore sezione sezioni shape sicod sig signed sigra sindacale sindaco sintesi sito situazione sn
        soccorso societa soggetti sovr sovrapposto spesa spese sportello stalli stampa stamped stato statuto stima stock stralcio straordinario tab
        tabella tabelle tav tavola tavole tavolo tecn tecnica tecniche tecnico tempestivita tempestività tempi tempo ter terreni terreno territori
        territorio terzo testo tetto tipo tipologia transazione transitoria trasformazione trasparente trasparenza tributi triennale trim trimestre
        trimetre turistica turistico turni turno ubicazione ufficiale ufficio urbana urbanistica urbanistico uso utenza valore valutazione var
        variante varianti variata vas vecchio vendita verb verbale vi via viabilita viabilità vice vicesindaco vincoli vincolo visura volontari volume
        web zonizzazione
        """);

    private static readonly FrozenSet<string> Small = Words("""
        ai al alla alle con da dal dalla de degli dei del della delle dello di ed gli il in la le lo per su sul sulla tra un una
        """);

    /// <summary>Places and bodies: the name with them is theirs.</summary>
    private static readonly FrozenSet<string> Places = Words("""
        abbazia agr agricola agriturismo albergo ambito area asd asilo associazione az azienda bagni bar basilica biblioteca borgo campo cappella casa
        cascina casetta castel castello centro chiesa cimitero cinema comparto comune condominio consorzio contrada coop cooperativa corso ditta domus
        duomo est farmacia festa fiera fiume fondazione fontanile forte fosso frazione galleria giardini giardino gruppo hotel ic impresa isola
        istituto lago largo liceo lido loc localita località loco lottizzazione maso masseria memorial molino monte mulino museo nido nord onlus
        ospedale ovest palazzetto palazzina palazzo palestra parco parrocchia piazza piazzale pieve piscina pizzeria plesso podere poggio ponte porta
        porto premio pro provincia quartiere regione rio rione ristorante rocca sagra saint san sant santa santo santuario sas scuola scuole sentiero
        snc soc sociale societa società spa spiaggia srl srls ss ssd stadio strada strade studio sud teatro tenuta terme torre torrente trofeo unione
        val valle via viale vicolo villa villanova villar zona
        """);

    /// <summary>The municipalities whose name looks like a person's.</summary>
    private static readonly string[][] Municipalities = """
        alice bel colle,
        anticoli corrado,
        caprese michelangelo,
        colle umberto,
        fano adriano,
        giuliano teatino,
        mariano comense,
        martina franca,
        santi cosma e damiano,
        silvano d'orba,
        silvano pietra,
        vito d'asio,
        vittorio veneto,
        mariano del friuli,
        giuliano di roma,
        """.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(m => m.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Where(m => m.Length > 0).ToArray();

    private static readonly string[] Elided = ["sant'", "dell'", "all'", "nell'", "sull'", "l'"];

    private static readonly string[] Extensions = [".pdf", ".p7m", ".doc", ".docx", ".xls", ".xlsx", ".odt", ".ods", ".csv", ".rtf", ".txt", ".zip", ".jpg", ".jpeg", ".png", ".tif", ".tiff", ".xml", ".htm", ".html", ".dwf", ".dwg"];

    public static bool Is(string title)
    {
        var text = title.AsSpan().Trim();
        if (text.Length > Longest)
        {
            return false;
        }

        while (Extension(text) is > 0 and var length)
        {
            text = text[..^length];
        }

        // This is asked of every title at each step of an update: nothing is copied.
        var (first, office, small, places) = (First.GetAlternateLookup<ReadOnlySpan<char>>(), Office.GetAlternateLookup<ReadOnlySpan<char>>(), Small.GetAlternateLookup<ReadOnlySpan<char>>(), Places.GetAlternateLookup<ReadOnlySpan<char>>());
        var (left, startsWithName, endsWithName) = (0, false, false);
        for (var start = 0; start < text.Length;)
        {
            if (!IsOfWord(text[start]))
            {
                start++;
                continue;
            }

            var end = start + 1;
            while (end < text.Length && IsOfWord(text[end]) && !(char.IsLower(text[end - 1]) && char.IsUpper(text[end])))
            {
                end++;
            }

            var word = text[start..end];
            start = end;
            if (places.Contains(word) || IsElided(word))
            {
                return false;
            }

            if (word.Length == 1 || office.Contains(word) || small.Contains(word))
            {
                continue;
            }

            if (word.Length == 2 || ++left > 3)
            {
                return false;
            }

            endsWithName = first.Contains(word);
            startsWithName |= left == 1 && endsWithName;
        }

        return left >= 2 && (startsWithName || endsWithName) && !IsMunicipality(text);
    }

    private static bool IsOfWord(char c) => char.IsLetter(c) || c is '\'' or '’';

    private static int Extension(ReadOnlySpan<char> text)
    {
        foreach (var extension in Extensions)
        {
            if (text.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                return extension.Length;
            }
        }

        return 0;
    }

    private static bool IsElided(ReadOnlySpan<char> word)
    {
        foreach (var start in Elided)
        {
            if (word.Length > start.Length && word[start.Length - 1] is '\'' or '’' && word.StartsWith(start.AsSpan(0, start.Length - 1), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsMunicipality(ReadOnlySpan<char> text)
    {
        var words = text.ToString().Split([' ', '_', '-', '.'], StringSplitOptions.RemoveEmptyEntries);
        return Municipalities.Any(m => Enumerable.Range(0, Math.Max(0, words.Length - m.Length + 1)).Any(i => m.AsSpan().SequenceEqual(words.AsSpan(i, m.Length), StringComparer.OrdinalIgnoreCase)));
    }

    private static FrozenSet<string> Words(string list) => list.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToFrozenSet(StringComparer.OrdinalIgnoreCase);
}
