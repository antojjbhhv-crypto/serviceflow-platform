using ServiceFlow.Domain.SharedKernel;
using Xunit;

namespace ServiceFlow.UnitTests.SharedKernel;

public sealed class MoneyTests
{
    [Fact]
    public void Create_RoundsHalfUpToTwoDecimals()
    {
        var money = Money.Create(10.005m, "usd");

        Assert.Equal(10.01m, money.Amount);
        Assert.Equal("USD", money.Currency);
    }

    [Fact]
    public void Add_WithSameCurrency_ReturnsRoundedSum()
    {
        var first = Money.Create(10.10m, "USD");
        var second = Money.Create(2.20m, "USD");

        var result = first.Add(second);

        Assert.Equal(12.30m, result.Amount);
        Assert.Equal("USD", result.Currency);
    }

    [Fact]
    public void Add_WithDifferentCurrency_Throws()
    {
        var first = Money.Create(10m, "USD");
        var second = Money.Create(10m, "EUR");

        Assert.Throws<InvalidOperationException>(() => first.Add(second));
    }

    [Theory]
    [InlineData("US")]
    [InlineData("USDD")]
    [InlineData("U1D")]
    public void Create_WithInvalidCurrency_Throws(string currency)
    {
        Assert.Throws<ArgumentException>(() => Money.Create(1m, currency));
    }

    [Fact]
    public void Zero_UsesNormalizedCurrency()
    {
        var money = Money.Zero("eur");

        Assert.Equal(0m, money.Amount);
        Assert.Equal("EUR", money.Currency);
    }
}
