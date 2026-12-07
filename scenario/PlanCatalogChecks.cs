#nullable enable
using System.Text;
using System.Text.Json;

namespace SalesScenario;

public static class PlanCatalogChecks
{
    public static int Run()
    {
        int count = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("plan catalog: " + name);
            count++;
        }

        PlanCatalog Parse(string json) => PlanCatalog.Parse(Encoding.UTF8.GetBytes(json));
        void Reject(string json, string name)
        {
            try { _ = Parse(json); }
            catch (Exception e) when (e is JsonException or InvalidDataException)
            {
                Check(true, name);
                return;
            }
            Check(false, name);
        }

        const string zone = "America/New_York";
        const string sun = "2026-12-13T11:00:00-05:00";
        const string mon = "2026-12-14T14:30:00-05:00";
        static string Slot(string id, string purpose, string instant) =>
            JsonSerializer.Serialize(new { id, purpose, startsAt = instant });
        static string Catalog(string tz, params string[] slots) =>
            "{\"version\":1,\"revision\":\"Winter.1\",\"callerTimeZone\":" + JsonSerializer.Serialize(tz) +
            ",\"slots\":[" + string.Join(',', slots) + "]}";

        string first = Slot("sunday-battery-am", "battery_inspection", sun);
        string second = Slot("sunday-assessment-am", "full_assessment", sun);
        string third = Slot("monday-callback-pm", "callback", mon);
        string good = Catalog(zone, first, second, third);
        var catalog = Parse(good);
        Check(catalog.Version == 1 && catalog.Revision == "Winter.1" && catalog.CallerTimeZone == zone, "catalog header");
        Check(catalog.Slots.Count == 3 && catalog.Slots.Select(s => s.Id).SequenceEqual(
            ["sunday-battery-am", "sunday-assessment-am", "monday-callback-pm"]), "input order and multitype same instant");
        Check(catalog.Slots.Select(s => s.Purpose).SequenceEqual(
            [PlanPurpose.BatteryInspection, PlanPurpose.FullAssessment, PlanPurpose.Callback]), "typed purposes");
        Check(catalog.OnDate(new(2026, 12, 13)).Count() == 2 &&
            catalog.OnDate(new(2026, 12, 14), PlanPurpose.Callback).Single() == catalog.Slots[2], "filter local day and purpose");
        Check(catalog.OnDate(new(2026, 12, 14), PlanPurpose.BatteryInspection).Count() == 0, "wrong purpose unavailable");
        Check(((IList<PlanSlot>)catalog.Slots).IsReadOnly, "immutable slots");
        Check(catalog.Slots[2].StartsAt.UtcDateTime == new DateTime(2026, 12, 14, 19, 30, 0, DateTimeKind.Utc), "exact instant");
        Check(Parse(Catalog("UTC", Slot("midnight", "callback", "2026-12-14T00:00:00Z")))
            .Slots[0].StartsAt.Offset == TimeSpan.Zero, "explicit UTC");
        Check(Parse(Catalog("Asia/Dhaka", Slot("midnight", "callback", "2026-12-14T00:00:00+06:00")))
            .Slots[0].LocalDate == new DateOnly(2026, 12, 14), "offset-local day distinct from UTC");

        var overlap = Parse(Catalog(zone, Slot("first", "callback", "2026-11-01T01:30:00-04:00"),
            Slot("second", "callback", "2026-11-01T01:30:00-05:00"))).Slots;
        Check(overlap[0].StartsAt.DateTime == overlap[1].StartsAt.DateTime &&
            overlap[1].StartsAt - overlap[0].StartsAt == TimeSpan.FromHours(1), "fall overlap disambiguated by offset");
        Check(Parse(Catalog(zone, Slot("a", "callback", "2026-03-08T01:59:59-05:00"),
            Slot("b", "callback", "2026-03-08T03:00:00-04:00"))).Slots.Count == 2, "spring boundary offsets");
        Check(Parse(Catalog("Asia/Kathmandu", Slot("a", "callback", "2026-12-13T19:15:00+05:45"))).Slots[0].StartsAt.Offset.TotalMinutes == 345,
            "fractional timezone offset");

        Reject(Catalog(zone, Slot("gap", "callback", "2026-03-08T02:30:00-05:00")), "before-offset spring gap");
        Reject(Catalog(zone, Slot("gap", "callback", "2026-03-08T02:30:00-04:00")), "after-offset spring gap");
        Reject(Catalog(zone, Slot("overlap", "callback", "2026-11-01T01:30:00-06:00")), "invalid overlap offset");
        Reject(Catalog(zone, Slot("winter", "callback", "2026-12-13T13:30:00-04:00")), "wrong seasonal offset");
        Reject(Catalog(zone, Slot("winter", "callback", "2026-12-13T13:30:00Z")), "offset doesn't match caller timezone");
        Reject(Catalog(zone, Slot("spring", "callback", "2026-03-08T03:30:00")), "mandatory offset");
        Reject(Catalog("UTC", Slot("unknown", "callback", "2026-12-13T13:30:00-00:00")), "unknown offset");
        Reject(Catalog(zone, Slot("bad-date", "callback", "2026-02-29T13:30:00-05:00")), "nonleap date");
        Reject(Catalog(zone, Slot("bad-date", "callback", "2026-02-01T24:00:00-05:00")), "noncanonical time");
        Reject(Catalog(zone, Slot("bad-date", "callback", "2026-02-01T00:00:00-0500")), "ambiguous offset syntax");
        Reject(Catalog(zone, first, first), "duplicate ID");
        Reject(Catalog(zone, first, Slot("another", "battery_inspection", sun)), "duplicate purpose and instant");
        Reject(Catalog(zone, Slot("WrongCase", "callback", sun)), "noncanonical ID");
        Reject(Catalog(zone, Slot("raw id", "callback", sun)), "raw space in ID");
        Reject(Catalog(zone, Slot("safe-id", "Callback", sun)), "unknown purpose");
        Reject(Catalog(zone, Slot("safe-id", "mcp_booking", sun)), "only replay purposes");
        Reject(Catalog(zone, "null"), "null slot");
        Reject(Catalog(zone), "empty catalog");
        Reject(Catalog("Bangladesh Standard Time", first), "platform-specific zone rejected");
        Reject(Catalog("Fake/Nowhere", first), "unknown zone");
        Reject(Catalog("../America/New_York", first), "path-like zone");
        Reject(good.Replace("\"version\":1", "\"version\":2"), "future schema");
        Reject(good.Replace("\"version\":1", "\"version\":1.0"), "nonintegral wire type");
        Reject(good.Replace("\"version\":1", "\"version\":1,\"version\":1"), "duplicate schema property");
        Reject(good.Replace("\"version\":1", "\"version\":1,\"internal\":true"), "unknown catalog key");
        Reject(good.Replace("\"revision\":\"Winter.1\"", "\"revision\":null"), "missing revision");
        Reject(good.Replace("\"revision\":\"Winter.1\"", "\"revision\":\"../other\""), "invalid revision");
        Reject(good.Replace("\"id\":", "\"approved\":true,\"id\":"), "extra slot authority");
        Reject(good.Replace("\"id\":", "\"id\":\"duplicate\",\"id\":"), "duplicate slot key");
        Reject(good.Replace("\"startsAt\"", "\"StartsAt\""), "case-sensitive keys");
        Reject(good + "{}", "trailing JSON");
        Reject(new string(' ', 65537), "oversize");
        Reject(Catalog(zone, Enumerable.Repeat(first, 257).ToArray()), "too many slots");
        return count;
    }
}
