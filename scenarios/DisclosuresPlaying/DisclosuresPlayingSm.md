AFTER TRANSFORMATIONS
===========================================================

Vertex: Preamble.\<ChoicePoint>(AfterBargeIn)
-----------------------------------------
- Parent: Preamble
- Type: ChoicePoint
- Diagram Id: AfterBargeIn

### Behaviors
    [bargeInCount <= maxBargeIns] TransitionTo(PlayingSegment)

    else TransitionTo(CouldNotFinish)


Vertex: CallerAway
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: CallerAway

### Behaviors
    enter / { callBack = true; }


Vertex: CallerTalking
-----------------------------------------
- Parent: Preamble
- Type: State
- Diagram Id: CallerTalking

### Behaviors
    TALK_TIMEOUT [relayMode] / { relayWaits += 1; }

    CALLER_DONE TransitionTo(Preamble.<ChoicePoint>(AfterBargeIn))

    TALK_TIMEOUT [!relayMode || relayWaits > maxRelayWaits] TransitionTo(Preamble.<ChoicePoint>(AfterBargeIn))

    HOLD_ASKED / { holdTicks = 0; } TransitionTo(OnHold)


Vertex: CallLater
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: CallLater

### Behaviors
    enter / { callbackAsked = true; }


Vertex: Complete
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: Complete

### Behaviors
    enter / { preambleComplete = true; }


Vertex: CouldNotFinish
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: CouldNotFinish

### Behaviors
    enter / { preambleComplete = false; }


Vertex: Preamble.\<ChoicePoint>(CountSegments)
-----------------------------------------
- Parent: Preamble
- Type: ChoicePoint
- Diagram Id: CountSegments

### Behaviors
    [admtRequired] / { segmentCount = 7; } TransitionTo(PlayingSegment)

    else / { segmentCount = 6; } TransitionTo(PlayingSegment)


Vertex: ROOT
-----------------------------------------
- Type: StateMachine
- Diagram Id: DisclosuresPlayingSm
- Initial State: ROOT.\<InitialState>

### Behaviors


Vertex: Preamble.\<ChoicePoint>(HoldTick)
-----------------------------------------
- Parent: Preamble
- Type: ChoicePoint
- Diagram Id: HoldTick

### Behaviors
    [holdTicks < maxHoldTicks] TransitionTo(OnHold)

    else TransitionTo(CallerAway)


Vertex: HumanAsked
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: HumanAsked

### Behaviors
    enter / { humanAsked = true; }


Vertex: HungUp
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: HungUp

### Behaviors


Vertex: LeadAway
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: LeadAway

### Behaviors
    enter / { callBack = true; }


Vertex: Opening.\<ChoicePoint>(LeadTick)
-----------------------------------------
- Parent: Opening
- Type: ChoicePoint
- Diagram Id: LeadTick

### Behaviors
    [holdTicks < maxHoldTicks] TransitionTo(WaitingForLead)

    else TransitionTo(CallerAway)


Vertex: Opening.\<InitialState>
-----------------------------------------
- Parent: Opening
- Type: InitialState
- Diagram Id: line_19_column_4

### Behaviors
    TransitionTo(Preamble)


Vertex: Preamble.\<InitialState>
-----------------------------------------
- Parent: Preamble
- Type: InitialState
- Diagram Id: line_22_column_8

### Behaviors
    TransitionTo(Preamble.<ChoicePoint>(CountSegments))


Vertex: ROOT.\<InitialState>
-----------------------------------------
- Parent: ROOT
- Type: InitialState
- Diagram Id: line_3_column_0

### Behaviors
    TransitionTo(Opening)


Vertex: LineDropped
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: LineDropped

### Behaviors
    enter / { callBack = true; }


Vertex: Preamble.\<ChoicePoint>(NextSegment)
-----------------------------------------
- Parent: Preamble
- Type: ChoicePoint
- Diagram Id: NextSegment

### Behaviors
    [segmentIndex < segmentCount] TransitionTo(PlayingSegment)

    else TransitionTo(Complete)


Vertex: NotInterested
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: NotInterested

### Behaviors
    enter / { notInterested = true; }


Vertex: OnHold
-----------------------------------------
- Parent: Preamble
- Type: State
- Diagram Id: OnHold

### Behaviors
    enter / { waitMs = holdWaitMs; holds += 1; }

    exit / { waitMs = 0; }

    CALLER_BACK TransitionTo(PlayingSegment)

    SILENCE_TICK / { holdTicks += 1; } TransitionTo(Preamble.<ChoicePoint>(HoldTick))


Vertex: Opening
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: Opening
- Initial State: Opening.\<InitialState>

### Behaviors
    enter / { holdWaitMs = 15000; maxHoldTicks = 8; waitMs = 0; holds = 0; leadRestarts = 0; }

    STOP TransitionTo(StopRequested)

    HANGUP TransitionTo(HungUp)

    LINE_DROPPED TransitionTo(LineDropped)

    HUMAN_ASKED TransitionTo(HumanAsked)

    NOT_INTERESTED TransitionTo(NotInterested)

    OTHER_TIME TransitionTo(CallLater)

    WRONG_NUMBER TransitionTo(WrongPerson)

    LEAD_UNAVAILABLE TransitionTo(LeadAway)

    DISTRESS TransitionTo(Upset)


Vertex: PlayingSegment
-----------------------------------------
- Parent: Preamble
- Type: State
- Diagram Id: PlayingSegment

### Behaviors
    enter / { playing = true; }

    exit / { playing = false; }

    SEGMENT_DONE / { segmentIndex += 1; } TransitionTo(Preamble.<ChoicePoint>(NextSegment))

    BARGE_IN / { bargeInCount += 1; } TransitionTo(CallerTalking)

    HOLD_ASKED / { holdTicks = 0; } TransitionTo(OnHold)


Vertex: Preamble
-----------------------------------------
- Parent: Opening
- Type: State
- Diagram Id: Preamble
- Initial State: Preamble.\<InitialState>

### Behaviors
    enter / { segmentIndex = 0; bargeInCount = 0; maxBargeIns = 4; relayWaits = 0; maxRelayWaits = 2; }

    LEAD_FETCHING / { holdTicks = 0; } TransitionTo(WaitingForLead)


Vertex: StopRequested
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: StopRequested

### Behaviors
    enter / { stopRequested = true; }


Vertex: Upset
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: Upset

### Behaviors
    enter / { upset = true; }


Vertex: WaitingForLead
-----------------------------------------
- Parent: Opening
- Type: State
- Diagram Id: WaitingForLead

### Behaviors
    enter / { waitMs = holdWaitMs; }

    exit / { waitMs = 0; }

    LEAD_CONFIRMED / { leadRestarts += 1; } TransitionTo(Preamble)

    CALLER_BACK / { leadRestarts += 1; } TransitionTo(Preamble)

    SILENCE_TICK / { holdTicks += 1; } TransitionTo(Opening.<ChoicePoint>(LeadTick))


Vertex: WrongPerson
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: WrongPerson

### Behaviors
    enter / { wrongPerson = true; }
