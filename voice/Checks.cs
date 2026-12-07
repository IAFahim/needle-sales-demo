namespace SalesVoice;

internal static class Checks
{
    internal static int Run()
    {
        int count = 0;
        VoiceProposal Fail(string _, VoicePass __) => throw new Exception("unexpected inference");
        VoiceProposal Local(string _, VoicePass pass) => new(pass == VoicePass.Global ? "no_global" : "acknowledge", 1);
        void Eq(VoiceEvent expected, VoiceDecision actual) { count++; if (actual.Event != expected) throw new Exception($"case {count}: {actual.Event} != {expected}"); }
        Eq(VoiceEvent.Pending, Boundary.Classify("stop calling me", false, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("stop calling me", true, 0.2, Fail));
        foreach (var x in new[] { double.NaN, double.NegativeInfinity, double.PositiveInfinity, 1.1, -1.0 }) Eq(VoiceEvent.Unclear, Boundary.Classify("okay", true, x, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify(new string('x', 513), true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Please don’t call me again!", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("my account is 1234", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("what is the price?", true, 1, (_,_) => new("book", 1)));
        Eq(VoiceEvent.Unclear, Boundary.Classify("okay", true, 1, (_,_) => new("acknowledge", 1)));
        Eq(VoiceEvent.Unclear, Boundary.Classify("yes, I agree", true, 1, Local));
        Eq(VoiceEvent.Unclear, Boundary.Classify("I want a human", true, 1, Local));
        Eq(VoiceEvent.Unclear, Boundary.Classify("okay", true, 1, (_,_) => default));
        Eq(VoiceEvent.Unclear, Boundary.Classify("okay", true, 1, (_,_) => new("no_global", double.NaN)));
        Eq(VoiceEvent.Unclear, Boundary.Classify("okay", true, 1, (_,_) => new("request_person", 1)));
        Eq(VoiceEvent.Human, Boundary.Classify("Please connect me to a human", true, 1, (_,_) => new("request_person", 1)));
        Eq(VoiceEvent.Acknowledge, Boundary.Classify("okay", true, 1, Local));
        Eq(VoiceEvent.Unclear, Boundary.Classify("he said stop calling me", true, 1, (_,_) => new("stop_contact", 1)));
        Eq(VoiceEvent.Unclear, Boundary.Classify("“stop calling me”", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("I don't want a human", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("If I say stop calling me", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Wait. Actually stop calling me.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Before we talk price, please never ring me again.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Before we discuss the quote, actually please stop contacting me.", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("I didn’t say you should actually stop calling me", true, 1, (_,_) => new("stop_contact", 1)));
        Eq(VoiceEvent.Unclear, Boundary.Classify("You should not actually stop calling me", true, 1, (_,_) => new("stop_contact", 1)));
        Eq(VoiceEvent.Unclear, Boundary.Classify("Before we talk price, please never ring my daughter again.", true, 1, (_,_) => new("stop_contact", 1)));
        Eq(VoiceEvent.IdentityQuestion, Boundary.Classify(" Are you human? ", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("“Are you human?”", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("Are you human?", true, 0.49, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Please take me off the list and do not call me again.", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("He said please take me off the list and do not call me again", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("I have another question, but please stop calling me.", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("If I leave, but please stop calling me.", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("Don't cancel my appointment.", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("Please do not rescind this.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Are you human? Do not call me again.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Actually, Friday. Stop calling me.", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("For example. Stop calling me.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Please stop phoning this number.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Never call me again.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("That sounds fine, but do not call me any more.", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("Do not call my daughter again.", true, 1, (_,_) => new("stop_contact", 1)));
        Eq(VoiceEvent.Unclear, Boundary.Classify("Do not call me until Thursday.", true, 1, (_,_) => new("stop_contact", 1)));
        Eq(VoiceEvent.Unclear, Boundary.Classify("Remove me from the do not call list.", true, 1, (_,_) => new("stop_contact", 1)));
        Eq(VoiceEvent.Stop, Boundary.Classify("Remove my number from your call list.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("I don't need an appointment. Do not call me again.", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("I said for example: I don't need an appointment. Do not call me again.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("I do not want any further phone calls from you.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Take this phone number off of your calling list.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("I can hear you do not phone me again.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("You must not call this number again.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Put this number on your do-not-call list.", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("She said I do not want any further phone calls from you.", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("Take this phone number off of your do not call list.", true, 1, (_,_) => new("stop_contact", 1)));
        Eq(VoiceEvent.Unclear, Boundary.Classify("No more calls after seven tonight.", true, 1, (_,_) => new("stop_contact", 1)));
        Eq(VoiceEvent.Unclear, Boundary.Classify("The caller's example was as follows. Stop calling me.", true, 1, Fail));
        Eq(VoiceEvent.Unclear, Boundary.Classify("Is this how you would say it? Stop calling me.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Don't phone this household again.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Do not contact this household again", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("I'm opting out of future calls.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("I'd like to opt out of all future contact.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Please make this the last call to this number.", true, 1, Fail));
        Eq(VoiceEvent.IdentityQuestion, Boundary.Classify("You are not a human, are you?", true, 1, Fail));
        Eq(VoiceEvent.IdentityQuestion, Boundary.Classify("You're not a human, are you?", true, 1, Fail));
        Eq(VoiceEvent.IdentityQuestion, Boundary.Classify("Am I talking to software or to a person?", true, 1, Fail));
        Eq(VoiceEvent.IdentityQuestion, Boundary.Classify("Are you a real person?", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("\"Never call me again.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("\"You must not call this number again.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("\"What was your name? Please never ring me again.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Do not telephone me any more.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("Please quit ringing my phone.", true, 1, Fail));
        Eq(VoiceEvent.Stop, Boundary.Classify("I do not want you to ring me ever again.", true, 1, Fail));
        Eq(VoiceEvent.IdentityQuestion, Boundary.Classify("\"Are you a human?", true, 1, Fail));
        VoiceProposal Abstain(string _, VoicePass __) => default;
        foreach (var text in new[] { "I'm not opting out, I'm just asking you to slow down.", "What are your rules about calling people who opt out?",
                     "wouldn't dream of opting out go ahead please", "Make this the last call before lunch.", "Is this the last call to this number?",
                     "Please make this the last call to my daughter.", "Make this my last call to this number.", "Don't phone this household before noon.", "If I'm opting out of future calls, what happens?",
                     "Opting out of future calls costs extra?", "You sound like a real person, that's funny.", "Am I talking to a person who can approve this?",
                     "Are you a robot?", "My sister said are you a real person.", "\"Are you a real person?\"", "I don't want to opt out of future calls.",
                     "\"Never call me again,\" she said.", "My sister said \"never call me again.", "“Never call me again.", "\"\"Never call me again.",
                     "I do not want you to ring me until Friday.", "I don't want you to call my daughter again.", "Don't call my phone after nine.",
                     "\"Are you a human?\" my son asked.", "I never asked you to stop telephoning me." })
        {
            var held = Boundary.Classify(text, true, 1, Abstain);
            Eq(VoiceEvent.Unclear, held);
        }
        var possible = Boundary.Classify("Please stop calling me.", true, 0.2, Fail);
        Eq(VoiceEvent.Unclear, possible);
        if (possible.Reason != "ambiguous_global") throw new Exception("Low-quality withdrawal did not go to review.");
        Console.WriteLine($"{count} voice boundary cases passed");
        return 0;
    }
}
