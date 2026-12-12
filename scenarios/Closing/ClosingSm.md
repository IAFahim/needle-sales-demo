AFTER TRANSFORMATIONS
===========================================================

Vertex: AcknowledgingStop
-----------------------------------------
- Parent: AgentSpeaking
- Type: State
- Diagram Id: AcknowledgingStop

### Behaviors
    enter / { offerPending = false; stopRequested = true; callBack = false; appointmentConfirmed = false; callbackConfirmed = false; appointmentTentative = false; humanCallback = false; }

    (STOP, BYE, HOLD_ASKED)

    QUESTION / { stopQuestion = true; }

    (CALLEE_YES, HUMAN_ASKED, OTHER_TIME) / { stopQuestion = true; }

    SPEECH_DONE [stopQuestion] TransitionTo(AnsweringAfterStop)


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


Vertex: AnsweringAfterStop
-----------------------------------------
- Parent: AgentSpeaking
- Type: State
- Diagram Id: AnsweringAfterStop

### Behaviors
    (STOP, QUESTION, BYE, CALLEE_YES, HUMAN_ASKED, OTHER_TIME, CALLEE_NO, NOT_INTERESTED, HOLD_ASKED)

    SPEECH_DONE TransitionTo(HangingUp)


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


Vertex: CallerHolding
-----------------------------------------
- Parent: Closing
- Type: State
- Diagram Id: CallerHolding

### Behaviors
    enter / { waitMs = 15000; holds += 1; holdYesAsked = false; }

    exit / { waitMs = 0; }

    (CALLER_BACK, PERSON_SPEAKS, OTHER_TIME) TransitionTo(Closing.<ChoicePoint>(HoldReturn))

    SILENCE_TICK / { holdTicks += 1; } TransitionTo(Closing.<ChoicePoint>(HoldTick))

    NOT_INTERESTED [lastAsked == 2 && humanAsked] / { appointmentTentative = appointmentTentative || appointmentConfirmed; appointmentConfirmed = false; callbackOpen = false; } TransitionTo(Closing.<ChoicePoint>(OfferDeclined))

    NOT_INTERESTED / { offerPending = false; notInterested = true; callBack = false; humanCallback = false; appointmentTentative = false; } TransitionTo(PoliteClose)

    BYE TransitionTo(PoliteClose)

    QUESTION [questions < maxQuestions] / { questions += 1; } TransitionTo(Closing.<ChoicePoint>(HoldReturn))

    QUESTION [lastAsked == 2] TransitionTo(PoliteClose)

    CALLEE_YES [lastAsked == 1 && !holdYesAsked] / { holdYesAsked = true; } TransitionTo(Closing.<ChoicePoint>(HoldReturn))

    CALLEE_YES TransitionTo(ROOT.<ChoicePoint>(HoldYes))

    CALLEE_NO TransitionTo(ROOT.<ChoicePoint>(HoldNo))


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
    NOT_INTERESTED / { offerPending = false; notInterested = true; callBack = false; appointmentConfirmed = false; callbackConfirmed = false; appointmentTentative = false; humanCallback = false; }

    OTHER_TIME

    enter / { maxConfirmAsks = 2; maxReschedules = 1; maxCallbackAsks = 2; maxStillThere = 2; maxQuestions = 2; maxLastQuestions = 1; maxRelayWaits = 2; maxHoldTicks = 8; stopRequested = stopAsked; }

    QUESTION / { humanCallback = true; } TransitionTo(ConfirmingCallback)

    STOP TransitionTo(AcknowledgingStop)

    HUMAN_ASKED / { notInterested = false; humanAsked = true; callbackOpen = lastAsked == 2 && callBack && !callbackConfirmed && !humanCallback; } TransitionTo(Closing.<ChoicePoint>(TransferOk))

    SILENCE_TICK TransitionTo(HangingUp)

    HANGUP TransitionTo(CallerHungUp)

    (LINE_DROPPED, CALL_ENDED) TransitionTo(LineDropped)

    TRANSFER_CONNECTED [!stopRequested && !notInterested] / { transferred = true; callBack = false; humanCallback = false; callbackConfirmed = false; cancelTransfer = false; } TransitionTo(Transferred)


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
    enter / { waitMs = 0; callBack = true; confirmAsks += 1; appointmentTentative = true; lastAsked = 1; }

    PERSON_SPEAKS [confirmAsks < maxConfirmAsks] TransitionTo(ConfirmingAppointment)

    CALLEE_YES / { appointmentConfirmed = true; appointmentTentative = false; callBack = false; } TransitionTo(ThankingForBooking)

    PERSON_SPEAKS / { appointmentTentative = true; } TransitionTo(ThankingForBooking)

    OTHER_TIME [reschedules < maxReschedules] / { reschedules += 1; appointmentTentative = false; } TransitionTo(BackToBooking)

    OTHER_TIME / { appointmentTentative = false; } TransitionTo(ConfirmingCallback)

    CALLEE_NO / { notInterested = true; callBack = false; appointmentTentative = false; } TransitionTo(PoliteClose)


Vertex: ConfirmingCallback
-----------------------------------------
- Parent: WaitingForAnswer
- Type: State
- Diagram Id: ConfirmingCallback

### Behaviors
    enter / { waitMs = 0; callBack = true; callbackAsks += 1; lastAsked = 2; offerPending = humanAsked && humanCallback; }

    (OTHER_TIME, PERSON_SPEAKS) [callbackAsks < maxCallbackAsks] TransitionTo(ConfirmingCallback)

    CALLEE_YES / { offerPending = false; callbackOpen = false; callbackConfirmed = true; callbackForSpecialist = humanCallback; } TransitionTo(PoliteClose)

    CALLEE_NO TransitionTo(Closing.<ChoicePoint>(OfferDeclined))

    NOT_INTERESTED [humanAsked] / { appointmentTentative = appointmentTentative || appointmentConfirmed; appointmentConfirmed = false; callbackOpen = false; } TransitionTo(Closing.<ChoicePoint>(OfferDeclined))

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
    HUMAN_ASKED [stopRequested && stopAnswered]

    CALLEE_YES [lastAsked == 1 && appointmentTentative] / { appointmentTentative = false; appointmentConfirmed = true; callBack = false; }

    CALLEE_YES [lastAsked == 2 && callBack] / { offerPending = false; callbackOpen = false; callbackConfirmed = true; callbackForSpecialist = humanCallback; }

    HOLD_ASKED [!stopRequested] / { holdTicks = 0; } TransitionTo(GoodbyeHold)

    HOLD_ASKED [stopRequested && !stopHeld] / { holdTicks = 0; stopHeld = true; } TransitionTo(GoodbyeHold)

    CALLEE_YES [lastAsked == 0 && notInterested && !appointmentConfirmed && !appointmentTentative && !callbackConfirmed && !stopRequested && reschedules < maxReschedules] / { notInterested = false; reschedules += 1; } TransitionTo(BackToBooking)

    CALLEE_YES [lastAsked == 1 && notInterested && !appointmentConfirmed && !appointmentTentative && !stopRequested && reschedules < maxReschedules] / { notInterested = false; reschedules += 1; } TransitionTo(BackToBooking)

    CALLEE_YES [notInterested && lastAsked <= 1 && reschedules >= maxReschedules && !stopRequested && !appointmentConfirmed && !appointmentTentative && !callbackConfirmed && !finalSaid] / { finalSaid = true; notInterested = false; callBack = true; humanCallback = true; callbackConfirmed = true; callbackForSpecialist = true; } TransitionTo(LateYesCallback)

    CALLEE_YES [stopRequested && !stopAnswered] / { stopAnswered = true; } TransitionTo(AnsweringAfterStop)

    HUMAN_ASKED [stopRequested && !stopAnswered] / { stopAnswered = true; } TransitionTo(AnsweringAfterStop)

    BYE TransitionTo(HangingUp)

    QUESTION [stopRequested] TransitionTo(AnsweringAfterStop)

    QUESTION [lastQuestions < maxLastQuestions] / { lastQuestions += 1; } TransitionTo(AnsweringLastQuestion)

    QUESTION TransitionTo(FinalGoodbye)

    CALLEE_NO [lastAsked == 1 && (appointmentConfirmed || appointmentTentative)] / { appointmentConfirmed = false; appointmentTentative = false; notInterested = true; callBack = false; } TransitionTo(PoliteClose)

    CALLEE_NO [lastAsked == 2 && offerPending && (callbackConfirmed || callbackOpen)] TransitionTo(Closing.<ChoicePoint>(OfferDeclined))

    CALLEE_NO [lastAsked == 2 && callBack] / { offerPending = false; callbackConfirmed = false; humanCallback = false; notInterested = true; callBack = appointmentTentative; lastAsked = 0; } TransitionTo(PoliteClose)

    NOT_INTERESTED [lastAsked == 2 && offerPending] / { appointmentTentative = appointmentTentative || appointmentConfirmed; appointmentConfirmed = false; callbackOpen = false; } TransitionTo(Closing.<ChoicePoint>(OfferDeclined))

    NOT_INTERESTED [appointmentConfirmed || callbackConfirmed || appointmentTentative] / { offerPending = false; appointmentConfirmed = false; callbackConfirmed = false; appointmentTentative = false; notInterested = true; callBack = false; humanCallback = false; } TransitionTo(PoliteClose)

    OTHER_TIME [lastAsked == 3 && !stopRequested && callbackAsks < maxCallbackAsks] / { humanCallback = !callbackConfirmed || callbackForSpecialist; callbackConfirmed = false; appointmentTentative = appointmentTentative || appointmentConfirmed; appointmentConfirmed = false; } TransitionTo(ConfirmingCallback)

    OTHER_TIME [lastAsked < 2 && (appointmentConfirmed || appointmentTentative)] TransitionTo(Closing.<ChoicePoint>(OtherTime))

    OTHER_TIME [!stopRequested && (callbackConfirmed || callbackAsks < maxCallbackAsks)] / { callbackConfirmed = false; } TransitionTo(ConfirmingCallback)


Vertex: GoodbyeHold
-----------------------------------------
- Parent: Goodbye
- Type: State
- Diagram Id: GoodbyeHold

### Behaviors
    enter / { waitMs = 15000; holds += 1; }

    exit / { waitMs = 0; }

    HOLD_ASKED

    (CALLER_BACK, PERSON_SPEAKS) [stopRequested] / { stopAnswered = true; } TransitionTo(AnsweringAfterStop)

    (CALLER_BACK, PERSON_SPEAKS) TransitionTo(StillHere)

    SILENCE_TICK / { holdTicks += 1; } TransitionTo(Goodbye.<ChoicePoint>(GoodbyeHoldTick))


Vertex: Goodbye.\<ChoicePoint>(GoodbyeHoldTick)
-----------------------------------------
- Parent: Goodbye
- Type: ChoicePoint
- Diagram Id: GoodbyeHoldTick

### Behaviors
    [holdTicks < maxHoldTicks] TransitionTo(GoodbyeHold)

    else TransitionTo(HangingUp)


Vertex: HangingUp
-----------------------------------------
- Parent: Closing
- Type: State
- Diagram Id: HangingUp

### Behaviors
    enter / { waitMs = 1000; hangUpSent = true; }

    STOP / { offerPending = false; stopRequested = true; callBack = false; appointmentConfirmed = false; callbackConfirmed = false; appointmentTentative = false; humanCallback = false; }

    (HUMAN_ASKED, QUESTION, TRANSFER_CONNECTED)

    (CALL_ENDED, HANGUP, LINE_DROPPED, SILENCE_TICK) TransitionTo(AgentHungUp)


Vertex: ROOT.\<ChoicePoint>(HoldNo)
-----------------------------------------
- Parent: ROOT
- Type: ChoicePoint
- Diagram Id: HoldNo

### Behaviors
    [lastAsked == 1] / { notInterested = true; callBack = false; appointmentTentative = false; } TransitionTo(PoliteClose)

    else TransitionTo(Closing.<ChoicePoint>(OfferDeclined))


Vertex: Closing.\<ChoicePoint>(HoldReturn)
-----------------------------------------
- Parent: Closing
- Type: ChoicePoint
- Diagram Id: HoldReturn

### Behaviors
    [lastAsked == 1] / { confirmAsks -= 1; } TransitionTo(ConfirmingAppointment)

    else / { callbackAsks -= 1; } TransitionTo(ConfirmingCallback)


Vertex: Closing.\<ChoicePoint>(HoldTick)
-----------------------------------------
- Parent: Closing
- Type: ChoicePoint
- Diagram Id: HoldTick

### Behaviors
    [holdTicks < maxHoldTicks] TransitionTo(CallerHolding)

    else TransitionTo(HangingUp)


Vertex: ROOT.\<ChoicePoint>(HoldYes)
-----------------------------------------
- Parent: ROOT
- Type: ChoicePoint
- Diagram Id: HoldYes

### Behaviors
    [lastAsked == 1] / { appointmentConfirmed = true; appointmentTentative = false; callBack = false; } TransitionTo(ThankingForBooking)

    else / { offerPending = false; callbackOpen = false; callbackConfirmed = true; callbackForSpecialist = humanCallback; } TransitionTo(PoliteClose)


Vertex: LateYesCallback
-----------------------------------------
- Parent: AgentSpeaking
- Type: State
- Diagram Id: LateYesCallback

### Behaviors
    (QUESTION, CALLEE_YES, OTHER_TIME)

    SPEECH_DONE TransitionTo(HangingUp)


Vertex: Transferring.\<InitialState>
-----------------------------------------
- Parent: Transferring
- Type: InitialState
- Diagram Id: line_51_column_8

### Behaviors
    TransitionTo(OnHold)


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


Vertex: ListeningAgain
-----------------------------------------
- Parent: Goodbye
- Type: State
- Diagram Id: ListeningAgain

### Behaviors
    enter / { waitMs = 8000; }

    PERSON_SPEAKS TransitionTo(FinalGoodbye)

    SILENCE_TICK TransitionTo(HangingUp)


Vertex: Closing.\<ChoicePoint>(OfferDeclined)
-----------------------------------------
- Parent: Closing
- Type: ChoicePoint
- Diagram Id: OfferDeclined

### Behaviors
    [callbackOpen && humanCallback] / { offerPending = false; notInterested = true; humanCallback = false; callBack = true; lastAsked = 2; } TransitionTo(PoliteClose)

    else / { offerPending = false; notInterested = true; humanCallback = callbackConfirmed && callbackForSpecialist; callBack = appointmentTentative || callbackConfirmed; lastAsked = 3; } TransitionTo(PoliteClose)


Vertex: OnHold
-----------------------------------------
- Parent: Transferring
- Type: State
- Diagram Id: OnHold

### Behaviors
    enter / { waitMs = 20000; }

    (PERSON_SPEAKS, QUESTION) TransitionTo(StillConnecting)


Vertex: Closing.\<ChoicePoint>(OtherTime)
-----------------------------------------
- Parent: Closing
- Type: ChoicePoint
- Diagram Id: OtherTime

### Behaviors
    [reschedules < maxReschedules] / { appointmentConfirmed = false; appointmentTentative = false; reschedules += 1; } TransitionTo(BackToBooking)

    else / { appointmentConfirmed = false; appointmentTentative = false; } TransitionTo(ConfirmingCallback)


Vertex: PoliteClose
-----------------------------------------
- Parent: AgentSpeaking
- Type: State
- Diagram Id: PoliteClose

### Behaviors


Vertex: StillConnecting
-----------------------------------------
- Parent: Transferring
- Type: State
- Diagram Id: StillConnecting

### Behaviors
    enter / { waitMs = 0; }

    (PERSON_SPEAKS, QUESTION)

    SPEECH_DONE TransitionTo(OnHold)


Vertex: StillHere
-----------------------------------------
- Parent: AgentSpeaking
- Type: State
- Diagram Id: StillHere

### Behaviors
    SPEECH_DONE TransitionTo(ListeningAgain)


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
- Initial State: Transferring.\<InitialState>

### Behaviors
    enter / { callBack = true; humanCallback = true; cancelTransfer = false; lastAsked = 2; offerPending = true; }

    exit / { cancelTransfer = true; }

    HUMAN_ASKED

    TRANSFER_CONNECTED / { transferred = true; callBack = false; humanCallback = false; callbackConfirmed = false; cancelTransfer = false; } TransitionTo(Transferred)

    (TRANSFER_FAILED, SILENCE_TICK, OTHER_TIME) / { humanCallback = true; } TransitionTo(ConfirmingCallback)

    CALLEE_NO TransitionTo(Closing.<ChoicePoint>(OfferDeclined))

    NOT_INTERESTED / { appointmentTentative = appointmentTentative || appointmentConfirmed; appointmentConfirmed = false; callbackOpen = false; } TransitionTo(Closing.<ChoicePoint>(OfferDeclined))

    BYE / { humanCallback = true; } TransitionTo(PoliteClose)


Vertex: WaitingForAnswer
-----------------------------------------
- Parent: Closing
- Type: State
- Diagram Id: WaitingForAnswer

### Behaviors
    SPEECH_DONE / { waitMs = 4500; relayWaits = 0; }

    SILENCE_TICK [(!relayMode || relayWaits >= maxRelayWaits) && stillThereAsks < maxStillThere] / { stillThereAsks += 1; waitMs = 0; }

    SILENCE_TICK [relayMode && relayWaits < maxRelayWaits] / { relayWaits += 1; }

    QUESTION [questions < maxQuestions] / { questions += 1; waitMs = 0; }

    BYE TransitionTo(PoliteClose)

    HOLD_ASKED / { holdTicks = 0; } TransitionTo(CallerHolding)

    NOT_INTERESTED / { offerPending = false; notInterested = true; callBack = false; humanCallback = false; appointmentTentative = false; } TransitionTo(PoliteClose)


Vertex: WaitingForBye
-----------------------------------------
- Parent: Goodbye
- Type: State
- Diagram Id: WaitingForBye

### Behaviors
    enter / { waitMs = 2000; relayWaits = 0; }

    SILENCE_TICK [relayMode] / { relayWaits += 1; }

    PERSON_SPEAKS TransitionTo(HangingUp)

    SILENCE_TICK [!relayMode || relayWaits > maxRelayWaits] TransitionTo(HangingUp)


Vertex: ROOT.\<ChoicePoint>(WhyClosing)
-----------------------------------------
- Parent: ROOT
- Type: ChoicePoint
- Diagram Id: WhyClosing

### Behaviors
    [stopAsked] TransitionTo(AcknowledgingStop)

    [justHangUp] TransitionTo(HangingUp)

    [appointmentBooked && humanAsked] / { appointmentTentative = true; callBack = true; } TransitionTo(Closing.<ChoicePoint>(TransferOk))

    [appointmentBooked] TransitionTo(ConfirmingAppointment)

    [callbackAsked] / { humanCallback = humanAsked; } TransitionTo(ConfirmingCallback)

    [humanAsked] TransitionTo(Closing.<ChoicePoint>(TransferOk))

    [notInterested] / { callBack = false; } TransitionTo(PoliteClose)

    else TransitionTo(PoliteClose)
