namespace Lunair.Cfdi.Service.Infrastructure.Pac;

public abstract record CancellationResult
{
    private CancellationResult()
    {
    }

    /// <summary>The SAT has the request, but the invoice isn't cancelled yet. The recipient may have to accept it.</summary>
    public sealed record Received : CancellationResult;

    public sealed record Cancelled : CancellationResult;

    /// <summary>The SAT or the recipient didn't accept it, so the invoice is still valid.</summary>
    public sealed record Rejected(string Reason) : CancellationResult;

    /// <summary>This request wasn't processed. It says nothing about an earlier one for the same invoice.</summary>
    public sealed record Refused(string Reason) : CancellationResult;

    /// <summary>It isn't known whether the request reached the SAT.</summary>
    public sealed record Unknown(string Reason) : CancellationResult;
}
