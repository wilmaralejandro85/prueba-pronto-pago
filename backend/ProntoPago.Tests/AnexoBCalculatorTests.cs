using ProntoPago.Domain;
using Xunit;

namespace ProntoPago.Tests;

public sealed class AnexoBCalculatorTests
{
    [Fact]
    public void Should_Match_Reference_Vectors()
    {
        var requestDate = new DateOnly(2026, 3, 2);

        var inv001 = InvoiceCalculator.Calculate(requestDate, 10000.00m, new DateOnly(2026, 4, 16));
        Assert.Equal(45, inv001.TermDays);
        Assert.Equal(0.1050m, inv001.AnnualRate);
        Assert.Equal(131.25m, inv001.Discount);
        Assert.Equal(50.00m, inv001.Commission);
        Assert.Equal(9818.75m, inv001.NetAmount);

        var inv002 = InvoiceCalculator.Calculate(requestDate, 2500.50m, new DateOnly(2026, 4, 1));
        Assert.Equal(30, inv002.TermDays);
        Assert.Equal(0.0900m, inv002.AnnualRate);
        Assert.Equal(18.75m, inv002.Discount);
        Assert.Equal(12.50m, inv002.Commission);
        Assert.Equal(2469.25m, inv002.NetAmount);

        var inv004 = InvoiceCalculator.Calculate(requestDate, 200.00m, new DateOnly(2026, 3, 12));
        Assert.Equal(10, inv004.TermDays);
        Assert.Equal(0.0900m, inv004.AnnualRate);
        Assert.Equal(0.50m, inv004.Discount);
        Assert.Equal(2.00m, inv004.Commission);
        Assert.Equal(197.50m, inv004.NetAmount);
    }
}