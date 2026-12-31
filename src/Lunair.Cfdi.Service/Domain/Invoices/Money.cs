namespace Lunair.Cfdi.Service.Domain.Invoices;

public static class Money
{
    /// <summary>Keeps the calculations inside what a decimal and the SAT's schema can hold.</summary>
    public const decimal Maximum = 999_999_999m;

    /// <summary>Amounts are rounded to 2 decimals, so only currencies that use 2 are accepted.</summary>
    public static readonly IReadOnlyList<string> Currencies = ["MXN", "USD", "EUR"];

    /// <summary>Rounds an amount and gives it exactly 2 decimals.</summary>
    public static decimal Round(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero) + 0.00m;

    /// <summary>Whether it is more than 0, at most the maximum, and has at most 2 decimals.</summary>
    public static bool IsPositiveAmount(decimal amount) => amount is > 0 and <= Maximum && decimal.Round(amount, 2) == amount;
}
