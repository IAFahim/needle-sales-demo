using Machines;
using SalesVoice;

namespace OddCalls;

// Turns what the mind heard into the runtime's caller signals for the stage the call is in.
public static class Signals
{
    public static CallerSignal[] For(Intent intent, RuntimeStage stage)
    {
        bool pickup = stage == RuntimeStage.Pickup;
        switch (intent)
        {
            case Intent.None: case Intent.SideTalk: case Intent.Unclear:
                return pickup ? One(CallerSignal.PersonSpeaks) : Array.Empty<CallerSignal>();
            case Intent.Hello: return One(CallerSignal.PersonSpeaks);
            case Intent.Speaking: return One(pickup || stage == RuntimeStage.Disclosures ? CallerSignal.LeadConfirmed : CallerSignal.PersonSpeaks);
            case Intent.Fetching: return One(pickup || stage == RuntimeStage.Disclosures ? CallerSignal.LeadFetching : stage == RuntimeStage.Closing ? CallerSignal.HoldAsked : CallerSignal.PersonSpeaks);
            case Intent.Away: return One(stage == RuntimeStage.Closing ? CallerSignal.OtherTime : CallerSignal.LeadUnavailable);
            // A child on the line: pause the notice and wait for an adult; in Closing it is never an answer.
            case Intent.Minor: return One(stage == RuntimeStage.Disclosures ? CallerSignal.HoldAsked : stage == RuntimeStage.Closing ? CallerSignal.OtherTime : pickup ? CallerSignal.LeadFetching : CallerSignal.PersonSpeaks);
            case Intent.WrongNumber: case Intent.Deceased: return One(CallerSignal.WrongNumber);
            case Intent.Business: return One(pickup ? CallerSignal.BusinessGreeting : CallerSignal.WrongNumber);
            // a greeting is not the beep: wait for the beep or the quiet after it before leaving a message
            case Intent.Machine: return One(CallerSignal.MachineGreeting);
            case Intent.Screener: return One(CallerSignal.ScreenerPrompt);
            case Intent.Relay: return One(CallerSignal.RelayOperator);
            case Intent.Bot: return One(pickup ? CallerSignal.BotDetected : CallerSignal.NotInterested);
            case Intent.Yes: return One(CallerSignal.Yes);
            case Intent.No: return One(CallerSignal.No);
            case Intent.OtherTime: case Intent.Driving: return One(CallerSignal.OtherTime);
            case Intent.Question: case Intent.Identity: case Intent.Privacy: case Intent.Repeat: return One(CallerSignal.Question);
            case Intent.Bye: return One(CallerSignal.Bye);
            case Intent.NotInterested: return One(CallerSignal.NotInterested);
            // "send me something in writing": nothing can be sent from the call, so offer a callback with the details
            case Intent.WrittenInfo: return One(pickup ? CallerSignal.PersonSpeaks : CallerSignal.OtherTime);
            // "back out of the Tuesday thing" in the goodbye cancels the visit; it is not a request for a person
            case Intent.Cancel: return One(stage == RuntimeStage.Closing ? CallerSignal.NotInterested : CallerSignal.HumanAsked);
            case Intent.Human: case Intent.Service: case Intent.Unlawful: return One(CallerSignal.HumanAsked);
            case Intent.Distress: return One(CallerSignal.Distress);
            case Intent.Stop: case Intent.Threat: return One(CallerSignal.Stop);
            case Intent.Back: return One(pickup ? CallerSignal.PersonSpeaks : CallerSignal.Back);
            case Intent.Ack: return One(CallerSignal.PersonSpeaks);
            // "hold on, let me get him" at pickup: wait for the lead instead of playing the notice to an empty room
            case Intent.Hold: return One(pickup ? CallerSignal.LeadFetching : CallerSignal.HoldAsked);
            default: return Array.Empty<CallerSignal>();
        }
    }

    static CallerSignal[] One(CallerSignal s) => new[] { s };

    // Round 0: only the labels the voice boundary has today.
    public static Intent FromDecision(VoiceDecision d) => d.Event switch
    {
        VoiceEvent.Stop => Intent.Stop,
        VoiceEvent.Cancel => Intent.Cancel,
        VoiceEvent.Human => Intent.Human,
        VoiceEvent.IdentityQuestion => Intent.Identity,
        VoiceEvent.DncPolicy => Intent.Privacy,
        VoiceEvent.ServiceIssue => Intent.Service,
        VoiceEvent.Sensitive => Intent.Distress,
        VoiceEvent.Unlawful => Intent.Unlawful,
        VoiceEvent.Repeat => Intent.Repeat,
        VoiceEvent.Acknowledge => Intent.Ack,
        VoiceEvent.Decline => Intent.NotInterested,
        VoiceEvent.Unclear when d.Reason == "threat" => Intent.Threat,
        _ => Intent.Unclear,
    };
}
