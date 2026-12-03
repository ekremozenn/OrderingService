namespace Ordering.Domain.SharedKernel;

/// <summary>Value object: an amount always travels with its currency, and is compared by value.</summary>
public sealed record Money
{
    public decimal Amount { get; }
    public string Currency { get; }

    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public static Money Of(decimal amount, string currency = "TRY")
    {
        if (amount < 0)
            throw new DomainException("money.negative", "Amount cannot be negative.");
        if (currency is not { Length: 3 } || !currency.All(char.IsAsciiLetterUpper))
            throw new DomainException("money.currency", "Currency must be a 3-letter ISO code, e.g. TRY.");

        return new Money(decimal.Round(amount, 2, MidpointRounding.AwayFromZero), currency);
    }

    public static Money Zero(string currency = "TRY") => new(0, currency);

    public Money Add(Money other)
    {
        EnsureSameCurrency(other);
        return new Money(Amount + other.Amount, Currency);
    }

    public Money Multiply(int quantity) => new(Amount * quantity, Currency);

    private void EnsureSameCurrency(Money other)
    {
        if (other.Currency != Currency)
            throw new DomainException("money.currency_mismatch", $"Cannot combine {Currency} and {other.Currency}.");
    }

    public override string ToString() => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Amount:0.00} {Currency}");
}
