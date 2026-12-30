using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

namespace Lunair.Cfdi.Service.IntegrationTests;

/// <summary>Returns the status that a test sets, so that tests never call the SAT.</summary>
public sealed class FakeTaxStatusClient : ITaxStatusClient
{
    public TaxStatus? Status { get; set; }

    public Task<TaxStatus?> GetAsync(Invoice invoice, CancellationToken cancellationToken) => Task.FromResult(Status);
}
