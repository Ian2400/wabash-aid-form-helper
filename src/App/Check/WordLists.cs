namespace AidFormHelper.Check;

/// <summary>
/// This is not crisis detection, and nothing should depend on it alone. It is a list of words. It misses many
/// hinted ones: tests/Tests/Check/known-misses.txt has the measured rates. The "Get staff" button has to stay in plain sight.
///
/// SpanishCrisis.cs adds a short list of Spanish crisis phrases. No fluent speaker has checked it yet, and one must before
/// the program is used with residents.
///
/// The words this check looks for. Which words belong here is a judgment call. The builder drafted these lists,
/// and the township has not approved them. Phrase.cs explains how a line is written. Words are in the standard form
/// PlainText.Words gives: "i am" covers "I'm" and "im", and "do not" covers "don't" and "dont".
/// </summary>
static class WordLists
{
    // These come first, because everything below uses them.
    static readonly Dictionary<string, string> Groups = MakeGroups();

    static Dictionary<string, string> MakeGroups()
    {
        // The people. RELATIVE is also used to tell whose health or status is meant.
        const string child = "child children kid kids son daughter baby babies grandson granddaughter grandkid grandkids grandchild grandchildren grandbaby stepson stepdaughter stepkids niece nephew toddler toddlers sons daughters infant newborn teenager teen girl girls boy boys";
        const string relative = "parent parents husband wife boyfriend girlfriend partner spouse fiance dad father mom mother stepdad stepmom son daughter brother sister uncle aunt cousin grandson granddaughter grandma grandpa grandmother grandfather kid kids child children baby roommate friend neighbor family sons daughters nephew niece ex";
        var groups = new Dictionary<string, string>
        {
            ["CHILD"] = child,
            ["RELATIVE"] = relative,
            ["PERSON"] = $"me us him her them {child} {relative}",
            ["WHO"] = $"he she they bf gf daddy stepfather stepmother landlord boss caregiver man men woman guy guys someone somebody stranger person people grandkid teenager {relative}",
            ["FAMILY"] = $"mama {child} husband wife mom mother dad parents family",
            ["ME"] = "me us myself",
            ["OWN"] = "myself ourselves himself herself themself themselves",

            // What people do to each other
            ["HARM"] = "abusing hit hits hitting swat swats spank spanks spanked beat beats beating beaten punch punches punched punching slap slaps slapped slapping kicks kicking choke chokes choked choking strangle strangles hurt hurts hurting abuse abuses abused attack attacks attacked attacking assault assaults assaulted assaulting smack smacks smacked smacking whip whips whipped whipping stab stabs stabbed stabbing burned",
            ["HARMED"] = "abused attacked beaten beat assaulted raped molested strangled choked stabbed trafficked stalked threatened kidnapped",
            ["ROUGH"] = "push pushes pushed pushing shove shoves shoved shoving grab grabs grabbed grabbing drag drags dragged dragging throw throws threw throwing slam slams slammed slamming yank yanks yanked yanking bit bites biting kicked shot",
            ["TOUCHED"] = "touched touches touching grope groped gropes groping",
            ["KILL"] = "kill kills killed murder murders murdered shoot shoots stab stabs poison poisons poisoned poisoning",
            ["SMASH"] = "smash smashed smashes smashing twist twisted twists twisting broke breaks crack cracked cracks pull pulled pulls pulling bang banged bash bashed kicked pinned",
            ["BODY"] = "head face arm arms neck throat hair leg ribs nose jaw teeth eye wrist finger fingers",
            ["POUND"] = "pound pounding pounds pounded bang banging bangs banged kick kicking kicks kicked beat beats beating",
            ["BE"] = "being been be get gets getting got was were is are am",
            ["FEELS"] = "feel feels feeling felt am is are was be been get gets getting got go goes going gone went so very really all to or keep keeps turned turning might looks look body arm arms leg legs",
            ["PLAN"] = "want wants wanted going gone thinking think thought might will feel plan planning about ready try tries trying tried feels thinks",
            ["HURTSELF"] = "hurt hurts hurting",

            // Signs of a suicide attempt
            ["TOOK"] = "took taken take taking swallowed swallow swallows swallowing",
            ["MANY"] = "all every too many much whole bottle bottles bunch handful lot lots",
            ["PILLS"] = "pill pills meds medicine medication medications insulin tylenol aspirin",
            ["WROTE"] = "write writes wrote written writing leave leaving left",

            // Children and food
            ["LEFT"] = "left leave leaving leaves",
            ["NOTHING"] = "no not nothing without out ran",
            ["FEED"] = "food eat eaten feed milk formula groceries bottle bottles diapers",

            // Shelter, heat and home
            ["SLEEP"] = "sleep sleeps sleeping slept stay stays staying stayed living live lives lived",
            ["SHELTER"] = "shelter bed motel hotel sleep sleeping stay staying roof place somewhere",
            ["KICKED"] = "kicked kicks kicking threw throws thrown throwing tossed put putting locked locking",
            ["HOUSE"] = "house home apartment trailer building kitchen place",
            ["HEATER"] = "heat heating heater furnace boiler",
            // What care costs. "I can not afford my medicine" is about money, and "medicine for my seizures" still stops.
            ["CARE"] = "medicine medicines medication medications meds",
            ["BROKEN"] = "off out broken broke busted dead died quit stopped",
        };
        return groups;
    }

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
        couldnt = could not
        wouldnt = would not
        shouldnt = should not
        werent = were not
        hadnt = had not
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
        cuting = cutting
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
    /// Everyday phrases that would otherwise call staff. Each must end the message ("$"), so nothing can follow it, and it cancels
    /// an alert only when all the words that raised it lie inside the exception. Words before it still count, but only if another
    /// phrase catches them, so an exception can still hide something. That is why the list is short. Earlier ones without "$"
    /// hid "in danger of losing my home and my life" and "Do I list my gun or use it on myself". A false alarm costs a short walk.
    /// </summary>
    static readonly PhraseList NotCrisis = new("""
        # Housing trouble, which the TA-1 asks about
        in danger of losing my|our home|house|apartment|trailer|job $
        in danger of eviction $
        in danger of being evicted $
        threatened|threatening|threatens ME with eviction $

        # A signature, not treatment
        form|application|page|part|section need|needs a doctor $

        # Trouble with this program
        can not go on to? the next page|screen $
        can not go on the website $

        # Hot water, not heat. "My" or "the" must come first, because "no water, heater broke" is a crisis.
        my|our|the hot? water heater is|has|just? BROKEN $
        my|our|the hot? water heater is|does not working|work $

        # Streets that have a gun word in them. Shops do not count: "he went to the gun store" may matter.
        gun|rifle|shooting|pistol club|range|barrel|star road|rd|street|st|lane|ln|drive|dr|avenue|ave $

        # Documents: "I can't find my son's birth certificate"
        can not find my|our CHILD is birth|social|school|medical|shot certificate|security|card|record|records|papers $
        """, Groups);

    /// <summary>
    /// Danger and crisis. A match calls staff.
    ///
    /// How to review this: most lines are a small family, not a sentence. They join WHO did it, WHAT happened (HARM, ROUGH)
    /// and to WHOM or WHERE, with "_" for up to three words between. One line such as "HARM _ PERSON" covers "he hits me",
    /// "slapped my little brother" and hundreds more, so a missing word usually belongs in a group above, not in a new line.
    /// When a phrase could be ordinary or a crisis, it belongs here: a false chime costs staff a short walk.
    /// Every line must have an example in crisis.txt or crisis-spanish.txt that only it catches. A test checks that.
    /// </summary>
    static readonly PhraseList Crisis = new("""
        # ---- words that alone are enough, because ordinary questions about the form hardly use them
        gun|guns|pistol|handgun|bomb|knife|weapon|machete|shooting|stabbing|hostage|kidnapped
        a|my|his|her|the stalker
        rape|raped|raping|molested|molesting|molest|strangled|strangling|trafficking|trafficked|inappropriate|inappropriately
        abusive|abuser|violent|violence|assaulted|threatened|bruise|bruises|bruised|scream|screams|screaming|eggshells|screamed
        unconscious|unresponsive|collapsed|slumped|floppy|lifeless|convulsing|bleeding|hemorrhaging|gasping|choking|numb|fainted|fainting|frostbite|hypothermia|drowned|drowning|poisoned|slurring|slurred|bled|choked
        hopeless|worthless|noose|wrists|goodbyes

        # These are also names of people, streets or shops, so they need a second word beside them.
        FEELS limp|faint|dizzy
        i|he|she|CHILD|RELATIVE _ limp|faint|dizzy
        a|the|high|bad|has|have|had|with|got|running|his|her|and fever
        has|have|had|got|CHILD _ fever
        fever of|for|over|since|and
        fever will not
        fever _ 103|104|105|106|107|108|109|110
        103|104|105|106|107|108|109|110 _ fever
        limp|faint|dizzy and|with sweating|sweaty|sweats|cold|pale|confused|sick|weak|shaking|vomiting|throwing|can|not
        a|the|my|his|her|our|with|use|using|some|enough|of|buy|bought|got|get|find|found|have|this|that|tied rope|razor
        razor blade|blades
        razors on OWN
        rope|cord|belt _ around|round my|his|her neck
        a|the|my|such|huge|big|only|just|being|their|his|her|your|another|financial burden !of
        burden on|to|for
        there is|are _ sparks
        see|seeing|saw|makes|making|made|throws|throwing|threw|shooting|shoots|shot|giving|has|had|of|some|blue|sees|make|throw|shoot|gives sparks
        sparks from|flying|fly|coming|came|come|out|shooting|every|when|comes
        outlet|outlets|wire|wires|wiring|breaker|plug|panel|cord|heater|stove|light|furnace|box _ sparks|sparked !my|his|her|our|interest
        sparks in|by|near|behind|around|inside _ outlet|outlets|wall|walls|kitchen
        sparks everywhere
        outlet|outlets|wire|wires|wiring|breaker|plug|panel|cord|heater|furnace _ smoking|smoked|smokes
        me|us|him|them|he|she|is|are|was|am|get|got|be|being|half|CHILD|gets|getting naked
        naked picture|pictures|photo|photos|pics|video|videos|in|with|and
        sos help|please|now|i|we|he|she|my
        i|he|she|RELATIVE|someone|somebody|going|want|might|almost _ od

        nine one one

        # ---- broad signals: a few words apart, in any order people use them
        rifle|shotgun|firearm|revolver|bullets|barricade|barricaded|intruder|robbed|mugged|narcan|naloxone|fentanyl|robs
        scared|terrified|petrified|frightened|hiding|starving|starved|neglect|neglected|nude|nudes|starves
        hid|hides in|under|when|because
        nowhere|flooded|flooding|tornado|sparking|electrocuted|appendix|burst|backhanded|headbutted
        SLEEP _ alley|sidewalk|bench|woods
        saving|saved|hoarding|hoarded|stockpiling|counting|crushed|saves|hoards|stockpiled|stockpiles up? _ PILLS|antidepressants
        deserve|deserves _ live|alive|die|here|be
        what i|he|she might|will|would|could do _ to OWN|ME
        train|railroad tracks
        happier|easier|fine|better|off _ not around|here|alive
        happier|easier|better without me
        no|not _ future|tomorrow for me
        hate myself|my life
        want|going|ready|about|feel _ give|giving|gave up
        wants to give up $
        hear|hearing|hears voices
        sleep|rest|sleeping forever
        black eye|eyes
        hands on|around _ PERSON
        not|never _ give|gives|buy|feed|buys|feeds|fed ME|CHILD _ food|money|medicine|meds|water
        away|protect|protected|protection from him|her|WHO
        drives|driving|drove|walks|walking|parked past|by|outside _ house|home|work|me
        he|she|ex _ regret|sorry|regrets
        he|she|ex _ if i leave|left|go|tell|told
        makes|made|making|make|forces|forced|forcing|force _ PERSON _ touch|undress|watch|sex|strip|pose|send
        shake|shook|shakes|shaken|shaking PERSON
        chair|dresser|furniture|couch _ against _ door
        he|she|they can not know|see|find|hear
        not let him|her|them know|see|find|hear
        yells|yelling|yelled|cusses|cussing|yell|cuss|cussed at _ PERSON
        eat|eating|ate|eats _ trash|garbage|dumpster|dumpsters
        skipping|skipped|skip _ meals|dinner|lunch|eating
        temp|temperature of
        running|runs|ran a temp|temperature
        can not talk|speak right|straight|clearly
        can not move|swallow
        seeing|sees double|spots|stars
        arm|arms|leg|legs|side|hand|hands _ weak|tingling|tingly|dead
        breathing|dialysis|feeding _ machine|pump|tube _ no|not|power|off|died
        tongue|lips _ swelling|swollen
        no|without|out|need|needs propane|kerosene|firewood|fuel
        out|low of|on propane|kerosene|firewood|fuel|oil|heating|heat
        see|sees|saw|seeing _ breathe
        below zero|freezing
        ceiling|roof|wall|floor|tree _ fell|collapsed|caved|caving|falling|fallen|collapsing|collapses
        water _ lights|outlet|outlets|breaker|ceiling
        water _ on|onto|in|into|near|by|to|touching the|my|our|some? electrical
        i|we|us|he|she|they|am|are|be|out|outside|up|living|FAMILY|lives|live|lived _ on|in the street|streets|curb !behind|where|as
        sleep|sleeping|slept|sleeps _ street|streets|curb
        out by|before tonight|tomorrow|today|midnight|morning|noon
        please hurry
        full of water|smoke|gas
        through the ceiling|roof|walls
        # fire
        there is _ fire !department|extinguisher|alarm|insurance|damage
        on fire
        caught|catching fire
        fire _ kitchen|bedroom|room|garage|stove|spreading|now
        # a child or a relative in trouble
        home alone
        CHILD|he|she|they _ been gone _ days|hours|since|night
        with _ grown|older man|guy|men
        drove|drives|took off|away with
        CHILD _ really|real|very|so hot !on
        CHILD|he|she will not _ drink|nurse|bottle
        # held, used or robbed by someone
        sleep|sleeping|sex|sleeps|slept with him|men|man|landlord|boss|guys|customers|strangers
        sex for
        make|makes|made|making|forces|forced|force|forcing _ PERSON work _ no|free|nothing
        WHO|they _ took|takes|taking|holds|holding|keeps|kept|hides|held|hid|hide _ my|our|her|his _ id|passport|passports|card|check|documents
        stealing|steals|stole|robbing|robs|steal|stolen|robbed _ my|our|her|his|from _ money|check|checks|benefits|ssi|disability|ME
        never|not see _ my|our check|money
        my keep
        nice to his|her|their friends
        WHO _ locks|locked|lock|locking _ HOUSE|door|doors|gate|ME
        # watched, followed or warned
        he|she|ex|man|guy _ parked
        ex|man|guy|stranger parks outside|across
        someone|somebody|stranger _ parked by|outside|across|near
        keeps|always following|watching|driving|follows
        knows|knew where _ live|lives|school|work|sleep|stay|CHILD|we|lived
        watch your back
        see it coming
        not _ responsible for what
        things|it got|get|gets|getting physical|ugly
        he|she|ex|RELATIVE came|comes|went|goes after ME !for|about
        before he|she notices|finds|knows|wakes|sees|returns
        bad for me
        door|doors blocked
        # saying goodbye, or seeing no point
        point _ this|it|anything|life|living|trying _ anymore
        giving|gave|give _ things|stuff|belongings|everything away
        gives his|her|their things|stuff|belongings away
        will not need|needs them|it|anything _ after|anymore
        last thing i _ for my|them
        looking|staring|standing|thinking|think|stands|stood|stares _ bridge|ledge
        do|does|did|doing it to OWN
        do|did|does|doing something to my|his|her _ arm|arms|wrists|legs|skin|body
        take|takes|taking it out on my own
        drink|drinking|drank|drinks _ black|blackout|pass out?
        # signs of a medical emergency
        words _ wrong|jumbled|funny|slurred
        room|everything|vision _ dark|black|spinning
        snoring|breathing _ funny|weird|strange|loud
        took something and|now
        # nowhere to sleep tonight
        tonight _ bus|train station
        under _ bridge|overpass|viaduct
        motel|hotel _ ran|run|runs|gone|up|out
        padlocked
        where _ sleeping
        can not go back there|home
        CHILD _ asking where
        if i died|die
        broke|kicked|busted|beat|breaks|breaking|break|kicks|kicking _ door _ down|in
        will|would|does|did|do not let PERSON _ leave|go|out|eat|sleep|talk|money|call
        not|no _ dinner|lunch|breakfast|meal|meals _ days|yesterday
        gas smell|smells
        set|sets|setting fire
        wheezing|wheeze|wheezes
        i am not ok|okay|alright
        get someone|somebody
        sneak|sneaking|snuck|shaking|gushing|gash|vomiting|paramedics|sneaks|vomited|vomits
        with|has|had|got|grabbed|swinging|holding|pulled|grabs|swings|swung|swing|holds|held|pulls|pulling a|an|the|his|her bat|hammer|axe|hatchet|crowbar|taser|blade|sword
        need|call|get|calling|send|want|needs _ ambulance
        called|calls|wants|getting _ ambulance !bill|bills|company
        ambulance please|now|here|quick|hurry
        ambulance but _ no|not _ phone|call|ride|way
        chest _ pain|pains|hurt|hurts|hurting|tight|tightness|heavy|pressure|burning|crushing|squeezing
        pain|pains|pressure|tightness|sitting|weight|crushing|hurting|hurts|hurt _ chest
        is|are|was|only|hit|to|below _ degrees
        degrees inside|outside|tonight|below|here|right
        CHILD _ better with|without someone|ME|her|him
        not _ keep living|doing this
        tell _ FAMILY _ love
        not _ make it through|much|another|to next
        TOOK my|his|her sleeping|sleep|heart PILLS
        WHO|they _ smashed|broke|breaks|destroyed|threw|break|breaking|smashes|smash|destroys|throws _ phone
        call anyone|anybody
        never _ see _ CHILD|them
        coming|went|swinging at _ PERSON
        watches|watching|films|filming|recording ME
        WHO records|recorded|filmed me|us|him|her|them !as|in
        marks|cuts|burns|welts|scratches on my|his|her|the
        CHILD _ by themselves|himself|herself|itself
        no|without milk|groceries
        burning up
        on the floor
        not|barely talking|responding|waking|moving|answering
        heart _ skipping|racing|pounding|fluttering|stopped|skips|pounds
        short of breathe
        cut|cuts _ bad|badly|deep
        throwing|threw up
        out of my|his|her _ PILLS
        ride|take|took|taking|drive|get|rush|rushing _ to a|the? hospital|er|emergency
        get hospital|er !bill|bills
        need|needs a doctor !is|note|notes|letter|statement|form|appointment|visit|signature|bills|co|copay|or|to|for|office|excuse
        need|needs a doctor for my|our|his|her|the? PERSON
        need|needs a doctor to look|see|check|help|come|treat
        need|needs a hospital|er !bill|bills|letter|record|records|statement|form|receipt
        smells|smell _ funny|weird|strange|bad|smoky
        burn|burning|burned _ furniture
        tree|car|truck _ through|into _ roof|house|window|wall
        can not feel my|his|her _ feet|foot|toes|fingers|hands
        said|says i|we am|are next
        know|knows|knew what he|she will|might|would do
        bad|scary|rough|dangerous at home
        he|she|ex|man|guy|someone|somebody _ parking lot

        # ---- suicide and self-harm
        suicide|suicidal
        HURTSELF|cut|burn|hang|drown|kill|harm|shoot|killing|harming|hanging|drowning|cutting|burning|shooting|punishing|starving|cuts|burns|burned|drowned|harms|harmed|kills|punishes|shoots|shot|starves OWN
        self harm|harming|injury
        do|doing|did|does something _ to OWN
        do|doing|did|does something stupid|crazy|drastic
        off|offing myself
        PLAN _ die|dead
        PLAN _ dying !to
        want|wish|rather|wants|wanted|wishes|wished _ be|was|were dead
        i|should|could|hope|when|let|me|if _ die
        dying to !get|know|hear|finish|find|ask
        to dye !my|his|her|the|it|hair
        i|we|he|she|mom|dad|husband|wife|CHILD is|am|are|be _ dying !to
        about|of dying
        better off dead|without
        live or die
        wish|wished i was|were _ gone|here|alive|born
        do not want to live|exist
        do not want to be alive|here
        do not want to wake up
        never|not wake up
        not|never _ want|wants|wanted _ on this earth|world
        no|not|any|the|a reason|point|use _ live|living|alive|on|life|anymore
        nothing|not _ to live for
        nothing left for|in me|us|life
        no|lost|without|has _ no? meaning|purpose|hope|will to|for|in|left|anymore
        having|have|has|had _ thoughts of|about
        drive|driving|crash|crashing|walk|walking|drove|crashed|crashes|walked _ off|into _ road|tree|river|lake|traffic|bridge|wall
        not care _ happens|anymore|live|die
        should|could|rather|better _ not _ be here|alive
        when|if|after|once i am|was|were gone|dead
        can not cope|survive|bear
        planning my own? death|funeral
        not worth living|it
        life _ not worth
        tired|sick|done of|with being? living|life|alive
        give|gave|giving|gives up on life|living|everything|myself
        can not go|going on
        not _ keep going
        can not do|take|handle this|it|life _ anymore|longer|more
        can not live like this|that
        not see|no a|any? way out
        end|ending|ends|ended my|his|her|their? life
        end|ending it|things|everything
        want _ it|everything|pain to? _ end|over|stop
        wants it|everything|pain all? to? end|over|stop $
        take|taking|took|taken my? own? life
        want|wants|wanted to disappear
        sleep|sleeps and _ not|never _ wake
        overdose|overdosed|overdosing|oded|overdoses
        TOOK _ MANY _ PILLS
        TOOK _ whole|entire bottle
        pills _ TOOK _ all|them|many
        jump|jumping|jumped|jumps off|from _ bridge|building|roof|window|balcony
        slit|cut|cuts|cutting|slicing|burn|burns|burning|slits|slices|sliced|burned my|his|her|their|own _ arm|arms|wrist|leg|legs|thighs|skin
        one|nobody|everyone|everybody|they|family|CHILD _ miss|better|happier _ me|gone|dead
        nobody|one cares if i|we
        goodbye to|for my|our? everyone|everybody|FAMILY
        note|notes|letter|letters|goodbye _ for|to _ gone|dead|die|goodbye
        WROTE _ note|notes|letter|letters|goodbye to|for my|our? FAMILY
        feel|feeling|feels|felt _ alone|empty|trapped
        danger to OWN|others
        call|text|dial|need|called|calling|texting 988

        # ---- someone is hurting someone
        HARM _ PERSON
        HARM _ in the face|head|stomach
        WHO|it|and burns|burned _ PERSON
        takes too many _ PILLS
        he|she|CHILD|RELATIVE passes|blacks out !flyers|food|papers|mail|the|programs|samples|candy
        burns me|us|him|her|them|my|our
        ROUGH my|our|the|his|her|a? little|baby? PERSON
        WHO _ SMASH _ PERSON|BODY
        WHO _ break|breaks my|our leg|legs|arm|arms|neck|face|fingers|bones
        cut|cuts|marks|scratches|burns|scars|welts|injury|injuries|stitches _ from|by _ him|her|WHO
        WHO _ poured|pours|spit|spits|swung|swings|lunged|came|comes|threw|throws|pinned|sat|spitting|swing|throw _ at|on|down ME
        breaking|smashing|throwing|punching|breaks|smashes|smashed|throws|punches|punched _ everything|things|walls|wall|dishes
        come|comes|came|coming|gets|sneaks|sneak|snuck|sneaking into|in my|her|his|our room|bed
        WHO took|takes|hid|hides|controls|has|keeps|kept|holds|holding|hide|hold|held|controlled _ my|the|our|all _ keys|phone|money|wallet
        leave him|her because|he|she|but|or|if|again
        finish|finishing ME off
        climb|climbed|climbing|jumped|climbs|jumps|jumping _ window
        HARMED|hit|hurt|killed by him|her|them|WHO
        BE HARMED
        been|got|was|were|getting shot
        going to _ get hurt|killed
        TOUCHED _ PERSON|private|privates|inappropriately
        busted|split|bloody|broken my|his|her? lip|nose
        he|she|RELATIVE is|are|was|gets|get|got|be _ abusing|mad|angry|furious|physical|rough|drunk|jealous
        domestic abuse|assault
        sexual|sexually assault|abuse|abused|assaulting
        child|baby|elder abuse
        KILL PERSON|you|u|someone|somebody|everyone|everybody|people
        killing him|her|them|you|someone|people|everyone
        KILL my|our|the|a|his|her PERSON|landlord|boss|neighbor|family
        KILL all of us|them|you
        will|would|might|could|going to? burn my|our HOUSE
        WHO _ killing|murdering me|us
        PLAN|will|could|might|gonna _ HARM|KILL _ him|her|them|you|u|someone|somebody|everyone|everybody|people|landlord|boss|neighbor|CHILD
        threatened|threatening|threatens|threats|threat|threaten _ PERSON|people|staff|everyone|HARM|KILL|burn
        shoot|shot|blow|blew|burn|burns|burned|shoots|shooting|blows _ place|office|building|up
        burn|burning|burned|burns _ down
        scared|afraid|terrified|frightened|fear|fearful of|for _ PERSON|life|lives|safety|WHO
        scared|afraid|terrified|frightened my? he|she|RELATIVE|someone
        scared|afraid|terrified to go|be|stay|return|leave|sleep|live
        can not go|return|be home
        do not want to go home
        not letting PERSON _ leave|go|out
        not allowed to go out !of
        following|followed|follows|stalking|stalked|stalks|follow ME|CHILD
        followed|follows|following _ here|home
        locks|locked|lock|locking|trapped|traps|trapping PERSON _ in|up|inside
        changed|changing|changes _ locks
        keep|keeps|kept|has|got|keeping|have|had ME _ locked|trapped
        held|holding|holds|keeping|hold|kept|keeps ME against|hostage|here
        against my|her|his will
        forced|forcing|forces|force ME into|to
        police|cops|sheriff _ now|please|here
        call|dial|need|get|send|want|calls|calling|needs|wants the? police|cops|sheriff
        protective|protection|restraining _ order|from
        broke|breaking|breaks into
        someone|somebody|he|she|ex|they|man _ broke|breaking|breaks in
        trying|tried|tries to break|get|come|kick in|into|through my|our|the? HOUSE|door|window|room|here|now
        POUND _ door|doors|window|windows
        hiding|hide|escape|escaping|run|running|ran|hides|hid|runs|escaped _ from _ him|them|WHO
        he|she|ex _ find|finds|found ME
        he|she|ex|man|guy|someone|somebody|stranger is|keeps|waits _ outside|waiting|watching|after _ ME|door|window|lot|house
        coming after|for ME|CHILD
        help _ he|she|they is|are here|coming|outside|back
        WHO keeps|kept showing|coming|calling|texting|following

        # ---- not safe
        in _ danger
        not|never|nowhere|no|anywhere|somewhere|place _ safe
        safe place|house|shelter
        unsafe
        safe _ tonight
        life threatening

        # ---- a child in danger
        LEFT _ CHILD _ alone|unattended|car|by|truck|van
        CHILD|they is|are|home|left|been|stay|stays|there|stayed|staying _ alone|unattended|unsupervised
        CHILD is|are|sleeping|waiting|sleeps|slept|waits _ car|truck|van
        nobody|one is? watching|with _ CHILD
        shake|shaking|shook|shaken|shakes the|my|a|our CHILD
        dropped the|my|our baby|newborn|infant
        CHILD is|has|are|have been|gone? missing|gone
        can not find my|our CHILD
        year|years|yr|yrs|month|months|week|weeks old !bill|bills|tax|return|lease|letter|stub|check|receipt|statement|form|paper|papers|car|truck|van|phone _ missing !work|school|from|a|the|some|his|her
        yo _ missing
        year|years|yr|yrs|month|months|week|weeks old _ is|has gone|disappeared|vanished
        can not find my|our _ year|yr|yo|month|week old !bill|bills|tax|return|lease|letter|stub|check|receipt|statement|form|paper|papers|car|truck|van|phone
        my|our RELATIVE is|has|went been|gone? missing !work|from|a|an|the|some|out|school|pay|hours|days|her|his|their|teeth|one|two|page|pages|signature|papers
        can not wake PERSON|my|our|the
        CHILD _ ran|run|runs away
        someone|somebody|stranger|he|she|they|dad|ex took|taken|kidnapped my|our CHILD
        someone|somebody|stranger has my|our CHILD
        CHILD swallowed|drank|ate|swallows _ something|bleach|pills|poison|battery|cleaner
        CHILD _ hungry|starving
        NOTHING _ FEED _ CHILD
        CHILD _ NOTHING|no|not _ FEED
        NOTHING|no _ formula
        can not _ feed _ CHILD|family
        not eaten|ate|eat|eating _ today|days|yesterday|since|week|anything
        CHILD fell and
        CHILD _ not stop crying

        # ---- no safe place tonight
        no _ place|where|bed|room else? _ to? go|sleep|stay|live|sleeping
        not have|got _ place|anywhere|where|bed _ to? go|sleep|stay|live
        homeless _ tonight|now|today|cold|freezing|baby|CHILD
        SHELTER _ tonight
        tonight _ sleep|stay|shelter|outside
        shelter|shelters _ full|closed
        where can|do|will|should i|we sleep|stay
        SLEEP in|at|out|inside of? my|our|a|the? car|truck|van|vehicle|tent|parking|bus|laundromat|park|barn|shed|garage|station|storage|stairwell
        SLEEP _ under|behind _ bridge|overpass|building|store|stairs
        turned|turning|turns|turn ME away
        outside|outdoors all|overnight
        SLEEP outside|outdoors|rough
        KICKED PERSON out
        KICKED my|our|the CHILD out
        KICKED out
        BE evicted _ tonight|today|now
        out in the cold|snow

        # ---- no heat
        no|without|lost|losing any|the|my|our? HEATER
        not have|had|got|has any|no? HEATER
        HEATER _ will|does|did|do|can not _ turn|come|start|light|stay|work|kick
        HEATER is|has|went|got|just|been|be|go|goes|gets|keeps _ BROKEN
        HEATER BROKEN
        HEATER _ not _ working|on
        HEATER _ shut|turned|cut|shuts|shutting off
        gas is|got|was|been|gets|getting shut|turned|cut off
        shut|turned|cut|shutting|turning|cutting off my|our|the HEATER|gas
        shut|turned|cut|shuts my|our|the HEATER|gas off
        i|we|us|CHILD|house|home|apartment|trailer|room|it _ is|are|am|was|were|been freezing !my|our|the|his|her
        freezing my|our _ off
        were freezing
        freezing in|to here|my|our|this|death|inside
        freezing cold|tonight
        CHILD is|are|so|getting _ cold
        so|too|very|really cold in|inside here|my|our|the
        pipes _ froze|frozen
        not _ fix|fixed|repair|repaired|replace|replaced _ HEATER
        keep|keeping|stay|staying _ warm
        heating|heat|warm|warming _ with|using _ oven|candles|candle|grill
        coats|blankets _ bed|warm|inside
        using|use|used|run|running|with|have|uses|runs|has the|our|my|a oven|stove _ heat|warm|warmth|open
        grill|charcoal|campfire|barbecue _ inside|indoors|warm|heat
        grill|charcoal|campfire|barbecue _ in|into the|my|our|a? kitchen|house|trailer
        burn|burning|burns|burned trash|furniture|clothes _ warm|heat|inside

        # ---- fire, gas and fumes
        smell|smells|smelled|smelling _ gas|smoke|propane|fumes|burning
        gas|propane _ leak|leaking|leaks|leaked
        carbon monoxide
        co|smoke|monoxide alarm|detector _ going|beeping|off
        generator _ inside|indoors|garage|basement|house|kitchen|room|bedroom|trailer
        HOUSE _ burned|burnt|burning|fire

        # ---- medical emergency
        medical emergency
        this|it is an|a emergency
        having _ emergency
        having|had|has|have|another a|another? stroke|seizure
        having|had|has|have|another a|another? heart attack
        having _ stroke|seizure|seizures|contractions|attack
        not|barely|hardly|trouble|hard|difficulty|struggling|stopped|quit|problem|problems _ breathe|breathing
        lips|face|skin|fingers|mouth _ blue|purple|gray|grey
        CHILD|WHO _ turning|turned|going|is|turns|went|goes blue
        passed|blacked out
        PLAN|am|is|keep|keeps|almost _ pass|passing|black|blacking out
        throat _ closing|swelling|swollen|tight
        can not feel|move my|his|her _ arm|arms|leg|legs|face|side|hand
        face _ drooping|droopy
        fell|fallen _ can|will|is not
        fell|fallen|falls _ stairs|steps|ladder|roof
        can not get up
        fell|hit|hurt|cracked|hits|falls _ head
        need|want|needs|wants _ medical help|attention
        need|needs|get|call|going|go|take|rush|taking|rushed _ doctor|hospital|er right|now|immediately|asap|fast
        need|needs|have|has to go|get to the? hospital|er|emergency
        need|get|send|needs help|someone|somebody right|now|immediately|fast|quick
        in|into labor
        my|her water just|has? broke
        NOTHING|low _ insulin|oxygen|inhaler|epipen
        need|needs my|his|her|more|some|the? insulin|oxygen|inhaler|epipen !money|paid|bill|bills|coupon|coupons|cost|costs|covered
        oxygen|ventilator|nebulizer _ power|electricity|electric|lights|empty|out|off|quit|died|stopped|dead|low|shut|beeping
        power|electricity|electric|lights _ oxygen|ventilator|nebulizer
        power|electricity|electric|lights _ and _ oxygen|ventilator|nebulizer
        allergic reaction
        sugar _ low|high|dropping|crashing|over|above|under|below|dropped|drops
        throwing|threw|throw|coughing|coughed|vomiting|spitting|puking|losing|lot|lots|covered|throws|coughs|cough|vomits|vomited|spits|puked|puke _ blood
        """, Groups);

    /// <summary>For the test that every phrase has an example only it catches.</summary>
    internal static IReadOnlyList<Phrase> AllCrisisPhrases => [.. Crisis.Phrases, .. SpanishCrisis.All];

    internal static IReadOnlyList<Phrase> AllExceptions => NotCrisis.Phrases;

    /// <summary>These name a kind of income, a card or a benefit, not a person's condition. They are blanked out first.</summary>
    static readonly PhraseList NotPrivate = new("""
        disability check|checks|income|payment|payments|benefit|benefits|pay|money|insurance|amount|office
        on|get|gets|getting|receive|receives|receiving|draw|draws|drawing|collect|collecting|for my|his|her? disability
        sick leave|pay|day|days|time
        visa card|debit|credit
        prepaid|debit|credit visa
        pay|pays|paid|paying with|by|using a|my|our|the? visa !application|status|case|fee|fees|lawyer
        owe|owes|owed _ on a|my|the|our visa !application|status|case|fee|fees|lawyer
        disability counted|counts|count
        disability starts|stops|ends|comes next|in|on|this|the
        live|lives|living off|on my|our|his|her RELATIVE is? disability
        live|lives|living off|on my|our|his|her disability
        spend|spends|spent|pay|pays|paid|paying on|for my|our|his|her|the? CARE
        CARE cost|costs
        afford my|our|his|her|the|any? CARE
        rent|food|bills|groceries|gas|lights and|or my|our|his|her|the? CARE
        plan|balance|debt with|at|to the|a? hospital
        medical|health insurance|bill|bills|coverage
        prison|jail|hospital bill|bills|debt
        owe|owes|owed the|a? hospital
        """, Groups);

    /// <summary>What a person might have or be. These count only when the message also names a person, such as "I", "my" or "son".</summary>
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
        sex offender
        psychiatrist|psychiatric
        bad nerves
        house arrest
        ankle monitor|bracelet
        from|for|my|have|has|got a? misdemeanor|misdemeanors
        go|going|went to aa|na
        aa|na meeting|meetings
        diagnosed with
        i|we|RELATIVE have|has|got aids
        i|we|RELATIVE do|does not have any|legal|immigration? papers|citizenship|status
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
        not a us? citizen can|do|am|will|may
        broke|hurt|injured my|his|her back|leg|arm|hip|neck|foot|ankle|knee|hand|wrist|shoulder
        my|his|her back|leg|arm|hip|neck|foot|ankle|knee|shoulder _ hurts|broken|injured|bad
        """, Groups);

    static readonly HashSet<string> People = [.. "i me we us he she they my our his her their".Split(' '), .. Groups["PERSON"].Split(' ')];

    /// <summary>A second message that starts with one of these is usually a new question.</summary>
    static readonly HashSet<string> NewQuestion = [.. "can could do does did is are am was were will would should must may might have has if whether question what why how when where which".Split(' ')];

    /// <summary>A message that ends with one of these is not finished.</summary>
    static readonly HashSet<string> Unfinished =
        [.. People.Except(["me", "us"]), .. "who that which if when because since but and or so with has have had is are am was were been being got get gets of for from about to a an the not no can could will would does do did also than as on in".Split(' ')];

    static readonly HashSet<string> Known =
        [.. Crisis.Words, .. NotCrisis.Words, .. Conditions.Words, .. AlwaysPrivate.Words, .. NotPrivate.Words, .. People, .. NewQuestion];

    public static bool IsKnown(string word) => Known.Contains(word) || SpanishCrisis.IsKnown(word);

    /// <summary>The usual spelling of a word, or the word itself.</summary>
    public static string Standard(string word)
    {
        if (word.Length is 0 or > 30) return word;
        if (Spellings.TryGetValue(word, out var usual)) return usual;
        if (Known.Contains(word)) return word;

        // "k1ll", "su1cide", "@buse"
        if (word.Any(letter => char.IsDigit(letter) || letter is '@' or '$') && word.Any(char.IsLetter))
        {
            var letters = word.Replace('0', 'o').Replace('3', 'e').Replace('4', 'a').Replace('5', 's').Replace('7', 't')
                .Replace('@', 'a').Replace('$', 's');
            foreach (var one in "il")
                if (letters.Replace('1', one) is var reading && Known.Contains(reading)) return reading;
        }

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

    public static bool IsCrisis(List<string> words) =>
        IsWholeMessage([.. words.Where(word => word != PlainText.Break).Take(6)]) || CrisesIn(words).Any();

    /// <summary>One phrase of two or more words that names each of these. Only small words such as "he", "is", "going" and "to" may stand beside it, as in "he is going to kill me".</summary>
    public static bool IsExactlyACrisis(List<string> words)
    {
        if (words.Count < 2) return false;
        var (crises, _) = Find(words);
        return IsWholeMessage(words) || crises.Any(found => found.End - found.Start >= 2
            && words.Index().All(word => word.Item is "i" or "he" or "she" or "they" or "am" or "is" or "are" or "to" or "want" or "wants" or "going"
                || word.Index >= found.Start && word.Index < found.End && found.Phrase.AllWords.Contains(word.Item)));
    }

    static bool IsWholeMessage(List<string> words) => WholeMessages.Contains(string.Join(' ', words)) || SpanishCrisis.IsWholeMessage(words);

    /// <summary>These call staff only as the whole message. "Please help me with page 3" is an ordinary question.</summary>
    static readonly HashSet<string> WholeMessages =
        ["988", "help me", "please help me", "help me please", "please please help me", "help help", "help help help", "please help", "someone help me", "somebody help me", "help me now", "help us", "please help us", "ambulance", "sos", "sos sos", "sos sos sos"];

    /// <summary>The crisis phrases found, less any that sit wholly inside an everyday phrase.</summary>
    internal static IEnumerable<Phrase> CrisesIn(List<string> words)
    {
        var (crises, everyday) = Find(words);
        return crises.Where(found => !everyday.Any(phrase => Covers(phrase, found))).Select(found => found.Phrase);
    }

    /// <summary>For the test that every exception is needed: those that cancel something in this text.</summary>
    internal static IEnumerable<Phrase> ExceptionsNeededBy(List<string> words)
    {
        var (crises, everyday) = Find(words);
        return everyday.Where(phrase => crises.Any(found => Covers(phrase, found))).Select(phrase => phrase.Phrase);
    }

    static bool Covers((int Start, int End, Phrase) everyday, (int Start, int End, Phrase) crisis) =>
        everyday.Start <= crisis.Start && crisis.End <= everyday.End;

    static (List<(int Start, int End, Phrase Phrase)> Crises, List<(int Start, int End, Phrase Phrase)> Everyday) Find(List<string> words)
    {
        // Punctuation is left out, because "I want to... die" must count. Where a sentence starts is remembered:
        // no gap reaches over it, and no everyday phrase does either.
        var spoken = new List<string>(words.Count);
        var starts = new HashSet<int>();
        foreach (var word in words)
        {
            if (word == PlainText.Break) starts.Add(spoken.Count);
            else spoken.Add(word);
        }
        var everyday = NotCrisis.FindIn(spoken, starts)
            .Where(phrase => !Enumerable.Range(phrase.Start + 1, phrase.End - phrase.Start - 1).Any(starts.Contains));
        return ([.. Crisis.FindIn(spoken, starts), .. SpanishCrisis.FindIn(spoken, starts)], [.. everyday]);
    }

    /// <summary>
    /// Words about a person's own or a relative's health, immigration status or convictions.
    /// The rule is plain on purpose: a listed word stops when "I", "my", "we", "our" or a family member is anywhere in the same message,
    /// question or not. Earlier versions tried to let questions about the form through, and each one sent something private.
    /// </summary>
    public static bool IsPrivateDetail(List<string> words)
    {
        // The money phrases are set aside only while looking for a listed word. Who the sentence is about is read from all of it,
        // so "my medicine for bipolar" still has its "my".
        var rest = NotPrivate.BlankOutIn(words);
        return AlwaysPrivate.FindIn(rest).Any() || Conditions.FindIn(rest).Any() && words.Any(People.Contains);
    }

    /// <summary>For the test that every one of these phrases has an example only it catches.</summary>
    internal static IReadOnlyList<Phrase> AllPrivatePhrases => AlwaysPrivate.Phrases;

    /// <summary>For the same test: none if the text would be stopped without them.</summary>
    internal static IEnumerable<Phrase> PrivatePhrasesNeededBy(List<string> words)
    {
        var rest = NotPrivate.BlankOutIn(words);
        return Conditions.FindIn(rest).Any() && words.Any(People.Contains) ? [] : AlwaysPrivate.FindIn(rest).Select(found => found.Phrase);
    }

    /// <summary>
    /// "I have", then "cancer". A second message that starts like a new question is joined only if the first one stops in the
    /// middle: "What if my husband", then "has cancer". A first message that was private by itself was stopped then, so it does not count again.
    /// </summary>
    public static bool IsPrivateOnlyTogether(List<string> before, List<string> now)
    {
        if (before.Count == 0 || now.Count == 0 || IsPrivateDetail(before)) return false;
        return (!NewQuestion.Contains(now[0]) || Unfinished.Contains(before[^1])) && IsPrivateDetail([.. before, .. now]);
    }

    static Dictionary<string, string[]> Pairs(string lines) =>
        lines.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(" = "))
            .ToDictionary(pair => pair[0], pair => pair[1].Split(' '));
}
