namespace Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

/// <summary>The time of central Mexico, which stamps use. CFDI dates have no offset.</summary>
public static class MexicoTime
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City");

    /// <returns>The local time, without fractions of a second because the schema rejects them.</returns>
    public static DateTime FromUtc(DateTimeOffset time)
    {
        var local = TimeZoneInfo.ConvertTime(time, Zone).DateTime;
        return local.AddTicks(-(local.Ticks % TimeSpan.TicksPerSecond));
    }

    public static DateTimeOffset ToUtc(DateTime localTime) =>
        new(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localTime, DateTimeKind.Unspecified), Zone));
}
