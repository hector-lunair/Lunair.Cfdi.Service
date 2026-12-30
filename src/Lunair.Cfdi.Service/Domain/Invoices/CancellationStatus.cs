namespace Lunair.Cfdi.Service.Domain.Invoices;

/// <summary>Stored by name, so don't rename the values.</summary>
public enum CancellationStatus
{
    /// <summary>
    /// Sent, but not confirmed. The recipient may have to accept it, or the PAC's answer isn't known.
    /// </summary>
    Requested,

    Cancelled,

    /// <summary>The recipient or the SAT didn't accept it, so the invoice is still valid. It can be requested again.</summary>
    Rejected,
}
