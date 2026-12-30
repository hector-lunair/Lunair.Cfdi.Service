namespace Lunair.Cfdi.Service.Infrastructure.Pac;

public interface IPacClient
{
    /// <summary>Saved with each invoice, so don't change it.</summary>
    string Name { get; }

    /// <summary>
    /// Sends a sealed invoice to be stamped. Sending the same XML again must return the same stamp, not a new one.
    /// </summary>
    Task<StampingResult> StampAsync(byte[] sealedXml, CancellationToken cancellationToken);

    /// <summary>
    /// Sends a signed cancellation request for an invoice that this PAC stamped. It is safe to repeat.
    /// </summary>
    Task<CancellationResult> CancelAsync(byte[] signedRequest, CancellationToken cancellationToken);
}
