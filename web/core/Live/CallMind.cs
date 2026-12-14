#nullable enable
using Machines;
using SalesScenario;
using SalesVoice;

namespace SalesLive;

public enum ClosingAnswer { None, Yes, No, OtherTime, Bye, Thanks, Question }

public sealed record MindReading(VoiceDecision Decision, bool HasWords, bool Urgent, ClosingAnswer Answer, string? Floored, MindRecord? Record)
{
    public static readonly MindReading Silent = new(new VoiceDecision(VoiceEvent.Unclear, "no_words"), false, false, ClosingAnswer.None, null, null);

    public static MindReading Unusable(string reason) => new(new VoiceDecision(VoiceEvent.Unclear, reason), true, false, ClosingAnswer.None, null, null);
}

public readonly record struct StageSignal(CallerSignal? Signal, bool Hold, string Rule);

public static class CallMind
{
    public const string Source = "live";

    public static MindReading Read(IMind mind, int turn, string? text, double quality)
    {
        if (string.IsNullOrWhiteSpace(text)) return MindReading.Silent;
        var ear = new EarRecord(turn, Source, true, true, true, quality, null, null, null, text);
        var step = new ScenarioStep("text", null, null, text, null, true, quality, null, null, null, null);
        if (!SeamGate.Valid(ear, turn, step)) return MindReading.Unusable("invalid_observation");
        var record = mind.Propose(turn, step, ear, new MindContext(null, null)) with { Source = mind.Name };
        if (!SeamGate.Valid(record, turn)) record = SeamGate.Invalid(turn, mind.Name);
        var decision = record.Decision;
        string? floored = null;
        if (SeamGate.Floor(ear, text, decision) is { } floor)
        {
            decision = floor;
            floored = floor.Reason;
        }
        var inquiry = record.Inquiry;
        if (SeamGate.HazardFloor(text, decision, inquiry) is { } hazard)
        {
            inquiry = hazard;
            floored ??= "active_hazard";
        }
        bool clear = double.IsFinite(quality) && quality >= Boundary.AsrFloor && quality <= 1;
        bool urgent = clear && decision.Event != VoiceEvent.Stop && inquiry.Urgent;
        return new(decision, true, urgent, ClosingReader.Read(text), floored, record);
    }

    public static StageSignal Map(RuntimeStage stage, ClosingSm.StateId closing, MindReading reading)
    {
        var d = reading.Decision;
        if (d.Event == VoiceEvent.Stop) return new(CallerSignal.Stop, false, "stop");
        if (!reading.HasWords) return new(null, false, "silent");
        if (stage == RuntimeStage.Ended) return new(null, false, "ended");
        if (reading.Urgent) return new(CallerSignal.HumanAsked, true, "urgent_inquiry");
        if (d.RequiresSafetyReview) return new(CallerSignal.HumanAsked, true, "safety_review:" + d.Reason);
        switch (d.Event)
        {
            case VoiceEvent.Cancel:
            case VoiceEvent.DncPolicy:
            case VoiceEvent.ServiceIssue:
            case VoiceEvent.Sensitive:
            case VoiceEvent.Unlawful:
                return new(CallerSignal.HumanAsked, true, "review:" + d.Event);
            case VoiceEvent.Human:
                return new(CallerSignal.HumanAsked, false, "human");
            case VoiceEvent.Decline:
                return new(CallerSignal.NotInterested, false, "decline");
        }
        switch (stage)
        {
            case RuntimeStage.Pickup:
                return new(CallerSignal.PersonSpeaks, false, "person");
            case RuntimeStage.Closing:
                return Closing(closing, reading);
            default:
                return new(null, false, "barge_in_only");
        }
    }

    static StageSignal Closing(ClosingSm.StateId state, MindReading reading)
    {
        var d = reading.Decision;
        if (d.Event == VoiceEvent.IdentityQuestion) return new(CallerSignal.Question, false, "identity_question");
        if (d.Event == VoiceEvent.Repeat) return new(CallerSignal.PersonSpeaks, false, "repeat");
        bool readable = d.Event == VoiceEvent.Acknowledge ||
            d.Event == VoiceEvent.Unclear && d.Reason is not ("asr_quality" or "turn_length" or "invalid_observation" or "invalid_proposal");
        if (!readable) return new(CallerSignal.PersonSpeaks, false, "unclear:" + d.Reason);
        switch (reading.Answer)
        {
            case ClosingAnswer.Yes: return new(CallerSignal.Yes, false, "yes");
            case ClosingAnswer.No: return new(CallerSignal.No, false, "no");
            case ClosingAnswer.OtherTime: return new(CallerSignal.OtherTime, false, "other_time");
            case ClosingAnswer.Bye: return new(CallerSignal.Bye, false, "bye");
            case ClosingAnswer.Question: return new(CallerSignal.Question, false, "question");
            case ClosingAnswer.Thanks when InGoodbye(state): return new(CallerSignal.Bye, false, "thanks_at_goodbye");
            default: return new(CallerSignal.PersonSpeaks, false, "other");
        }
    }

    static bool InGoodbye(ClosingSm.StateId s) =>
        s == ClosingSm.StateId.WAITINGFORBYE || s == ClosingSm.StateId.AGENTSPEAKING || s == ClosingSm.StateId.POLITECLOSE ||
        s == ClosingSm.StateId.THANKINGFORBOOKING || s == ClosingSm.StateId.ANSWERINGLASTQUESTION;
}

public static class ClosingReader
{
    static readonly HashSet<string> Lead = new(StringComparer.Ordinal) { "oh", "well", "um", "umm", "uh", "uhh", "er", "erm", "so", "hmm" };

    static readonly HashSet<string> Yes = Set(
        "yes", "yeah", "yep", "yup", "yes please", "sure", "sure thing", "of course", "absolutely", "definitely", "correct",
        "that's right", "that's correct", "yes that's right", "yes that's correct", "that works", "that works for me", "works for me",
        "yes that works", "yeah that works", "yes that works for me", "yeah that works for me", "yes it does", "yeah it does", "it does",
        "sounds good", "that sounds good", "sounds great", "that sounds great", "yes sounds good", "yeah sounds good", "perfect",
        "that's perfect", "that's fine", "yes that's fine", "yeah that's fine", "that's good", "yes that's good", "that suits me",
        "yes that suits me", "yes definitely", "yes absolutely", "yeah sure", "yes sure", "sure that works", "ok that works",
        "okay that works", "ok sounds good", "okay sounds good", "ok yes", "okay yes", "ok yeah", "okay yeah");

    static readonly HashSet<string> No = Set(
        "no", "nope", "nah", "no it doesn't", "no it does not", "it doesn't", "it does not", "that doesn't work", "that does not work",
        "no that doesn't work", "no that does not work", "doesn't work", "not really", "no not really", "no sorry", "sorry no",
        "i don't think so", "no i don't think so", "that won't work", "no that won't work", "no that's not good", "that's not good");

    static readonly HashSet<string> OtherTime = Set(
        "another time", "a different time", "different time", "some other time", "other time", "another day", "a different day",
        "different day", "some other day", "not then", "not that time", "not that day", "a later time", "later", "maybe later",
        "that time doesn't work", "that time does not work", "that day doesn't work", "that day does not work",
        "can we do another time", "can we do a different time", "can we do another day", "can we do a different day",
        "could we do another time", "could we do a different time", "could we do another day", "how about another time",
        "how about another day", "can we change the time", "can we change the day", "can we pick another time",
        "no another time", "no a different time", "no another day", "no a different day", "another time please",
        "not that time another time", "i need a different time", "i need another time", "i need a different day");

    static readonly HashSet<string> Bye = Set(
        "bye", "goodbye", "good bye", "bye bye", "bye now", "ok bye", "okay bye", "alright bye", "all right bye", "thanks bye",
        "thank you bye", "ok thanks bye", "okay thanks bye", "ok thank you bye", "okay thank you bye", "see you", "see ya",
        "see you then", "talk to you later", "take care", "have a good day", "have a nice day", "have a good one", "you too",
        "you too bye", "thanks you too", "thank you you too", "cheers bye", "bye thanks", "bye thank you", "goodbye thanks",
        "goodbye thank you");

    static readonly HashSet<string> Thanks = Set(
        "thanks", "thank you", "thank you very much", "thanks a lot", "ok thanks", "okay thanks", "ok thank you", "okay thank you",
        "alright thanks", "all right thanks", "great thanks", "great thank you", "cheers", "ok cheers", "okay cheers");

    static HashSet<string> Set(params string[] items) => new(items, StringComparer.Ordinal);

    public static ClosingAnswer Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > Boundary.MaxChars) return ClosingAnswer.None;
        string words = Words(text);
        if (words.Length == 0) return ClosingAnswer.None;
        if (Yes.Contains(words)) return ClosingAnswer.Yes;
        if (No.Contains(words)) return ClosingAnswer.No;
        if (OtherTime.Contains(words)) return ClosingAnswer.OtherTime;
        if (Bye.Contains(words)) return ClosingAnswer.Bye;
        if (Thanks.Contains(words)) return ClosingAnswer.Thanks;
        return text.TrimEnd().EndsWith('?') ? ClosingAnswer.Question : ClosingAnswer.None;
    }

    public static string Words(string text)
    {
        var kept = new List<string>();
        var word = new System.Text.StringBuilder();
        foreach (char raw in text + " ")
        {
            char c = raw is '’' or '‘' ? '\'' : char.ToLowerInvariant(raw);
            if (char.IsLetter(c) || c == '\'' && word.Length > 0) { word.Append(c); continue; }
            if (char.IsDigit(c)) return "";
            if (word.Length == 0) continue;
            string w = word.ToString().TrimEnd('\'');
            word.Clear();
            if (w.Length == 0 || kept.Count > 0 && kept[^1] == w) continue;
            kept.Add(w);
        }
        int start = 0;
        while (start < kept.Count && Lead.Contains(kept[start])) start++;
        return string.Join(' ', kept.Skip(start));
    }
}
