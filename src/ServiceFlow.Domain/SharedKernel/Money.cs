namespace ServiceFlow.Domain.SharedKernel;

public readonly struct Money
{
    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public decimal Amount { get; }

    public string Currency { get; }

    public static Money Create(decimal amount, string currency)
    {
        var normalizedCurrency = NormalizeCurrency(currency);
        var roundedAmount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

        return new Money(roundedAmount, normalizedCurrency);
    }

    public static Money Zero(string currency) => Create(0m, currency);

    public Money Add(Money other)
    {
        EnsureSameCurrency(other);
        return Create(Amount + other.Amount, Currency);
    }

    public Money Subtract(Money other)
    {
        EnsureSameCurrency(other);
        return Create(Amount - other.Amount, Currency);
    }

    public override string ToString() => FormattableString.Invariant($"{Amount:0.00} {Currency}");

    private static string NormalizeCurrency(string currency)
    {
        if (currency is null)
        {
            throw new ArgumentNullException(nameof(currency));
        }

        var normalized = currency.Trim().ToUpperInvariant();

        if (normalized.Length != 3)
        {
            throw new ArgumentException("Currency must be a three-letter ISO code.", nameof(currency));
        }

        foreach (var character in normalized)
        {
            if (character is < 'A' or > 'Z')
            {
                throw new ArgumentException("Currency must be a three-letter ISO code.", nameof(currency));
            }
        }

        return normalized;
    }

    private void EnsureSameCurrency(Money other)
    {
        if (!string.Equals(Currency, other.Currency, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Money operations require the same currency.");
        }
    }
}
