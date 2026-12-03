AFTER TRANSFORMATIONS
===========================================================

Vertex: AcknowledgingStop
-----------------------------------------
- Parent: AgentSpeaking
- Type: State
- Diagram Id: AcknowledgingStop

### Behaviors
    enter / { stopRequested = true; callBack = false; appointmentConfirmed = false; callbackConfirmed = false; }

    STOP


Vertex: AgentHungUp
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: AgentHungUp

### Behaviors


Vertex: AgentSpeaking
-----------------------------------------
- Parent: Goodbye
- Type: State
- Diagram Id: AgentSpeaking

### Behaviors
    enter / { waitMs = 0; }

    (PERSON_SPEAKS, SILENCE_TICK)

    SPEECH_DONE TransitionTo(WaitingForBye)


Vertex: AnsweringLastQuestion
-----------------------------------------
- Parent: AgentSpeaking
- Type: State
- Diagram Id: AnsweringLastQuestion

### Behaviors


Vertex: BackToBooking
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: BackToBooking

### Behaviors


Vertex: CallerHungUp
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: CallerHungUp

### Behaviors


Vertex: Closing
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: Closing

### Behaviors
    NOT_INTERESTED

    OTHER_TIME

    enter / { maxConfirmAsks = 2; maxReschedules = 1; maxCallbackAsks = 2; maxStillThere = 2; maxQuestions = 2; maxLastQuestions = 1; stopRequested = stopAsked; }

    QUESTION / { humanCallback = true; } TransitionTo(ConfirmingCallback)

    STOP TransitionTo(AcknowledgingStop)

    HUMAN_ASKED TransitionTo(Closing.<ChoicePoint>(TransferOk))

    SILENCE_TICK TransitionTo(HangingUp)

    HANGUP TransitionTo(CallerHungUp)

    LINE_DROPPED TransitionTo(LineDropped)


Vertex: ROOT
-----------------------------------------
- Type: StateMachine
- Diagram Id: ClosingSm
- Initial State: ROOT.\<InitialState>

### Behaviors


Vertex: ConfirmingAppointment
-----------------------------------------
- Parent: WaitingForAnswer
- Type: State
- Diagram Id: ConfirmingAppointment

### Behaviors
    enter / { waitMs = 4500; callBack = true; confirmAsks += 1; }

    PERSON_SPEAKS [confirmAsks < maxConfirmAsks] TransitionTo(ConfirmingAppointment)

    CALLEE_YES / { appointmentConfirmed = true; callBack = false; } TransitionTo(ThankingForBooking)

    PERSON_SPEAKS TransitionTo(ThankingForBooking)

    OTHER_TIME [reschedules < maxReschedules] / { reschedules += 1; } TransitionTo(BackToBooking)

    OTHER_TIME TransitionTo(ConfirmingCallback)

    CALLEE_NO / { notInterested = true; callBack = false; } TransitionTo(PoliteClose)


Vertex: ConfirmingCallback
-----------------------------------------
- Parent: WaitingForAnswer
- Type: State
- Diagram Id: ConfirmingCallback

### Behaviors
    enter / { waitMs = 4500; callBack = true; callbackAsks += 1; }

    (OTHER_TIME, PERSON_SPEAKS) [callbackAsks < maxCallbackAsks] TransitionTo(ConfirmingCallback)

    CALLEE_YES / { callbackConfirmed = true; } TransitionTo(PoliteClose)

    CALLEE_NO / { notInterested = true; callBack = false; } TransitionTo(PoliteClose)

    (OTHER_TIME, PERSON_SPEAKS) TransitionTo(PoliteClose)

    QUESTION [questions >= maxQuestions] TransitionTo(PoliteClose)


Vertex: FinalGoodbye
-----------------------------------------
- Parent: AgentSpeaking
- Type: State
- Diagram Id: FinalGoodbye

### Behaviors
    QUESTION

    SPEECH_DONE TransitionTo(HangingUp)


Vertex: Goodbye
-----------------------------------------
- Parent: Closing
- Type: State
- Diagram Id: Goodbye

### Behaviors
    HUMAN_ASKED [stopRequested]

    BYE TransitionTo(HangingUp)

    QUESTION [lastQuestions < maxLastQuestions] / { lastQuestions += 1; } TransitionTo(AnsweringLastQuestion)

    QUESTION TransitionTo(FinalGoodbye)

    NOT_INTERESTED [appointmentConfirmed || callbackConfirmed] / { appointmentConfirmed = false; callbackConfirmed = false; notInterested = true; callBack = false; } TransitionTo(PoliteClose)

    OTHER_TIME [appointmentConfirmed || callbackConfirmed] TransitionTo(Closing.<ChoicePoint>(OtherTime))


Vertex: HangingUp
-----------------------------------------
- Parent: Closing
- Type: State
- Diagram Id: HangingUp

### Behaviors
    enter / { waitMs = 1000; hangUpSent = true; }

    STOP / { stopRequested = true; callBack = false; appointmentConfirmed = false; callbackConfirmed = false; }

    (HUMAN_ASKED, QUESTION)

    (CALL_ENDED, HANGUP, LINE_DROPPED, SILENCE_TICK) TransitionTo(AgentHungUp)


Vertex: ROOT.\<InitialState>
-----------------------------------------
- Parent: ROOT
- Type: InitialState
- Diagram Id: line_8_column_0

### Behaviors
    TransitionTo(ROOT.<ChoicePoint>(WhyClosing))


Vertex: LineDropped
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: LineDropped

### Behaviors


Vertex: Closing.\<ChoicePoint>(OtherTime)
-----------------------------------------
- Parent: Closing
- Type: ChoicePoint
- Diagram Id: OtherTime

### Behaviors
    [appointmentConfirmed] / { appointmentConfirmed = false; reschedules += 1; } TransitionTo(BackToBooking)

    else / { callbackConfirmed = false; } TransitionTo(ConfirmingCallback)


Vertex: PoliteClose
-----------------------------------------
- Parent: AgentSpeaking
- Type: State
- Diagram Id: PoliteClose

### Behaviors


Vertex: ThankingForBooking
-----------------------------------------
- Parent: AgentSpeaking
- Type: State
- Diagram Id: ThankingForBooking

### Behaviors


Vertex: Closing.\<ChoicePoint>(TransferOk)
-----------------------------------------
- Parent: Closing
- Type: ChoicePoint
- Diagram Id: TransferOk

### Behaviors
    [transferAvailable] TransitionTo(Transferring)

    else / { humanCallback = true; } TransitionTo(ConfirmingCallback)


Vertex: Transferred
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: Transferred

### Behaviors


Vertex: Transferring
-----------------------------------------
- Parent: Closing
- Type: State
- Diagram Id: Transferring

### Behaviors
    enter / { waitMs = 20000; callBack = true; }

    QUESTION

    TRANSFER_CONNECTED / { transferred = true; callBack = false; } TransitionTo(Transferred)

    (TRANSFER_FAILED, SILENCE_TICK) / { humanCallback = true; } TransitionTo(ConfirmingCallback)


Vertex: WaitingForAnswer
-----------------------------------------
- Parent: Closing
- Type: State
- Diagram Id: WaitingForAnswer

### Behaviors
    SILENCE_TICK [stillThereAsks < maxStillThere] / { stillThereAsks += 1; }

    QUESTION [questions < maxQuestions] / { questions += 1; }

    NOT_INTERESTED / { notInterested = true; callBack = false; } TransitionTo(PoliteClose)


Vertex: WaitingForBye
-----------------------------------------
- Parent: Goodbye
- Type: State
- Diagram Id: WaitingForBye

### Behaviors
    enter / { waitMs = 2000; }

    (PERSON_SPEAKS, SILENCE_TICK) TransitionTo(HangingUp)


Vertex: ROOT.\<ChoicePoint>(WhyClosing)
-----------------------------------------
- Parent: ROOT
- Type: ChoicePoint
- Diagram Id: WhyClosing

### Behaviors
    [stopAsked] TransitionTo(AcknowledgingStop)

    [justHangUp] TransitionTo(HangingUp)

    [appointmentBooked] TransitionTo(ConfirmingAppointment)

    [callbackAsked] TransitionTo(ConfirmingCallback)

    [humanAsked] TransitionTo(Closing.<ChoicePoint>(TransferOk))

    [notInterested] / { callBack = false; } TransitionTo(PoliteClose)

    else TransitionTo(PoliteClose)
