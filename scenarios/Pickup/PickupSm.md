AFTER TRANSFORMATIONS
===========================================================

Vertex: AgentSaysHello
-----------------------------------------
- Parent: Listening
- Type: State
- Diagram Id: AgentSaysHello

### Behaviors
    enter / { helloCount += 1; }

    SILENCE_TICK [helloCount < maxHellos] / { helloCount += 1; }


Vertex: AlreadyTalking
-----------------------------------------
- Parent: Listening
- Type: State
- Diagram Id: AlreadyTalking

### Behaviors
    SILENCE_TICK

    PICKUP_TIMEOUT TransitionTo(AgentSaysHello)

    CALLER_DONE TransitionTo(ReadyForOpening)


Vertex: APersonIsThere
-----------------------------------------
- Parent: Identifying
- Type: State
- Diagram Id: APersonIsThere

### Behaviors


Vertex: AskingForLead
-----------------------------------------
- Parent: APersonIsThere
- Type: State
- Diagram Id: AskingForLead

### Behaviors
    enter / { askedForLead = true; }

    BUSINESS_GREETING

    PERSON_SPEAKS [leadAsks < maxLeadAsks] / { leadAsks += 1; } TransitionTo(AskingForLead)

    PERSON_SPEAKS TransitionTo(LeadAway)


Vertex: NoPersonYet.\<ChoicePoint>(BareBeep)
-----------------------------------------
- Parent: NoPersonYet
- Type: ChoicePoint
- Diagram Id: BareBeep

### Behaviors
    [voicemailAllowed] TransitionTo(LeavingMessage)

    else TransitionTo(CallBackLater)


Vertex: BotAnswers
-----------------------------------------
- Parent: NotOurCall
- Type: State
- Diagram Id: BotAnswers

### Behaviors


Vertex: BusinessAnswers
-----------------------------------------
- Parent: NotOurCall
- Type: State
- Diagram Id: BusinessAnswers

### Behaviors


Vertex: CallBackLater
-----------------------------------------
- Parent: CallEnded
- Type: State
- Diagram Id: CallBackLater

### Behaviors
    enter / { callBack = true; }


Vertex: CallEnded
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: CallEnded

### Behaviors


Vertex: CallerHungUp
-----------------------------------------
- Parent: CallEnded
- Type: State
- Diagram Id: CallerHungUp

### Behaviors
    enter / { callBack = true; }


Vertex: DoNotCallBack
-----------------------------------------
- Parent: CallEnded
- Type: State
- Diagram Id: DoNotCallBack

### Behaviors
    enter / { callBack = false; }


Vertex: HoldingForLead
-----------------------------------------
- Parent: APersonIsThere
- Type: State
- Diagram Id: HoldingForLead

### Behaviors
    PICKUP_TIMEOUT [leadWaits < maxLeadWaits] / { leadWaits += 1; }

    (BUSINESS_GREETING, BOT_DETECTED, BEEP)

    PERSON_SPEAKS / { leadAsks = 0; } TransitionTo(AskingForLead)


Vertex: HumanAsked
-----------------------------------------
- Parent: CallEnded
- Type: State
- Diagram Id: HumanAsked

### Behaviors
    enter / { humanAsked = true; }


Vertex: Identifying
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: Identifying
- Initial State: Identifying.\<InitialState>

### Behaviors
    RELAY_OPERATOR TransitionTo(RelayOrCaptions)

    HELLO_REPEATED TransitionTo(OneWayAudio)

    MACHINE_GREETING TransitionTo(NoPersonYet.<ChoicePoint>(VoicemailAllowed))

    BEEP TransitionTo(NoPersonYet.<ChoicePoint>(BareBeep))

    SCREENER_PROMPT TransitionTo(ScreeningAssistant)

    BOT_DETECTED TransitionTo(BotAnswers)

    BUSINESS_GREETING TransitionTo(AskingForLead)


Vertex: InboundCall
-----------------------------------------
- Parent: Listening
- Type: State
- Diagram Id: InboundCall

### Behaviors
    enter / { agentGreeted = true; }

    SILENCE_TICK TransitionTo(AgentSaysHello)


Vertex: LeadAway
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: LeadAway

### Behaviors
    enter / { leadAway = true; }

    PICKUP_TIMEOUT

    LEAD_UNAVAILABLE

    HUMAN_ASKED

    GOODBYE_DONE TransitionTo(CallBackLater)


Vertex: LeavingMessage
-----------------------------------------
- Parent: Voicemail
- Type: State
- Diagram Id: LeavingMessage

### Behaviors
    enter / { messageStarted = true; }

    PICKUP_TIMEOUT

    BEEP [messageRestarts < 1] / { messageRestarts += 1; }

    MESSAGE_DONE TransitionTo(LeftMessage)


Vertex: LeftMessage
-----------------------------------------
- Parent: CallEnded
- Type: State
- Diagram Id: LeftMessage

### Behaviors
    enter / { messageLeft = true; }


Vertex: Pickup.\<InitialState>
-----------------------------------------
- Parent: Pickup
- Type: InitialState
- Diagram Id: line_136_column_4

### Behaviors
    TransitionTo(Identifying)


Vertex: ROOT.\<InitialState>
-----------------------------------------
- Parent: ROOT
- Type: InitialState
- Diagram Id: line_3_column_0

### Behaviors
    TransitionTo(Pickup)


Vertex: Listening.\<InitialState>
-----------------------------------------
- Parent: Listening
- Type: InitialState
- Diagram Id: line_45_column_12

### Behaviors
    TransitionTo(Listening.<ChoicePoint>(WhoStarted))


Vertex: Identifying.\<InitialState>
-----------------------------------------
- Parent: Identifying
- Type: InitialState
- Diagram Id: line_68_column_8

### Behaviors
    TransitionTo(Listening)


Vertex: Voicemail.\<InitialState>
-----------------------------------------
- Parent: Voicemail
- Type: InitialState
- Diagram Id: line_76_column_12

### Behaviors
    TransitionTo(WaitingForBeep)


Vertex: Listening
-----------------------------------------
- Parent: Identifying
- Type: State
- Diagram Id: Listening
- Initial State: Listening.\<InitialState>

### Behaviors
    SILENCE_TICK TransitionTo(CallBackLater)

    PERSON_SPEAKS TransitionTo(ReadyForOpening)

    SPEECH_AT_PICKUP TransitionTo(AlreadyTalking)


Vertex: NoPersonYet
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: NoPersonYet

### Behaviors


Vertex: NotInterested
-----------------------------------------
- Parent: CallEnded
- Type: State
- Diagram Id: NotInterested

### Behaviors
    enter / { notInterested = true; callBack = false; }


Vertex: NotOurCall
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: NotOurCall

### Behaviors
    enter / { goodbyeSaid = true; }

    PICKUP_TIMEOUT

    WRONG_NUMBER

    (HUMAN_ASKED, NOT_INTERESTED)

    GOODBYE_DONE TransitionTo(DoNotCallBack)

    HANGUP TransitionTo(DoNotCallBack)


Vertex: OneWayAudio
-----------------------------------------
- Parent: APersonIsThere
- Type: State
- Diagram Id: OneWayAudio

### Behaviors
    enter / { hearAsks += 1; }

    BEEP [messageStarted]

    HELLO_REPEATED [hearAsks < maxHearAsks] TransitionTo(OneWayAudio)

    HELLO_REPEATED TransitionTo(CallBackLater)

    (AGENT_HEARD, PERSON_SPEAKS) [askedForLead] TransitionTo(AskingForLead)

    (AGENT_HEARD, PERSON_SPEAKS) TransitionTo(ReadyForOpening)


Vertex: Pickup
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: Pickup
- Initial State: Pickup.\<InitialState>

### Behaviors
    enter / { helloCount = 0; maxHellos = 2; relayWaits = 0; maxRelayWaits = 2; hearAsks = 0; maxHearAsks = 2; screenerWaits = 0; maxScreenerWaits = 1; vmQuietTicks = 0; messageRestarts = 0; beepWaits = 0; maxBeepWaits = 2; screenerBeeps = 0; leadAsks = 0; maxLeadAsks = 2; leadWaits = 0; maxLeadWaits = 3; screenerAnswers = 0; }

    PICKUP_TIMEOUT TransitionTo(CallBackLater)

    LEAD_CONFIRMED TransitionTo(ReadyForOpening)

    LEAD_FETCHING TransitionTo(HoldingForLead)

    LEAD_UNAVAILABLE TransitionTo(LeadAway)

    WRONG_NUMBER TransitionTo(BusinessAnswers)

    STOP TransitionTo(StopCalling)

    HANGUP TransitionTo(CallerHungUp)

    NOT_IN_SERVICE / { numberDead = true; } TransitionTo(DoNotCallBack)

    UNREACHABLE TransitionTo(CallBackLater)

    NOT_INTERESTED TransitionTo(NotInterested)

    HUMAN_ASKED TransitionTo(HumanAsked)


Vertex: ROOT
-----------------------------------------
- Type: StateMachine
- Diagram Id: PickupSm
- Initial State: ROOT.\<InitialState>

### Behaviors


Vertex: ReadyForOpening
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: ReadyForOpening

### Behaviors
    enter / { personOnLine = true; }


Vertex: RelayOrCaptions
-----------------------------------------
- Parent: APersonIsThere
- Type: State
- Diagram Id: RelayOrCaptions

### Behaviors
    enter / { relayMode = true; }

    PICKUP_TIMEOUT [relayWaits < maxRelayWaits] / { relayWaits += 1; }

    PERSON_SPEAKS TransitionTo(ReadyForOpening)


Vertex: ScreeningAssistant
-----------------------------------------
- Parent: NoPersonYet
- Type: State
- Diagram Id: ScreeningAssistant

### Behaviors
    enter / { screenerAnswers += 1; }

    PICKUP_TIMEOUT [screenerWaits < maxScreenerWaits] / { screenerWaits += 1; }

    SCREENER_PROMPT / { screenerAnswers += 1; }

    BEEP [screenerBeeps >= 1] TransitionTo(NoPersonYet.<ChoicePoint>(BareBeep))

    BEEP / { screenerBeeps += 1; } TransitionTo(ScreeningAssistant)

    HELLO_REPEATED TransitionTo(OneWayAudio)

    PERSON_SPEAKS TransitionTo(ReadyForOpening)

    MACHINE_GREETING TransitionTo(NoPersonYet.<ChoicePoint>(VoicemailAllowed))

    SCREENER_DECLINED TransitionTo(CallBackLater)


Vertex: SilentPickup
-----------------------------------------
- Parent: Listening
- Type: State
- Diagram Id: SilentPickup

### Behaviors
    SILENCE_TICK TransitionTo(AgentSaysHello)


Vertex: StopCalling
-----------------------------------------
- Parent: CallEnded
- Type: State
- Diagram Id: StopCalling

### Behaviors
    enter / { stopRequested = true; }


Vertex: Voicemail
-----------------------------------------
- Parent: NoPersonYet
- Type: State
- Diagram Id: Voicemail
- Initial State: Voicemail.\<InitialState>

### Behaviors
    (PERSON_SPEAKS, LEAD_CONFIRMED) / { pickedUpDuringMessage = true; } TransitionTo(ReadyForOpening)

    HELLO_REPEATED / { pickedUpDuringMessage = true; } TransitionTo(OneWayAudio)

    HANGUP TransitionTo(CallBackLater)


Vertex: NoPersonYet.\<ChoicePoint>(VoicemailAllowed)
-----------------------------------------
- Parent: NoPersonYet
- Type: ChoicePoint
- Diagram Id: VoicemailAllowed

### Behaviors
    [voicemailAllowed] TransitionTo(Voicemail)

    else TransitionTo(CallBackLater)


Vertex: WaitingForBeep
-----------------------------------------
- Parent: Voicemail
- Type: State
- Diagram Id: WaitingForBeep

### Behaviors
    MACHINE_GREETING / { vmQuietTicks = 0; }

    PICKUP_TIMEOUT [beepWaits < maxBeepWaits] / { beepWaits += 1; }

    BEEP TransitionTo(LeavingMessage)

    SILENCE_TICK [vmQuietTicks < 1] / { vmQuietTicks += 1; } TransitionTo(WaitingForBeep)

    SILENCE_TICK TransitionTo(LeavingMessage)


Vertex: Listening.\<ChoicePoint>(WhoStarted)
-----------------------------------------
- Parent: Listening
- Type: ChoicePoint
- Diagram Id: WhoStarted

### Behaviors
    [inbound] TransitionTo(InboundCall)

    else TransitionTo(SilentPickup)
