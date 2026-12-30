namespace Lunair.Cfdi.Service.Shared;

/// <summary>The scopes that Lunair.Identity gives to the apps that use this API.</summary>
public static class Scopes
{
    public const string Issue = "cfdi.issue";

    public const string Cancel = "cfdi.cancel";

    /// <summary>To see saved invoices and their status, without issuing or cancelling.</summary>
    public const string Read = "cfdi.read";

    /// <summary>To upload CSDs. Separate from issuing, because it handles private keys.</summary>
    public const string DigitalSeals = "cfdi.digital-seals";

    public static readonly IReadOnlyList<string> All = [Issue, Cancel, Read, DigitalSeals];
}
