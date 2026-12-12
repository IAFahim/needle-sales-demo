
#nullable enable

namespace Machines
{
    public partial struct OpeningSm
    {
        public enum EventId
        {
            BILL_UNDER_100 = 0,
            BILLS_BEHIND = 1,
            CREDIT_UNDER_650 = 2,
            DO_NOT_CALL = 3,
            GREETING = 4,
            HANGUP = 5,
            HUMAN_ASKED = 6,
            NO = 7,
            NO_UTILITY = 8,
            NOT_INTERESTED = 9,
            NUMBER = 10,
            RENTER = 11,
            REPEAT = 12,
            SILENCE_TICK = 13,
            SPEECH_DONE = 14,
            STOP = 15,
            UNCLEAR = 16,
            YES = 17,
        }

        public const int EventIdCount = 18;

        public enum StateId
        {
            ROOT = 0,
            BILLSBEHIND = 1,
            BILLTOOLOW = 2,
            COULDNOTCONFIRM = 3,
            CREDITTOOLOW = 4,
            HUMANASKED = 5,
            HUNGUP = 6,
            NOANSWER = 7,
            NOTHOMEOWNER = 8,
            NOTINTERESTED = 9,
            NOUTILITY = 10,
            OPENING = 11,
            ASKING = 12,
            ASKINGHOMEOWNER = 13,
            ASKINGUTILITY = 14,
            CONFIRMINGNAME = 15,
            INTRODUCING = 16,
            OPENINGDONE = 17,
            STOPREQUESTED = 18,
            WRONGPERSON = 19,
        }

        public const int StateIdCount = 20;

        public const int ROOT_SubtreeEndId = 19;
        public const int BILLSBEHIND_SubtreeEndId = 1;
        public const int BILLTOOLOW_SubtreeEndId = 2;
        public const int COULDNOTCONFIRM_SubtreeEndId = 3;
        public const int CREDITTOOLOW_SubtreeEndId = 4;
        public const int HUMANASKED_SubtreeEndId = 5;
        public const int HUNGUP_SubtreeEndId = 6;
        public const int NOANSWER_SubtreeEndId = 7;
        public const int NOTHOMEOWNER_SubtreeEndId = 8;
        public const int NOTINTERESTED_SubtreeEndId = 9;
        public const int NOUTILITY_SubtreeEndId = 10;
        public const int OPENING_SubtreeEndId = 16;
        public const int ASKING_SubtreeEndId = 15;
        public const int ASKINGHOMEOWNER_SubtreeEndId = 13;
        public const int ASKINGUTILITY_SubtreeEndId = 14;
        public const int CONFIRMINGNAME_SubtreeEndId = 15;
        public const int INTRODUCING_SubtreeEndId = 16;
        public const int OPENINGDONE_SubtreeEndId = 17;
        public const int STOPREQUESTED_SubtreeEndId = 18;
        public const int WRONGPERSON_SubtreeEndId = 19;

        public StateId stateId;

        public struct Vars
        {
            public bool relayMode;
            public int waitMs;
            public int answerWaitMs;
            public int question;
            public int line;
            public int reasks;
            public int maxReasks;
            public int repeats;
            public int maxRepeats;
            public int silences;
            public int maxSilences;
            public bool heardGreeting;
            public bool nameConfirmed;
            public bool homeowner;
            public bool withUtility;
            public bool openingComplete;
            public bool stopRequested;
            public bool dncAsked;
            public bool notInterested;
            public bool humanAsked;
            public bool callBack;
            public int notSuitable;
            public int unconfirmed;
        }

        public Vars vars;

        public void Start()
        {
            ROOT_enter();
            {



                {


                    OPENING_enter();

                    {


                        ASKING_enter();

                        {


                            CONFIRMINGNAME_enter();

                            return;
                        }
                    }
                }
            }
        }

        public void DispatchEvent(EventId eventId)
        {
            switch (this.stateId)
            {
                case StateId.ROOT:
                    break;

                case StateId.BILLSBEHIND:
                    break;

                case StateId.BILLTOOLOW:
                    break;

                case StateId.COULDNOTCONFIRM:
                    break;

                case StateId.CREDITTOOLOW:
                    break;

                case StateId.HUMANASKED:
                    break;

                case StateId.HUNGUP:
                    break;

                case StateId.NOANSWER:
                    break;

                case StateId.NOTHOMEOWNER:
                    break;

                case StateId.NOTINTERESTED:
                    break;

                case StateId.NOUTILITY:
                    break;

                case StateId.OPENING:
                    switch (eventId)
                    {
                        case EventId.UNCLEAR: OPENING_unclear(); break;
                        case EventId.GREETING: OPENING_greeting(); break;
                        case EventId.NUMBER: OPENING_number(); break;
                        case EventId.REPEAT: OPENING_repeat(); break;
                        case EventId.SILENCE_TICK: OPENING_silence_tick(); break;
                        case EventId.STOP: OPENING_stop(); break;
                        case EventId.DO_NOT_CALL: OPENING_do_not_call(); break;
                        case EventId.NOT_INTERESTED: OPENING_not_interested(); break;
                        case EventId.HUMAN_ASKED: OPENING_human_asked(); break;
                        case EventId.HANGUP: OPENING_hangup(); break;
                        case EventId.RENTER: OPENING_renter(); break;
                        case EventId.NO_UTILITY: OPENING_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: OPENING_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: OPENING_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: OPENING_bills_behind(); break;
                    }
                    break;

                case StateId.ASKING:
                    switch (eventId)
                    {
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: OPENING_stop(); break;
                        case EventId.DO_NOT_CALL: OPENING_do_not_call(); break;
                        case EventId.NOT_INTERESTED: OPENING_not_interested(); break;
                        case EventId.HUMAN_ASKED: OPENING_human_asked(); break;
                        case EventId.HANGUP: OPENING_hangup(); break;
                        case EventId.RENTER: OPENING_renter(); break;
                        case EventId.NO_UTILITY: OPENING_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: OPENING_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: OPENING_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: OPENING_bills_behind(); break;
                    }
                    break;

                case StateId.ASKINGHOMEOWNER:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGHOMEOWNER_yes(); break;
                        case EventId.NO: ASKINGHOMEOWNER_no(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: OPENING_stop(); break;
                        case EventId.DO_NOT_CALL: OPENING_do_not_call(); break;
                        case EventId.NOT_INTERESTED: OPENING_not_interested(); break;
                        case EventId.HUMAN_ASKED: OPENING_human_asked(); break;
                        case EventId.HANGUP: OPENING_hangup(); break;
                        case EventId.RENTER: OPENING_renter(); break;
                        case EventId.NO_UTILITY: OPENING_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: OPENING_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: OPENING_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: OPENING_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.ASKINGUTILITY:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGUTILITY_yes(); break;
                        case EventId.NO: ASKINGUTILITY_no(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: OPENING_stop(); break;
                        case EventId.DO_NOT_CALL: OPENING_do_not_call(); break;
                        case EventId.NOT_INTERESTED: OPENING_not_interested(); break;
                        case EventId.HUMAN_ASKED: OPENING_human_asked(); break;
                        case EventId.HANGUP: OPENING_hangup(); break;
                        case EventId.RENTER: OPENING_renter(); break;
                        case EventId.NO_UTILITY: OPENING_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: OPENING_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: OPENING_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: OPENING_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.CONFIRMINGNAME:
                    switch (eventId)
                    {
                        case EventId.YES: CONFIRMINGNAME_yes(); break;
                        case EventId.NO: CONFIRMINGNAME_no(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: OPENING_stop(); break;
                        case EventId.DO_NOT_CALL: OPENING_do_not_call(); break;
                        case EventId.NOT_INTERESTED: OPENING_not_interested(); break;
                        case EventId.HUMAN_ASKED: OPENING_human_asked(); break;
                        case EventId.HANGUP: OPENING_hangup(); break;
                        case EventId.RENTER: OPENING_renter(); break;
                        case EventId.NO_UTILITY: OPENING_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: OPENING_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: OPENING_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: OPENING_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.INTRODUCING:
                    switch (eventId)
                    {
                        case EventId.REPEAT: INTRODUCING_repeat(); break;
                        case EventId.YES: INTRODUCING_yes(); break;
                        case EventId.NO: INTRODUCING_no(); break;
                        case EventId.UNCLEAR: INTRODUCING_unclear(); break;
                        case EventId.GREETING: INTRODUCING_greeting(); break;
                        case EventId.NUMBER: INTRODUCING_number(); break;
                        case EventId.SILENCE_TICK: INTRODUCING_silence_tick(); break;
                        case EventId.SPEECH_DONE: INTRODUCING_speech_done(); break;
                        case EventId.STOP: OPENING_stop(); break;
                        case EventId.DO_NOT_CALL: OPENING_do_not_call(); break;
                        case EventId.NOT_INTERESTED: OPENING_not_interested(); break;
                        case EventId.HUMAN_ASKED: OPENING_human_asked(); break;
                        case EventId.HANGUP: OPENING_hangup(); break;
                        case EventId.RENTER: OPENING_renter(); break;
                        case EventId.NO_UTILITY: OPENING_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: OPENING_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: OPENING_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: OPENING_bills_behind(); break;
                    }
                    break;

                case StateId.OPENINGDONE:
                    break;

                case StateId.STOPREQUESTED:
                    break;

                case StateId.WRONGPERSON:
                    break;
            }

        }

        private void ExitUpToStateHandler(StateId desiredState)
        {
            while (this.stateId != desiredState)
            {
                switch (this.stateId)
                {
                    case StateId.BILLSBEHIND: BILLSBEHIND_exit(); break;

                    case StateId.BILLTOOLOW: BILLTOOLOW_exit(); break;

                    case StateId.COULDNOTCONFIRM: COULDNOTCONFIRM_exit(); break;

                    case StateId.CREDITTOOLOW: CREDITTOOLOW_exit(); break;

                    case StateId.HUMANASKED: HUMANASKED_exit(); break;

                    case StateId.HUNGUP: HUNGUP_exit(); break;

                    case StateId.NOANSWER: NOANSWER_exit(); break;

                    case StateId.NOTHOMEOWNER: NOTHOMEOWNER_exit(); break;

                    case StateId.NOTINTERESTED: NOTINTERESTED_exit(); break;

                    case StateId.NOUTILITY: NOUTILITY_exit(); break;

                    case StateId.OPENING: OPENING_exit(); break;

                    case StateId.ASKING: ASKING_exit(); break;

                    case StateId.ASKINGHOMEOWNER: ASKINGHOMEOWNER_exit(); break;

                    case StateId.ASKINGUTILITY: ASKINGUTILITY_exit(); break;

                    case StateId.CONFIRMINGNAME: CONFIRMINGNAME_exit(); break;

                    case StateId.INTRODUCING: INTRODUCING_exit(); break;

                    case StateId.OPENINGDONE: OPENINGDONE_exit(); break;

                    case StateId.STOPREQUESTED: STOPREQUESTED_exit(); break;

                    case StateId.WRONGPERSON: WRONGPERSON_exit(); break;

                    default: return;
                }
            }
        }



        private void ROOT_enter()
        {
            this.stateId = StateId.ROOT;
        }



        private void BILLSBEHIND_enter()
        {
            this.stateId = StateId.BILLSBEHIND;

            {
                this.vars.notSuitable = 5; this.vars.callBack = false;
            }
        }

        private void BILLSBEHIND_exit()
        {
            this.stateId = StateId.ROOT;
        }



        private void BILLTOOLOW_enter()
        {
            this.stateId = StateId.BILLTOOLOW;

            {
                this.vars.notSuitable = 4; this.vars.callBack = false;
            }
        }

        private void BILLTOOLOW_exit()
        {
            this.stateId = StateId.ROOT;
        }



        private void COULDNOTCONFIRM_enter()
        {
            this.stateId = StateId.COULDNOTCONFIRM;

            {
                this.vars.unconfirmed = this.vars.question; this.vars.callBack = true;
            }
        }

        private void COULDNOTCONFIRM_exit()
        {
            this.stateId = StateId.ROOT;
        }



        private void CREDITTOOLOW_enter()
        {
            this.stateId = StateId.CREDITTOOLOW;

            {
                this.vars.notSuitable = 3; this.vars.callBack = false;
            }
        }

        private void CREDITTOOLOW_exit()
        {
            this.stateId = StateId.ROOT;
        }



        private void HUMANASKED_enter()
        {
            this.stateId = StateId.HUMANASKED;

            {
                this.vars.humanAsked = true;
            }
        }

        private void HUMANASKED_exit()
        {
            this.stateId = StateId.ROOT;
        }



        private void HUNGUP_enter()
        {
            this.stateId = StateId.HUNGUP;

            {
                this.vars.callBack = true;
            }
        }

        private void HUNGUP_exit()
        {
            this.stateId = StateId.ROOT;
        }



        private void NOANSWER_enter()
        {
            this.stateId = StateId.NOANSWER;

            {
                this.vars.callBack = true;
            }
        }

        private void NOANSWER_exit()
        {
            this.stateId = StateId.ROOT;
        }



        private void NOTHOMEOWNER_enter()
        {
            this.stateId = StateId.NOTHOMEOWNER;

            {
                this.vars.notSuitable = 1; this.vars.callBack = false;
            }
        }

        private void NOTHOMEOWNER_exit()
        {
            this.stateId = StateId.ROOT;
        }



        private void NOTINTERESTED_enter()
        {
            this.stateId = StateId.NOTINTERESTED;

            {
                this.vars.notInterested = true; this.vars.callBack = false;
            }
        }

        private void NOTINTERESTED_exit()
        {
            this.stateId = StateId.ROOT;
        }



        private void NOUTILITY_enter()
        {
            this.stateId = StateId.NOUTILITY;

            {
                this.vars.notSuitable = 2; this.vars.callBack = false;
            }
        }

        private void NOUTILITY_exit()
        {
            this.stateId = StateId.ROOT;
        }



        private void OPENING_enter()
        {
            this.stateId = StateId.OPENING;

            {
                this.vars.line = 0; this.vars.maxReasks = 1; this.vars.maxRepeats = 2; this.vars.maxSilences = 1; this.vars.question = 0; this.vars.answerWaitMs = this.vars.relayMode ? 13500 : 4500;
            }
        }

        private void OPENING_exit()
        {
            this.stateId = StateId.ROOT;
        }

        private void OPENING_bill_under_100()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                BILLTOOLOW_enter();

                return;
            }

        }

        private void OPENING_bills_behind()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                BILLSBEHIND_enter();

                return;
            }

        }

        private void OPENING_credit_under_650()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                CREDITTOOLOW_enter();

                return;
            }

        }

        private void OPENING_do_not_call()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);

                this.vars.dncAsked = true;

                STOPREQUESTED_enter();

                return;
            }

        }

        private void OPENING_greeting()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                COULDNOTCONFIRM_enter();

                return;
            }

        }

        private void OPENING_hangup()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                HUNGUP_enter();

                return;
            }

        }

        private void OPENING_human_asked()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                HUMANASKED_enter();

                return;
            }

        }

        private void OPENING_no_utility()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                NOUTILITY_enter();

                return;
            }

        }

        private void OPENING_not_interested()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                NOTINTERESTED_enter();

                return;
            }

        }

        private void OPENING_number()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                COULDNOTCONFIRM_enter();

                return;
            }

        }

        private void OPENING_renter()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                NOTHOMEOWNER_enter();

                return;
            }

        }

        private void OPENING_repeat()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                COULDNOTCONFIRM_enter();

                return;
            }

        }

        private void OPENING_silence_tick()
        {
            if (this.vars.waitMs > 0)
            {
                ExitUpToStateHandler(StateId.ROOT);


                NOANSWER_enter();

                return;
            }

        }

        private void OPENING_stop()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                STOPREQUESTED_enter();

                return;
            }

        }

        private void OPENING_unclear()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                COULDNOTCONFIRM_enter();

                return;
            }

        }



        private void ASKING_enter()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKING_exit()
        {
            this.stateId = StateId.OPENING;
        }

        private void ASKING_greeting()
        {
            bool consume_event = false;

            if (this.vars.reasks < this.vars.maxReasks)
            {
                consume_event = true;
                this.vars.reasks += 1; this.vars.heardGreeting = true; this.vars.waitMs = 0; this.vars.line += 1;
            }

            if (!consume_event)
            {
                OPENING_greeting();
            }
        }

        private void ASKING_number()
        {
            bool consume_event = false;

            if (this.vars.reasks < this.vars.maxReasks)
            {
                consume_event = true;
                this.vars.reasks += 1; this.vars.waitMs = 0; this.vars.line += 1;
            }

            if (!consume_event)
            {
                OPENING_number();
            }
        }

        private void ASKING_repeat()
        {
            bool consume_event = false;

            if (this.vars.repeats < this.vars.maxRepeats)
            {
                consume_event = true;
                this.vars.repeats += 1; this.vars.waitMs = 0; this.vars.line += 1;
            }

            if (!consume_event)
            {
                OPENING_repeat();
            }
        }

        private void ASKING_silence_tick()
        {
            bool consume_event = false;

            if (this.vars.waitMs > 0 && this.vars.silences < this.vars.maxSilences)
            {
                consume_event = true;
                this.vars.silences += 1; this.vars.waitMs = 0; this.vars.line += 1;
            }

            if (!consume_event)
            {
                OPENING_silence_tick();
            }
        }

        private void ASKING_speech_done()
        {
            {
                this.vars.waitMs = this.vars.answerWaitMs;
            }

        }

        private void ASKING_unclear()
        {
            bool consume_event = false;

            if (this.vars.reasks < this.vars.maxReasks)
            {
                consume_event = true;
                this.vars.reasks += 1; this.vars.waitMs = 0; this.vars.line += 1;
            }

            if (!consume_event)
            {
                OPENING_unclear();
            }
        }



        private void ASKINGHOMEOWNER_enter()
        {
            this.stateId = StateId.ASKINGHOMEOWNER;

            {
                this.vars.question = 2; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGHOMEOWNER_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGHOMEOWNER_no()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                NOTHOMEOWNER_enter();

                return;
            }

        }

        private void ASKINGHOMEOWNER_yes()
        {
            {
                ASKINGHOMEOWNER_exit();

                this.vars.homeowner = true;

                ASKINGUTILITY_enter();

                return;
            }

        }



        private void ASKINGUTILITY_enter()
        {
            this.stateId = StateId.ASKINGUTILITY;

            {
                this.vars.question = 3; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGUTILITY_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGUTILITY_no()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                NOUTILITY_enter();

                return;
            }

        }

        private void ASKINGUTILITY_yes()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);

                this.vars.withUtility = true;

                OPENINGDONE_enter();

                return;
            }

        }



        private void CONFIRMINGNAME_enter()
        {
            this.stateId = StateId.CONFIRMINGNAME;

            {
                this.vars.question = 1; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void CONFIRMINGNAME_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void CONFIRMINGNAME_no()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                WRONGPERSON_enter();

                return;
            }

        }

        private void CONFIRMINGNAME_yes()
        {
            {
                ExitUpToStateHandler(StateId.OPENING);

                this.vars.nameConfirmed = true;

                INTRODUCING_enter();

                return;
            }

        }



        private void INTRODUCING_enter()
        {
            this.stateId = StateId.INTRODUCING;

            {
                this.vars.question = 0; this.vars.repeats = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void INTRODUCING_exit()
        {
            this.stateId = StateId.OPENING;
        }

        private void INTRODUCING_greeting()
        {
            bool consume_event = false;

            {
                consume_event = true;
            }

            if (!consume_event)
            {
                OPENING_greeting();
            }
        }

        private void INTRODUCING_no()
        {
            {
            }

        }

        private void INTRODUCING_number()
        {
            bool consume_event = false;

            {
                consume_event = true;
            }

            if (!consume_event)
            {
                OPENING_number();
            }
        }

        private void INTRODUCING_repeat()
        {
            bool consume_event = false;

            if (this.vars.repeats < this.vars.maxRepeats)
            {
                consume_event = true;
                this.vars.repeats += 1; this.vars.waitMs = 0; this.vars.line += 1;
            }

            if (!consume_event)
            {
                OPENING_repeat();
            }
        }

        private void INTRODUCING_silence_tick()
        {
            bool consume_event = false;

            {
                consume_event = true;
            }

            if (!consume_event)
            {
                OPENING_silence_tick();
            }
        }

        private void INTRODUCING_speech_done()
        {
            {
                INTRODUCING_exit();


                ASKING_enter();
                ASKINGHOMEOWNER_enter();

                return;
            }

        }

        private void INTRODUCING_unclear()
        {
            bool consume_event = false;

            {
                consume_event = true;
            }

            if (!consume_event)
            {
                OPENING_unclear();
            }
        }

        private void INTRODUCING_yes()
        {
            {
            }

        }



        private void OPENINGDONE_enter()
        {
            this.stateId = StateId.OPENINGDONE;

            {
                this.vars.question = 0; this.vars.openingComplete = true;
            }
        }

        private void OPENINGDONE_exit()
        {
            this.stateId = StateId.ROOT;
        }



        private void STOPREQUESTED_enter()
        {
            this.stateId = StateId.STOPREQUESTED;

            {
                this.vars.stopRequested = true; this.vars.callBack = false;
            }
        }

        private void STOPREQUESTED_exit()
        {
            this.stateId = StateId.ROOT;
        }



        private void WRONGPERSON_enter()
        {
            this.stateId = StateId.WRONGPERSON;

            {
                this.vars.callBack = true;
            }
        }

        private void WRONGPERSON_exit()
        {
            this.stateId = StateId.ROOT;
        }

        public static string StateIdToString(StateId id)
        {
            switch (id)
            {
                case StateId.ROOT: return "ROOT";
                case StateId.BILLSBEHIND: return "BILLSBEHIND";
                case StateId.BILLTOOLOW: return "BILLTOOLOW";
                case StateId.COULDNOTCONFIRM: return "COULDNOTCONFIRM";
                case StateId.CREDITTOOLOW: return "CREDITTOOLOW";
                case StateId.HUMANASKED: return "HUMANASKED";
                case StateId.HUNGUP: return "HUNGUP";
                case StateId.NOANSWER: return "NOANSWER";
                case StateId.NOTHOMEOWNER: return "NOTHOMEOWNER";
                case StateId.NOTINTERESTED: return "NOTINTERESTED";
                case StateId.NOUTILITY: return "NOUTILITY";
                case StateId.OPENING: return "OPENING";
                case StateId.ASKING: return "ASKING";
                case StateId.ASKINGHOMEOWNER: return "ASKINGHOMEOWNER";
                case StateId.ASKINGUTILITY: return "ASKINGUTILITY";
                case StateId.CONFIRMINGNAME: return "CONFIRMINGNAME";
                case StateId.INTRODUCING: return "INTRODUCING";
                case StateId.OPENINGDONE: return "OPENINGDONE";
                case StateId.STOPREQUESTED: return "STOPREQUESTED";
                case StateId.WRONGPERSON: return "WRONGPERSON";
                default: return "?";
            }
        }

        public static string EventIdToString(EventId id)
        {
            switch (id)
            {
                case EventId.BILL_UNDER_100: return "BILL_UNDER_100";
                case EventId.BILLS_BEHIND: return "BILLS_BEHIND";
                case EventId.CREDIT_UNDER_650: return "CREDIT_UNDER_650";
                case EventId.DO_NOT_CALL: return "DO_NOT_CALL";
                case EventId.GREETING: return "GREETING";
                case EventId.HANGUP: return "HANGUP";
                case EventId.HUMAN_ASKED: return "HUMAN_ASKED";
                case EventId.NO: return "NO";
                case EventId.NO_UTILITY: return "NO_UTILITY";
                case EventId.NOT_INTERESTED: return "NOT_INTERESTED";
                case EventId.NUMBER: return "NUMBER";
                case EventId.RENTER: return "RENTER";
                case EventId.REPEAT: return "REPEAT";
                case EventId.SILENCE_TICK: return "SILENCE_TICK";
                case EventId.SPEECH_DONE: return "SPEECH_DONE";
                case EventId.STOP: return "STOP";
                case EventId.UNCLEAR: return "UNCLEAR";
                case EventId.YES: return "YES";
                default: return "?";
            }
        }

        public static StateId GetParentId(StateId id)
        {
            switch (id)
            {
                case StateId.ROOT: return StateId.ROOT;
                case StateId.BILLSBEHIND: return StateId.ROOT;
                case StateId.BILLTOOLOW: return StateId.ROOT;
                case StateId.COULDNOTCONFIRM: return StateId.ROOT;
                case StateId.CREDITTOOLOW: return StateId.ROOT;
                case StateId.HUMANASKED: return StateId.ROOT;
                case StateId.HUNGUP: return StateId.ROOT;
                case StateId.NOANSWER: return StateId.ROOT;
                case StateId.NOTHOMEOWNER: return StateId.ROOT;
                case StateId.NOTINTERESTED: return StateId.ROOT;
                case StateId.NOUTILITY: return StateId.ROOT;
                case StateId.OPENING: return StateId.ROOT;
                case StateId.ASKING: return StateId.OPENING;
                case StateId.ASKINGHOMEOWNER: return StateId.ASKING;
                case StateId.ASKINGUTILITY: return StateId.ASKING;
                case StateId.CONFIRMINGNAME: return StateId.ASKING;
                case StateId.INTRODUCING: return StateId.OPENING;
                case StateId.OPENINGDONE: return StateId.ROOT;
                case StateId.STOPREQUESTED: return StateId.ROOT;
                case StateId.WRONGPERSON: return StateId.ROOT;
                default: return StateId.ROOT;
            }
        }
    }
}
