using Lunair.Cfdi.Service.Domain.Invoices;

namespace Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

public interface ITaxStatusClient
{
    /// <returns>What the SAT knows about a stamped invoice, or null if the SAT didn't answer.</returns>
    Task<TaxStatus?> GetAsync(Invoice invoice, CancellationToken cancellationToken);
}

/// <param name="State">The SAT's Estado: Vigente, Cancelado or No Encontrado.</param>
/// <param name="Cancellable">Whether it can be cancelled, and if the recipient has to accept it.</param>
/// <param name="CancellationState">The progress of the cancellation, such as "En proceso". Empty if there is none.</param>
public sealed record TaxStatus(string State, string? Cancellable, string? CancellationState)
{
    public bool IsCancelled => Is(State, "Cancelado");

    public bool IsCancellationRejected => Is(State, "Vigente") && Is(CancellationState, "Solicitud rechazada");

    private static bool Is(string? value, string expected) =>
        string.Equals(value?.Trim(), expected, StringComparison.OrdinalIgnoreCase);
}
