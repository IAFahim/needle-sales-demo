using Machines;
using SalesVoice;
using SalesScenario;
using SP = Machines.OfflineSalesPath;
using P = Machines.PickupSm.EventId;

var time = new DateTimeOffset(2028, 2, 28, 0, 0, 0, TimeSpan.Zero);
var valid = new SP.FixtureQuote("test-policy", "test-terms", SP.QuoteSource.VerifiedCalculatorAndPolicy, time.AddSeconds(1));
int decisions = 0, cases = 0, disclosures = 0, distinctReceipts = 0;
SP At(SP.Stage s)
{
    var p = new SP(s != SP.Stage.NoSale, () => time);
    while (p.Current != s)
    {
        switch (p.Current)
        {
            case SP.Stage.Identity: p.Identity(p.Prompt, SP.IdentityResult.IndependentlyVerified); break;
            case SP.Stage.Qualification: p.Qualify(p.Prompt, SP.QualificationResult.VerifiedRecordsComplete); break;
            case SP.Stage.Suitability: p.Suitability(p.Prompt, SP.FitResult.Suitable); break;
            case SP.Stage.Quote: p.Offer(p.Prompt, valid); break;
            case SP.Stage.ReadBack: p.ReadBack(p.Prompt, valid, SP.Delivery.FarEndComplete); break;
            default: throw new ArgumentException(s.ToString());
        }
    }
    return p;
}

foreach (SP.Stage s in Enum.GetValues<SP.Stage>().Take(7))
foreach (var signal in Enum.GetValues<SP.Signal>())
foreach (var form in Enum.GetValues<SP.SpeechForm>())
foreach (string spoken in new[] { null, "", "yes", "  YES\t", "yes?", "no", "yes but", "he said yes", "yes. stop.", "yes\u200B" })
foreach (bool final in new[] { false, true })
foreach (int age in new[] { -1, 0, 1 })
foreach (int relation in new[] { 0, 1, 2, 3 })
{
    time = valid.ValidUntil.AddSeconds(-1);
    var p = At(relation == 1 && s == SP.Stage.NoSale ? SP.Stage.Identity : s);
    var stale = p.Prompt;
    if (relation == 1)
    {
        if (s == SP.Stage.NoSale) p.HangUp();
        else p.Hear(stale, SP.Signal.Unclear, true);
    }
    var key = relation switch { 0 => p.Prompt, 1 => stale, 2 => new SP(true).Prompt, _ => null };
    time = valid.ValidUntil.AddSeconds(age);
    p.Hear(key, signal, final, spoken, form);
    bool expected = s == SP.Stage.Decision && signal == SP.Signal.Affirm && form == SP.SpeechForm.Direct
        && (spoken == "yes" || spoken == "  YES\t") && final && age < 0 && relation == 0;
    if ((p.Current == SP.Stage.SimulatedRequest) != expected)
        throw new Exception($"Decision / {s} / {signal} / {form} / {spoken} / final={final} / age={age} / key={relation}");
    if (expected) ++decisions;
    ++cases;
}

var seenReceipts = new HashSet<long>();
for (int n = 6; n <= 7; ++n)
for (int offset = 0; offset <= n; ++offset)
for (int word = 0; word < 16807; ++word)
{
    var flow = new VoiceFlow(n == 7);
    flow.PickupEvent(P.PERSON_SPEAKS);
    var foreign = new VoiceFlow(n == 7);
    foreign.PickupEvent(P.PERSON_SPEAKS);
    long other = foreign.PlaybackToken;
    long staleReceipt = 0;
    int index = 0, barge = 0, code = word;
    bool active = true, talking = false, ended = false, closing = false, complete = false, stopped = false;
    Track(other);
    Track(flow.PlaybackToken);
    for (int k = 0; k < offset + 5; ++k)
    {
        int op = k < offset ? 0 : code % 7;
        if (k >= offset) code /= 7;
        long previous = flow.PlaybackToken;
        switch (op)
        {
            case 0:
                flow.PlaybackDone(previous);
                if (active)
                {
                    complete = ++index == n;
                    active = !complete;
                }
                if (previous != 0) staleReceipt = previous;
                break;
            case 1: flow.PlaybackDone(staleReceipt); break;
            case 2: flow.PlaybackDone(other); break;
            case 3:
                flow.BargeIn();
                if (active)
                {
                    active = false;
                    talking = true;
                    ++barge;
                    staleReceipt = previous;
                }
                break;
            case 4:
                flow.CallerDone();
                if (talking)
                {
                    talking = false;
                    closing = barge > 2;
                    active = !closing;
                }
                break;
            case 5:
                flow.HangUp();
                active = talking = false;
                ended = true;
                break;
            case 6:
                flow.Hear(VoiceEvent.Stop);
                active = talking = false;
                stopped = true;
                closing = !ended;
                break;
        }
        if (flow.PlaybackToken != previous && flow.PlaybackToken != 0) Track(flow.PlaybackToken);
        var opStage = ended ? CallStage.Ended : closing ? CallStage.Closing : complete ? CallStage.ConsentBoundary : CallStage.Disclosures;
        if (flow.SegmentIndex != index || flow.PreambleComplete != complete || flow.StopRequested != stopped ||
            flow.Stage != opStage || (flow.PlaybackToken != 0) != active || (flow.Path != null) != complete ||
            (stopped && flow.CallBack))
            throw new Exception($"Playback / {n} / {offset} / {word} / {k} / {op} / expected stage {opStage}");
        ++disclosures;
    }
}
int calendar = 0;
var firstDate = new DateOnly(2000, 1, 1);
for (int i = 0; i < 146097; ++i)
{
    DateOnly date = firstDate.AddDays(i);
    foreach (DayOfWeek requested in Enum.GetValues<DayOfWeek>())
    {
        var result = CalendarProbe.Observe("I need an appointment on " + requested, true, date);
        if (date.DayOfWeek == requested)
        {
            var today = CalendarProbe.Observe("today", true, date, result);
            var next = CalendarProbe.Observe("next " + requested, true, date, result);
            if (result.Kind != "Clarify" || result.Dates.Length != 0 ||
                today.Kind != "Preference" || today.Dates.Length != 1 || today.Dates[0] != IsoDate(date) ||
                next.Kind != "Preference" || next.Dates.Length != 1 || next.Dates[0] != IsoDate(date.AddDays(7)))
                throw new Exception($"Calendar ambiguity / {date} / {requested}");
            calendar += 2;
        }
        else
        {
            DateOnly expected = date.AddDays(1);
            while (expected.DayOfWeek != requested) expected = expected.AddDays(1);
            if (result.Kind != "Preference" || result.Dates.Length != 1 || result.Dates[0] != IsoDate(expected))
                throw new Exception($"Calendar advance / {date} / {requested}");
        }
        if (!result.Weekdays.SequenceEqual(new[] { requested.ToString() }))
            throw new Exception($"Calendar weekday / {date} / {requested}");
        ++calendar;
    }
}
Console.WriteLine($"Gregorian calendar oracle comparisons: {calendar}.");

static string IsoDate(DateOnly d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

Console.WriteLine($"Path Cartesian checks: {cases}, accepted {decisions}; playback exhaustive transitions: {disclosures}; unique issued receipts: {distinctReceipts}.");

void Track(long receipt)
{
    if (receipt <= 0 || !seenReceipts.Add(receipt)) throw new Exception("Playback receipt replay");
    ++distinctReceipts;
}
