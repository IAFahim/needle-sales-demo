AFTER TRANSFORMATIONS
===========================================================

Vertex: Asking
-----------------------------------------
- Parent: Opening
- Type: State
- Diagram Id: Asking
- Initial State: Asking.\<InitialState>

### Behaviors
    SPEECH_DONE / { waitMs = answerWaitMs; }

    GREETING [reasks < maxReasks] / { reasks += 1; heardGreeting = true; waitMs = 0; line += 1; }

    UNCLEAR [reasks < maxReasks] / { reasks += 1; waitMs = 0; line += 1; }

    NUMBER [reasks < maxReasks] / { reasks += 1; waitMs = 0; line += 1; }

    REPEAT [repeats < maxRepeats] / { repeats += 1; waitMs = 0; line += 1; }

    PURPOSE [purposes < maxPurposes] / { purposes += 1; waitMs = 0; line += 1; }

    SILENCE_TICK [waitMs > 0 && silences < maxSilences] / { silences += 1; waitMs = 0; line += 1; }


Vertex: AskingForLead
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingForLead

### Behaviors
    enter / { question = 18; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES TransitionTo(ConfirmingName)

    NO TransitionTo(WrongPerson)


Vertex: AskingHomeowner
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingHomeowner

### Behaviors
    enter / { question = 2; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { homeowner = true; } TransitionTo(AskingUtility)

    NO TransitionTo(NotHomeowner)


Vertex: AskingUtility
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingUtility

### Behaviors
    enter / { question = 3; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { withUtility = true; } TransitionTo(OpeningDone)

    NO TransitionTo(NoUtility)


Vertex: BillsBehind
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: BillsBehind

### Behaviors
    enter / { notSuitable = 5; callBack = false; }


Vertex: BillTooLow
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: BillTooLow

### Behaviors
    enter / { notSuitable = 4; callBack = false; }


Vertex: CallBackLater
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: CallBackLater

### Behaviors
    enter / { callBackAsked = true; callBack = true; }


Vertex: ConfirmingName
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: ConfirmingName

### Behaviors
    enter / { question = 1; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { nameConfirmed = true; } TransitionTo(Introducing)

    NO [!askedForLead] / { askedForLead = true; } TransitionTo(AskingForLead)

    NO [askedForLead] TransitionTo(WrongPerson)


Vertex: CouldNotConfirm
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: CouldNotConfirm

### Behaviors
    enter / { unconfirmed = question; callBack = true; }


Vertex: CreditTooLow
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: CreditTooLow

### Behaviors
    enter / { notSuitable = 3; callBack = false; }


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
    enter / { callBack = true; }


Vertex: Introducing
-----------------------------------------
- Parent: Opening
- Type: State
- Diagram Id: Introducing

### Behaviors
    enter / { question = 0; repeats = 0; waitMs = 0; line += 1; }

    REPEAT [repeats < maxRepeats] / { repeats += 1; waitMs = 0; line += 1; }

    (YES, NO, UNCLEAR, GREETING, NUMBER, SILENCE_TICK)

    SPEECH_DONE TransitionTo(AskingHomeowner)


Vertex: Asking.\<InitialState>
-----------------------------------------
- Parent: Asking
- Type: InitialState
- Diagram Id: line_55_column_8

### Behaviors
    TransitionTo(ConfirmingName)


Vertex: Opening.\<InitialState>
-----------------------------------------
- Parent: Opening
- Type: InitialState
- Diagram Id: line_72_column_4

### Behaviors
    TransitionTo(Asking)


Vertex: ROOT.\<InitialState>
-----------------------------------------
- Parent: ROOT
- Type: InitialState
- Diagram Id: line_8_column_0

### Behaviors
    TransitionTo(Opening)


Vertex: NoAnswer
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: NoAnswer

### Behaviors
    enter / { callBack = true; }


Vertex: NotHomeowner
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: NotHomeowner

### Behaviors
    enter / { notSuitable = 1; callBack = false; }


Vertex: NotInterested
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: NotInterested

### Behaviors
    enter / { notInterested = true; callBack = false; }


Vertex: NoUtility
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: NoUtility

### Behaviors
    enter / { notSuitable = 2; callBack = false; }


Vertex: Opening
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: Opening
- Initial State: Opening.\<InitialState>

### Behaviors
    enter / { line = 0; askedForLead = false; maxReasks = 1; maxRepeats = 2; maxSilences = 1; maxPurposes = 2; purposes = 0; question = 0; answerWaitMs = relayMode ? 13500 : 4500; }

    (UNCLEAR, GREETING, NUMBER, REPEAT, PURPOSE) TransitionTo(CouldNotConfirm)

    SILENCE_TICK [waitMs > 0] TransitionTo(NoAnswer)

    STOP TransitionTo(StopRequested)

    DO_NOT_CALL / { dncAsked = true; } TransitionTo(StopRequested)

    NOT_INTERESTED TransitionTo(NotInterested)

    HUMAN_ASKED TransitionTo(HumanAsked)

    CALL_BACK_LATER TransitionTo(CallBackLater)

    HANGUP TransitionTo(HungUp)

    RENTER TransitionTo(NotHomeowner)

    NO_UTILITY TransitionTo(NoUtility)

    CREDIT_UNDER_650 TransitionTo(CreditTooLow)

    BILL_UNDER_100 TransitionTo(BillTooLow)

    BILLS_BEHIND TransitionTo(BillsBehind)


Vertex: OpeningDone
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: OpeningDone

### Behaviors
    enter / { question = 0; openingComplete = true; }


Vertex: ROOT
-----------------------------------------
- Type: StateMachine
- Diagram Id: OpeningSm
- Initial State: ROOT.\<InitialState>

### Behaviors


Vertex: StopRequested
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: StopRequested

### Behaviors
    enter / { stopRequested = true; callBack = false; }


Vertex: WrongPerson
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: WrongPerson

### Behaviors
    enter / { callBack = true; }
