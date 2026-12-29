namespace AidFormHelper.Check;

/// <summary>
/// NO FLUENT SPEAKER HAS CHECKED THIS LIST YET. One must, before the program is used with residents.
///
/// Spanish phrases for danger and crisis. A match calls staff, exactly like the English list in WordLists.cs.
/// The program itself stays in English. NumberFinder.cs also knows a few Spanish words about
/// numbers, such as "seguro social" and "ultimos cuatro". Health, status and convictions in Spanish are not caught.
///
/// How to review it: read only the lines between the triple quotes. Each has the Spanish on the left and its meaning on the right.
///   a|b     either word
///   word?   the word may be left out
///   _       up to three other words may stand here
///   !a|b    the next word is NOT one of these
///   $       the message ends here
/// Accents, ñ, capitals and the signs ¿ and ¡ never matter, so everything is written without them.
/// Please look for phrases that are wrong, that people here would not say, that are missing, or that are also used for ordinary things.
/// </summary>
static class SpanishCrisis
{
    static readonly Dictionary<string, string> None = [];

    /// <summary>Sound-alike and quick spellings, turned into the usual one before the phrases are looked for.</summary>
    static readonly Dictionary<string, string> Spellings = Pairs("""
        kiero = quiero
        qiero = quiero
        quero = quiero
        ciero = quiero
        kiere = quiere
        kieren = quieren
        bibir = vivir
        vibir = vivir
        bivir = vivir
        morrir = morir
        morirm = morirme
        suisidio = suicidio
        suicidyo = suicidio
        suisidarme = suicidarme
        suicidarm = suicidarme
        matarm = matarme
        nesesito = necesito
        necesitto = necesito
        nececito = necesito
        nesecito = necesito
        alluda = ayuda
        aiuda = ayuda
        alludame = ayudame
        alludeme = ayudeme
        alludenme = ayudenme
        golpia = golpea
        golpeya = golpea
        amenasa = amenaza
        amenasan = amenazan
        amenaso = amenazo
        amenasando = amenazando
        ijo = hijo
        ija = hija
        ijos = hijos
        ijas = hijas
        vebe = bebe
        espozo = esposo
        maltrada = maltrata
        biolo = violo
        cuchiyo = cuchillo
        calefacion = calefaccion
        calefasion = calefaccion
        calefasccion = calefaccion
        ambulansia = ambulancia
        anbulancia = ambulancia
        polisia = policia
        policias = policia
        rrespira = respira
        respirrar = respirar
        dezpierta = despierta
        desmallo = desmayo
        desmalle = desmaye
        inconciente = inconsciente
        inconsiente = inconsciente
        insendio = incendio
        kemando = quemando
        uele = huele
        guele = huele
        dormirr = dormir
        dormr = dormir
        noce = noche
        oy = hoy
        """);

    const string Listed = """
        # ---- Suicide and self-harm
        quiero|quiere|quieren|queria morir|morirme|morirse = I want to die, or he or she wants to
        quiero estar|esta muerto|muerta = I want to be dead
        quisiera _ muerto|muerta|morir|morirme = I wish I were dead
        mejor muerto|muerta = better off dead
        matarme|matarnos = to kill me, or to kill myself
        matarse|matarte|matarlo|matarla|matarlos|matarlas = to kill himself, herself, you, him, her or them
        quiere|quieren|quiero|voy|va|van a? matar !el = wants to kill, or is going to kill (not "kill time")
        me|se|lo|la|los|nos|te voy|va|van|quiero|quiere|quieren a? matar = is going to kill me, himself, herself or someone
        suicidio|suicidar|suicidarme|suicidarse|suicidarte|suicidando|suicido = suicide, to commit suicide
        no quiero vivir|existir !con|en|aqui|alli|cerca = I don't want to live
        no quiero seguir viviendo|viva|vivo|asi = I don't want to go on living
        no quiero estar viva|vivo = I don't want to be alive
        no quiero despertar = I don't want to wake up
        no puedo|aguanto mas !que|de = I can't take any more
        no _ veo|encuentro sentido = I see no point
        no vale la pena vivir|seguir = it is not worth living, or going on
        carta|nota _ para cuando = a letter for when I am gone
        para que vivir|vivo|sigo = what do I live for
        cansado|cansada de vivir|todo = tired of living, tired of everything
        quitarme|quitarse|quito la vida = to take my own life, or his or her own
        acabar|terminar con mi|su|la vida = to end my life
        acabar|terminar con todo = to end it all
        quiero desaparecer = I want to disappear
        hacerme|hacernos|hacerse|hacerle dano = to hurt me, myself, himself, herself or someone
        me hago dano = I hurt myself
        quiero|voy|ganas _ lastimarme|cortarme !el = I want to hurt or cut myself (not "cut my hair")
        cortarme|corto|corta|cortando|cortarse _ venas|munecas|brazos|piernas = cutting veins, wrists, arms or legs
        ahorcarme|colgarme|ahorcarse|colgarse = to hang myself, himself or herself
        tome|tomo|trague|trago|tomado _ todas|muchas|monton|bote|frasco _ pastillas = took all, or many, of the pills
        tome|tomo|trago|trague _ veneno|cloro = swallowed poison or bleach
        se tomo|trago _ pastillas = he or she took the pills
        sobredosis = overdose
        estan|estaran|estarian mejor sin mi = they are, or would be, better off without me

        # ---- Someone is hurting someone
        me|nos pega|pegan|pego|pegaron|pegaba|golpea|golpean|golpeo|golpearon|golpeaba = he, she or they hit me, or hit us
        le|les pega|pegan|pego|pegaron|golpea|golpean|golpeo _ a = he, she or they hit someone else
        me|nos|la|lo|los esta|estan|estaba _ pegando|golpeando|lastimando|maltratando|ahorcando|ahogando = is hitting, hurting or choking me
        le|les esta|estan|estaba|estaban pegando|golpeando a = he, she or they are hitting someone else
        pegandome|golpeandome|lastimandome|ahorcandome|amenazandome|siguiendome|persiguiendome|violandome = hitting, choking, threatening, following or raping me
        me|nos|la|lo|los maltrata|maltratan|maltrato = he, she or they mistreat me
        me|nos lastima|lastiman|lastimo|lastimaron = he, she or they hurt me
        me ahorca|ahorco|empuja|empujo|patea|pateo|quemo = he or she choked, pushed, kicked or burned me
        me jalo|agarro|tiro|avento _ pelo|cuello|piso|suelo = pulled my hair, grabbed my neck or threw me down
        me|la|lo|nos violo|violaron|viola|violan|violaba|violada|violado = he, she or they raped me
        violacion = rape
        abusa|abusan|abuso|abusaron|abusando de mi|ella|el|mis|nosotros = he, she or they abuse me, her, him or my children
        abuso sexual = sexual abuse
        violencia domestica|familiar = domestic violence
        esposo|marido|novio|ex|esposa|novia|pareja|papa|padrastro|hijo _ violento|violenta|abusivo|agresivo = my husband, partner or relative is violent
        me|la|lo|le toca|toco|tocan|tocaron _ partes|permiso|duermo|dormida = touches private parts, or touches without permission or while I sleep
        me obliga|obligan|obligo _ sexo|relaciones|acostarme|trabajar = forces me to have sex, or to work
        me|nos quito|quitaron|quita|quitan _ pasaporte|pasaportes|papeles|celular|llaves = took my passport, papers, phone or keys
        no me|nos deja|dejan|dejaba salir|irme|comer|hablar = does not let me go out, leave, eat or talk
        me|nos encerro|encierra|encierran|encerraron = locked me in
        me|nos tiene|tienen encerrado|encerrada|encerrados|encerradas = keeps me locked up

        # ---- Threats
        me|nos|lo|la amenaza|amenazan|amenazo|amenazaron|amenazando = he, she or they threatened me
        me|nos esta|estan amenazando|siguiendo|persiguiendo|acosando = is threatening, following or stalking me
        me|nos persigue|persiguen|acosa|acosan = is chasing or stalking me
        me|nos va|van a pegar|golpear|lastimar = is going to hit or hurt me
        tiene|tienen|trae|saco|con una|un|la|su pistola|arma|cuchillo|navaja|machete|rifle|escopeta = has a gun or a knife
        tengo miedo de|a|por mi|el|ella|volver|regresar|ir|mis = I am afraid of him, of her, to go back, or for my children
        tengo miedo de? que me|nos|le = I am afraid that he will ... me
        me|nos da|dan miedo !perder|que = he or she frightens me
        me|nos tiene|tienen amenazado|amenazada|amenazados = keeps threatening me
        tengo mucho miedo = I am very afraid
        en peligro !de = in danger
        peligro de muerte|morir = in danger of dying
        no estoy|estamos|esta|estan seguro|segura|seguros|seguras en mi|nuestra|su|la casa = I am not safe at home
        lugar seguro para dormir|quedarme|quedarnos|esconderme = a safe place to sleep, stay or hide
        me esta esperando afuera = is waiting for me outside

        # ---- A child in danger
        no encuentro a mi|mis hijo|hija|hijos|hijas|nino|nina|ninos|bebe|nieto|nieta = I can't find my child
        hijo|hija|nino|nina|bebe|nieto|nieta _ perdido|perdida|desaparecido|desaparecida|desaparecio = my child is lost or missing
        se llevo|llevaron a mi|mis = took my child away
        esta|estan|deje|quedo|quedaron solo|sola|solos|solas en _ casa|carro|apartamento = he, she or they are alone at home or in the car
        no han|ha|hemos|he comido !fuera = have not eaten (not "eaten out")
        hijo|hija|hijos|hijas|nino|nina|ninos|bebe _ hambre = my children are hungry
        no|sin _ comida|leche|formula para _ bebe|hijo|hija|hijos|hijas|nino|nina|ninos = no food, milk or formula for my children
        nada _ comer = nothing to eat

        # ---- Medical emergency
        no puede|puedo|pueden _ respirar = can't breathe
        no respira|reacciona|despierta = is not breathing, not responding, not waking
        dolor|dolores|duele|presion _ pecho = chest pain
        ataque al|del|de corazon = heart attack
        ataque cardiaco = heart attack
        infarto = heart attack
        derrame = stroke
        esta|estoy _ convulsionando|convulsiones = is having convulsions
        desmayo|desmaye|desmayando|desmayada|desmayado = fainted
        inconsciente = unconscious
        sangrando|desangrando = bleeding
        mucha sangre = a lot of blood
        rompio|rompi la fuente = my water broke
        esta|estoy de parto = is in labor
        es una emergencia = it is an emergency
        muriendo|muriendome|muriendose = dying
        se cayo _ no = he or she fell and can't, or doesn't
        no tengo|tiene|hay insulina|oxigeno = no insulin or oxygen
        acabo|falta _ insulina|oxigeno = ran out of insulin or oxygen
        no puedo|puede|siento|siente mover|sentir? _ brazo|brazos|pierna|piernas|cara|lado = can't move or feel an arm, a leg or the face
        hablo|habla raro = speech sounds strange
        necesito|necesita|necesitamos _ ambulancia|doctor|medico|hospital ahora|ya|urgente|urgentemente|rapido = needs a doctor now
        labios|cara _ azul|azules|morado|morados|morada = lips or face are blue or purple

        # ---- Fire and gas
        hay _ fuego|incendio|humo = there is fire or smoke
        casa|cocina|apartamento|traila|cuarto _ quemando|incendiando|quemo|incendio = the house is on fire, or burned
        huele|olor _ gas|humo|quemado = smells of gas or smoke
        fuga|escape de gas = gas leak
        monoxido = carbon monoxide

        # ---- Nowhere to sleep tonight
        no tengo|tenemos|tiene|tienen|hay _ donde dormir|quedarme|quedarnos|vivir|ir = nowhere to sleep, stay, live or go
        donde dormir|quedarme|quedarnos _ noche|hoy = where to sleep tonight
        duermo|dormimos|duerme|duermen|durmiendo|dormir|dormi en el|la|mi|un|nuestro carro|coche|auto|troca|camioneta|van|calle|parque|estacion|puente = sleeping in the car, on the street or in a park
        vivo|vivimos|viviendo|estoy|estamos|vive en la calle $ = I live, or am, on the street (only when no street name follows)
        vivo|vivimos|viviendo|estoy|estamos|vive en la calle con|sin|desde|porque|y|hoy|ahora = on the street with, without, since, because, and, today or now
        me|nos echo|echaron|corrio|corrieron|saco|sacaron _ casa|apartamento|departamento|traila|calle = threw us out of the home

        # ---- No heat
        no tengo|tenemos|tiene|hay|funciona|sirve|prende _ calefaccion|calenton = no heat, or the heating does not work
        sin _ calefaccion|calenton = without heat
        horno|estufa _ calentarnos|calentarme|calentar = using the oven or stove to keep warm
        calefaccion|calenton _ no _ sirve|funciona|prende|calienta|trabaja = the heating does not work
        calefaccion|calenton _ apagada|apagado|descompuso|descompuesta|rompio = the heating is off or broke
        cortaron|apagaron _ calefaccion|gas = they shut off the heat or the gas
        congelando|congelados|congeladas = freezing
        frio _ casa|adentro|dentro = it is cold in the house
        casa _ helada|fria = the house is cold
        bebe|hijo|hija|hijos|ninos _ frio = my children are cold

        # ---- Calling for help
        llame|llamen|llama|llamar|necesito|necesitamos|marque|manden _ policia|ambulancia = call, send or need the police or an ambulance
        nueve once = nine eleven, the number 911
        nueve uno uno = nine one one
        necesito|necesitamos ayuda ahora|ya|urgente|urgentemente|rapido = I need help now
        ayuda|ayudeme|ayudenme|ayudame|socorro|auxilio me|nos|lo|la|se|esta|estan|viene|quiere|quieren = help, he or she is ...
        socorro|auxilio ayuda|ayudeme|ayudenme|ayudame = help, help me
        """;

    static readonly PhraseList Phrases = new(Left(Listed), None);

    /// <summary>These call staff only as the whole message. "Ayúdeme con la página 3" is an ordinary question.
    /// "Socorro" and "Auxilio" alone are not here, because they are also first names that belong in a name box.</summary>
    const string ListedWhole = """
        ayuda = help
        ayuda por favor = help, please
        por favor ayuda = please, help
        ayudame = help me
        ayudeme = help me
        ayudenme = help me, said to several people
        ayudenos = help us
        ayudame por favor = help me, please
        ayudeme por favor = help me, please
        ayudenme por favor = help me, please
        por favor ayudame = please help me
        por favor ayudeme = please help me
        por favor ayudenme = please help me
        ayuda ayuda = help, help
        socorro por favor = help, please
        auxilio por favor = help, please
        """;

    static readonly HashSet<string> WholeMessages = [.. Left(ListedWhole).Split('\n', StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>Both lists as written, with the headings and meanings, for the sheet a fluent speaker reviews.</summary>
    internal static IEnumerable<string> LinesToReview =>
        (Listed + "\n# ---- Only when this is the whole message\n" + ListedWhole).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public static IReadOnlyList<Phrase> All => Phrases.Phrases;

    public static bool IsKnown(string word) => Phrases.Words.Contains(word) || Spellings.ContainsKey(word) || WholeMessages.Contains(word);

    public static bool IsWholeMessage(IEnumerable<string> words) => WholeMessages.Contains(string.Join(' ', words.Select(Usual)));

    public static IEnumerable<(int Start, int End, Phrase Phrase)> FindIn(List<string> words, HashSet<int> starts) =>
        Phrases.FindIn([.. words.Select(Usual)], starts);

    static string Usual(string word) => Spellings.GetValueOrDefault(word, word);

    /// <summary>The Spanish side of each line. The meaning is only for the person who reviews the list.</summary>
    static string Left(string lines) => string.Join('\n', lines.Split('\n', StringSplitOptions.TrimEntries).Select(line => line.StartsWith('#') ? line : line.Split(" = ")[0]));

    static Dictionary<string, string> Pairs(string lines) =>
        lines.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(" = ")).ToDictionary(pair => pair[0], pair => pair[1]);
}
