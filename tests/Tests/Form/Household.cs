using AidFormHelper.Form;

namespace AidFormHelper.Tests.Form;

/// <summary>Made-up households. Every name, address and number here is invented.</summary>
static class Household
{
    static readonly string[] First = ["Testy", "Sample", "Pretend", "Example", "Madeup", "Fiction", "Notreal", "Mock", "Trial", "Dummy"];
    static readonly string[] Programs =
        ["housing", "utility-allotment", "food-stamps", "afdc", "other-trustee", "social-security", "va", "eap", "fema", "unemployment", "grants-loans", "other"];

    public static string FirstName(int person) => First[person % First.Length];
    public static string LastName(int person) => $"McTest-{person + 1}";

    /// <summary>A household with answers like real ones. The adults come first among the people.</summary>
    public static AnswerSet Of(int adults, int people, int vehicles = 1, int relatives = 2, int debts = 3, int payments = 5)
    {
        var a = new AnswerSet { Adults = adults };
        a.Write("phone", "(765) 555-0142");
        a.Write("address.street", "1200 North Imaginary Street");
        a.Write("address.apartment", "4B");
        a.Write("address.city", "Wabash, IN");
        a.Write("address.zip", "46992");
        a.Write("address.months", "7");
        a.Write("address.years", "2");
        a.Write("previous-address.street", "88 Pretend Lane");
        a.Write("previous-address.city", "North Manchester, IN");
        a.Write("previous-address.zip", "46962");
        a.Write("previous-address.years", "11");
        for (var i = 0; i < adults; i++) AddAdult(a, i);

        for (var i = 0; i < people; i++)
        {
            a.Write("person.name", $"{FirstName(i)} {LastName(i)}", i);
            a.Choose("person.relationship", i == 0 ? "Yourself" : i < adults ? i % 2 == 1 ? "Spouse" : "Other Adult" : "Child", i);
            a.Write("person.birthdate", i < adults ? $"{i % 12 + 1}/15/{1960 + i}" : $"{i % 12 + 1:00}/02/{2010 + i % 10}", i);
            a.Choose("person.income", i == 0 ? ["Wages", "Support"] : i < adults ? ["Social Security", "Veteran's"] : ["No Income"], i);
            if (i < adults) a.Write("person.amount", i == 0 ? "Wages $820\nSupport $150" : "$640", i);
        }

        a.Write("household.adults", $"{adults}");
        a.Write("household.children", $"{people - adults}");
        a.Write("household.total", $"{people}");
        a.Write("household.income", "$1,610.00");
        a.Choose("temporary", "Yes");
        a.Write("temporary.explanation", "A made-up nephew, two weekends a month");
        for (var i = 0; i < vehicles; i++)
        {
            a.Write("vehicle.type", i % 2 == 0 ? "Car" : "Truck", i);
            a.Write("vehicle.year", $"{2001 + i}", i);
            a.Write("vehicle.make", $"Make {i + 1}", i);
        }
        a.Choose("claims", "No");

        a.Write("lease.adults", $"{adults}");
        a.Write("lease.co-lessee", "Sample McTest-2");
        a.Write("landlord.name", "Pretend Apartments");
        a.Write("landlord.address", "1 Imaginary Plaza, Wabash, IN 46992");
        a.Write("landlord.phone", "765-555-0110");
        a.Write("rent.move-in-date", "05/01/2024");
        a.Write("rent.amount", "$575");
        a.Choose("landlord.related", "No");
        a.Choose("utilities-included", "Yes");
        a.Write("utilities-included.which", "Water, sewer and trash");

        a.Write("maiden-name", "Notreal");
        for (var i = 0; i < relatives; i++)
        {
            a.Write("relative.name", $"Relative McTest {i + 1}", i);
            a.Write("relative.address", $"{i + 10} Made-up Road, Peru, IN", i);
            a.Write("relative.contact", $"765-555-01{i:00}", i);
            a.Write("relative.help", $"Gave ${i + 20} for gas; maybe", i);
        }
        a.Choose("child-support.ordered", "No");
        a.Choose("child-support.go-to-court", "Yes");
        a.Choose("child-support.receiving", "Yes");
        a.Write("child-support.amount", "$150 a month");
        a.Write("child-support.other-parent", "Mock Trial, 5 Pretend Ct, Marion, IN 46952");
        a.Choose("other-help", "Yes");
        a.Write("other-help.explanation", "The made-up church on Pretend Street paid $60 toward the electric bill in October, "
            + "and a friend lent $40 for groceries in November. Nobody else has helped since then.");
        for (var i = 0; i < debts; i++)
        {
            a.Write("debt.amount", $"${900 + i}", i);
            a.Write("debt.purchased", $"03/{i + 1:00}/2025", i);
            a.Write("debt.creditor", $"Creditor {i + 1}", i);
            a.Write("debt.items", $"Item {i + 1}", i);
            a.Write("debt.value", $"${300 + i}", i);
            a.Write("debt.paid", $"${50 + i}", i);
            a.Write("debt.last-paid", $"11/{i + 1:00}/2026", i);
        }

        for (var i = 0; i < payments; i++)
        {
            a.Write("payment.amount", $"${10 + i}.00", i);
            a.Write("payment.to", $"Pretend Store {i + 1}", i);
            a.Write("payment.date", $"12/{i % 28 + 1:00}/2026", i);
        }
        string[] owed = ["housing", "utilities", "electricity", "gas", "water", "cable", "landline", "sewer", "trash", "other"];
        for (var i = 0; i < owed.Length; i++) a.Write($"owed.{owed[i]}", $"$1{i}1.50");
        a.Choose("bills-in-other-name", "Yes");
        a.Write("bills-in-other-name.explanation", "Electricity, in the name of Example McTest-4");
        a.Choose("reason", ["Not enough income", "Emergency Event"]);
        a.Choose("emergency", "Yes");
        a.Write("emergency.explanation", "The made-up furnace stopped on December 3 and the repair took the rent money. "
            + "The pretend landlord gave until the end of the month. This sentence is here so that the answer runs on to a third line, "
            + "where it can be seen sitting on the line below the other two and not on top of them.");
        a.Write("request", "Help with one month of rent and the electric bill.");
        return a;
    }

    static void AddAdult(AnswerSet a, int i)
    {
        a.Write("name.last", LastName(i), i);
        a.Write("name.first", FirstName(i), i);
        a.Write("name.middle", $"{(char)('A' + i)}", i);
        a.Choose("sex", i % 2 == 0 ? "Female" : "Male", i);
        a.Write("birthdate", $"{i % 12 + 1}/15/{1960 + i}", i);
        a.Choose("housing-status", i == 0 ? "Renting" : "Other", i);
        a.Choose("marital-status", i < 2 ? "Married" : "Single", i);
        a.Choose("income-status", i == 0 ? ["Receiving Income", "Waiting on Income"] : ["No Income"], i);
        a.Choose("employment-status", i == 0 ? ["Currently working"] : ["Laid off", "Trying to find work"], i);
        if (i > 0) a.Write("employment-status.laid-off-date", $"{10 + i % 3}/20/2026", i);
        foreach (var item in new[] { "life-insurance", "other-insurance", "investments" }) a.Choose(item, "No", i);
        a.Choose("cash", "Yes", i);
        a.Write("cash.amount", $"$2{i}", i);
        a.Choose("checking", i % 2 == 0 ? "Yes" : "No", i);
        a.Choose("savings", i % 2 == 0 ? "No" : "Yes", i);
        a.Write("bank.name", $"Pretend Bank {i + 1}", i);
        a.Write("bank.balance", $"${100 + i}.25", i);
        a.Choose("property", "No", i);
        foreach (var job in new[] { "recent-job", "second-job" })
        {
            a.Write($"{job}.employer", $"Mock Factory {i + 1}", i);
            a.Write($"{job}.start-date", $"0{i % 9 + 1}/01/2019", i);
            a.Write($"{job}.ended", $"0{i % 9 + 1}/20/2026", i);
            a.Write($"{job}.reason", "The pretend plant closed its second shift", i);
        }
        if (i == 1)
        {
            a.Write("military.enlisted", "06/01/1985", i);
            a.Write("military.branch", "Army", i);
            a.Write("military.discharged", "06/01/1989", i);
        }
        for (var p = 0; p < Programs.Length; p++)
        {
            var yes = p % 3 == i % 3;
            a.Choose($"aid.{Programs[p]}", yes ? "Yes" : "No", i);
            if (!yes) continue;
            a.Write($"aid.{Programs[p]}.date", $"{p + 1}/{i + 1}/2026", i);
            if (p > 0) a.Write($"aid.{Programs[p]}.amount", $"${p}{i}.00", i);
        }
    }

    /// <summary>
    /// The same words in every written item and every row, with a few rows more than the form has room for.
    /// Items that take one choice get the one at this position. The others get all of them.
    /// </summary>
    public static AnswerSet Everything(FormMap map, string words, int choice = 0)
    {
        var a = new AnswerSet();
        foreach (var field in map.Fields)
        {
            for (var next = 0; next < (field.MaxRows ?? 1) + (field.MaxRows is null ? 0 : 1); next++)
            {
                var row = field.Shared && next == 1 ? 3 : next; // the first adult on the extra page
                if (field.Kind == "text")
                    a.Write(field.Id, field.Format switch { "date" => "08/28/2088", "phone" => "888-888-8888", "number" => "888", _ => words }, row);
                else if (field.Id == "person.relationship")
                    a.Choose(field.Id, field.Choices[row == 0 ? 0 : 1 + choice % 5], row);
                else
                    a.Choose(field.Id, field.OneOnly ? [field.Choices[choice % field.Choices.Count]] : field.Choices, row);
            }
        }
        return a;
    }
}
