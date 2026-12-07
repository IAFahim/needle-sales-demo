#nullable enable
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SalesScenario;

public enum PlanPurpose { BatteryInspection, FullAssessment, Callback }

public sealed record PlanSlot(string Id, PlanPurpose Purpose, DateTimeOffset StartsAt)
{
    public DateOnly LocalDate => DateOnly.FromDateTime(StartsAt.DateTime);
}

public sealed class PlanCatalog
{
    const int Limit = 64 * 1024;
    const string OffsetFormat = "yyyy-MM-dd'T'HH:mm:sszzz";

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 6,
        AllowDuplicateProperties = false
    };

    sealed class WireCatalog
    {
        public int Version { get; set; }
        public string? Revision { get; set; }
        public string? CallerTimeZone { get; set; }
        public WireSlot?[]? Slots { get; set; }
    }

    sealed class WireSlot
    {
        public string? Id { get; set; }
        public string? Purpose { get; set; }
        public string? StartsAt { get; set; }
    }

    public int Version { get; }
    public string Revision { get; }
    public string CallerTimeZone { get; }
    public IReadOnlyList<PlanSlot> Slots { get; }

    PlanCatalog(int version, string revision, string callerTimeZone, PlanSlot[] slots) =>
        (Version, Revision, CallerTimeZone, Slots) = (version, revision, callerTimeZone, Array.AsReadOnly(slots));

    public IEnumerable<PlanSlot> OnDate(DateOnly date, PlanPurpose? purpose = null) =>
        Slots.Where(s => s.LocalDate == date && (!purpose.HasValue || s.Purpose == purpose.Value));

    public static PlanCatalog Read(string path)
    {
        using var stream = File.OpenRead(path);
        byte[] buffer = new byte[Limit + 1];
        int length = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        return Parse(buffer.AsSpan(0, length));
    }

    public static PlanCatalog Parse(ReadOnlySpan<byte> utf8)
    {
        if (utf8.Length > Limit) throw new InvalidDataException("Plan catalog exceeds 64 KiB.");
        var source = JsonSerializer.Deserialize<WireCatalog>(utf8, Json);
        if (source is null || source.Version != 1) throw new InvalidDataException("Unsupported plan catalog version.");
        if (!Key(source.Revision, 96, true)) throw new InvalidDataException("Invalid plan catalog revision.");
        if (!TryZone(source.CallerTimeZone, out var zone)) throw new InvalidDataException("Invalid caller time zone.");
        if (source.Slots is not { Length: >= 1 and <= 256 }) throw new InvalidDataException("Plan catalog requires 1 to 256 slots.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var instances = new HashSet<(PlanPurpose, long)>();
        var slots = new PlanSlot[source.Slots.Length];
        for (int i = 0; i < slots.Length; ++i)
        {
            var item = source.Slots[i];
            if (!Key(item?.Id, 64, false) || !ids.Add(item!.Id!))
                throw new InvalidDataException($"Invalid or duplicate slot ID at index {i}.");
            var purpose = item.Purpose switch
            {
                "battery_inspection" => PlanPurpose.BatteryInspection,
                "full_assessment" => PlanPurpose.FullAssessment,
                "callback" => PlanPurpose.Callback,
                _ => throw new InvalidDataException($"Unsupported slot purpose at index {i}.")
            };
            if (!TryInstant(item.StartsAt, out var instant) || TimeZoneInfo.ConvertTime(instant, zone).Offset != instant.Offset)
                throw new InvalidDataException($"Slot instant or time-zone offset is invalid at index {i}.");
            if (!instances.Add((purpose, instant.UtcTicks)))
                throw new InvalidDataException($"Duplicate purpose and instant at index {i}.");
            slots[i] = new(item.Id!, purpose, instant);
        }
        return new(source.Version, source.Revision!, source.CallerTimeZone!, slots);
    }

    static bool Key(string? value, int max, bool revision) =>
        value is { Length: > 0 } && value.Length <= max && LetterOrDigit(value[0], revision) &&
        value.All(c => LetterOrDigit(c, revision) || c is '-' or '_' || revision && c == '.');

    static bool LetterOrDigit(char c, bool upper) =>
        c is >= 'a' and <= 'z' or >= '0' and <= '9' || upper && c is >= 'A' and <= 'Z';

    static bool TryZone(string? value, out TimeZoneInfo zone)
    {
        if (value == "UTC")
        {
            zone = TimeZoneInfo.Utc;
            return true;
        }
        zone = TimeZoneInfo.Utc;
        if (value is null || value.Length > 80 || !value.Contains('/') ||
            value.Split('/').Any(p => p.Length == 0 || !p.All(c => LetterOrDigit(c, true) || c is '-' or '_' or '+')))
            return false;
        if (!TimeZoneInfo.TryConvertIanaIdToWindowsId(value, out _) ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(value, out var found) || found is null) return false;
        zone = found;
        return true;
    }

    static bool TryInstant(string? value, out DateTimeOffset instant)
    {
        instant = default;
        if (value is null) return false;
        string offset = value is { Length: 20 } && value[^1] == 'Z' ? value[..^1] + "+00:00" : value;
        return offset.Length == 25 && DateTimeOffset.TryParseExact(offset, OffsetFormat,
            CultureInfo.InvariantCulture, DateTimeStyles.None, out instant) &&
            instant.Year is >= 2000 and <= 9998 && instant.ToString(OffsetFormat, CultureInfo.InvariantCulture) == offset;
    }
}
