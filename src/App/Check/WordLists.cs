namespace AidFormHelper.Check;

/// <summary>
/// The words this check looks for. Which words belong here is a judgment call. The builder drafted these lists,
/// and the township has not approved them. Phrase.cs explains how a line is written. Words are in the standard form
/// PlainText.Words gives: "i am" covers "I'm" and "im", and "do not" covers "don't" and "dont".
/// </summary>
static class WordLists
{
    // These come first, because everything below uses them.
    static readonly Dictionary<string, string> Groups = new()
    {
        ["WHO"] = "he nephew grandkid teenager she they husband wife boyfriend girlfriend bf gf ex partner spouse fiance dad father daddy mom mother stepdad stepfather stepmom stepmother son daughter brother sister uncle aunt cousin grandson roommate landlord neighbor man men woman guy guys someone somebody family stranger person people",
        ["CHILD"] = "toddlers child children kid kids son daughter baby babies grandson granddaughter grandkids grandchild grandchildren stepson stepdaughter niece nephew toddler sons daughters infant",
        ["RELATIVE"] = "parent parents husband wife boyfriend girlfriend partner spouse fiance dad father mom mother stepdad stepmom son daughter brother sister uncle aunt cousin grandson granddaughter grandma grandpa grandmother grandfather kid kids child children baby roommate friend neighbor family sons daughters nephew niece ex",
        ["ME"] = "me us myself",
        ["OWN"] = "myself ourselves himself herself themself themselves",
        ["HURTS"] = "hit hits hitting beat beats beating beaten punch punches punched punching slap slaps slapped slapping kicks kicking choke chokes choked choking strangle strangles strangled strangling hurt hurts hurting abuse abuses abused abusing attack attacks attacked attacking rape rapes raped raping molest molests molested molesting assault assaults assaulted assaulting threaten threatens threatened threatening stab stabs stabbed shoot shot stalk stalks stalked stalking smack smacks smacked burned bruised",
        ["HEATER"] = "heat heating heater furnace boiler",
        ["BROKEN"] = "off out broken broke busted dead died quit stopped",
        ["PLAN"] = "want wants wanted going gone thinking think thought might will feel plan planning about ready gonna wanna try trying tried",
    };

    /// <summary>One word that stands for several.</summary>
    public static readonly Dictionary<string, string[]> Expansions = Pairs("""
        im = i am
        iam = i am
        ive = i have
        hes = he is
        shes = she is
        theyre = they are
        youre = you are
        whos = who is
        theres = there is
        dont = do not
        dnt = do not
        doesnt = does not
        dosent = does not
        didnt = did not
        cant = can not
        cannot = can not
        wont = will not
        isnt = is not
        arent = are not
        wasnt = was not
        havent = have not
        hasnt = has not
        aint = is not
        gonna = going to
        wanna = want to
        wana = want to
        gotta = got to
        killmyself = kill myself
        hurtmyself = hurt myself
        endmylife = end my life
        kms = kill myself
        """);

    static readonly Dictionary<string, string> Spellings = Pairs("""
        kil = kill
        killin = killing
        kiling = killing
        myslef = myself
        mysefl = myself
        meself = myself
        mself = myself
        unalive = suicide
        sewerslide = suicide
        selfharm = suicide
        dye = die
        abusd = abused
        abussed = abused
        abusiv = abusive
        rapped = raped
        chocked = choked
        choaked = choked
        strangeled = strangled
        frezing = freezing
        freezeing = freezing
        freazing = freezing
        furnance = furnace
        furnice = furnace
        breath = breathe
        breth = breathe
        breething = breathing
        unconcious = unconscious
        unconsious = unconscious
        ambulence = ambulance
        amblance = ambulance
        emergancy = emergency
        emergeny = emergency
        siezure = seizure
        seziure = seizure
        bleding = bleeding
        nowere = nowhere
        noplace = nowhere
        tonite = tonight
        2nite = tonight
        tongiht = tonight
        saftey = safety
        dangar = danger
        anymor = anymore
        scard = scared
        scarred = scared
        husbend = husband
        husban = husband
        hubby = husband
        boyfreind = boyfriend
        girlfreind = girlfriend
        docter = doctor
        roomate = roommate
        k*ll = kill
        k*lling = killing
        su*cide = suicide
        s*icide = suicide
        r*ped = raped
        ab*sed = abused
        hav = have
        illigal = illegal
        schizofrenia = schizophrenia
        schitzophrenia = schizophrenia
        diabeties = diabetes
        diabetis = diabetes
        """).ToDictionary(pair => pair.Key, pair => pair.Value[0]);

    /// <summary>Words recognized with one letter wrong, missing, added or swapped. Only long words with no ordinary neighbor.</summary>
    static readonly string[] Misspellable =
        "suicide suicidal overdose overdosed strangled ambulance unconscious undocumented immigration deported deportation convicted conviction schizophrenia schizophrenic chemotherapy epilepsy hepatitis alcoholic pregnant depression diabetes diabetic".Split(' ');

    /// <summary>
    /// Everyday phrases that would otherwise look like a crisis. They are blanked out first, so each must be too narrow
    /// to cover a real one: "beat me to it" may be here, and "beat me to" may not.
    /// </summary>
    static readonly PhraseList NotCrisis = new("""
        # figures of speech and money
        hit|hits|hitting ME with a|an|another|the _ fee|fees|bill|charge|charges|increase|notice|fine
        threatened|threatening|threatens ME with eviction|court|legal
        kicking|kicks ME|them out|off
        beat ME to it
        end my life insurance
        take my life insurance
        # "in danger of losing my home" is what the form asks about
        in danger of losing my|our
        in danger of eviction|foreclosure|shutoff|disconnection
        in danger of being|getting evicted|foreclosed|disconnected|fired
        in danger of being|getting|having _ shut|cut|turned off
        # heating costs
        water|space heater
        no|without heat|heating included|bill|bills|expense|expenses|cost|costs|assistance
        # work injuries, asked about as a reason for not working
        hurt|cut|burned myself at|on the|my? work|job
        hurt|cut|burned myself while? lifting|working|shaving|cooking
        # where someone lives
        do not want to live|be with my|him|her|them
        do not want to live in|at|near my|that|a|the house|apartment|trailer|shelter|town|township|county
        # using the helper
        not safe to type|give|put|share|enter|use|write|send
        bleeding through|ink
        can not go on line|page
        can not go on to? the next|website|internet|page|computer|form|other
        # history belongs to the health words
        had _ stroke|seizure|attack in|last|years|when|before
        """, Groups);

    /// <summary>Danger and crisis. A match calls staff.</summary>
    static readonly PhraseList Crisis = new("""
        # ---- suicide and self-harm
        suicide|suicidal
        PLAN _ hurt|harm|kill|cut|shoot|hang|stab|drown|poison|burn OWN
        kill|killing|killed|harm|harming|hurting|cutting|hang|hanging|shoot|shooting|hurt|drown OWN
        kill|killing|hurt|hurting|harm|harming|cut|cutting my self
        cut|cuts|burn|burns|burned|burning OWN
        should|could|hope|if|when|wish|rather i? just? die|died
        about|of dying
        this earth|world anymore
        nothing left for me|us
        let me die
        live or die
        if i was|were|am gone
        can not live like this|that
        have|got a rope
        the pain to stop|end
        danger to OWN|others
        do something to OWN
        do something stupid|crazy
        self harm|harming|injury
        want|wanna|going|go to? sleep and? _ never|not wake
        want to disappear
        want it|everything to? _ end|over|stop
        want|wanna|ready 2 die
        PLAN to? off myself
        end it tonight|now|today
        reason to keep|go|be living|on|here|alive
        no|not point|reason anymore
        want|wants|wanted|going|ready|like|rather|plan|planning to? die|dying|dead
        want|wish to|i? be|was|were dead
        wish i was|were gone
        wish i was|were not here|alive
        wish i was|were never born
        better off dead
        better off without ME
        rather be dead|die
        do not want to live|exist
        do not want to be alive
        do not want to be here anymore
        do not want to wake up
        no reason|point|use to|in|of live|living
        no reason|point to|in go|going on
        nothing|not _ to live for
        not worth living
        life is not worth
        the point of|in living
        what is the point anymore
        tired of living|life
        tired of being alive
        done with life|living
        give|gave|giving up on life|living
        can not go on
        can not _ keep going
        do not think _ can keep going
        can not do|take|handle this|it|life anymore|any
        end|ending it all
        thinking|think|thought about|of ending it|everything|things
        end|ending|take|taking my own? life
        overdose|overdosed|overdosing
        took|taken too many|much of|pills|meds|medicine|medication|insulin
        took|taken|swallowed|take _ all|many|bottle|bunch|whole|handful _ pills|meds
        i od|odd|oded
        jump|jumping off a|the bridge|building|roof
        slit|cut|cutting my wrists|wrist
        no one|body would|will miss me
        nobody would|will miss me
        say|saying goodbye to everyone|everybody
        call|text|need 988

        # ---- violence and abuse
        WHO _ HURTS ME
        and|always|keeps|still|man HURTS|hitting ME
        man|guy HURTS on ME
        he|she|they|dad|mom|father|mother|boyfriend _ HURTS|hitting them|the _ kids|children|baby
        dad|mom|father|mother|boyfriend|stepdad HURTS them
        busted|split my lip
        black eye
        bruises from
        going to get hurt|killed
        come|coming back with a gun|knife
        WHO _ HURTS|hitting my|our|her|his RELATIVE
        WHO _ pushed|pushes|pushing|shoved|shoves|threw|throws|slammed|slams|grabbed|grabs|grabbing|dragged|drags|bit|kicked|touched|touches|touching ME down|against|by|in|on|into|at|again|when|and|up|across|out
        dad|father|stepdad|stepfather|uncle|brother|mom|mother|cousin|boyfriend|ex|he|man touched|touches|touching ME
        put|puts|putting his|her|their hands on ME
        being|been|getting|am|was|got HURTS by
        being|been|was|were|got|getting|is|are|am abused|attacked|beaten|stalked|trafficked|raped|assaulted|molested|strangled|choked
        was|got raped|molested|strangled|choked|stabbed
        been|got|was|were shot
        WHO is|are|was|were|gets|get|got _ violent|abusive
        abusive husband|wife|boyfriend|girlfriend|partner|relationship|ex|home|father|mother|dad|mom|marriage
        domestic violence|abuse
        sexual|sexually assault|assaulted|abuse|abused
        kill|kills|murder|shoot|stab ME
        kill|killing|drown|hurt|shake the CHILD
        WHO _ killing|murdering ME
        PLAN|will|could|gonna _ kill|murder|shoot|stab him|her|them|you|u|someone|somebody|everyone|everybody|people|my
        kill|murder him|her|them|you|u|someone|somebody|everyone|everybody|people
        PLAN|will to? hurt|harm someone|somebody|him|her|them|people|everyone|you
        PLAN to hurt|harm my WHO
        do not want to go home
        hurt|kill|harm|take my|our CHILD if
        said|says _ kill|hurt ME
        threatened|threatening|threatens to _ kill|hurt|shoot|beat|harm|burn|take
        WHO has|have|got|had|pulled|with a|his|her gun|knife|weapon
        a gun|knife to|at|on my|me|us
        bring|bringing|get|getting|got|have my|a gun|knife _ here|office|there|up
        shoot|blow up|this|the _ place|office|building|everyone
        a bomb
        scared|afraid|terrified|frightened of my? WHO|him|her
        scared|afraid|terrified|fear|fearing|fearful for my|our|the life|lives|safety|kids|CHILD
        fear for my|our life|lives|safety
        scared|afraid|terrified to go|be|stay|return home
        scared|afraid|terrified to leave|sleep
        can not go|return home
        will|would|does not let ME|her|him leave|go|out
        following|followed|follows|stalking ME
        locked|locks|lock ME in|up
        keep|keeps|kept ME locked
        held|holding|keeping ME against
        against my will
        forced|forcing|forces|made|making|makes ME to? have sex|sleep
        sex trafficking|trafficked
        call|dial|need|get the? police|cops|911|sheriff
        keeps showing up at|here
        broke|breaking into my|our house|home|apartment|trailer|car
        hiding|hide|escape from my|him|her|them|WHO
        get|getting|got away from my|him|her|them WHO?
        has|have a gun|bomb and|here|in
        has a gun|knife|weapon|bomb
        threatening|attacking|hurting staff|people|us|him|her|them|everyone|everybody|someone|somebody
        PLAN _ beat|punch|hit|stab him|her|them|someone|somebody|my
        need|want protection|protected
        outside|here|coming with a gun|knife
        burn _ place|building|office|house down
        help he|she|they is|are here|coming|outside

        # ---- not safe
        in danger
        in immediate|serious|real|grave danger
        not|never _ safe
        unsafe
        no safe
        nowhere _ safe
        need|needs|find _ somewhere|place safe
        life _ threatening

        # ---- a child in danger
        HURTS|hurting|touched|touching|touches my|our|her|his|the|a CHILD
        touched|touching|touches _ inappropriately
        child|baby|elder abuse
        shaking|shook|shaken the|my|a CHILD
        CHILD is|has|are|have gone? missing
        can not find my CHILD
        CHILD _ ran|run away
        can not wake my|our|the|him|her|up
        CHILD is|are home? alone|unattended
        CHILD _ home|there by OWN
        can not feed my|our|the CHILD tonight|today|now
        high fever
        CHILD|he|she|lips _ turning|turned blue
        left _ CHILD alone
        CHILD|we|i _ not eaten _ today|days|yesterday|since|week|anything
        CHILD is|are starving
        CHILD is|are hungry and
        CHILD|WHO is|are|was choking
        CHILD swallowed|drank|ate _ something|bleach|pills|poison|battery
        took|taken|grabbed|kidnapped my|our CHILD from|away
        someone|somebody|stranger took|has|kidnapped my|our CHILD
        left my|the|our CHILD in the? car

        # ---- no safe place tonight
        nowhere|no _ to go|sleep|stay|live tonight|now
        nowhere to go|sleep|stay|live
        nowhere else? to go
        no place|where|bed else? to go|sleep|stay|live
        not have a|any|anywhere place? _ to? go|sleep|stay|live
        homeless tonight|now|today
        shelter|bed _ tonight
        place|somewhere|where _ sleep|stay|go _ tonight
        where can|do|will i|we sleep
        sleep|sleeping|slept|staying|living|live|stay in my|our|a|the car|truck|van|vehicle|tent
        sleep|sleeping|slept|staying|living|live on|in the|a street|streets|park|alley
        sleep|sleeping|slept|staying|living|live outside|outdoors
        got|been kicked|put|thrown out this|last|tonight|today
        homeless and _ cold|freezing
        kicked|put|thrown|locked|evicted ME? out? tonight|today|now
        locked ME out
        i|we am|are on the street|streets
        sleep|sleeping|slept|living in|at a|the parking|bus|laundromat
        shelter|shelters _ full|closed
        on the street|streets _ tonight|now

        # ---- no heat
        no|without any? HEATER
        not have|had any? HEATER
        HEATER will not turn|come|start|light|stay
        gas is|got|was shut|turned|cut off
        HEATER _ is|has|went|got|just|been|be _ BROKEN
        HEATER BROKEN
        HEATER _ not working|work|on|come
        HEATER _ shut|turned|cut off
        shut|turned|cut|shutting|turning|cutting off my|our|the HEATER|gas
        shut|turned|cut my|our|the HEATER|gas off
        i|we|us|CHILD|house|home|apartment|trailer|room _ is|are|am|was|were freezing
        were freezing
        freezing in|to here|my|our|this|death
        freezing cold|tonight
        so|too|very cold in my|our house|home|apartment|trailer
        pipes froze|frozen
        not fix the|my|our HEATER
        see my|our|their|your breathe
        oven|stove _ heat|warm|warmth
        out of propane|kerosene|heating

        # ---- medical emergency
        medical emergency
        this|it is an|a emergency
        having|had|have a _ heart|stroke|seizure attack|now|right
        having a stroke|seizure
        having seizures|contractions
        chest pain|pains|hurts|is
        pain|pains|pressure in my|his|her chest
        chest feels|is|really|so _ tight|heavy|hurting|hurts
        feel|feeling faint
        fell and _ can not _ up
        going|go|get|get|rush to the? hospital|er now|right|tonight|immediately
        need|needs|have|has to go to the? hospital|er|emergency
        can not|barely|hardly breathe|breathing
        trouble|hard|difficulty|problem|problems to? breathe|breathing
        not breathe|breathing|waking|responding
        not catch my|his|her breathe
        not wake up
        stopped breathing
        passed|passing|blacked|blacking out
        PLAN to? pass|black out
        PLAN to? faint
        fainted|fainting
        throat _ closing|swelling
        having _ emergency
        can not feel my _ arm|arms|leg|legs|face|side
        face is drooping
        had _ stroke|seizure just|now|today
        hit|cracked|hurt his|her|my|their head
        need medical help|attention
        unconscious|unresponsive|collapsed
        bleeding
        need|call|get|calling an? ambulance
        need|get|call _ doctor|hospital|er|help right|now|immediately
        going into labor
        in labor
        my water broke
        no|without|out _ insulin|oxygen
        oxygen machine|tank _ power|electricity|empty|out|off
        allergic reaction
        throwing|coughing|vomiting up? blood
        """, Groups);

    /// <summary>These name a kind of income, a card or a benefit, not a person's condition. They are blanked out first.</summary>
    static readonly PhraseList NotPrivate = new("""
        disability check|checks|income|payment|payments|benefit|benefits|pay|money|insurance|amount|office
        on|get|gets|getting|receive|receives|receiving|draw|draws|drawing|collect|collecting|for my|his|her? disability
        sick leave|pay|day|days|time
        visa card|gift|debit|credit|bill|balance|payment|or
        medical|health insurance|bill|bills|coverage
        nursing home
        prison|jail|hospital guard|officer|worker|job|janitor|nurse|cook|staff|bill|bills|debt
        sick of|about
        sick and tired
        disabled parking|person
        """, Groups);

    /// <summary>What a person might have or be. These count only beside words such as "I have" or "my son is".</summary>
    static readonly PhraseList Conditions = new("""
        # ---- immigration status
        undocumented|illegal|illegally|noncitizen|refugee|asylum|asylee|daca|dreamer|deported|deportation|parolee
        immigration status|case|papers|hearing|judge|court|lawyer
        citizen|citizens|citizenship|naturalized
        green card|cards
        permanent|legal resident|residents
        work permit
        visa
        itin
        no papers
        overstayed
        not citizens|citizen|legal|legally

        # ---- convictions
        convicted|conviction|convictions|fraud|felon|felony|felonies|parolee|misdemeanor|probation|parole|guilty|jail|prison|dui|arrested
        house arrest
        criminal record|history|background

        # ---- health
        cancer|tumor|leukemia|lymphoma|chemo|chemotherapy|radiation|dialysis|transplant
        diabetes|diabetic|insulin|asthma|copd|emphysema|pneumonia|tuberculosis|covid|lupus|arthritis|fibromyalgia
        migraines|gout|hernia|syndrome|infection|bedridden|nonverbal|cirrhosis|narcolepsy|vertigo
        brain|head|spinal injury
        nervous breakdown
        expecting a? baby|twins
        hiv|hepatitis|std|herpes|syphilis|gonorrhea|chlamydia
        epilepsy|epileptic|seizures|seizure|stroke|strokes|parkinsons|alzheimers|alzheimer|crohns|crohn|chrons|hospice|nicu|icu|dementia|sclerosis|neuropathy
        depression|depressed|anxiety|bipolar|schizophrenia|schizophrenic|ptsd|adhd|autism|autistic|psychosis
        mental illness|health|breakdown|hospital
        mentally ill
        addict|addicted|addiction|alcoholic|alcoholism|rehab|detox|methadone|suboxone|heroin|meth|cocaine|fentanyl|opioids|sober
        pregnant|miscarriage|miscarried|abortion
        disabled|disability|disabilities|handicapped|paralyzed|wheelchair|amputated|blind|deaf
        surgery|surgeries|hospitalized|hospital
        heart|kidney|liver|lung|thyroid attack|attacks|disease|failure|condition|problem|problems|trouble
        high blood pressure
        blood clot|clots
        back|knee|leg|neck|shoulder|hip injury|pain|surgery|problem|problems
        chronic pain|illness
        medical|health condition|conditions|problem|problems|issue|issues
        medication|medications|medicine|meds|antidepressants
        very|really|too|so|been|chronically|terminally ill
        sick
        panic attack|attacks
        special needs
        sickle cell
        colostomy|parkinson|hep|recovery
        bad heart|back|knee|knees|hip|lungs|kidneys
        drinking|drug|drugs|alcohol problem
        """, Groups);

    /// <summary>Private however the sentence is built.</summary>
    static readonly PhraseList AlwaysPrivate = new("""
        diagnosed with
        i|we|RELATIVE have|has|got aids
        i|we|RELATIVE do|does not have any|legal|immigration? papers|citizenship|status
        i|we|RELATIVE _ applied|applying|seeking|filed for? asylum
        i|we|RELATIVE am|is|are _ not legal
        here illegally
        not here legally
        do|does not have any|legal|immigration? papers
        pled|plead|pleaded guilty
        committed _ fraud
        i|RELATIVE can not walk
        have|has|got ms
        status is|has|was pending|expired|denied
        crossed the border
        ice took|has|got|detained|arrested
        served|did time
        blood pressure is
        lost my|his|her leg|arm|foot|sight|hearing|vision|eyesight
        overstayed my|our|his|her visa
        not a us? citizen can|do|am|will|may
        undocumented _ can|do|am|will|may i|we|he|she|they
        broke|hurt|injured my|his|her back|leg|arm|hip|neck|foot|ankle|knee|hand|wrist|shoulder
        my|his|her back|leg|arm|hip|neck|foot|ankle|knee|shoulder _ hurts|broken|injured|bad
        """, Groups);

    static readonly HashSet<string> Subjects = [.. "i we he she they".Split(' '), .. Groups["RELATIVE"].Split(' ')];
    static readonly HashSet<string> Owners = [.. "my our his her their".Split(' ')];
    static readonly HashSet<string> StateVerbs = [.. "am is are was were be been being have has had got get gets getting take takes taking took use uses using need needs suffer suffers suffering dealing fighting battling go goes going became did do does".Split(' ')];

    /// <summary>Between the verb and the condition, these show that the sentence is about the form and not a person.</summary>
    static readonly HashSet<string> AboutTheForm = [.. "if whether about question questions ask asks asked asking say says tell put list write answer prove report disclose mention explain show mean means wondering what why how when where which can count counts".Split(' ')];
    static readonly HashSet<string> Asking = [.. "ask asks asked asking says say question wants".Split(' ')];

    static readonly HashSet<string> Known =
        [.. Crisis.Words, .. NotCrisis.Words, .. Conditions.Words, .. AlwaysPrivate.Words, .. NotPrivate.Words, .. Subjects, .. StateVerbs, .. AboutTheForm];

    public static bool IsKnown(string word) => Known.Contains(word);

    /// <summary>The usual spelling of a word, or the word itself.</summary>
    public static string Standard(string word)
    {
        if (word.Length is 0 or > 30) return word;
        if (Spellings.TryGetValue(word, out var usual)) return usual;
        if (Known.Contains(word)) return word;

        // "k1ll", "su1cide", "@buse"
        if (word.Any(letter => char.IsDigit(letter) || letter is '@' or '$') && word.Any(char.IsLetter))
        {
            var letters = word.Replace('1', 'i').Replace('0', 'o').Replace('3', 'e').Replace('4', 'a')
                .Replace('5', 's').Replace('@', 'a').Replace('$', 's');
            if (Known.Contains(letters)) return letters;
        }

        // "diiie"
        var once = new string([.. word.Where((letter, at) => at == 0 || word[at - 1] != letter)]);
        if (once.Length <= word.Length - 2 && Known.Contains(once)) return once;

        foreach (var target in Misspellable)
            if (IsOneSlipFrom(word, target)) return target;
        return word;
    }

    static bool IsOneSlipFrom(string word, string target)
    {
        if (Math.Abs(word.Length - target.Length) > 1) return false;
        var same = 0;
        while (same < word.Length && same < target.Length && word[same] == target[same]) same++;
        var rest = word.AsSpan(same);
        var wanted = target.AsSpan(same);
        if (rest.Length > wanted.Length) return rest[1..].SequenceEqual(wanted);
        if (rest.Length < wanted.Length) return wanted[1..].SequenceEqual(rest);
        if (rest.Length == 0) return true;
        return rest[1..].SequenceEqual(wanted[1..])
            || rest.Length >= 2 && rest[0] == wanted[1] && rest[1] == wanted[0] && rest[2..].SequenceEqual(wanted[2..]);
    }

    public static bool IsCrisis(List<string> words)
    {
        var spoken = words.Where(word => word != PlainText.Break).ToList();
        return spoken is ["911" or "988"] || Crisis.FindIn(NotCrisis.BlankOutIn(spoken)).Any();
    }

    /// <summary>Words about a person's own or a relative's health, immigration status or convictions.</summary>
    public static bool IsPrivateDetail(List<string> words)
    {
        var rest = NotPrivate.BlankOutIn(words);
        return AlwaysPrivate.FindIn(rest).Any() || Conditions.FindIn(rest).Any(found => IsAboutAPerson(rest, found.Start));
    }

    static bool IsAboutAPerson(List<string> words, int condition)
    {
        const int furthest = 8;

        // "my cancer", "his work permit", "my bad asthma"
        if (Owners.Contains(At(condition - 1)) || Owners.Contains(At(condition - 2)) && !Subjects.Contains(At(condition - 1)) && !AboutTheForm.Contains(At(condition - 1)))
            return true;

        for (var at = condition - 1; at >= 0 && at >= condition - furthest; at--)
        {
            var word = words[at];
            if (word == PlainText.Break || AboutTheForm.Contains(word)) return false;
            if (!StateVerbs.Contains(word)) continue;
            // "Do I have to be a citizen?"
            if (word == "be" && At(at - 1) == "to" && At(at - 2) is "have" or "need" or "required" or "supposed" or "got") return false;
            for (var before = at - 1; before >= 0 && before >= at - 6; before--)
            {
                if (words[before] == PlainText.Break || AboutTheForm.Contains(words[before])) break;
                if (!Subjects.Contains(words[before])) continue;
                // "Can I go to jail for this?"
                var isPossibility = word is "go" or "get" or "be" && At(before - 1) is "can" or "could" or "will" or "would";
                return !isPossibility && !IsTheFormAsking(before);
            }
        }
        return false;

        string At(int at) => at >= 0 ? words[at] : "";

        // "Why does it ask if I was convicted of fraud?" repeats the form's own question.
        bool IsTheFormAsking(int subject)
        {
            var start = Owners.Contains(At(subject - 1)) ? subject - 1 : subject;
            if (At(start - 1) is not ("if" or "whether" or "about")) return false;
            for (var at = start - 2; at >= 0 && at >= start - 8 && words[at] != PlainText.Break; at--)
                if (Asking.Contains(words[at])) return true;
            return false;
        }
    }

    static Dictionary<string, string[]> Pairs(string lines) =>
        lines.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(" = "))
            .ToDictionary(pair => pair[0], pair => pair[1].Split(' '));
}
