AFTER TRANSFORMATIONS
===========================================================

Vertex: AgentSaysHello
-----------------------------------------
- Parent: Listening
- Type: State
- Diagram Id: AgentSaysHello

### Behaviors
    enter / { helloCount += 1; }

    SILENCE_TICK [helloCount < maxHellos] TransitionTo(AgentSaysHello)


Vertex: AlreadyTalking
-----------------------------------------
- Parent: APersonIsThere
- Type: State
- Diagram Id: AlreadyTalking

### Behaviors
    PICKUP_TIMEOUT

    CALLER_DONE TransitionTo(ReadyForOpening)


Vertex: APersonIsThere
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: APersonIsThere

### Behaviors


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


Vertex: DoNotCallBack
-----------------------------------------
- Parent: CallEnded
- Type: State
- Diagram Id: DoNotCallBack

### Behaviors
    enter / { callBack = false; }


Vertex: InboundCall
-----------------------------------------
- Parent: APersonIsThere
- Type: State
- Diagram Id: InboundCall

### Behaviors
    enter / { agentGreeted = true; }

    PERSON_SPEAKS TransitionTo(ReadyForOpening)


Vertex: LeavingMessage
-----------------------------------------
- Parent: Voicemail
- Type: State
- Diagram Id: LeavingMessage

### Behaviors
    PICKUP_TIMEOUT

    MESSAGE_DONE TransitionTo(LeftMessage)


Vertex: LeftMessage
-----------------------------------------
- Parent: CallEnded
- Type: State
- Diagram Id: LeftMessage

### Behaviors
    enter / { messageLeft = true; }


Vertex: ROOT.\<InitialState>
-----------------------------------------
- Parent: ROOT
- Type: InitialState
- Diagram Id: line_3_column_0

### Behaviors
    TransitionTo(Pickup)


Vertex: Voicemail.\<InitialState>
-----------------------------------------
- Parent: Voicemail
- Type: InitialState
- Diagram Id: line_42_column_12

### Behaviors
    TransitionTo(WaitingForBeep)


Vertex: Listening.\<InitialState>
-----------------------------------------
- Parent: Listening
- Type: InitialState
- Diagram Id: line_66_column_8

### Behaviors
    TransitionTo(SilentPickup)


Vertex: Pickup.\<InitialState>
-----------------------------------------
- Parent: Pickup
- Type: InitialState
- Diagram Id: line_83_column_4

### Behaviors
    TransitionTo(Pickup.<ChoicePoint>(WhoStarted))


Vertex: Listening
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: Listening
- Initial State: Listening.\<InitialState>

### Behaviors
    SILENCE_TICK TransitionTo(CallBackLater)

    PERSON_SPEAKS TransitionTo(ReadyForOpening)

    SPEECH_AT_PICKUP TransitionTo(AlreadyTalking)

    RELAY_OPERATOR TransitionTo(RelayOrCaptions)

    HELLO_REPEATED TransitionTo(OneWayAudio)

    MACHINE_GREETING TransitionTo(NoPersonYet.<ChoicePoint>(VoicemailAllowed))

    SCREENER_PROMPT TransitionTo(ScreeningAssistant)

    BOT_DETECTED TransitionTo(BotAnswers)

    BUSINESS_GREETING TransitionTo(BusinessAnswers)


Vertex: NoPersonYet
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: NoPersonYet

### Behaviors


Vertex: NotOurCall
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: NotOurCall

### Behaviors
    enter / { goodbyeSaid = true; }

    PICKUP_TIMEOUT

    GOODBYE_DONE TransitionTo(DoNotCallBack)


Vertex: OneWayAudio
-----------------------------------------
- Parent: APersonIsThere
- Type: State
- Diagram Id: OneWayAudio

### Behaviors
    enter / { canYouHearMeAsked = true; }

    AGENT_HEARD TransitionTo(ReadyForOpening)

    HELLO_REPEATED TransitionTo(CallBackLater)


Vertex: Pickup
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: Pickup
- Initial State: Pickup.\<InitialState>

### Behaviors
    enter / { helloCount = 0; maxHellos = 2; relayWaits = 0; maxRelayWaits = 2; }

    PICKUP_TIMEOUT TransitionTo(CallBackLater)

    STOP TransitionTo(StopCalling)

    HANGUP TransitionTo(CallerHungUp)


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

    PERSON_SPEAKS TransitionTo(ReadyForOpening)

    PICKUP_TIMEOUT [relayWaits < maxRelayWaits] / { relayWaits += 1; } TransitionTo(RelayOrCaptions)


Vertex: ScreeningAssistant
-----------------------------------------
- Parent: NoPersonYet
- Type: State
- Diagram Id: ScreeningAssistant

### Behaviors
    enter / { screenerAnswered = true; }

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
    BEEP TransitionTo(LeavingMessage)


Vertex: Pickup.\<ChoicePoint>(WhoStarted)
-----------------------------------------
- Parent: Pickup
- Type: ChoicePoint
- Diagram Id: WhoStarted

### Behaviors
    [inbound] TransitionTo(InboundCall)

    else TransitionTo(Listening)
