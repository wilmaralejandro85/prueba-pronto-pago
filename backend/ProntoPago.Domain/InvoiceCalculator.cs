namespace ProntoPago.Domain;

public sealed record CalculationResult(
    DateOnly ValueDate,
    int TermDays,
    decimal AnnualRate,
    decimal Discount,
    decimal Commission,
    decimal NetAmount
);

public static class InvoiceCalculator
{
    private static readonly HashSet<DateOnly> Holidays =
    [
        new DateOnly(2026, 3, 9),
        new DateOnly(2026, 5, 1)
    ];

    public static DateOnly GetValueDate(DateOnly baseDate)
    {
        var current = baseDate;
        while (current.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || Holidays.Contains(current))
        {
            current = current.AddDays(1);
        }
        return current;
    }

    public static decimal GetAnnualRate(int termDays) => termDays switch
    {
        >= 10 and <= 30 => 0.0900m,
        >= 31 and <= 60 => 0.1050m,
        >= 61 and <= 90 => 0.1200m,
        >= 91 and <= 120 => 0.1350m,
        _ => throw new ArgumentOutOfRangeException(nameof(termDays), "El plazo debe estar entre 10 y 120 días.")
    };

    public static CalculationResult Calculate(DateOnly requestDate, decimal faceValue, DateOnly dueDate)
    {
        var valueDate = GetValueDate(requestDate);
        var termDays = dueDate.DayNumber - valueDate.DayNumber;
        var rate = GetAnnualRate(termDays);

        var rawDiscount = faceValue * rate * termDays / 360m;
        var discount = Math.Round(rawDiscount, 2, MidpointRounding.AwayFromZero);

        var rawCommission = Math.Max(2.00m, faceValue * 0.005m);
        var commission = Math.Round(rawCommission, 2, MidpointRounding.AwayFromZero);

        var netAmount = faceValue - discount - commission;
        if (netAmount <= 0m)
        {
            throw new InvalidOperationException("El neto debe ser mayor que 0.");
        }

        return new CalculationResult(valueDate, termDays, rate, discount, commission, netAmount);
    }
}