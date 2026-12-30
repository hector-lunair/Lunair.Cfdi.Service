namespace Lunair.Cfdi.Service.Infrastructure.Pac;

public abstract record StampingResult
{
    private StampingResult()
    {
    }

    /// <param name="Uuid">The folio fiscal.</param>
    /// <param name="StampedAt">When the PAC stamped it.</param>
    /// <param name="StampedXml">Exactly what the PAC returned.</param>
    public sealed record Stamped(Guid Uuid, DateTimeOffset StampedAt, byte[] StampedXml) : StampingResult;

    /// <summary>The PAC checked the invoice and it isn't valid, so it was never stamped.</summary>
    public sealed record Rejected(string Reason) : StampingResult;

    /// <summary>
    /// The PAC didn't process this request, for example because no stamps are left.
    /// It says nothing about an earlier request for the same invoice.
    /// </summary>
    public sealed record Refused(string Reason) : StampingResult;

    /// <summary>It isn't known whether the invoice was stamped.</summary>
    public sealed record Unknown(string Reason) : StampingResult;
}
