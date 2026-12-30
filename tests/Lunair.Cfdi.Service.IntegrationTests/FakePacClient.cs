using System.Collections.Concurrent;
using Lunair.Cfdi.Service.Infrastructure.Pac;
using Lunair.Cfdi.Service.UnitTests;

namespace Lunair.Cfdi.Service.IntegrationTests;

/// <summary>Stamps everything, unless a test sets other answers. Like the real PAC, it stamps the same XML only once.</summary>
public sealed class FakePacClient : IPacClient
{
    private readonly ConcurrentDictionary<string, StampingResult.Stamped> _stamps = new();

    public string Name => "Fake";

    /// <summary>The next answers, in order.</summary>
    public ConcurrentQueue<StampingResult> Answers { get; } = new();

    public ConcurrentQueue<byte[]> Requests { get; } = new();

    public Task<StampingResult> StampAsync(byte[] sealedXml, CancellationToken cancellationToken)
    {
        Requests.Enqueue(sealedXml);
        return Task.FromResult(Answers.TryDequeue(out var answer) ? answer : Stamp(sealedXml));
    }

    private StampingResult.Stamped Stamp(byte[] sealedXml) =>
        _stamps.GetOrAdd(Convert.ToBase64String(sealedXml), _ =>
        {
            var uuid = Guid.NewGuid();
            return new StampingResult.Stamped(uuid, DateTimeOffset.UtcNow, TestStamp.AddTo(sealedXml, uuid));
        });
}
