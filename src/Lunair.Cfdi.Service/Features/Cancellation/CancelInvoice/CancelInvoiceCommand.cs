using System.ComponentModel.DataAnnotations;

namespace Lunair.Cfdi.Service.Features.Cancellation.CancelInvoice;

public sealed record CancelInvoiceCommand : IValidatableObject
{
    private const string ReplacedByAnother = "01";

    /// <summary>
    /// The SAT's code: 01 (errors, replaced by another invoice), 02 (errors, not replaced), 03 (the operation didn't happen)
    /// or 04 (operation included in a global invoice).
    /// </summary>
    [AllowedValues(ReplacedByAnother, "02", "03", "04")]
    public required string Reason { get; init; }

    /// <summary>The invoice that replaces this one, which must already be stamped. Only for reason 01.</summary>
    public Guid? ReplacementUuid { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if ((Reason == ReplacedByAnother) != (ReplacementUuid is not null))
        {
            yield return new("The replacement is required for reason 01, and only for it.", [nameof(ReplacementUuid)]);
        }
    }
}
