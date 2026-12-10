AFTER TRANSFORMATIONS
===========================================================

Vertex: Asking
-----------------------------------------
- Parent: Qualify
- Type: State
- Diagram Id: Asking
- Initial State: Asking.\<InitialState>

### Behaviors
    SPEECH_DONE / { waitMs = answerWaitMs; }

    GREETING [reasks < maxReasks] / { reasks += 1; waitMs = 0; line += 1; }

    UNCLEAR [reasks < maxReasks] / { reasks += 1; waitMs = 0; line += 1; }

    NUMBER [reasks < maxReasks] / { reasks += 1; waitMs = 0; line += 1; }

    REPEAT [repeats < maxRepeats] / { repeats += 1; waitMs = 0; line += 1; }

    PURPOSE [purposes < maxPurposes] / { purposes += 1; waitMs = 0; line += 1; }

    SILENCE_TICK [waitMs > 0 && silences < maxSilences] / { silences += 1; waitMs = 0; line += 1; }


Vertex: AskingBattery
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingBattery

### Behaviors
    enter / { question = 15; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { wantsBattery = true; } TransitionTo(AskingEv)

    NO TransitionTo(NothingToOffer)


Vertex: AskingBill
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingBill

### Behaviors
    enter / { question = 5; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { billBand = 3; } TransitionTo(AskingRoofType)

    NUMBER [amount >= 150] / { billAmount = amount; billBand = 3; } TransitionTo(AskingRoofType)

    NUMBER [amount >= 100] / { billAmount = amount; billBand = 2; } TransitionTo(AskingRoofType)

    NUMBER / { billAmount = amount; } TransitionTo(BillTooLow)

    NO / { billUnder150 = true; } TransitionTo(AskingBillOver100)

    (UNCLEAR, GREETING) TransitionTo(AskingBillOver100)


Vertex: AskingBillOver100
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingBillOver100

### Behaviors
    enter / { question = 6; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { billBand = 2; } TransitionTo(AskingRoofType)

    NUMBER [amount >= 150] / { billAmount = amount; billBand = 3; } TransitionTo(AskingRoofType)

    NUMBER [amount >= 100] / { billAmount = amount; billBand = 2; } TransitionTo(AskingRoofType)

    NUMBER / { billAmount = amount; } TransitionTo(BillTooLow)

    NO TransitionTo(BillTooLow)

    (UNCLEAR, GREETING) / { billBand = 1; billAbout150 = true; } TransitionTo(AskingRoofType)


Vertex: AskingBillsCurrent
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingBillsCurrent

### Behaviors
    enter / { question = 10; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { billsCurrent = true; } TransitionTo(AskingCredit)

    NO TransitionTo(BillsBehind)


Vertex: AskingCredit
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingCredit

### Behaviors
    enter / { question = 11; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { creditOk = true; } TransitionTo(Qualified)

    NO TransitionTo(CreditTooLow)


Vertex: AskingEv
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingEv

### Behaviors
    enter / { question = 16; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { hasEv = true; } TransitionTo(AskingPanelsEnough)

    NO TransitionTo(AskingPanelsEnough)


Vertex: AskingOwnership
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingOwnership

### Behaviors
    enter / { question = 12; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { ownsPanels = true; path = 2; } TransitionTo(AskingTrueUp)

    NO / { leased = true; path = 3; } TransitionTo(AskingBattery)


Vertex: AskingPanelsEnough
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingPanelsEnough

### Behaviors
    enter / { question = 17; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { panelsEnough = true; } TransitionTo(Qualified)

    NO / { panelsShort = true; } TransitionTo(Qualified)


Vertex: AskingRoofCondition
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingRoofCondition

### Behaviors
    enter / { question = 8; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { roofGood = true; } TransitionTo(AskingShade)

    NO / { roofNeedsWork = true; } TransitionTo(AskingShade)


Vertex: AskingRoofType
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingRoofType

### Behaviors
    enter / { question = 7; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { roofShingleOrTile = true; } TransitionTo(AskingRoofCondition)

    NO / { roofOther = true; } TransitionTo(AskingRoofCondition)


Vertex: AskingShade
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingShade

### Behaviors
    enter / { question = 9; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { shaded = true; } TransitionTo(AskingBillsCurrent)

    NO TransitionTo(AskingBillsCurrent)


Vertex: AskingSolar
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingSolar

### Behaviors
    enter / { question = 4; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    NO / { hasSolar = false; path = 1; } TransitionTo(AskingBill)

    YES / { hasSolar = true; } TransitionTo(AskingOwnership)


Vertex: AskingTrueUp
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingTrueUp

### Behaviors
    enter / { question = 13; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { trueUp = true; } TransitionTo(AskingTrueUpAmount)

    NO / { path = 3; } TransitionTo(AskingBattery)


Vertex: AskingTrueUpAmount
-----------------------------------------
- Parent: Asking
- Type: State
- Diagram Id: AskingTrueUpAmount

### Behaviors
    enter / { question = 14; reasks = 0; repeats = 0; silences = 0; waitMs = 0; line += 1; }

    YES / { trueUpBand = 2; } TransitionTo(Qualified)

    NUMBER [amount >= 1800] / { trueUpAmount = amount; trueUpBand = 2; } TransitionTo(Qualified)

    NUMBER / { trueUpAmount = amount; trueUpBand = 1; path = 3; } TransitionTo(AskingBattery)

    NO / { trueUpBand = 1; path = 3; } TransitionTo(AskingBattery)

    (UNCLEAR, GREETING) / { trueUpUnknown = true; } TransitionTo(Qualified)


Vertex: BillsBehind
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: BillsBehind

### Behaviors
    enter / { billsBehind = true; notSuitable = 5; callBack = false; }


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


Vertex: Asking.\<InitialState>
-----------------------------------------
- Parent: Asking
- Type: InitialState
- Diagram Id: line_123_column_8

### Behaviors
    TransitionTo(AskingSolar)


Vertex: Qualify.\<InitialState>
-----------------------------------------
- Parent: Qualify
- Type: InitialState
- Diagram Id: line_134_column_4

### Behaviors
    TransitionTo(Asking)


Vertex: ROOT.\<InitialState>
-----------------------------------------
- Parent: ROOT
- Type: InitialState
- Diagram Id: line_8_column_0

### Behaviors
    TransitionTo(Qualify)


Vertex: NoAnswer
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: NoAnswer

### Behaviors
    enter / { callBack = true; }


Vertex: NothingToOffer
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: NothingToOffer

### Behaviors
    enter / { callBack = false; }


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


Vertex: Qualified
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: Qualified

### Behaviors
    enter / { question = 0; qualified = true; }


Vertex: Qualify
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: Qualify
- Initial State: Qualify.\<InitialState>

### Behaviors
    enter / { line = 0; maxReasks = 1; maxRepeats = 2; maxSilences = 1; maxPurposes = 2; purposes = 0; question = 0; path = 0; answerWaitMs = relayMode ? 13500 : 4500; }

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


Vertex: ROOT
-----------------------------------------
- Type: StateMachine
- Diagram Id: QualifySm
- Initial State: ROOT.\<InitialState>

### Behaviors


Vertex: StopRequested
-----------------------------------------
- Parent: ROOT
- Type: State
- Diagram Id: StopRequested

### Behaviors
    enter / { stopRequested = true; callBack = false; }
