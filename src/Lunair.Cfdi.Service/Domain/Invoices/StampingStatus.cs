namespace Lunair.Cfdi.Service.Domain.Invoices;

/// <summary>Stored by name, so don't rename the values.</summary>
public enum StampingStatus
{
    /// <summary>Sealed, but not sent to any PAC.</summary>
    Pending,

    /// <summary>Sent to a PAC whose answer isn't known. It may be stamped, so don't send it to another one.</summary>
    Submitted,

    Stamped,

    /// <summary>The PAC certainly didn't stamp it, so it can be sent again.</summary>
    Rejected,
}
