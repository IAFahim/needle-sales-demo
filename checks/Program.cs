using System;
using Machines;
using System.Collections.Generic;
using P = Machines.PickupSm.EventId;
using D = Machines.DisclosuresPlayingSm.EventId;
using CE = Machines.ClosingSm.EventId;
if (args.Length == 2 && args[0] == "--voice-replay") return VoiceReplay.Run(args[1]);
if (args.Length >= 3 && args[0] == "--rt-replay") return CallRuntimeChecks.Replay(args[1], args[2], args.Length > 3);
int rtSeeds = 50000, rtSteps = 80, searchDepth = 8;
bool showTime = false;
for (int i = 0; i < args.Length; i++)
{
    bool hasValue = i + 1 < args.Length && int.TryParse(args[i + 1], out _);
    switch (args[i])
    {
        case "--rt-seeds" when hasValue: rtSeeds = int.Parse(args[++i]); break;
        case "--rt-steps" when hasValue: rtSteps = int.Parse(args[++i]); break;
        case "--depth" when hasValue: searchDepth = int.Parse(args[++i]); break;
        case "--time": showTime = true; break;
        default:
            Console.Error.WriteLine("usage: Checks [--rt-seeds N] [--rt-steps N] [--depth N] [--time] | --rt-replay <setup> <ops> [trace] | --voice-replay <file>");
            return 2;
    }
}
static string Run(bool inbound, bool vm, params P[] es){ var m=new PickupSm(); m.vars.inbound=inbound; m.vars.voicemailAllowed=vm; m.Start(); foreach(var e in es) m.DispatchEvent(e); return m.stateId.ToString(); }
int failed = 0;
void Check(string name, string got, string want)
{
    if (got == want) Console.WriteLine("ok   " + name + " -> " + got);
    else
    {
        failed++;
        Console.Error.WriteLine("FAIL " + name + " -> " + got + " (expected " + want + ")");
    }
}
Check("1 ordinary", Run(false,false,P.PERSON_SPEAKS), "READYFOROPENING");
Check("2 silent line", Run(false,false,P.SILENCE_TICK,P.SILENCE_TICK,P.SILENCE_TICK), "CALLBACKLATER");
Check("2b two ticks still hello", Run(false,false,P.SILENCE_TICK,P.SILENCE_TICK), "AGENTSAYSHELLO");
Check("3 answers after hello", Run(false,false,P.SILENCE_TICK,P.PERSON_SPEAKS), "READYFOROPENING");
Check("4 voicemail not allowed", Run(false,false,P.MACHINE_GREETING), "CALLBACKLATER");
Check("5 voicemail allowed", Run(false,true,P.MACHINE_GREETING,P.BEEP,P.MESSAGE_DONE), "LEFTMESSAGE");
Check("5b no beep", Run(false,true,P.MACHINE_GREETING,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT), "CALLBACKLATER");
Check("5c timeout during message ignored", Run(false,true,P.MACHINE_GREETING,P.BEEP,P.PICKUP_TIMEOUT), "LEAVINGMESSAGE");
Check("6 heard after asking", Run(false,false,P.HELLO_REPEATED,P.AGENT_HEARD), "READYFOROPENING");
Check("6b asks twice", Run(false,false,P.HELLO_REPEATED,P.HELLO_REPEATED), "ONEWAYAUDIO");
Check("6c still can't hear", Run(false,false,P.HELLO_REPEATED,P.HELLO_REPEATED,P.HELLO_REPEATED), "CALLBACKLATER");
Check("7 business", Run(false,false,P.BUSINESS_GREETING,P.WRONG_NUMBER,P.GOODBYE_DONE), "DONOTCALLBACK");
Check("7b bot", Run(false,false,P.BOT_DETECTED,P.GOODBYE_DONE), "DONOTCALLBACK");
Check("8 screener then owner", Run(false,false,P.SCREENER_PROMPT,P.PERSON_SPEAKS), "READYFOROPENING");
Check("8b screener to voicemail", Run(false,true,P.SCREENER_PROMPT,P.MACHINE_GREETING), "WAITINGFORBEEP");
Check("9 relay two waits", Run(false,false,P.RELAY_OPERATOR,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT), "RELAYORCAPTIONS");
Check("9b relay third wait", Run(false,false,P.RELAY_OPERATOR,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT), "CALLBACKLATER");
Check("10 inbound", Run(true,false,P.PERSON_SPEAKS), "READYFOROPENING");
Check("11 already talking", Run(false,false,P.SPEECH_AT_PICKUP,P.CALLER_DONE), "READYFOROPENING");
Check("12 stop", Run(false,true,P.MACHINE_GREETING,P.STOP), "STOPCALLING");
Check("13 hangup", Run(false,false,P.HANGUP), "CALLERHUNGUP");
var d=new DisclosuresPlayingSm(); d.Start(); for(int i=0;i<6;i++) d.DispatchEvent(D.SEGMENT_DONE); Check("D complete", d.stateId.ToString(), "COMPLETE");
Check("14 long talk gets a hello", Run(false,false,P.SPEECH_AT_PICKUP,P.PICKUP_TIMEOUT), "AGENTSAYSHELLO");
Check("15 timeout during goodbye ignored", Run(false,false,P.BOT_DETECTED,P.PICKUP_TIMEOUT), "BOTANSWERS");
Check("16 can't hear then silence", Run(false,false,P.HELLO_REPEATED,P.PICKUP_TIMEOUT), "CALLBACKLATER");
Check("17 inbound silent", Run(true,false,P.PICKUP_TIMEOUT), "CALLBACKLATER");
Check("18 screener one extra wait", Run(false,false,P.SCREENER_PROMPT,P.PICKUP_TIMEOUT), "SCREENINGASSISTANT");
Check("18b screener silent", Run(false,false,P.SCREENER_PROMPT,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT), "CALLBACKLATER");
Check("RT3.P1 red team r03: a screener that says stay on the line is waited for, not hung up on", Run(false,false,P.SCREENER_PROMPT,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT), "SCREENINGASSISTANT");
Check("R1.1 talk then voicemail", Run(false,false,P.SPEECH_AT_PICKUP,P.MACHINE_GREETING), "CALLBACKLATER");
Check("R1.1b talk then voicemail allowed", Run(false,true,P.SPEECH_AT_PICKUP,P.MACHINE_GREETING), "WAITINGFORBEEP");
Check("R1.1c talk then screener", Run(false,false,P.SPEECH_AT_PICKUP,P.SCREENER_PROMPT), "SCREENINGASSISTANT");
Check("R1.1d talk then business", Run(false,false,P.SPEECH_AT_PICKUP,P.BUSINESS_GREETING), "ASKINGFORLEAD");
Check("R1.1e talk then can't hear", Run(false,false,P.SPEECH_AT_PICKUP,P.HELLO_REPEATED), "ONEWAYAUDIO");
Check("R1.1f talk, pause, done", Run(false,false,P.SPEECH_AT_PICKUP,P.SILENCE_TICK,P.CALLER_DONE), "READYFOROPENING");
Check("R1.2 picks up after beep", Run(false,true,P.MACHINE_GREETING,P.BEEP,P.PERSON_SPEAKS), "READYFOROPENING");
Check("R1.2b picks up during greeting", Run(false,true,P.MACHINE_GREETING,P.PERSON_SPEAKS), "READYFOROPENING");
Check("R1.3 screener asks again", Run(false,false,P.SCREENER_PROMPT,P.SCREENER_PROMPT,P.PERSON_SPEAKS), "READYFOROPENING");
Check("R1.3b owner after a long hold", Run(false,false,P.SCREENER_PROMPT,P.PICKUP_TIMEOUT,P.PERSON_SPEAKS), "READYFOROPENING");
Check("R1.4 inbound talks first", Run(true,false,P.SPEECH_AT_PICKUP,P.CALLER_DONE), "READYFOROPENING");
Check("R1.4b inbound can't hear", Run(true,false,P.HELLO_REPEATED,P.AGENT_HEARD), "READYFOROPENING");
{ var m=new PickupSm(); m.vars.inbound=true; m.Start(); m.DispatchEvent(P.RELAY_OPERATOR); m.DispatchEvent(P.PERSON_SPEAKS); Check("R1.4c inbound relay", m.stateId+" relay="+m.vars.relayMode, "READYFOROPENING relay=True"); }
Check("R1.4d inbound silent", Run(true,false,P.SILENCE_TICK), "AGENTSAYSHELLO");
Check("R1.5 voicemail no beep", Run(false,true,P.MACHINE_GREETING,P.SILENCE_TICK,P.SILENCE_TICK), "LEAVINGMESSAGE");
Check("R1.5b bare beep", Run(false,true,P.BEEP), "LEAVINGMESSAGE");
Check("R1.5c bare beep not allowed", Run(false,false,P.BEEP), "CALLBACKLATER");
Check("R1.7 heard after second ask", Run(false,false,P.HELLO_REPEATED,P.HELLO_REPEATED,P.AGENT_HEARD), "READYFOROPENING");
Check("R1.7b says something else", Run(false,false,P.HELLO_REPEATED,P.PERSON_SPEAKS), "READYFOROPENING");
Check("R2.1 pause in greeting", Run(false,true,P.MACHINE_GREETING,P.SILENCE_TICK), "WAITINGFORBEEP");
Check("R2.1b pause then more greeting", Run(false,true,P.MACHINE_GREETING,P.SILENCE_TICK,P.MACHINE_GREETING,P.SILENCE_TICK), "WAITINGFORBEEP");
{ var m=new PickupSm(); m.vars.voicemailAllowed=true; m.Start(); foreach(var e in new[]{P.MACHINE_GREETING,P.SILENCE_TICK,P.SILENCE_TICK,P.BEEP}) m.DispatchEvent(e); Check("R2.1c late beep restarts", m.stateId+" restarts="+m.vars.messageRestarts, "LEAVINGMESSAGE restarts=1"); m.DispatchEvent(P.BEEP); Check("R2.1d second late beep", m.stateId+" restarts="+m.vars.messageRestarts, "LEAVINGMESSAGE restarts=1"); }
Check("R2.2 hello during message", Run(false,true,P.MACHINE_GREETING,P.BEEP,P.HELLO_REPEATED,P.AGENT_HEARD), "READYFOROPENING");
Check("R2.2b hello after screener", Run(false,false,P.SCREENER_PROMPT,P.HELLO_REPEATED,P.PERSON_SPEAKS), "READYFOROPENING");
Check("R2.3 sole trader", Run(false,false,P.BUSINESS_GREETING,P.LEAD_CONFIRMED), "READYFOROPENING");
Check("R2.3b business silent", Run(false,false,P.BUSINESS_GREETING,P.PICKUP_TIMEOUT), "CALLBACKLATER");
Check("R2.5 long greeting", Run(false,true,P.MACHINE_GREETING,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT,P.BEEP), "LEAVINGMESSAGE");
Check("R2.6 endless talk", Run(false,false,P.SPEECH_AT_PICKUP,P.PICKUP_TIMEOUT,P.SILENCE_TICK,P.SILENCE_TICK), "CALLBACKLATER");
Check("R2.6b endless talk then they answer", Run(false,false,P.SPEECH_AT_PICKUP,P.PICKUP_TIMEOUT,P.PERSON_SPEAKS), "READYFOROPENING");
Check("R2.7 name after the tone", Run(false,false,P.SCREENER_PROMPT,P.BEEP,P.PERSON_SPEAKS), "READYFOROPENING");
{ var m=new PickupSm(); m.Start(); m.DispatchEvent(P.SCREENER_PROMPT); m.DispatchEvent(P.BEEP); Check("R2.7b answered after tone", m.stateId+" beeps="+m.vars.screenerBeeps, "SCREENINGASSISTANT beeps=1"); }
Check("R2.7c second beep is voicemail", Run(false,true,P.SCREENER_PROMPT,P.BEEP,P.BEEP), "LEAVINGMESSAGE");
Check("R2.8 mailbox full", Run(false,true,P.MACHINE_GREETING,P.SILENCE_TICK,P.HANGUP), "CALLBACKLATER");
string R(bool inb, bool vm, params P[] es){ var m=new PickupSm(); m.vars.inbound=inb; m.vars.voicemailAllowed=vm; m.Start(); foreach(var e in es) m.DispatchEvent(e); return m.stateId+" cb="+m.vars.callBack; }
Check("R3.1 sole trader vm", R(false,true,P.BUSINESS_GREETING,P.MACHINE_GREETING,P.BEEP,P.MESSAGE_DONE), "LEFTMESSAGE cb=False");
Check("R3.1b biz vm not allowed", R(false,false,P.BUSINESS_GREETING,P.MACHINE_GREETING), "CALLBACKLATER cb=True");
Check("R3.1c biz ivr", R(false,false,P.BUSINESS_GREETING,P.BOT_DETECTED,P.GOODBYE_DONE), "DONOTCALLBACK cb=False");
Check("R3.1d biz bare beep", R(false,true,P.BUSINESS_GREETING,P.BEEP), "LEAVINGMESSAGE cb=False");
Check("R3.2 who's calling", R(false,false,P.BUSINESS_GREETING,P.PERSON_SPEAKS,P.SILENCE_TICK,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R3.2b gatekeeper keeps talking", R(false,false,P.BUSINESS_GREETING,P.PERSON_SPEAKS,P.PERSON_SPEAKS,P.PERSON_SPEAKS), "LEADAWAY cb=False");
Check("R3.2c silence in ask not ended", R(false,false,P.BUSINESS_GREETING,P.SILENCE_TICK,P.SILENCE_TICK,P.SILENCE_TICK), "ASKINGFORLEAD cb=False");
Check("R3.2d greeting continues ignored", R(false,false,P.BUSINESS_GREETING,P.BUSINESS_GREETING,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R3.3 hold", R(false,false,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R3.3b hold forever", R(false,false,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT), "CALLBACKLATER cb=True");
Check("R3.3c hold silence", R(false,false,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.SILENCE_TICK,P.SILENCE_TICK,P.SILENCE_TICK,P.PERSON_SPEAKS), "ASKINGFORLEAD cb=False");
Check("R3.3c2 hold silence then Mike", R(false,false,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.SILENCE_TICK,P.SILENCE_TICK,P.SILENCE_TICK,P.PERSON_SPEAKS,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R3.3d transferred to vm", R(false,true,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.MACHINE_GREETING,P.BEEP,P.MESSAGE_DONE), "LEFTMESSAGE cb=False");
Check("R3.3e back: he's busy", R(false,false,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.LEAD_UNAVAILABLE,P.GOODBYE_DONE), "CALLBACKLATER cb=True");
Check("R3.4 lead out", R(false,false,P.BUSINESS_GREETING,P.LEAD_UNAVAILABLE,P.GOODBYE_DONE), "CALLBACKLATER cb=True");
Check("R3.4b lead out timeout ignored", R(false,false,P.BUSINESS_GREETING,P.LEAD_UNAVAILABLE,P.PICKUP_TIMEOUT), "LEADAWAY cb=False");
Check("R3.4c walked in during goodbye", R(false,false,P.BUSINESS_GREETING,P.LEAD_UNAVAILABLE,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R3.4d wrong number walked in", R(false,false,P.BUSINESS_GREETING,P.WRONG_NUMBER,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R3.4e wrong number still banned", R(false,false,P.BUSINESS_GREETING,P.WRONG_NUMBER,P.PERSON_SPEAKS,P.GOODBYE_DONE), "DONOTCALLBACK cb=False");
Check("R3.4f goodbye ignores greetings", R(false,true,P.BUSINESS_GREETING,P.WRONG_NUMBER,P.MACHINE_GREETING,P.HELLO_REPEATED,P.GOODBYE_DONE), "DONOTCALLBACK cb=False");
Check("R3.5 oneway hangup", R(false,false,P.HELLO_REPEATED,P.HANGUP), "CALLERHUNGUP cb=True");
Check("R3.5b vm pickup hangup", R(false,true,P.MACHINE_GREETING,P.BEEP,P.HELLO_REPEATED,P.HANGUP), "CALLERHUNGUP cb=True");
Check("R3.5c screener hello hangup", R(false,false,P.SCREENER_PROMPT,P.HELLO_REPEATED,P.HANGUP), "CALLERHUNGUP cb=True");
Check("R3.5d dead air hangup", R(false,false,P.SILENCE_TICK,P.HANGUP), "CALLERHUNGUP cb=True");
Check("R3.5e bot hangup still banned", R(false,false,P.BOT_DETECTED,P.HANGUP), "DONOTCALLBACK cb=False");
Check("R3.5f stop still stops", R(false,false,P.HELLO_REPEATED,P.STOP), "STOPCALLING cb=False");
Check("R3.6 trader can't hear", R(false,false,P.BUSINESS_GREETING,P.HELLO_REPEATED,P.AGENT_HEARD), "ASKINGFORLEAD cb=False");
Check("R3.6b then confirms", R(false,false,P.BUSINESS_GREETING,P.HELLO_REPEATED,P.AGENT_HEARD,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R3.6c never hears", R(false,false,P.BUSINESS_GREETING,P.HELLO_REPEATED,P.HELLO_REPEATED,P.HELLO_REPEATED), "CALLBACKLATER cb=True");
Check("R3.6d biz then screener", R(false,false,P.BUSINESS_GREETING,P.SCREENER_PROMPT), "SCREENINGASSISTANT cb=False");
Check("R3.7 prank hello greeting", R(false,true,P.HELLO_REPEATED,P.MACHINE_GREETING,P.BEEP,P.MESSAGE_DONE), "LEFTMESSAGE cb=False");
Check("R3.7b prank not allowed", R(false,false,P.HELLO_REPEATED,P.MACHINE_GREETING), "CALLBACKLATER cb=True");
Check("R3.8 relay vm", R(false,true,P.RELAY_OPERATOR,P.MACHINE_GREETING,P.BEEP,P.MESSAGE_DONE), "LEFTMESSAGE cb=False");
Check("R3.8b relay silence kept", R(false,false,P.RELAY_OPERATOR,P.SILENCE_TICK,P.SILENCE_TICK,P.SILENCE_TICK,P.PERSON_SPEAKS), "READYFOROPENING cb=False");
Check("R3.x msg not restarted by greeting", R(false,true,P.MACHINE_GREETING,P.BEEP,P.MACHINE_GREETING), "LEAVINGMESSAGE cb=False");
Check("R3.x vm ignores business greeting", R(false,true,P.MACHINE_GREETING,P.BUSINESS_GREETING,P.BEEP), "LEAVINGMESSAGE cb=False");
Check("R3.x screener not banned as bot", R(false,false,P.SCREENER_PROMPT,P.BOT_DETECTED), "SCREENINGASSISTANT cb=False");
Check("R3.x oneway then screener", R(false,false,P.HELLO_REPEATED,P.SCREENER_PROMPT), "SCREENINGASSISTANT cb=False");
Check("R3.x inbound business", R(true,false,P.BUSINESS_GREETING,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R3.x vm pickup hello heard", R(false,true,P.MACHINE_GREETING,P.BEEP,P.HELLO_REPEATED,P.AGENT_HEARD), "READYFOROPENING cb=False");
string Q(bool inb, bool vm, params P[] es){ var m=new PickupSm(); m.vars.inbound=inb; m.vars.voicemailAllowed=vm; m.Start(); foreach(var e in es) m.DispatchEvent(e); return m.stateId+" cb="+m.vars.callBack+" pu="+m.vars.pickedUpDuringMessage; }
Check("R4.1 can't hear, then 'this is Mike'", R(false,false,P.BUSINESS_GREETING,P.HELLO_REPEATED,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R4.1b can't hear, then 'he's out'", R(false,false,P.BUSINESS_GREETING,P.HELLO_REPEATED,P.LEAD_UNAVAILABLE,P.GOODBYE_DONE), "CALLBACKLATER cb=True");
Check("R4.1c can't hear, then 'hold on'", R(false,false,P.BUSINESS_GREETING,P.HELLO_REPEATED,P.LEAD_FETCHING,P.PICKUP_TIMEOUT), "HOLDINGFORLEAD cb=False");
Check("R4.1d can't hear, then wrong number", R(false,false,P.BUSINESS_GREETING,P.HELLO_REPEATED,P.WRONG_NUMBER,P.PICKUP_TIMEOUT,P.GOODBYE_DONE), "DONOTCALLBACK cb=False");
Check("R4.1e screener then Mike", R(false,false,P.SCREENER_PROMPT,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R4.1f Mike picks up during message", Q(false,true,P.MACHINE_GREETING,P.BEEP,P.LEAD_CONFIRMED,P.MESSAGE_DONE), "READYFOROPENING cb=False pu=True");
Check("R4.1g wrong number picks up during message", R(false,true,P.MACHINE_GREETING,P.BEEP,P.WRONG_NUMBER,P.GOODBYE_DONE), "DONOTCALLBACK cb=False");
Check("R4.1h plain call 'this is Mike'", R(false,false,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R4.1i silent then 'Mike speaking'", R(false,false,P.SILENCE_TICK,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R4.1j screener then 'he's not here'", R(false,false,P.SCREENER_PROMPT,P.LEAD_UNAVAILABLE,P.GOODBYE_DONE), "CALLBACKLATER cb=True");
Check("R4.1k wrong number repeated: no second goodbye", R(false,false,P.BUSINESS_GREETING,P.WRONG_NUMBER,P.WRONG_NUMBER,P.GOODBYE_DONE), "DONOTCALLBACK cb=False");
{ var m=new PickupSm(); m.Start(); foreach(var e in new[]{P.BUSINESS_GREETING,P.WRONG_NUMBER}) m.DispatchEvent(e); var before=m.stateId; m.DispatchEvent(P.WRONG_NUMBER); Check("R4.1k2 still in goodbye", before+">"+m.stateId, "BUSINESSANSWERS>BUSINESSANSWERS"); }
Check("R4.1l 'he's out' repeated: one goodbye", R(false,false,P.BUSINESS_GREETING,P.LEAD_UNAVAILABLE,P.LEAD_UNAVAILABLE,P.GOODBYE_DONE), "CALLBACKLATER cb=True");
Check("R4.1m 'he's out... oh he just walked in, hold on'", R(false,false,P.BUSINESS_GREETING,P.LEAD_UNAVAILABLE,P.LEAD_FETCHING,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R4.1n hold counters kept across Pickup routes", T2(), "waits=3");
string T2(){ var m=new PickupSm(); m.Start(); foreach(var e in new[]{P.BUSINESS_GREETING,P.LEAD_FETCHING,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT,P.LEAD_FETCHING}) m.DispatchEvent(e); return "waits="+m.vars.leadWaits; }
Check("R4.1o hold re-said, budget still ends", R(false,false,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT,P.LEAD_FETCHING,P.PICKUP_TIMEOUT), "CALLBACKLATER cb=True");
Check("R4.1p stop still wins", R(false,false,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.STOP), "STOPCALLING cb=False");
Check("R4.2 hold recording as bot", R(false,false,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.BOT_DETECTED,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R4.2b hold recording as business greeting", R(false,false,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.PICKUP_TIMEOUT,P.BUSINESS_GREETING,P.PICKUP_TIMEOUT), "HOLDINGFORLEAD cb=False");
Check("R4.2c IVR before a hold still banned", R(false,false,P.BUSINESS_GREETING,P.BOT_DETECTED,P.GOODBYE_DONE), "DONOTCALLBACK cb=False");
Check("R4.2d transfer to vm during hold still works", R(false,true,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.BUSINESS_GREETING,P.MACHINE_GREETING,P.BEEP,P.MESSAGE_DONE), "LEFTMESSAGE cb=False");
Check("R4.3 hold beep, vm allowed", R(false,true,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.BEEP,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R4.3b hold beep, vm not allowed", R(false,false,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.BEEP), "HOLDINGFORLEAD cb=False");
Check("R4.3c sole trader vm beep kept (R3.1d)", R(false,true,P.BUSINESS_GREETING,P.BEEP), "LEAVINGMESSAGE cb=False");
Check("R4.4 receptionist checks in", R(false,false,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.PERSON_SPEAKS), "ASKINGFORLEAD cb=False");
Check("R4.4b 'still looking, hold on'", R(false,false,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.PERSON_SPEAKS,P.LEAD_FETCHING,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R4.4c Mike 'hello?' after gatekeeper used both asks", R(false,false,P.BUSINESS_GREETING,P.PERSON_SPEAKS,P.PERSON_SPEAKS,P.LEAD_FETCHING,P.PERSON_SPEAKS,P.PERSON_SPEAKS,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R4.5 third question: polite close", R(false,false,P.BUSINESS_GREETING,P.PERSON_SPEAKS,P.PERSON_SPEAKS,P.PERSON_SPEAKS,P.GOODBYE_DONE), "CALLBACKLATER cb=True");
Check("R4.5b 'oh hold on' during the close", R(false,false,P.BUSINESS_GREETING,P.PERSON_SPEAKS,P.PERSON_SPEAKS,P.PERSON_SPEAKS,P.LEAD_FETCHING,P.LEAD_CONFIRMED), "READYFOROPENING cb=False");
Check("R4.5c two questions still answered", R(false,false,P.BUSINESS_GREETING,P.PERSON_SPEAKS,P.PERSON_SPEAKS), "ASKINGFORLEAD cb=False");
Check("R4.6 hold, can't hear, heard: asks for lead", R(false,false,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.HELLO_REPEATED,P.AGENT_HEARD,P.LEAD_FETCHING,P.PICKUP_TIMEOUT), "HOLDINGFORLEAD cb=False");
Check("R4.7 two dropouts", R(false,false,P.BUSINESS_GREETING,P.HELLO_REPEATED,P.AGENT_HEARD,P.HELLO_REPEATED,P.HELLO_REPEATED), "CALLBACKLATER cb=True");
string F(bool inb, bool vm, params P[] es){ var m=new PickupSm(); m.vars.inbound=inb; m.vars.voicemailAllowed=vm; m.Start(); foreach(var e in es) m.DispatchEvent(e); return m.stateId+" cb="+m.vars.callBack+" dead="+m.vars.numberDead; }
Check("R5.2 not in service at pickup", F(false,false,P.NOT_IN_SERVICE), "DONOTCALLBACK cb=False dead=True");
Check("R5.2b intercept taken for voicemail, message started", F(false,true,P.MACHINE_GREETING,P.SILENCE_TICK,P.SILENCE_TICK,P.NOT_IN_SERVICE), "DONOTCALLBACK cb=False dead=True");
Check("R5.2c intercept heard as speech at pickup", F(false,false,P.SPEECH_AT_PICKUP,P.NOT_IN_SERVICE), "DONOTCALLBACK cb=False dead=True");
Check("R5.2d intercept first taken for a bot", F(false,false,P.BOT_DETECTED,P.NOT_IN_SERVICE), "DONOTCALLBACK cb=False dead=True");
Check("R5.2e temporary carrier message", F(false,false,P.UNREACHABLE), "CALLBACKLATER cb=True dead=False");
Check("R5.2f temporary message first taken for a bot", F(false,false,P.BOT_DETECTED,P.UNREACHABLE), "CALLBACKLATER cb=True dead=False");
Check("R5.2g temporary message taken for voicemail", F(false,true,P.MACHINE_GREETING,P.UNREACHABLE), "CALLBACKLATER cb=True dead=False");
Check("R5.2h temporary message after speech at pickup", F(false,false,P.SPEECH_AT_PICKUP,P.UNREACHABLE), "CALLBACKLATER cb=True dead=False");
Check("R5.2i real bot still banned, not marked dead", F(false,false,P.BOT_DETECTED,P.GOODBYE_DONE), "DONOTCALLBACK cb=False dead=False");
Check("R5.2j plain hangup still retried", F(false,false,P.HANGUP), "CALLERHUNGUP cb=True dead=False");
Check("R5.2k stop still stops", F(false,false,P.STOP), "STOPCALLING cb=False dead=False");
Check("R5.3 blocker as screener, then stop", F(false,false,P.SCREENER_PROMPT,P.STOP), "STOPCALLING cb=False dead=False");
Check("R5.3b blocker as speech at pickup, then stop", F(false,false,P.SPEECH_AT_PICKUP,P.STOP), "STOPCALLING cb=False dead=False");
Check("R5.3c blocker as voicemail, then stop", F(false,true,P.MACHINE_GREETING,P.SILENCE_TICK,P.SILENCE_TICK,P.STOP), "STOPCALLING cb=False dead=False");
Check("R5.3d blocker as bot, then stop", F(false,false,P.BOT_DETECTED,P.STOP), "STOPCALLING cb=False dead=False");
Check("R5.4 assistant, then 'he's out'", F(false,false,P.BUSINESS_GREETING,P.PERSON_SPEAKS,P.LEAD_UNAVAILABLE,P.GOODBYE_DONE), "CALLBACKLATER cb=True dead=False");
Check("R5.4b home hold, wife comes back, then 'he's out'", F(false,false,P.SPEECH_AT_PICKUP,P.LEAD_FETCHING,P.PERSON_SPEAKS,P.PERSON_SPEAKS,P.LEAD_UNAVAILABLE,P.GOODBYE_DONE), "CALLBACKLATER cb=True dead=False");
Check("R5.4c wife says no more: polite close, call back", F(false,false,P.BUSINESS_GREETING,P.PERSON_SPEAKS,P.PERSON_SPEAKS,P.PERSON_SPEAKS,P.GOODBYE_DONE), "CALLBACKLATER cb=True dead=False");
Check("R5.4d wife fetches him", F(false,false,P.BUSINESS_GREETING,P.PERSON_SPEAKS,P.LEAD_FETCHING,P.PERSON_SPEAKS,P.LEAD_CONFIRMED), "READYFOROPENING cb=False dead=False");
Check("R5.4e real wrong number still banned", F(false,false,P.BUSINESS_GREETING,P.WRONG_NUMBER,P.GOODBYE_DONE), "DONOTCALLBACK cb=False dead=False");
Check("R5.1 home pickup goes to the opening (identity comes after the preamble)", R(false,false,P.PERSON_SPEAKS), "READYFOROPENING cb=False");
Check("R5.5 silence after asking: call back at the timeout", R(false,false,P.BUSINESS_GREETING,P.PICKUP_TIMEOUT), "CALLBACKLATER cb=True");
Check("README 1", Run(false,false,P.PERSON_SPEAKS), "READYFOROPENING");
Check("README 2", Run(false,false,P.SILENCE_TICK,P.SILENCE_TICK,P.SILENCE_TICK), "CALLBACKLATER");
Check("README 3", Run(false,true,P.MACHINE_GREETING,P.BEEP,P.MESSAGE_DONE), "LEFTMESSAGE");
Check("README 4", Run(false,true,P.MACHINE_GREETING,P.BEEP,P.PERSON_SPEAKS), "READYFOROPENING");
Check("README 5", Run(false,false,P.HELLO_REPEATED,P.HELLO_REPEATED,P.AGENT_HEARD), "READYFOROPENING");
Check("README 6", Run(false,false,P.BUSINESS_GREETING,P.LEAD_CONFIRMED), "READYFOROPENING");
Check("README 7", Run(false,false,P.BUSINESS_GREETING,P.LEAD_FETCHING,P.PICKUP_TIMEOUT,P.PICKUP_TIMEOUT,P.LEAD_CONFIRMED), "READYFOROPENING");
Check("README 8", Run(false,false,P.BUSINESS_GREETING,P.WRONG_NUMBER,P.GOODBYE_DONE), "DONOTCALLBACK");
Check("README 9", Run(false,false,P.SCREENER_PROMPT,P.PICKUP_TIMEOUT,P.PERSON_SPEAKS), "READYFOROPENING");
Check("README 10", Run(false,false,P.NOT_IN_SERVICE), "DONOTCALLBACK");
string Cl(string why, params ClosingSm.EventId[] es){
    var m=new ClosingSm(); object v=m.vars;
    foreach(var w in why.Split(',',StringSplitOptions.RemoveEmptyEntries)){ var kv=w.Split('='); var f=typeof(ClosingSm.Vars).GetField(kv[0].Trim()); f.SetValue(v, kv.Length>1? (object)int.Parse(kv[1]) : true); }
    m.vars=(ClosingSm.Vars)v; m.Start(); foreach(var e in es) m.DispatchEvent(e);
    var x=m.vars; return $"{m.stateId} cb={x.callBack} appt={x.appointmentConfirmed} cbk={x.callbackConfirmed} stop={x.stopRequested} xfer={x.transferred} human={x.humanCallback}"+(x.appointmentTentative?" tent=True":"")+(x.cancelTransfer?" cancelXfer=True":"");
}
string St(string full)=>full.Split(' ')[0];
string Has(string full, string part)=> full.Contains(part)? St(full)+" "+part : full;
Check("C.E1 stop asked", Has(Cl("stopAsked"), "stop=True"), "ACKNOWLEDGINGSTOP stop=True");
Check("C.E2 just hang up", St(Cl("justHangUp")), "HANGINGUP");
Check("C.E3 booked", Has(Cl("appointmentBooked"), "cb=True"), "CONFIRMINGAPPOINTMENT cb=True");
Check("C.E4 callback asked", St(Cl("callbackAsked")), "CONFIRMINGCALLBACK");
Check("C.E5 wants a person, transfer up", St(Cl("humanAsked,transferAvailable")), "ONHOLD");
Check("C.E6 wants a person, nobody free", Has(Cl("humanAsked"), "human=True"), "CONFIRMINGCALLBACK human=True");
Check("C.E7 not interested", Has(Cl("notInterested,callBack"), "cb=False"), "POLITECLOSE cb=False");
Check("C.E8 nothing set", St(Cl("")), "POLITECLOSE");
Check("C.E9 stop beats booked", St(Cl("stopAsked,appointmentBooked")), "ACKNOWLEDGINGSTOP");
Check("C.E10 stop beats just hang up", St(Cl("stopAsked,justHangUp")), "ACKNOWLEDGINGSTOP");
Check("C.E11 booked beats callback", St(Cl("appointmentBooked,callbackAsked")), "CONFIRMINGAPPOINTMENT");
Check("C.B1 confirms", Cl("appointmentBooked",CE.CALLEE_YES), "THANKINGFORBOOKING cb=False appt=True cbk=False stop=False xfer=False human=False");
Check("C.B2 confirms, bye, line closes", Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=False appt=True cbk=False stop=False xfer=False human=False");
Check("C.B3 no bye: hang up after the wait", St(Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.SILENCE_TICK)), "HANGINGUP");
Check("C.B4 'ok thanks' counts as bye", St(Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.PERSON_SPEAKS)), "HANGINGUP");
Check("C.B5 they hang up first", Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HANGUP), "CALLERHUNGUP cb=False appt=True cbk=False stop=False xfer=False human=False");
Check("C.B6 unclear once: asks again", St(Cl("appointmentBooked",CE.PERSON_SPEAKS)), "CONFIRMINGAPPOINTMENT");
Check("C.B6b unclear twice: tentative, call to confirm", Cl("appointmentBooked",CE.PERSON_SPEAKS,CE.PERSON_SPEAKS), "THANKINGFORBOOKING cb=True appt=False cbk=False stop=False xfer=False human=False tent=True");
Check("C.B7 other time: back to booking", St(Cl("appointmentBooked",CE.OTHER_TIME)), "BACKTOBOOKING");
Check("C.B7b second other time: offer a callback", St(Cl("appointmentBooked,reschedules=1",CE.OTHER_TIME)), "CONFIRMINGCALLBACK");
Check("C.B8 says no", Has(Cl("appointmentBooked",CE.CALLEE_NO), "cb=False"), "POLITECLOSE cb=False");
Check("C.B9 not interested while confirming", Has(Cl("appointmentBooked",CE.NOT_INTERESTED), "cb=False"), "POLITECLOSE cb=False");
Check("C.B10 stop while confirming", Cl("appointmentBooked",CE.STOP,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=False appt=False cbk=False stop=True xfer=False human=False");
Check("C.B11 stop after confirming cancels", Has(Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.STOP), "appt=False"), "ACKNOWLEDGINGSTOP appt=False");
Check("C.B12 quiet twice: still there?", St(Cl("appointmentBooked",CE.SILENCE_TICK,CE.SILENCE_TICK)), "CONFIRMINGAPPOINTMENT");
Check("C.B12b quiet three times: hang up, call back", Has(Cl("appointmentBooked",CE.SILENCE_TICK,CE.SILENCE_TICK,CE.SILENCE_TICK), "cb=True"), "HANGINGUP cb=True");
Check("C.B13 two questions answered", St(Cl("appointmentBooked",CE.QUESTION,CE.QUESTION)), "CONFIRMINGAPPOINTMENT");
Check("C.B13b third question: specialist calls back", Has(Cl("appointmentBooked",CE.QUESTION,CE.QUESTION,CE.QUESTION), "human=True"), "CONFIRMINGCALLBACK human=True");
Check("C.B14 hang up mid-confirm", Has(Cl("appointmentBooked",CE.HANGUP), "cb=True"), "CALLERHUNGUP cb=True");
Check("C.B15 line drops mid-confirm", Has(Cl("appointmentBooked",CE.LINE_DROPPED), "cb=True"), "LINEDROPPED cb=True");
Check("C.B16 line drops in goodbye", Has(Cl("appointmentBooked",CE.CALLEE_YES,CE.LINE_DROPPED), "appt=True"), "LINEDROPPED appt=True");
Check("C.B17 one last question", St(Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.QUESTION)), "ANSWERINGLASTQUESTION");
Check("C.B17b answered, back to waiting", St(Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE)), "WAITINGFORBYE");
Check("C.B17c another question: final goodbye", St(Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE,CE.QUESTION)), "FINALGOODBYE");
Check("C.B17d question during final goodbye ignored", St(Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE,CE.QUESTION,CE.QUESTION)), "FINALGOODBYE");
Check("C.B17e final goodbye then hang up", St(Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE)), "HANGINGUP");
Check("RT1.C1 red team r01: hold after a polite close waits instead of hanging up", St(Cl("notInterested",CE.SPEECH_DONE,CE.HOLD_ASKED)), "GOODBYEHOLD");
Check("RT1.C2 red team r01: back from that hold, the agent says it is still there", St(Cl("notInterested",CE.SPEECH_DONE,CE.HOLD_ASKED,CE.CALLER_BACK)), "STILLHERE");
Check("RT1.C3 red team r01: the goodbye hold changes nothing agreed", Has(Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HOLD_ASKED,CE.CALLER_BACK,CE.SPEECH_DONE), "appt=True"), "LISTENINGAGAIN appt=True");
Check("RT2.C1 red team r02: words after \"I'm still here\" get a spoken goodbye, not a hang-up", St(Cl("notInterested",CE.SPEECH_DONE,CE.HOLD_ASKED,CE.CALLER_BACK,CE.SPEECH_DONE,CE.PERSON_SPEAKS)), "FINALGOODBYE");
Check("RT2.C2 red team r02: a yes after saying no at the read-back offers the visit again", St(Cl("appointmentBooked",CE.CALLEE_NO,CE.SPEECH_DONE,CE.CALLEE_YES)), "BACKTOBOOKING");
Check("RT3.C1 red team r03: a clear yes in the goodbye after declining in the middle goes back to booking", St(Cl("notInterested",CE.SPEECH_DONE,CE.CALLEE_YES)), "BACKTOBOOKING");
Check("RT1.C4 red team r01: a hold after a stop does not reopen the call", St(Cl("stopAsked",CE.HOLD_ASKED)), "ACKNOWLEDGINGSTOP");
Check("RT7.C1 red team r07: a hold after the stop goodbye waits instead of hanging up", St(Cl("stopAsked",CE.SPEECH_DONE,CE.HOLD_ASKED)), "GOODBYEHOLD");
Check("RT7.C2 red team r07: back from that hold gets the stay-off-the-list line, the stop holds", Has(Cl("stopAsked",CE.SPEECH_DONE,CE.HOLD_ASKED,CE.CALLER_BACK), "stop=True"), "ANSWERINGAFTERSTOP stop=True");
Check("RT7.C3 red team r07: the stay-off line after that hold ends the call", St(Cl("stopAsked",CE.SPEECH_DONE,CE.HOLD_ASKED,CE.CALLER_BACK,CE.SPEECH_DONE,CE.HOLD_ASKED)), "HANGINGUP");
Check("RT9.C1 red team r09: \"Yeah?\" after a silent hold at the read-back asks the read-back again", St(Cl("appointmentBooked",CE.SPEECH_DONE,CE.HOLD_ASKED,CE.SILENCE_TICK,CE.CALLEE_YES)), "CONFIRMINGAPPOINTMENT");
Check("RT9.C2 red team r09: a yes to the asked-again read-back books", St(Cl("appointmentBooked",CE.SPEECH_DONE,CE.HOLD_ASKED,CE.SILENCE_TICK,CE.CALLEE_YES,CE.SPEECH_DONE,CE.CALLEE_YES)), "THANKINGFORBOOKING");
Check("RT9.C3 red team r10: a yes said straight into the hold asks the read-back again", St(Cl("appointmentBooked",CE.SPEECH_DONE,CE.HOLD_ASKED,CE.CALLEE_YES)), "CONFIRMINGAPPOINTMENT");
Check("RT10.C1 red team r10: then a yes to the repeated read-back books", St(Cl("appointmentBooked",CE.SPEECH_DONE,CE.HOLD_ASKED,CE.CALLEE_YES,CE.SPEECH_DONE,CE.CALLEE_YES)), "THANKINGFORBOOKING");
Check("RT10.C2 red team r10: a second hold asks again too", St(Cl("appointmentBooked",CE.SPEECH_DONE,CE.HOLD_ASKED,CE.CALLEE_YES,CE.SPEECH_DONE,CE.HOLD_ASKED,CE.CALLEE_YES)), "CONFIRMINGAPPOINTMENT");
Check("RT1.C5 red team r01: no answer in the goodbye hold for two minutes hangs up", St(Cl("notInterested",CE.SPEECH_DONE,CE.HOLD_ASKED,CE.SILENCE_TICK,CE.SILENCE_TICK,CE.SILENCE_TICK,CE.SILENCE_TICK,CE.SILENCE_TICK,CE.SILENCE_TICK,CE.SILENCE_TICK,CE.SILENCE_TICK)), "HANGINGUP");
Check("C.B18 bye while agent is still talking", St(Cl("appointmentBooked",CE.CALLEE_YES,CE.BYE)), "HANGINGUP");
Check("C.B19 changes mind after confirming", Has(Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.NOT_INTERESTED), "appt=False"), "POLITECLOSE appt=False");
Check("C.B20 other time after confirming", Has(Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.OTHER_TIME), "appt=False"), "BACKTOBOOKING appt=False");
Check("C.B21 talking over the goodbye", St(Cl("appointmentBooked",CE.CALLEE_YES,CE.PERSON_SPEAKS)), "THANKINGFORBOOKING");
Check("C.B22 no hang-up while agent speaks", St(Cl("appointmentBooked",CE.CALLEE_YES,CE.SILENCE_TICK)), "THANKINGFORBOOKING");
Check("C.K1 callback agreed", Cl("callbackAsked",CE.CALLEE_YES), "POLITECLOSE cb=True appt=False cbk=True stop=False xfer=False human=False");
Check("C.K2 other time once", St(Cl("callbackAsked",CE.OTHER_TIME)), "CONFIRMINGCALLBACK");
Check("C.K2b other time twice: close, call back anyway", Cl("callbackAsked",CE.OTHER_TIME,CE.OTHER_TIME), "POLITECLOSE cb=True appt=False cbk=False stop=False xfer=False human=False");
Check("C.K3 no callback", Has(Cl("callbackAsked",CE.CALLEE_NO), "cb=False"), "POLITECLOSE cb=False");
Check("C.K4 agreed, then other time", Has(Cl("callbackAsked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.OTHER_TIME), "cbk=False"), "CONFIRMINGCALLBACK cbk=False");
Check("C.K5 agreed, then not interested", Has(Cl("callbackAsked",CE.CALLEE_YES,CE.NOT_INTERESTED), "cb=False"), "POLITECLOSE cb=False");
Check("C.K6 too many questions", St(Cl("callbackAsked",CE.QUESTION,CE.QUESTION,CE.QUESTION)), "POLITECLOSE");
Check("C.H1 transfer connects", Cl("humanAsked,transferAvailable",CE.TRANSFER_CONNECTED), "TRANSFERRED cb=False appt=False cbk=False stop=False xfer=True human=False");
Check("C.H2 transfer fails", Has(Cl("humanAsked,transferAvailable",CE.TRANSFER_FAILED), "human=True"), "CONFIRMINGCALLBACK human=True");
Check("C.H3 nobody picks up the transfer", St(Cl("humanAsked,transferAvailable",CE.SILENCE_TICK)), "CONFIRMINGCALLBACK");
Check("C.H4 hangs up on hold", Has(Cl("humanAsked,transferAvailable",CE.HANGUP), "cb=True"), "CALLERHUNGUP cb=True");
Check("C.H5 stop on hold", St(Cl("humanAsked,transferAvailable",CE.STOP)), "ACKNOWLEDGINGSTOP");
Check("C.H6 asks for a person while confirming", St(Cl("appointmentBooked,transferAvailable",CE.HUMAN_ASKED)), "ONHOLD");
Check("C.H7 no transfer after a stop", St(Cl("stopAsked,transferAvailable",CE.HUMAN_ASKED)), "ACKNOWLEDGINGSTOP");
Check("C.H8 asks for a person, nobody free", Has(Cl("appointmentBooked",CE.HUMAN_ASKED), "human=True"), "CONFIRMINGCALLBACK human=True");
Check("C.H9 question on hold: 'still connecting you', then back on hold", St(Cl("humanAsked,transferAvailable",CE.QUESTION)) + " " + St(Cl("humanAsked,transferAvailable",CE.QUESTION,CE.SPEECH_DONE)), "STILLCONNECTING ONHOLD");
Check("C.U1 line closes", St(Cl("justHangUp",CE.CALL_ENDED)), "AGENTHUNGUP");
Check("C.U2 they hang up as we do", St(Cl("justHangUp",CE.HANGUP)), "AGENTHUNGUP");
Check("C.U3 drop as we hang up", St(Cl("justHangUp",CE.LINE_DROPPED)), "AGENTHUNGUP");
Check("C.U4 line never confirms: done after 1 s", St(Cl("justHangUp",CE.SILENCE_TICK)), "AGENTHUNGUP");
Check("C.U5 stop as we hang up is still recorded", Has(Cl("justHangUp,callBack",CE.STOP), "stop=True"), "HANGINGUP stop=True");
Check("C.U6 ends ignore later events", St(Cl("justHangUp",CE.CALL_ENDED,CE.HANGUP,CE.STOP)), "AGENTHUNGUP");
Check("C.U7 stop ack, they say bye: the acknowledgement plays to its end, then the agent hangs up", St(Cl("stopAsked",CE.BYE,CE.SPEECH_DONE,CE.SILENCE_TICK,CE.CALL_ENDED)), "AGENTHUNGUP");
{ var m=new ClosingSm(); m.vars.appointmentBooked=true; m.Start(); var w0=m.vars.waitMs; m.DispatchEvent(CE.SPEECH_DONE); var w1=m.vars.waitMs; m.DispatchEvent(CE.CALLEE_YES); var w2=m.vars.waitMs; m.DispatchEvent(CE.SPEECH_DONE); var w3=m.vars.waitMs; m.DispatchEvent(CE.BYE); var w4=m.vars.waitMs;
  Check("C.W1 waits: reading back, answer, speaking, bye, hang-up", $"{w0} {w1} {w2} {w3} {w4}", "0 4500 0 2000 1000"); }
{ var m=new ClosingSm(); m.vars.humanAsked=true; m.vars.transferAvailable=true; m.Start(); Check("C.W2 transfer wait", m.vars.waitMs.ToString(), "20000"); }
string PC(bool vm, params P[] es){ var p=new PickupSm(); p.vars.voicemailAllowed=vm; p.Start(); foreach(var e in es) p.DispatchEvent(e); if(!Stages.ClosingAfterPickup(p, out var c)) return p.stateId+" -> no closing"; return p.stateId+" -> "+c.stateId+" cb="+c.vars.callBack+" stop="+c.vars.stopRequested; }
Check("C.R1 'actually no' after confirming cancels it", Cl("appointmentBooked",CE.CALLEE_YES,CE.CALLEE_NO), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False");
Check("C.R1b 'not interested' after a callback yes cancels it", Cl("callbackAsked",CE.CALLEE_YES,CE.NOT_INTERESTED), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False");
Check("C.R2 'not interested' while hanging up is still recorded", Cl("justHangUp,callBack",CE.NOT_INTERESTED), "HANGINGUP cb=False appt=False cbk=False stop=False xfer=False human=False");
Check("C.R3a 'not interested' on hold", Cl("humanAsked,transferAvailable",CE.NOT_INTERESTED), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False cancelXfer=True");
Check("C.R3b 'no' on hold", St(Cl("humanAsked,transferAvailable",CE.CALLEE_NO)), "POLITECLOSE");
Check("C.R3c 'bye' on hold: a person calls back", Has(Cl("humanAsked,transferAvailable",CE.BYE), "human=True"), "POLITECLOSE human=True");
Check("C.R3d 'call me another time' on hold", Has(Cl("humanAsked,transferAvailable",CE.OTHER_TIME), "human=True"), "CONFIRMINGCALLBACK human=True");
Check("C.R3e asking again on hold does not restart the wait", St(Cl("humanAsked,transferAvailable",CE.HUMAN_ASKED)), "ONHOLD");
Check("C.R3f leaving the hold cancels the transfer", Has(Cl("humanAsked,transferAvailable",CE.TRANSFER_FAILED), "cancelXfer=True"), "CONFIRMINGCALLBACK cancelXfer=True");
Check("C.R4a transfer connects after we gave up: still handed over", Cl("humanAsked,transferAvailable",CE.TRANSFER_FAILED,CE.TRANSFER_CONNECTED), "TRANSFERRED cb=False appt=False cbk=False stop=False xfer=True human=False");
Check("C.R4b late connect after they said stop is ignored", St(Cl("humanAsked,transferAvailable",CE.STOP,CE.TRANSFER_CONNECTED)), "ACKNOWLEDGINGSTOP");
Check("C.R4c late connect while hanging up is ignored", St(Cl("justHangUp",CE.TRANSFER_CONNECTED)), "HANGINGUP");
Check("C.R5 second 'other time' after confirming: no more rebooking", Has(Cl("appointmentBooked,reschedules=1",CE.CALLEE_YES,CE.OTHER_TIME), "appt=False"), "CONFIRMINGCALLBACK appt=False");
Check("C.R5b first 'other time' after confirming goes back to booking", St(Cl("appointmentBooked",CE.CALLEE_YES,CE.OTHER_TIME)), "BACKTOBOOKING");
Check("C.R7a late yes after a muddled answer confirms it", Cl("appointmentBooked",CE.PERSON_SPEAKS,CE.PERSON_SPEAKS,CE.CALLEE_YES), "THANKINGFORBOOKING cb=False appt=True cbk=False stop=False xfer=False human=False");
Check("C.R7b 'other time' after a muddled answer goes back to booking", St(Cl("appointmentBooked",CE.PERSON_SPEAKS,CE.PERSON_SPEAKS,CE.OTHER_TIME)), "BACKTOBOOKING");
Check("C.R7c 'no' after a muddled answer cancels it", Cl("appointmentBooked",CE.PERSON_SPEAKS,CE.PERSON_SPEAKS,CE.CALLEE_NO), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False");
Check("C.R7d stop clears a muddled booking", Cl("appointmentBooked",CE.PERSON_SPEAKS,CE.PERSON_SPEAKS,CE.STOP), "ACKNOWLEDGINGSTOP cb=False appt=False cbk=False stop=True xfer=False human=False");
Check("C.R6 'bye' while we confirm", St(Cl("appointmentBooked",CE.BYE)), "POLITECLOSE");
Check("C.R10 call ends from their side mid-close", St(Cl("appointmentBooked",CE.CALL_ENDED)), "LINEDROPPED");
Check("C.S1a stop after a specialist callback was offered cancels it", Cl("humanAsked",CE.STOP), "ACKNOWLEDGINGSTOP cb=False appt=False cbk=False stop=True xfer=False human=False");
Check("C.S1b 'no' to the specialist callback cancels it", Cl("humanAsked",CE.CALLEE_NO), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False");
Check("C.S1c 'not interested' after the transfer failed", Cl("humanAsked,transferAvailable",CE.TRANSFER_FAILED,CE.NOT_INTERESTED), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False cancelXfer=True");
Check("C.S1d stop after agreeing to a specialist callback", Cl("humanAsked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.STOP), "ACKNOWLEDGINGSTOP cb=False appt=False cbk=False stop=True xfer=False human=False");
Check("C.S2a hangs up on hold: a specialist still calls back", Has(Cl("humanAsked,transferAvailable",CE.HANGUP), "human=True"), "CALLERHUNGUP human=True");
Check("C.S2b line drops on hold: a specialist still calls back", Has(Cl("humanAsked,transferAvailable",CE.LINE_DROPPED), "human=True"), "LINEDROPPED human=True");
Check("C.S3a hang up during the read-back: slot stands, unconfirmed", Cl("appointmentBooked",CE.HANGUP), "CALLERHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False tent=True");
Check("C.S3b rejected the time, then hung up: slot released", Cl("appointmentBooked,reschedules=1",CE.OTHER_TIME,CE.HANGUP), "CALLERHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False");
Check("C.S3c late yes after agreeing to a callback does not cancel the callback", Has(Cl("appointmentBooked",CE.SPEECH_DONE,CE.QUESTION,CE.QUESTION,CE.QUESTION,CE.CALLEE_YES,CE.CALLEE_YES), "cb=True"), "POLITECLOSE cb=True");
Check("C.S5a no 'still there?' while the agent reads back", St(Cl("appointmentBooked",CE.SILENCE_TICK)), "CONFIRMINGAPPOINTMENT");
{ var m=new ClosingSm(); m.vars.appointmentBooked=true; m.Start(); m.DispatchEvent(CE.SPEECH_DONE); m.DispatchEvent(CE.QUESTION); var a=m.vars.waitMs; m.DispatchEvent(CE.SPEECH_DONE); var b=m.vars.waitMs;
  Check("C.S5b answering a side question stops the clock, then 4.5 s again", $"{a} {b}", "0 4500"); }
Check("C.S6a 'hello?' on hold gets an answer", St(Cl("humanAsked,transferAvailable",CE.PERSON_SPEAKS)), "STILLCONNECTING");
{ var m=new ClosingSm(); m.vars.humanAsked=true; m.vars.transferAvailable=true; m.Start(); m.DispatchEvent(CE.PERSON_SPEAKS); var a=m.vars.waitMs; m.DispatchEvent(CE.SPEECH_DONE); var b=m.vars.waitMs;
  Check("C.S6b 'still connecting you' then the hold wait again", $"{a} {b} {m.vars.cancelTransfer}", "0 20000 False"); }
Check("C.S7a 'call me next week' in a plain close becomes a callback", St(Cl("",CE.OTHER_TIME)), "CONFIRMINGCALLBACK");
Check("C.S7b the same after 'not interested'", Has(Cl("notInterested",CE.SPEECH_DONE,CE.OTHER_TIME,CE.CALLEE_YES), "cbk=True"), "POLITECLOSE cbk=True");
Check("C.S7c no callback after a stop", St(Cl("stopAsked",CE.OTHER_TIME)), "ACKNOWLEDGINGSTOP");
Check("C.S4 late connect after 'not interested' on hold is refused", St(Cl("humanAsked,transferAvailable",CE.NOT_INTERESTED,CE.TRANSFER_CONNECTED)), "POLITECLOSE");
Check("C.S8 callback and a person both asked: specialist callback", Has(Cl("callbackAsked,humanAsked",CE.CALLEE_YES), "human=True"), "POLITECLOSE human=True");
Check("C.T1a 'no thanks' to the specialist callback keeps the booked slot", Cl("appointmentBooked",CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.CALLEE_NO,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False tent=True");
Check("C.T1b 'no, forget it' on hold keeps the booked slot", Cl("appointmentBooked,transferAvailable",CE.HUMAN_ASKED,CE.CALLEE_NO), "POLITECLOSE cb=True appt=False cbk=False stop=False xfer=False human=False tent=True cancelXfer=True");
Check("C.T1c 'no' on hold, then 'no' again: a confirmed visit stays", Cl("appointmentBooked,transferAvailable",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.CALLEE_NO,CE.SPEECH_DONE,CE.CALLEE_NO), "WAITINGFORBYE cb=False appt=True cbk=False stop=False xfer=False human=False cancelXfer=True");
Check("C.T2a 'nah, don't bother' to 'a specialist will call you' turns it off", Cl("humanAsked,transferAvailable",CE.BYE,CE.SPEECH_DONE,CE.CALLEE_NO), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False cancelXfer=True");
Check("C.T2b 'no thanks' after 'I'll call you later this week then'", Cl("callbackAsked",CE.OTHER_TIME,CE.OTHER_TIME,CE.SPEECH_DONE,CE.CALLEE_NO), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False");
Check("C.T2c a 'no' to a plain goodbye changes nothing", Cl("callBack",CE.SPEECH_DONE,CE.CALLEE_NO), "WAITINGFORBYE cb=True appt=False cbk=False stop=False xfer=False human=False");
Check("C.T3a late yes to the callback time confirms the callback, not the visit", Cl("appointmentBooked",CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.OTHER_TIME,CE.SPEECH_DONE,CE.OTHER_TIME,CE.SPEECH_DONE,CE.CALLEE_YES), "WAITINGFORBYE cb=True appt=False cbk=True stop=False xfer=False human=True tent=True");
Check("C.T3b 'yeah OK' to the specialist after a bye on hold", Cl("appointmentBooked,transferAvailable",CE.HUMAN_ASKED,CE.BYE,CE.SPEECH_DONE,CE.CALLEE_YES), "WAITINGFORBYE cb=True appt=False cbk=True stop=False xfer=False human=True tent=True cancelXfer=True");
Check("C.T3c a yes after declining the hold confirms nothing", Cl("appointmentBooked,transferAvailable",CE.HUMAN_ASKED,CE.CALLEE_NO,CE.SPEECH_DONE,CE.CALLEE_YES), "WAITINGFORBYE cb=True appt=False cbk=False stop=False xfer=False human=False tent=True cancelXfer=True");
Check("C.T4a moving the specialist callback moves only the callback", Cl("appointmentBooked",CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.CALLEE_YES,CE.SPEECH_DONE,CE.OTHER_TIME), "CONFIRMINGCALLBACK cb=True appt=False cbk=False stop=False xfer=False human=True tent=True");
Check("C.T4b the same after one move: the slot stays", Cl("appointmentBooked,reschedules=1",CE.QUESTION,CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE,CE.CALLEE_YES,CE.SPEECH_DONE,CE.OTHER_TIME,CE.SPEECH_DONE,CE.CALLEE_YES), "POLITECLOSE cb=True appt=False cbk=True stop=False xfer=False human=True tent=True");
Check("C.T4c a confirmed visit stays confirmed when the callback moves", Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.CALLEE_YES,CE.SPEECH_DONE,CE.OTHER_TIME), "CONFIRMINGCALLBACK cb=True appt=True cbk=False stop=False xfer=False human=True");
Check("C.T5 a rep takes the call: an agreed callback is cleared", Cl("callbackAsked,transferAvailable",CE.SPEECH_DONE,CE.CALLEE_YES,CE.HUMAN_ASKED,CE.TRANSFER_CONNECTED), "TRANSFERRED cb=False appt=False cbk=False stop=False xfer=True human=False");
Check("C.T6 an earlier 'no', then asks for a person: a late rep is still put through", St(Cl("appointmentBooked,transferAvailable",CE.CALLEE_NO,CE.HUMAN_ASKED,CE.SILENCE_TICK,CE.TRANSFER_CONNECTED)), "TRANSFERRED");
Check("C.V1a 'never mind' on hold keeps the callback they agreed to", Cl("callbackAsked,transferAvailable",CE.SPEECH_DONE,CE.CALLEE_YES,CE.HUMAN_ASKED,CE.CALLEE_NO,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=False cancelXfer=True");
Check("C.V1b 'no thanks' to the specialist keeps the callback they agreed to", Cl("callbackAsked",CE.SPEECH_DONE,CE.CALLEE_YES,CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.CALLEE_NO,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=False");
Check("C.V1c 'not interested' at the specialist offer keeps the agreed callback", Cl("callbackAsked",CE.SPEECH_DONE,CE.CALLEE_YES,CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.NOT_INTERESTED,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=False");
Check("C.V1d a stray 'no' after declining the hold keeps the agreed callback", Cl("callbackAsked,transferAvailable",CE.SPEECH_DONE,CE.CALLEE_YES,CE.HUMAN_ASKED,CE.CALLEE_NO,CE.SPEECH_DONE,CE.CALLEE_NO), "WAITINGFORBYE cb=True appt=False cbk=True stop=False xfer=False human=False cancelXfer=True");
Check("C.V1e 'not interested' to their own callback time still cancels it", Cl("callbackAsked",CE.SPEECH_DONE,CE.NOT_INTERESTED), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False");
Check("C.V2a 'not interested' on hold: a confirmed visit stays, with a confirm call", Cl("appointmentBooked,transferAvailable",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.NOT_INTERESTED,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False tent=True cancelXfer=True");
Check("C.V2b 'not interested' on hold: an unconfirmed visit stays, with a confirm call", Cl("appointmentBooked,transferAvailable",CE.HUMAN_ASKED,CE.NOT_INTERESTED,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False tent=True cancelXfer=True");
Check("C.V2c 'not interested' at the specialist offer: the same", Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.NOT_INTERESTED,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False tent=True");
Check("C.V2d said again in the goodbye: the visit is cancelled", Cl("appointmentBooked,transferAvailable",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.NOT_INTERESTED,CE.SPEECH_DONE,CE.NOT_INTERESTED), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False cancelXfer=True");
Check("C.V2e a late rep after 'not interested' on hold is refused, the visit kept unconfirmed", Cl("appointmentBooked,transferAvailable",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.NOT_INTERESTED,CE.TRANSFER_CONNECTED), "POLITECLOSE cb=True appt=False cbk=False stop=False xfer=False human=False tent=True cancelXfer=True");
Check("C.V3a hold declined, then 'Thursday doesn't work': no longer confirmed, a specialist calls", Cl("appointmentBooked,transferAvailable",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.CALLEE_NO,CE.SPEECH_DONE,CE.OTHER_TIME), "CONFIRMINGCALLBACK cb=True appt=False cbk=False stop=False xfer=False human=True tent=True cancelXfer=True");
Check("C.V3b specialist declined, then 'Thursday doesn't work': the same", Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.CALLEE_NO,CE.SPEECH_DONE,CE.OTHER_TIME), "CONFIRMINGCALLBACK cb=True appt=False cbk=False stop=False xfer=False human=True tent=True");
Check("C.V3c the same with an unconfirmed visit", Cl("appointmentBooked,transferAvailable",CE.HUMAN_ASKED,CE.CALLEE_NO,CE.SPEECH_DONE,CE.OTHER_TIME), "CONFIRMINGCALLBACK cb=True appt=False cbk=False stop=False xfer=False human=True tent=True cancelXfer=True");
Check("C.V3d the same after one move: the visit is kept too", Cl("appointmentBooked,transferAvailable,reschedules=1",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.CALLEE_NO,CE.SPEECH_DONE,CE.OTHER_TIME), "CONFIRMINGCALLBACK cb=True appt=False cbk=False stop=False xfer=False human=True tent=True cancelXfer=True");
Check("C.V3e 'not interested' on hold, then 'another time': the same", St(Cl("appointmentBooked,transferAvailable",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.NOT_INTERESTED,CE.SPEECH_DONE,CE.OTHER_TIME)), "CONFIRMINGCALLBACK");
Check("C.Z1a hold declined, then 'can someone call me later?': a specialist callback, the visit kept unconfirmed", Cl("appointmentBooked,transferAvailable",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.CALLEE_NO,CE.OTHER_TIME), "CONFIRMINGCALLBACK cb=True appt=False cbk=False stop=False xfer=False human=True tent=True cancelXfer=True");
Check("C.Z1b the same after one move: the visit is not released", Cl("appointmentBooked,transferAvailable,reschedules=1",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.CALLEE_NO,CE.OTHER_TIME,CE.SPEECH_DONE,CE.CALLEE_YES,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=True tent=True cancelXfer=True");
Check("C.Z1c specialist declined, then 'could they call Wednesday instead?': the same", Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.CALLEE_NO,CE.SPEECH_DONE,CE.OTHER_TIME), "CONFIRMINGCALLBACK cb=True appt=False cbk=False stop=False xfer=False human=True tent=True");
Check("C.Z1d the same after one move, agreed", Cl("appointmentBooked,reschedules=1",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.CALLEE_NO,CE.SPEECH_DONE,CE.OTHER_TIME,CE.SPEECH_DONE,CE.CALLEE_YES,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=True tent=True");
Check("C.Z1e no visit: 'call me later' after declining the hold is a specialist callback", Cl("transferAvailable",CE.HUMAN_ASKED,CE.CALLEE_NO,CE.SPEECH_DONE,CE.OTHER_TIME), "CONFIRMINGCALLBACK cb=True appt=False cbk=False stop=False xfer=False human=True cancelXfer=True");
Check("C.Z1f then 'no' to that callback: the visit keeps its confirm call", Cl("appointmentBooked,transferAvailable",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.CALLEE_NO,CE.SPEECH_DONE,CE.OTHER_TIME,CE.SPEECH_DONE,CE.CALLEE_NO,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False tent=True cancelXfer=True");
Check("C.Z1g a stop after the decline: 'another time' brings no callback", Cl("appointmentBooked,transferAvailable",CE.CALLEE_YES,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.CALLEE_NO,CE.STOP,CE.OTHER_TIME), "ACKNOWLEDGINGSTOP cb=False appt=False cbk=False stop=True xfer=False human=False cancelXfer=True");
Check("C.Z1h a no to the callback in the goodbye, then 'another time': the visit still moves", St(Cl("appointmentBooked",CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.OTHER_TIME,CE.SPEECH_DONE,CE.OTHER_TIME,CE.SPEECH_DONE,CE.CALLEE_NO,CE.SPEECH_DONE,CE.OTHER_TIME)), "BACKTOBOOKING");
Check("C.Z1i agreed specialist callback, asked again, declined, 'another time': the callback moves, not back to booking", Cl("appointmentBooked",CE.HUMAN_ASKED,CE.CALLEE_YES,CE.HUMAN_ASKED,CE.CALLEE_NO,CE.OTHER_TIME), "CONFIRMINGCALLBACK cb=True appt=False cbk=False stop=False xfer=False human=True tent=True");
Check("C.Z2a asked for a callback, then a person, nobody free, 'no thanks': their callback stays", Cl("callbackAsked",CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.CALLEE_NO,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False");
Check("C.Z2b the same with 'never mind' on hold", Cl("callbackAsked,transferAvailable",CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.CALLEE_NO,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False cancelXfer=True");
Check("C.Z2c then a 'yes' answers their callback time", Cl("callbackAsked",CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.CALLEE_NO,CE.SPEECH_DONE,CE.CALLEE_YES), "WAITINGFORBYE cb=True appt=False cbk=True stop=False xfer=False human=False");
Check("C.Z2d then a 'no' cancels it", Cl("callbackAsked",CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.CALLEE_NO,CE.SPEECH_DONE,CE.CALLEE_NO), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False");
Check("C.Z2e 'no' to their callback first, then a person declined: no callback", Cl("callbackAsked",CE.SPEECH_DONE,CE.CALLEE_NO,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.CALLEE_NO), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False");
Check("C.Z2f kept callback moved, then 'no' to the new time: cancelled", Cl("callbackAsked,transferAvailable",CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.CALLEE_NO,CE.SPEECH_DONE,CE.OTHER_TIME,CE.SPEECH_DONE,CE.CALLEE_NO), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False cancelXfer=True");
Check("C.Z2g a person asked again and declined again: still kept", Cl("callbackAsked,transferAvailable",CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.CALLEE_NO,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.CALLEE_NO,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False cancelXfer=True");
Check("C.Z2h 'bye' before answering the time, then a person declined: still kept", Cl("callbackAsked",CE.SPEECH_DONE,CE.BYE,CE.SPEECH_DONE,CE.HUMAN_ASKED,CE.SPEECH_DONE,CE.CALLEE_NO,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False");
Check("C.Z2i callback and a person both asked before: a 'no' still cancels it", Cl("callbackAsked,humanAsked",CE.SPEECH_DONE,CE.CALLEE_NO), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False");
Check("C.Z3a three questions, then 'not interested' to the specialist offer: slot released, no call", Cl("appointmentBooked",CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE,CE.NOT_INTERESTED,CE.SPEECH_DONE,CE.BYE,CE.CALL_ENDED), "AGENTHUNGUP cb=False appt=False cbk=False stop=False xfer=False human=False");
Check("C.Z3b a plain 'no' there still keeps the unanswered slot with its confirm call", Cl("appointmentBooked",CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE,CE.CALLEE_NO), "POLITECLOSE cb=True appt=False cbk=False stop=False xfer=False human=False tent=True");
Check("C.Z3c a person asked for before: 'not interested' there turns off the offer only", Cl("appointmentBooked,humanAsked",CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE,CE.QUESTION,CE.SPEECH_DONE,CE.NOT_INTERESTED), "POLITECLOSE cb=True appt=False cbk=False stop=False xfer=False human=False tent=True");
{
    int depth = searchDepth;
    string[] reasons = { "", "stopAsked", "justHangUp", "appointmentBooked", "appointmentBooked,reschedules=1", "callbackAsked", "humanAsked", "callbackAsked,humanAsked", "appointmentBooked,humanAsked", "notInterested" };
    ClosingSm Begin(string why){ var m=new ClosingSm(); object v=m.vars; foreach(var w in why.Split(',',StringSplitOptions.RemoveEmptyEntries)){ var kv=w.Split('='); typeof(ClosingSm.Vars).GetField(kv[0]).SetValue(v, kv.Length>1? (object)int.Parse(kv[1]) : true); } m.vars=(ClosingSm.Vars)v; m.Start(); return m; }
    string Key(ClosingSm m, bool held)=> Convert.ToBase64String(System.Runtime.InteropServices.MemoryMarshal.AsBytes(System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpan(ref m, 1))) + (held?"h":"-");
    bool IsEnd(ClosingSm.StateId s)=> s==ClosingSm.StateId.AGENTHUNGUP||s==ClosingSm.StateId.CALLERHUNGUP||s==ClosingSm.StateId.LINEDROPPED||s==ClosingSm.StateId.TRANSFERRED||s==ClosingSm.StateId.BACKTOBOOKING;
    string Broken(ClosingSm m, bool held){
        var x=m.vars; var s=m.stateId;
        if (x.stopRequested && (x.callBack||x.appointmentConfirmed||x.appointmentTentative||x.callbackConfirmed||x.humanCallback||x.transferred)) return "a stop with something still on";
        if (x.stopRequested && !(s==ClosingSm.StateId.ACKNOWLEDGINGSTOP||s==ClosingSm.StateId.ANSWERINGAFTERSTOP||s==ClosingSm.StateId.WAITINGFORBYE||s==ClosingSm.StateId.GOODBYEHOLD||s==ClosingSm.StateId.HANGINGUP||IsEnd(s))) return "a line other than the stop acknowledgement after a stop";
        if (x.transferred && (x.callBack||x.callbackConfirmed||x.humanCallback||x.cancelTransfer)) return "transferred with a callback or a cancel";
        if (x.appointmentConfirmed && x.appointmentTentative) return "visit both confirmed and unconfirmed";
        if (x.waitMs!=0 && (s==ClosingSm.StateId.THANKINGFORBOOKING||s==ClosingSm.StateId.POLITECLOSE||s==ClosingSm.StateId.ACKNOWLEDGINGSTOP||s==ClosingSm.StateId.ANSWERINGLASTQUESTION||s==ClosingSm.StateId.FINALGOODBYE||s==ClosingSm.StateId.LATEYESCALLBACK||s==ClosingSm.StateId.STILLHERE||s==ClosingSm.StateId.STILLCONNECTING)) return "timer running while the agent speaks";
        if (s==ClosingSm.StateId.BACKTOBOOKING) return (x.callbackConfirmed||x.humanCallback)? "back to booking with a callback agreed" : null;
        if (!IsEnd(s) && s!=ClosingSm.StateId.HANGINGUP || s==ClosingSm.StateId.TRANSFERRED) return null;
        if (x.callbackConfirmed && !x.callBack) return "callback agreed but callBack off";
        if (x.humanCallback && !x.callBack) return "specialist callback but callBack off";
        if (x.appointmentTentative && !x.callBack) return "unconfirmed visit but callBack off";
        if (x.callBack && x.notInterested && x.lastAsked!=2 && !x.appointmentTentative && !x.callbackConfirmed && !x.humanCallback) return "not interested, called back about nothing";
        if (x.callBack && x.appointmentConfirmed && !x.appointmentTentative && !x.callbackConfirmed && !x.humanCallback && x.lastAsked!=2) return "called back about a confirmed visit only";
        if (held && !x.cancelTransfer) return "a hold that did not connect was not cancelled";
        return null;
    }
    var events=(CE[])Enum.GetValues(typeof(CE));
    string[] extras={"", ",transferAvailable", ",callBack", ",transferAvailable,callBack", ",relayMode"};
    long sequences=0; string fail=null; int starts=reasons.Length*extras.Length;
    var sw=System.Diagnostics.Stopwatch.StartNew();
    foreach (var reason in reasons) foreach (var extra in extras)
    {
        if (fail!=null) break;
        var why=reason+extra;
        var trail=new List<(int prev, CE e)>();
        var queue=new Queue<(ClosingSm m, bool held, int depth, int at)>();
        var seen=new HashSet<string>();
        var m0=Begin(why); seen.Add(Key(m0,false)); queue.Enqueue((m0,false,0,-1));
        while (queue.Count>0 && fail==null)
        {
            var (m,held,dd,at)=queue.Dequeue(); sequences++;
            var problem=Broken(m,held);
            if (problem==null && !IsEnd(m.stateId)) { var t=m; for(int k=0;k<15 && !IsEnd(t.stateId);k++) t.DispatchEvent(t.vars.waitMs>0?CE.SILENCE_TICK:CE.SPEECH_DONE); if(!IsEnd(t.stateId)) problem="stuck with nobody talking, in "+t.stateId; }
            if (problem!=null) {
                var path=new List<CE>(); for(int i=at;i>=0;i=trail[i].prev) path.Insert(0,trail[i].e);
                var x=m.vars; fail=$"{problem}: [{why.TrimStart(',')}] {string.Join(" ",path)} => {m.stateId} cb={x.callBack} appt={x.appointmentConfirmed} tent={x.appointmentTentative} cbk={x.callbackConfirmed} human={x.humanCallback} stop={x.stopRequested} xfer={x.transferred} cancelXfer={x.cancelTransfer} lastAsked={x.lastAsked}";
                break;
            }
            if (IsEnd(m.stateId) || dd>=depth) continue;
            foreach (var e in events)
            {
                if (e==CE.SILENCE_TICK && m.vars.waitMs<=0) continue;
                if (e==CE.SPEECH_DONE && m.vars.waitMs!=0) continue;
                if ((e==CE.TRANSFER_CONNECTED||e==CE.TRANSFER_FAILED) && !held) continue;
                var n=m; n.DispatchEvent(e);
                bool stopLine=m.stateId==ClosingSm.StateId.ACKNOWLEDGINGSTOP||m.stateId==ClosingSm.StateId.ANSWERINGAFTERSTOP;
                if (stopLine && n.stateId!=m.stateId && e!=CE.SPEECH_DONE && e!=CE.HANGUP && e!=CE.LINE_DROPPED && e!=CE.CALL_ENDED) {
                    var path=new List<CE>(); for(int i=at;i>=0;i=trail[i].prev) path.Insert(0,trail[i].e); path.Add(e);
                    fail=$"the stop line was cut off: [{why.TrimStart(',')}] {string.Join(" ",path)} => {n.stateId}";
                    break;
                }
                bool h=held || n.stateId==ClosingSm.StateId.ONHOLD || n.stateId==ClosingSm.StateId.STILLCONNECTING;
                if (!seen.Add(Key(n,h))) continue;
                trail.Add((at,e)); queue.Enqueue((n,h,dd+1,trail.Count-1));
            }
        }
    }
    var ok=$"no invariant broken in {sequences} sequences";
    Check($"C.X1 every event order to depth {depth} from {starts} hand-offs", fail ?? ok, ok);
    if (showTime) Console.WriteLine($"C.X1 took {sw.ElapsedMilliseconds} ms");
}
Check("C.P1 person answers", PC(false,P.PERSON_SPEAKS), "READYFOROPENING -> no closing");
Check("C.P2 caller hung up", PC(false,P.HANGUP), "CALLERHUNGUP -> no closing");
Check("C.P3 message left", PC(true,P.MACHINE_GREETING,P.BEEP,P.MESSAGE_DONE), "LEFTMESSAGE -> HANGINGUP cb=False stop=False");
Check("C.P4 nobody there", PC(false,P.SILENCE_TICK,P.SILENCE_TICK,P.SILENCE_TICK), "CALLBACKLATER -> HANGINGUP cb=True stop=False");
Check("C.P5 bot, goodbye said", PC(false,P.BOT_DETECTED,P.GOODBYE_DONE), "DONOTCALLBACK -> HANGINGUP cb=False stop=False");
Check("C.P6 stop at pickup gets acknowledged", PC(false,P.STOP), "STOPCALLING -> ACKNOWLEDGINGSTOP cb=False stop=True");
Check("C.P7 dead number", PC(false,P.NOT_IN_SERVICE), "DONOTCALLBACK -> HANGINGUP cb=False stop=False");

ClosingGapChecks.Run(Check, searchDepth);
PickupRoundChecks.Run(Check);
CallFlowChecks.Run(Check);
OfflineSalesPathChecks.Run(Check);
VoiceFlowChecks.Run(Check);
CallRuntimeChecks.Run(Check, rtSeeds, rtSteps, showTime);
MachineRound2Checks.Run(Check);
OddCallChecks.Run(Check);
return failed == 0 ? 0 : 1;
