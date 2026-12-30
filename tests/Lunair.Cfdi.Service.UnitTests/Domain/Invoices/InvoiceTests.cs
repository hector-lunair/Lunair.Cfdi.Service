using Lunair.Cfdi.Service.Domain.Invoices;

namespace Lunair.Cfdi.Service.UnitTests.Domain.Invoices;

public class InvoiceTests
{
    private readonly Invoice _invoice = new()
    {
        Type = InvoiceType.Income,
        IssuerRfc = "EKU9003173C9",
        ReceiverRfc = "XAXX010101000",
        Total = 116.00m,
        Currency = "MXN",
        CreatedAt = DateTimeOffset.UtcNow,
        SealedXml = [1],
        IdempotencyKey = "key",
        RequestHash = [1],
    };

    [Fact]
    public void Submitted_invoice_cannot_be_sent_to_another_pac()
    {
        _invoice.Submit("first");

        Assert.Throws<InvalidOperationException>(() => _invoice.Submit("second"));
        Assert.Equal("first", _invoice.Pac);
    }

    [Fact]
    public void Rejected_invoice_can_be_sent_to_another_pac()
    {
        _invoice.Submit("first");
        _invoice.Reject("CFDI40101");
        Assert.Equal("CFDI40101", _invoice.RejectionReason);

        _invoice.Submit("second");

        Assert.Equal(StampingStatus.Submitted, _invoice.Status);
        Assert.Equal("second", _invoice.Pac);
        Assert.Null(_invoice.RejectionReason);
    }

    [Fact]
    public void Stamped_invoice_cannot_change()
    {
        _invoice.Submit("first");
        _invoice.Stamp(Guid.NewGuid(), [2], DateTimeOffset.UtcNow);

        Assert.Throws<InvalidOperationException>(() => _invoice.Submit("second"));
        Assert.Throws<InvalidOperationException>(() => _invoice.Reject("late answer"));
        Assert.Throws<InvalidOperationException>(() => _invoice.Stamp(Guid.NewGuid(), [3], DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Only_a_stamped_invoice_can_be_cancelled()
    {
        Assert.Throws<InvalidOperationException>(() => _invoice.RequestCancellation("02", null, DateTimeOffset.UtcNow));
        Assert.Throws<InvalidOperationException>(() => _invoice.ConfirmCancellation(DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Rejected_cancellation_can_be_requested_again_but_a_confirmed_one_is_final()
    {
        _invoice.Submit("first");
        _invoice.Stamp(Guid.NewGuid(), [2], DateTimeOffset.UtcNow);

        _invoice.RequestCancellation("02", null, DateTimeOffset.UtcNow);
        Assert.Throws<InvalidOperationException>(() => _invoice.RequestCancellation("03", null, DateTimeOffset.UtcNow));

        _invoice.RejectCancellation("213");
        Assert.Throws<InvalidOperationException>(() => _invoice.RejectCancellation("213"));

        _invoice.RequestCancellation("03", null, DateTimeOffset.UtcNow);
        _invoice.ConfirmCancellation(DateTimeOffset.UtcNow);

        Assert.Equal(CancellationStatus.Cancelled, _invoice.Cancellation!.Status);
        Assert.Equal("03", _invoice.Cancellation.Reason);
        Assert.Throws<InvalidOperationException>(() => _invoice.RequestCancellation("02", null, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Invoice_that_was_not_submitted_cannot_be_stamped() =>
        Assert.Throws<InvalidOperationException>(() => _invoice.Stamp(Guid.NewGuid(), [2], DateTimeOffset.UtcNow));
}
