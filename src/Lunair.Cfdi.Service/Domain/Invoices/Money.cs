namespace Lunair.Cfdi.Service.Domain.Invoices;

public static class Money
{
    /// <summary>Rounds an amount and gives it exactly 2 decimals.</summary>
    public static decimal Round(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero) + 0.00m;
}
