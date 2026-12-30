namespace Lunair.Cfdi.Service.Infrastructure.Persistence;

/// <summary>A CSD as it is saved. Use <see cref="DigitalSealStore"/> to read or write it.</summary>
public class StoredDigitalSeal
{
    public required string Number { get; init; }

    public required string Rfc { get; init; }

    public required DateTimeOffset ValidFrom { get; init; }

    public required DateTimeOffset ValidTo { get; init; }

    public required byte[] Certificate { get; init; }

    public required byte[] ProtectedKey { get; set; }

    public required byte[] ProtectedPassword { get; set; }
}
