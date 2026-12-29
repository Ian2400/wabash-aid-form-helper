namespace AidFormHelper.Tests.Form;

/// <summary>
/// The order of the items on the printed form, written down by hand while reading it. A map with two columns, two rows
/// or Yes and No mixed up would still print neatly on the lines, with answers under the wrong headings.
/// </summary>
static class PrintedOrder
{
    static readonly string[] Aid = ["utility-allotment", "food-stamps", "afdc", "other-trustee", "social-security", "va", "eap", "fema", "unemployment", "grants-loans", "other"];

    /// <summary>For each page, its rows from top to bottom, and the items in each row from left to right.</summary>
    public static readonly (int Page, string[] Rows)[] Items =
    [
        (1,
        [
            "phone",
            "name.last name.first name.middle birthdate",
            "address.street address.apartment address.city address.zip address.months", "address.years",
            "previous-address.street previous-address.apartment previous-address.city previous-address.zip previous-address.months", "previous-address.years",
            "housing-status", "marital-status",
        ]),
        (2, ["person.name person.relationship person.birthdate person.income person.amount"]),
        (3,
        [
            "household.adults household.children", "household.total", "household.income", "temporary", "temporary.explanation",
            "vehicle.type vehicle.year vehicle.make",
            "income-status.name", "income-status", "employment-status", "employment-status.laid-off-date", "employment-status.explanation",
            "life-insurance", "other-insurance", "investments", "cash", "cash.amount", "checking", "savings", "bank.name", "bank.balance",
            "claims", "claims.explanation",
        ]),
        (4,
        [
            "property", "property.address", "property.mortgage-company", "property.mortgage-payment", "property.years-owned property.market-value",
            "lease.adults lease.co-lessee", "landlord.name", "landlord.address", "landlord.phone", "rent.move-in-date rent.amount",
            "landlord.related landlord.relationship", "utilities-included utilities-included.which",
            "employment.name",
            "recent-job.employer", "recent-job.start-date", "recent-job.ended", "recent-job.reason",
            "second-job.employer", "second-job.start-date", "second-job.ended", "second-job.reason",
            "military.enlisted", "military.branch", "military.discharged",
        ]),
        (5,
        [
            "maiden-name", "relative.name relative.address relative.contact relative.help",
            "child-support.ordered", "child-support.go-to-court", "child-support.explanation",
            "child-support.receiving child-support.amount", "child-support.other-parent",
            "other-help", "other-help.explanation",
            "debt.amount debt.purchased debt.creditor debt.items debt.value debt.paid debt.last-paid",
        ]),
        (6,
        [
            "payment.amount payment.to payment.date", "owed.housing", "owed.utilities",
            "owed.electricity owed.gas owed.water owed.cable", "owed.landline owed.sewer owed.trash owed.other",
            "bills-in-other-name", "bills-in-other-name.explanation", "reason", "emergency", "emergency.explanation", "request",
        ]),
        (7, ["aid.housing aid.housing.date", .. Aid.Select(name => $"aid.{name} aid.{name}.date aid.{name}.amount")]),
    ];

    /// <summary>Choices printed one above the other, from the top, with || where a second column starts. All others are Yes and No, side by side.</summary>
    public static readonly Dictionary<string, string> Choices = new()
    {
        ["sex"] = "Male|Female",
        ["housing-status"] = "Own|Buying|Renting|Homeless|Other",
        ["marital-status"] = "Married|Single|Divorced|Separated|Widowed",
        ["person.relationship"] = "Yourself|Child|Spouse|Relative|Room Mate|Other Adult",
        ["person.income"] = "No Income|Social Security|Unemployment|Veteran's|Insurance|Strike Benefits||Wages|AFDC|Pension|Support|Gifts|Other",
        ["income-status"] = "Wages Stopped|Waiting on Income|Receiving Income|No Income",
        ["employment-status"] = "Currently working|Laid off|Never worked|Quit|Fired|On Strike|Trying to find work",
        ["reason"] = "No Income|Not enough income|Income Stolen|Emergency Event",
    };
}
