namespace AidFormHelper.Check;

/// <summary>
/// Finds numbers that could belong to a person, in digits or in words, however they are spaced.
/// It first sets aside what is plainly money, a date, a time or a list of lines or ages.
/// When a number could be either, it counts as private.
/// </summary>
sealed class NumberFinder
{
    readonly record struct Token(string Text, bool IsNumber, string Gap);

    /// <summary>A stretch of tokens that makes one number. Doubtful: ordinary only if no loose number touches it.</summary>
    sealed record Item(int First, int Last, string Digits, bool Ordinary, bool Doubtful = false, bool WasDoubtful = false);

    /// <summary>Loose numbers that follow each other with nothing but spaces, signs or words like "dash" between them.</summary>
    sealed class Run(Item first)
    {
        public List<Item> Items { get; } = [first];
        public int First => Items[0].First;
        public int Last => Items[^1].Last;
        public int Length { get; private set; } = first.Digits.Length;

        public void Add(Item item)
        {
            Items.Add(item);
            Length += item.Digits.Length;
        }
    }

    public static readonly Dictionary<string, int> Months = MakeMonths();

    static readonly Dictionary<string, int> Ones = Numbered(0,
        "zero one two three four five six seven eight nine",
        "oh won tow thre foru fiv sixe sevin eigth nien",
        "nought oen twoo tree fuor fife siks sevn eght nin");
    static readonly Dictionary<string, int> Teens = Numbered(10,
        "ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen",
        "tenn elevin twelv thirten forteen fiveteen sixten seventen eightteen ninteen");
    static readonly Dictionary<string, int> Tens = Numbered(2,
        "twenty thirty forty fifty sixty seventy eighty ninety",
        "twenny thirdy fourty fivty sixtey seventey eightty ninty");

    static readonly HashSet<string> SpokenSeparators =
        Set("dash dashes hyphen space dot point slash comma then minus um uh oh");
    static readonly HashSet<string> Fillers = Set(
        "and then next followed by plus um uh the rest is are its it last middle second other part ones ending ends finally digits numbers here heres that thats was");
    static readonly HashSet<string> NotANumberBeforeOne = Set("no which this that any each every some the another other");

    static readonly HashSet<string> SocialWords = Set(
        "ssn ssns ssnumber social socials socail soical socal sosial soshal socila scoial sociel soial socia socialsecurity soc ss sosh");
    static readonly HashSet<string> NotAboutTheNumber = Set("worker workers services media work");
    static readonly HashSet<string> StrongWords = Set("ssn ssns ssnumber number numbers num nbr digits digit ends ending pin");
    static readonly HashSet<string> OtherIds = Set(
        "account accounts acct accnt acount card cards license licence licens lisence liscense routing passport id pin medicaid medicare visa mastercard itin ein ebt serial alien uscis");
    static readonly HashSet<string> Designators = Set("number numbers num nbr no pin ending ends digits last itin ein");
    static readonly HashSet<string> MoneyWords = Set(
        "rent income pay pays paid paying earn earns earned make makes made owe owes owed bill bills cost costs wages wage salary check checks payment payments benefit benefits deposit spend spent balance total amount");
    static readonly HashSet<string> GetWords = Set("get gets got getting receive receives received draw draws bring brings collect collects");
    static readonly HashSet<string> PerWords = Set("a per every each monthly weekly yearly annually month week year dollars bucks");
    static readonly HashSet<string> YearWords = Set("in since for during until till by year from before after tax");
    static readonly HashSet<string> TimeSpans = Set("month months week weeks year years day days job jobs address addresses pay paychecks checks stubs bills payments pages questions lines");
    static readonly HashSet<string> LineWords = Set("line lines page pages question questions item items box boxes section sections row rows number numbers step steps");
    static readonly HashSet<string> AgeWords = Set("age ages aged kid kids child children son sons daughter daughters grade grades grandkids grandchildren years");
    static readonly HashSet<string> EverydayLetters = Set("am pm st nd rd th x ft br bd ba k p a o");

    readonly List<Token> tokens = [];
    readonly List<Item> items = [];
    readonly List<Run> runs = [];
    readonly bool talksAboutIds;
    readonly bool hasIdShape;

    /// <param name="plain">Text that has been through PlainText.From.</param>
    public NumberFinder(string plain)
    {
        ReadTokens(plain);
        talksAboutIds = MentionsSocial || tokens.Any(token => OtherIds.Contains(token.Text));
        ReadItems();
        ReadRuns();
        hasIdShape = plain.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries).Any(IsIdShaped);
    }

    /// <summary>The question box: seven digits in a run, an ID, or four digits near words such as "social".</summary>
    public bool HasPrivateNumber() =>
        hasIdShape || runs.Any(run => run.Length >= 7 || IsNearIdWords(run, needsStrongWord: false)) || IsSpreadOut();

    /// <summary>
    /// Ordinary form boxes: like the question box, but a written-out phone number or an Indiana ZIP+4 is fine,
    /// and "social security" with an amount is an ordinary answer.
    /// </summary>
    public bool HasPrivateNumberForForm() =>
        hasIdShape
        || runs.Any(run => run.Length >= 7 && !IsPhoneOrZip(run) || IsNearIdWords(run, needsStrongWord: true))
        || IsSpreadOut();

    /// <summary>A number begun in one question and finished in the next.</summary>
    public static bool IsSplitOver(NumberFinder before, NumberFinder now)
    {
        if (now.runs.Count == 0) return before.runs.Count > 0 && now.MentionsSocial && now.tokens.Count <= 8 && before.IsMostly4To6Digits;
        if (before.MentionsSocial && now.IsMostly4To6Digits) return true;
        if (before.runs.Count == 0) return false;

        var (last, first) = (before.runs[^1], now.runs[0]);
        var together = last.Length + first.Length;
        var endsThere = before.OnlyFillersBetween(last.Last + 1, before.tokens.Count);
        var startsHere = now.OnlyFillersBetween(0, first.First);
        if (endsThere && startsHere) return together >= 7;

        // With other words around, only a number that comes out exactly like an SSN and is talked about as one.
        return together == 9 && (last.Length is 3 or 5)
            && (before.TalksAboutDigits || now.TalksAboutDigits);
    }

    bool MentionsSocial => Enumerable.Range(0, tokens.Count).Any(at => IsSocial(at) || IsLastFour(at));

    bool TalksAboutDigits => talksAboutIds || tokens.Any(token => token.Text is "digits" or "digit" or "rest" or "starts" or "begins" or "ends");

    bool IsMostly4To6Digits =>
        runs is [{ Length: >= 4 and <= 6 } only] && tokens.Count - (only.Last - only.First + 1) <= 4
        && !IsMoney(only) && !IsYear(only);

    // ---- Reading the text ----

    void ReadTokens(string plain)
    {
        var gapFrom = 0;
        var at = 0;
        while (at < plain.Length)
        {
            if (!char.IsLetterOrDigit(plain[at])) { at++; continue; }
            var start = at;
            while (at < plain.Length && (char.IsLetterOrDigit(plain[at])
                || plain[at] == '\'' && at + 1 < plain.Length && char.IsLetter(plain[at + 1]))) at++;
            var gap = plain[gapFrom..start];
            var chunk = plain[start..at].Replace("'", "");
            gapFrom = at;

            // "l23-45-67O9": letters that look like digits, among digits.
            var digits = chunk.Count(char.IsAsciiDigit);
            if (digits > 0 && digits < chunk.Length && chunk.All(letter => char.IsAsciiDigit(letter) || letter is 'o' or 'l' or 'i'))
                chunk = chunk.Replace('o', '0').Replace('l', '1').Replace('i', '1');

            for (var from = 0; from < chunk.Length;)
            {
                var isNumber = char.IsAsciiDigit(chunk[from]);
                var to = from;
                while (to < chunk.Length && char.IsAsciiDigit(chunk[to]) == isNumber) to++;
                tokens.Add(new Token(chunk[from..to], isNumber, from == 0 ? gap : ""));
                from = to;
            }
        }
        tokens.Add(new Token("", false, plain[gapFrom..])); // an end mark, so looking ahead is always safe
    }

    void ReadItems()
    {
        for (var at = 0; at < tokens.Count;)
        {
            var item = tokens[at].IsNumber
                ? ReadMoney(at) ?? ReadDate(at) ?? ReadTime(at) ?? ReadList(at) ?? ReadGrouped(at)
                    ?? new Item(at, at, tokens[at].Text, false)
                : ReadNumberWords(at);
            if (item is null) { at++; continue; }
            items.Add(item);
            at = item.Last + 1;
        }

        // "$1,200" is always money. "12-25-1990" touching more digits might be part of something longer.
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var touches = index > 0 && IsLoose(items[index - 1]) && items[index - 1].Last + 1 == item.First
                || index + 1 < items.Count && IsLoose(items[index + 1]) && item.Last + 1 == items[index + 1].First;
            if (item.Doubtful && touches) items[index] = item with { Ordinary = false, WasDoubtful = true };
        }

        // Only numbers that were loose from the start count, so one stray digit cannot undo a whole row of dates.
        static bool IsLoose(Item item) => !item.Ordinary && !item.WasDoubtful;
    }

    string TextAt(int at) => at >= 0 && at < tokens.Count ? tokens[at].Text : "";

    string GapAt(int at) => at >= 0 && at < tokens.Count ? tokens[at].Gap : "";

    bool IsNumberAt(int at) => at >= 0 && at < tokens.Count && tokens[at].IsNumber;

    string Join(int first, int last) => string.Concat(tokens.Skip(first).Take(last - first + 1).Where(token => token.IsNumber).Select(token => token.Text));

    /// <summary>Follows "1,250" or "1,250.00" and says where it ends.</summary>
    (int Last, int WholeDigits, bool Grouped, bool Cents) ReadAmount(int at)
    {
        var (last, whole, grouped, cents) = (at, tokens[at].Text.Length, false, false);
        while (whole <= 9 && tokens[at].Text.Length <= 3 && IsNumberAt(last + 1) && GapAt(last + 1) == "," && TextAt(last + 1).Length == 3)
        {
            whole += 3;
            last++;
            grouped = true;
        }
        if (IsNumberAt(last + 1) && GapAt(last + 1) == "." && TextAt(last + 1).Length == 2)
        {
            last++;
            cents = true;
        }
        return (last, whole, grouped, cents);
    }

    Item? ReadMoney(int at)
    {
        var (last, whole, grouped, _) = ReadAmount(at);
        if (whole > (grouped ? 9 : 6)) return null;
        // In "000$12$3456" the sign only separates digits.
        var hasSign = GapAt(at).TrimEnd().EndsWith('$') && !(GapAt(at) == "$" && IsNumberAt(at - 1));
        var signAfter = GapAt(last + 1).StartsWith('$') && !(GapAt(last + 1) == "$" && IsNumberAt(last + 1));
        if (!hasSign && !signAfter && TextAt(last + 1) is not ("dollar" or "dollars" or "bucks" or "buck")) return null;

        // "$1200-1500"
        if (hasSign && GapAt(last + 1) == "-" && IsNumberAt(last + 1) && ReadAmount(last + 1) is { WholeDigits: <= 6 } upTo)
            last = upTo.Last;
        return new Item(at, last, Join(at, last), true);
    }

    static bool IsMonth(string text) => text.Length <= 2 && int.Parse(text) is >= 1 and <= 12;

    static bool IsDay(string text) => text.Length <= 2 && int.Parse(text) is >= 1 and <= 31;

    static bool IsFullYear(string text) => text.Length == 4 && int.Parse(text) is >= 1900 and <= 2099;

    Item? ReadDate(int at)
    {
        var (first, second, third) = (TextAt(at), TextAt(at + 1), TextAt(at + 2));
        var gap = GapAt(at + 1);

        if (at > 0 && Months.ContainsKey(TextAt(at - 1)))
        {
            // "January 20, 2026", "Jan 20th 2026", "January 2026"
            if (IsFullYear(first)) return new Item(at, at, first, true, Doubtful: true);
            var yearAt = second is "st" or "nd" or "rd" or "th" ? at + 2 : at + 1;
            if (IsDay(first) && IsNumberAt(yearAt) && IsFullYear(TextAt(yearAt)))
                return new Item(at, yearAt, Join(at, yearAt), true);
        }

        if (IsNumberAt(at + 1) && IsNumberAt(at + 2) && gap is "/" or "-" or "." && GapAt(at + 2) == gap)
        {
            var isDate = (IsMonth(first) && IsDay(second) || IsDay(first) && IsMonth(second)) && (IsFullYear(third) || third.Length == 2)
                || IsFullYear(first) && IsMonth(second) && IsDay(third);
            if (isDate) return new Item(at, at + 2, Join(at, at + 2), true, Doubtful: gap != "/");
        }

        // "12/8"
        if (IsNumberAt(at + 1) && gap == "/" && GapAt(at + 2) != "/" && IsMonth(first) && IsDay(second))
            return new Item(at, at + 1, first + second, true, Doubtful: true);

        // "forms 1040, 1099"
        if (first is "1040" or "1099" && !talksAboutIds && Enumerable.Range(1, 3).Any(back => TextAt(at - back) is "form" or "forms" or "irs" or "ssa"))
            return new Item(at, at, first, true, Doubtful: true);

        // "01/2026"
        if (IsNumberAt(at + 1) && gap == "/" && IsMonth(first) && IsFullYear(second))
            return new Item(at, at + 1, first + second, true, Doubtful: true);

        // "2024, 2025": two years side by side, unless the talk is about IDs
        if (!talksAboutIds && IsFullYear(first)
            && (IsNumberAt(at + 1) && IsFullYear(second) || IsNumberAt(at - 1) && IsFullYear(TextAt(at - 1))))
            return new Item(at, at, first, true, Doubtful: true);
        return null;
    }

    Item? ReadTime(int at) =>
        IsNumberAt(at + 1) && GapAt(at + 1) == ":" && TextAt(at).Length <= 2 && int.Parse(TextAt(at)) <= 23
        && TextAt(at + 1).Length == 2 && int.Parse(TextAt(at + 1)) <= 59 && !(IsNumberAt(at + 2) && GapAt(at + 2) == ":")
            ? new Item(at, at + 1, Join(at, at + 1), true, Doubtful: true)
            : null;

    /// <summary>"1,250" or "950.00" with no dollar sign.</summary>
    Item? ReadGrouped(int at)
    {
        var (last, whole, grouped, cents) = ReadAmount(at);
        return (grouped || cents) && whole <= 6 ? new Item(at, last, Join(at, last), true, Doubtful: true) : null;
    }

    /// <summary>"lines 12, 13, 14 and 15" or "my kids are 10, 12, 14 and 16".</summary>
    Item? ReadList(int at)
    {
        if (talksAboutIds || TextAt(at).Length > 2) return null;
        var numbers = new List<int> { int.Parse(TextAt(at)) };
        var last = at;
        while (numbers.Count <= 40)
        {
            var next = last + 1;
            if (TextAt(next) == "and" && GapAt(next).Trim() is "" or ",") next++;
            var joined = next > last + 1 || GapAt(next).Trim() is "," or "&";
            if (!joined || !IsNumberAt(next) || TextAt(next).Length > 2) break;
            numbers.Add(int.Parse(TextAt(next)));
            last = next;
        }
        if (numbers.Count < 3) return null;

        var before = Enumerable.Range(1, 6).Select(back => TextAt(at - back)).ToList();
        var ascending = numbers.Zip(numbers.Skip(1)).All(pair => pair.First < pair.Second);
        var isList = ascending && before.Any(LineWords.Contains)
            || before.Any(AgeWords.Contains) && numbers.Count <= 12 && (ascending || numbers.Any(number => number > 9));
        return isList ? new Item(at, last, Join(at, last), true) : null;
    }

    /// <summary>"one two three", "twenty-three", "two hundred and five", "double four", or several run together.</summary>
    Item? ReadNumberWords(int at)
    {
        var word = TextAt(at);
        if (word == "") return null;
        if (word.Length > 1 && word.All(letter => letter == 'o') && (FollowsNumber(at) || StartsNumber(at + 1)))
            return new Item(at, at, new string('0', word.Length), false); // "OOO-12"
        if (word is "double" or "triple" && Ones.TryGetValue(TextAt(at + 1), out var repeated))
            return new Item(at, at + 1, new string((char)('0' + repeated), word == "double" ? 2 : 3), false);
        if (word == "o" && (FollowsNumber(at) || StartsNumber(at + 1)))
            return new Item(at, at, "0", false);
        if (word is "oh" or "won" or "tree" or "tow" && !FollowsNumber(at) && !StartsNumber(at + 1))
            return null; // ordinary words unless they sit among numbers
        if (word == "one" && NotANumberBeforeOne.Contains(TextAt(at - 1)) && !StartsNumber(at + 1)) return null;

        var (value, last) = ReadBelowHundred(at);
        if (last < at)
            return ReadGlued(word) is { } digits ? new Item(at, at, digits, false) : null;

        var asDigits = value.ToString();
        if (TextAt(last + 1) is "hundred" or "hundered" or "hunderd" or "thousand")
        {
            var total = 0;
            for (var step = 0; step < 4; step++)
            {
                var unit = TextAt(last + 1);
                if (unit == "thousand") { value = (total + value) * 1000; total = 0; last++; }
                else if (unit is "hundred" or "hundered" or "hunderd") { value *= 100; last++; }
                else break;
                total += value;
                value = 0;
                var next = TextAt(last + 1) == "and" ? last + 2 : last + 1;
                var (more, end) = ReadBelowHundred(next);
                if (end >= next) (value, last) = (more, end);
            }
            asDigits = (total + value).ToString();
        }
        return new Item(at, last, asDigits, false);
    }

    bool FollowsNumber(int at) => items.Count > 0 && items[^1].Last == at - 1;

    bool StartsNumber(int at) =>
        IsNumberAt(at) || Ones.ContainsKey(TextAt(at)) && TextAt(at) is not ("won" or "tree" or "tow")
        || Teens.ContainsKey(TextAt(at)) || Tens.ContainsKey(TextAt(at)) || TextAt(at) is "double" or "triple";

    /// <summary>Last is before the start when there is no number here.</summary>
    (int Value, int Last) ReadBelowHundred(int at)
    {
        if (Tens.TryGetValue(TextAt(at), out var tens))
            return Ones.TryGetValue(TextAt(at + 1), out var ones) && ones > 0 && TextAt(at + 1) is not ("won" or "tree" or "tow")
                ? (tens * 10 + ones, at + 1) : (tens * 10, at);
        if (Teens.TryGetValue(TextAt(at), out var teen)) return (teen, at);
        return Ones.TryGetValue(TextAt(at), out var one) ? (one, at) : (0, at - 1);
    }

    static readonly (string Word, string Digits)[] GluedWords =
        [.. "zero one two three four five six seven eight nine".Split(' ').Select((word, value) => (word, value.ToString())),
         .. "ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen".Split(' ').Select((word, value) => (word, (value + 10).ToString())),
         .. "twenty thirty forty fifty sixty seventy eighty ninety".Split(' ').Select((word, value) => (word, (value + 2).ToString()))];

    /// <summary>"onetwothree", if the whole word is made of number words. A round ten counts as one digit here.</summary>
    static string? ReadGlued(string word)
    {
        if (word.Length < 6 || !GluedWords.Any(number => word.StartsWith(number.Word, StringComparison.Ordinal))) return null;
        var best = new string?[word.Length + 1];
        best[0] = "";
        // Only the length matters later, so long words keep a capped result and stay quick.
        for (var at = 0; at < word.Length; at++)
        {
            if (best[at] is not { } soFar) continue;
            foreach (var (number, digits) in GluedWords)
                if (string.CompareOrdinal(word, at, number, 0, number.Length) == 0)
                    best[at + number.Length] = soFar.Length > 30 ? soFar : soFar + digits;
        }
        return best[word.Length];
    }

    void ReadRuns()
    {
        foreach (var item in items.Where(item => !item.Ordinary))
        {
            if (runs.Count > 0 && item.First - runs[^1].Last - 1 is var between and <= 3
                && Enumerable.Range(runs[^1].Last + 1, between).All(at => SpokenSeparators.Contains(TextAt(at))))
                runs[^1].Add(item);
            else
                runs.Add(new Run(item));
        }
    }

    // ---- Judging the runs ----

    bool OnlyFillersBetween(int from, int to)
    {
        for (var at = from; at < to; at++)
            if (TextAt(at) != "" && !Fillers.Contains(TextAt(at)) && !SpokenSeparators.Contains(TextAt(at))) return false;
        return true;
    }

    /// <summary>"123 and then 45 and the last is 6789": an SSN with small words between its parts.</summary>
    bool IsSpreadOut()
    {
        for (var at = 0; at + 1 < runs.Count; at++)
        {
            if (!AreClose(at)) continue;
            var (a, b) = (runs[at].Length, runs[at + 1].Length);
            if (a == 3 && b == 2 && at + 2 < runs.Count && runs[at + 2].Length == 4 && AreClose(at + 1)) return true;
            var onlyAnd = runs[at + 1].First - runs[at].Last == 2 && TextAt(runs[at].Last + 1) == "and";
            if (!onlyAnd && (a, b) is (5, 4) or (3, 6)) return true;
        }
        return false;

        bool AreClose(int run) =>
            runs[run + 1].First - runs[run].Last <= 6 && OnlyFillersBetween(runs[run].Last + 1, runs[run + 1].First);
    }

    /// <summary>Includes "S.S.N." but not "social worker" or "the social security office".</summary>
    bool IsSocial(int at) =>
        SocialWords.Contains(TextAt(at)) && !NotAboutTheNumber.Contains(TextAt(at + 1)) && TextAt(at + 2) != "office"
        || TextAt(at) == "s" && TextAt(at + 1) == "s" && TextAt(at + 2) == "n";

    bool IsLastFour(int at) =>
        TextAt(at) is "last" or "final" && TextAt(at + 1) is "four" or "4" or "foru" or "fuor" && !TimeSpans.Contains(TextAt(at + 2))
        || TextAt(at) == "last" && TextAt(at + 1) == "for" && TextAt(at + 2) is "digits" or "numbers"
        || TextAt(at) is "four" or "4" && TextAt(at + 1) == "last" && TextAt(at + 2) is "digits" or "numbers";

    bool IsNearIdWords(Run run, bool needsStrongWord)
    {
        if (run.Length is < 4 or > 6) return false;
        if (IsMasked(run)) return true;

        const int near = 8;
        var (from, to) = (Math.Max(0, run.First - near), Math.Min(tokens.Count - 1, run.Last + near));
        int? social = null, other = null;
        var (strong, designated) = (false, false);
        for (var at = from; at <= to; at++)
        {
            var distance = at < run.First ? run.First - at : at > run.Last ? at - run.Last : 0;
            // "last four" may itself be part of the run: "last 4 6789"
            if (IsLastFour(at)) (social, strong) = (Nearer(social, distance), true);
            if (distance == 0) continue;
            var word = TextAt(at);
            if (IsSocial(at)) social = Nearer(social, distance);
            if (StrongWords.Contains(word) || word == "n" && IsSocial(at - 2)) strong = true;
            if (distance <= 5 && OtherIds.Contains(word)) other = Nearer(other, distance);
            if (distance <= 5 && (Designators.Contains(word) || GapAt(at + 1).Contains('#'))) designated = true;
        }

        if (social is { } howNear && (strong || !needsStrongWord))
            return !IsMoneyNearerThan(run, howNear) && !IsYear(run) && (strong || !IsMoney(run) && !IsFormName(run));
        return other is { } otherNear && designated && !IsMoneyNearerThan(run, otherNear) && !IsYear(run);

        static int Nearer(int? known, int distance) => Math.Min(known ?? int.MaxValue, distance);
    }

    /// <summary>"xxx-xx-6789" and "***-**-6789"</summary>
    bool IsMasked(Run run)
    {
        if (TextAt(run.First - 1) is { Length: >= 2 } hidden && hidden.All(letter => letter == 'x')) return true;
        return GapAt(run.First).Count(sign => sign is '*' or '#' or '\u2022' or '\u25cf') >= 2;
    }

    /// <summary>A word like "rent" or "check" stands between the number and the ID word, so the number belongs to it.</summary>
    bool IsMoneyNearerThan(Run run, int distance)
    {
        for (var back = 1; back <= 3 && back < distance; back++)
            if (MoneyWords.Contains(TextAt(run.First - back))) return true;
        return false;
    }

    /// <summary>"I get 1200 from social security", "1200 a month"</summary>
    bool IsMoney(Run run)
    {
        if (PerWords.Contains(TextAt(run.Last + 1))) return true;
        for (var back = 1; back <= 5; back++)
            if (GetWords.Contains(TextAt(run.First - back)) || MoneyWords.Contains(TextAt(run.First - back))) return true;
        return MoneyWords.Contains(TextAt(run.Last + 1));
    }

    /// <summary>"since 2019", but not "ends in 2019"</summary>
    bool IsYear(Run run) =>
        run.First == run.Last && IsNumberAt(run.First) && IsFullYear(TextAt(run.First))
        && (YearWords.Contains(TextAt(run.First - 1)) || Months.ContainsKey(TextAt(run.First - 1)))
        && TextAt(run.First - 2) is not ("ends" or "ending" or "end");

    /// <summary>"my 1099 from social security"</summary>
    bool IsFormName(Run run) =>
        run.First == run.Last && TextAt(run.First) is "1099" or "1040"
        && TextAt(run.First - 1) is "a" or "the" or "my" or "form" or "ssa";

    bool IsPhoneOrZip(Run run)
    {
        var lengths = run.Items.Select(item => item.Last > item.First ? 0 : item.Digits.Length).ToList(); // 0 fits no shape
        if (TextAt(run.First - 1) is "in" or "indiana" && lengths[0] == 5)
        {
            lengths.RemoveAt(0);
            if (lengths is [4, ..] && GapAt(run.Items[1].First) == "-") lengths.RemoveAt(0);
        }
        return lengths is [] or [3, 4] or [3, 3, 4]
            || lengths is [1, 3, 3, 4] && run.Items[^4].Digits == "1";
    }

    /// <summary>One unbroken piece that mixes letters and digits several times, as ID and vehicle numbers do.</summary>
    static bool IsIdShaped(string piece)
    {
        if (piece.Length > 60 || piece.IndexOfAny([':', '/', '$', '@']) >= 0) return false;
        var text = string.Concat(piece.Where(char.IsLetterOrDigit));
        if (text.Length is < 8 or > 20 || text.Count(char.IsAsciiDigit) < 4) return false;
        var (changes, letters, onlyEveryday) = (0, "", true);
        for (var at = 0; at <= text.Length; at++)
        {
            var isLetter = at < text.Length && !char.IsAsciiDigit(text[at]);
            if (at > 0 && at < text.Length && isLetter == char.IsAsciiDigit(text[at - 1])) changes++;
            if (isLetter) { letters += text[at]; continue; }
            if (letters != "" && !EverydayLetters.Contains(letters)) onlyEveryday = false;
            letters = "";
        }
        return changes >= 3 && !onlyEveryday;
    }

    static HashSet<string> Set(string words) => [.. words.Split(' ')];

    static Dictionary<string, int> Numbered(int first, params string[] spellings)
    {
        var values = new Dictionary<string, int>();
        foreach (var spelling in spellings)
            foreach (var (value, word) in spelling.Split(' ').Index())
                values.TryAdd(word, first + value);
        return values;
    }

    static Dictionary<string, int> MakeMonths()
    {
        var months = Numbered(1,
            "january february march april may june july august september october november december",
            "jan feb mar apr may jun jul aug sep oct nov dec");
        months["sept"] = 9;
        return months;
    }
}
