AFTER TRANSFORMATIONS
===========================================================

Vertex: AlreadyTalking
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: AlreadyTalking

### Behaviors
    CALLER_DONE TransitionTo(ReadyForOpening)


Vertex: BotAnswers
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: BotAnswers

### Behaviors
    GOODBYE_DONE TransitionTo(DoNotCallBack)


Vertex: BusinessAnswers
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: BusinessAnswers

### Behaviors
    GOODBYE_DONE TransitionTo(DoNotCallBack)


Vertex: CallBackLater
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: CallBackLater

### Behaviors
    enter / { callBack = true; }


Vertex: CallerHungUp
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: CallerHungUp

### Behaviors


Vertex: DoNotCallBack
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: DoNotCallBack

### Behaviors
    enter / { callBack = false; }


Vertex: InboundCall
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: InboundCall

### Behaviors
    PERSON_SPEAKS TransitionTo(ReadyForOpening)


Vertex: LeftMessage
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: LeftMessage

### Behaviors
    enter / { messageLeft = true; }


Vertex: Pickup.\<InitialState>
-----------------------------------------
- Parent: Pickup
- Type: InitialState
- Diagram Id: line_13_column_4

### Behaviors
    TransitionTo(Pickup.<ChoicePoint>(WhoStarted))


Vertex: ROOT.\<InitialState>
-----------------------------------------
- Parent: ROOT
- Type: InitialState
- Diagram Id: line_3_column_0

### Behaviors
    TransitionTo(Pickup)


Vertex: OneWayAudio
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: OneWayAudio

### Behaviors
    enter / { audioTries += 1; }

    SILENCE_TICK [audioTries < maxAudioTries] TransitionTo(OneWayAudio)

    SILENCE_TICK [audioTries >= maxAudioTries] TransitionTo(CallBackLater)

    AGENT_HEARD TransitionTo(ReadyForOpening)


Vertex: Pickup
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: Pickup
- Initial State: Pickup.\<InitialState>

### Behaviors
    enter / { audioTries = 0; maxSilenceTicks = 3; maxAudioTries = 2; }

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
- Parent: Pickup
- Type: State
- Diagram Id: RelayOrCaptions

### Behaviors
    enter / { relayMode = true; }

    PERSON_SPEAKS TransitionTo(ReadyForOpening)


Vertex: ScreeningAssistant
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: ScreeningAssistant

### Behaviors
    enter / { screenerAnswered = true; }

    PERSON_SPEAKS TransitionTo(ReadyForOpening)

    SCREENER_DECLINED TransitionTo(CallBackLater)


Vertex: SilentPickup
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: SilentPickup

### Behaviors
    enter / { silenceTicks = 0; }

    SILENCE_TICK [silenceTicks < maxSilenceTicks] / { silenceTicks += 1; }

    SILENCE_TICK [silenceTicks >= maxSilenceTicks] TransitionTo(CallBackLater)

    PERSON_SPEAKS TransitionTo(ReadyForOpening)

    SPEECH_AT_PICKUP TransitionTo(AlreadyTalking)

    MACHINE_GREETING TransitionTo(Voicemail)

    SCREENER_PROMPT TransitionTo(ScreeningAssistant)

    BOT_DETECTED TransitionTo(BotAnswers)

    RELAY_OPERATOR TransitionTo(RelayOrCaptions)

    BUSINESS_GREETING TransitionTo(BusinessAnswers)

    HELLO_REPEATED TransitionTo(OneWayAudio)


Vertex: StopCalling
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: StopCalling

### Behaviors
    enter / { stopRequested = true; }


Vertex: Voicemail
-----------------------------------------
- Parent: Pickup
- Type: State
- Diagram Id: Voicemail

### Behaviors
    BEEP [voicemailAllowed] TransitionTo(LeftMessage)

    BEEP [!voicemailAllowed] TransitionTo(CallBackLater)


Vertex: Pickup.\<ChoicePoint>(WhoStarted)
-----------------------------------------
- Parent: Pickup
- Type: ChoicePoint
- Diagram Id: WhoStarted

### Behaviors
    [inbound] TransitionTo(InboundCall)

    else TransitionTo(SilentPickup)
