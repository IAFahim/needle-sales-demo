#nullable enable

namespace Machines
{
    public partial struct QualifySm
    {
        public enum EventId
        {
            BILL_UNDER_100 = 0,
            BILLS_BEHIND = 1,
            CALL_BACK_LATER = 2,
            CREDIT_UNDER_650 = 3,
            DO_NOT_CALL = 4,
            GREETING = 5,
            HANGUP = 6,
            HUMAN_ASKED = 7,
            NO = 8,
            NO_UTILITY = 9,
            NOT_INTERESTED = 10,
            NUMBER = 11,
            PURPOSE = 12,
            RENTER = 13,
            REPEAT = 14,
            SILENCE_TICK = 15,
            SPEECH_DONE = 16,
            STOP = 17,
            UNCLEAR = 18,
            YES = 19,
        }

        public const int EventIdCount = 20;

        public enum StateId
        {
            ROOT = 0,
            BILLSBEHIND = 1,
            BILLTOOLOW = 2,
            CALLBACKLATER = 3,
            COULDNOTCONFIRM = 4,
            CREDITTOOLOW = 5,
            HUMANASKED = 6,
            HUNGUP = 7,
            NOANSWER = 8,
            NOTHINGTOOFFER = 9,
            NOTHOMEOWNER = 10,
            NOTINTERESTED = 11,
            NOUTILITY = 12,
            QUALIFIED = 13,
            QUALIFY = 14,
            ASKING = 15,
            ASKINGBATTERY = 16,
            ASKINGBILL = 17,
            ASKINGBILLOVER100 = 18,
            ASKINGBILLSCURRENT = 19,
            ASKINGCREDIT = 20,
            ASKINGEV = 21,
            ASKINGOWNERSHIP = 22,
            ASKINGPANELSENOUGH = 23,
            ASKINGROOFCONDITION = 24,
            ASKINGROOFTYPE = 25,
            ASKINGSHADE = 26,
            ASKINGSOLAR = 27,
            ASKINGTRUEUP = 28,
            ASKINGTRUEUPAMOUNT = 29,
            STOPREQUESTED = 30,
        }

        public const int StateIdCount = 31;

        public const int ROOT_SubtreeEndId = 30;
        public const int BILLSBEHIND_SubtreeEndId = 1;
        public const int BILLTOOLOW_SubtreeEndId = 2;
        public const int CALLBACKLATER_SubtreeEndId = 3;
        public const int COULDNOTCONFIRM_SubtreeEndId = 4;
        public const int CREDITTOOLOW_SubtreeEndId = 5;
        public const int HUMANASKED_SubtreeEndId = 6;
        public const int HUNGUP_SubtreeEndId = 7;
        public const int NOANSWER_SubtreeEndId = 8;
        public const int NOTHINGTOOFFER_SubtreeEndId = 9;
        public const int NOTHOMEOWNER_SubtreeEndId = 10;
        public const int NOTINTERESTED_SubtreeEndId = 11;
        public const int NOUTILITY_SubtreeEndId = 12;
        public const int QUALIFIED_SubtreeEndId = 13;
        public const int QUALIFY_SubtreeEndId = 29;
        public const int ASKING_SubtreeEndId = 29;
        public const int ASKINGBATTERY_SubtreeEndId = 16;
        public const int ASKINGBILL_SubtreeEndId = 17;
        public const int ASKINGBILLOVER100_SubtreeEndId = 18;
        public const int ASKINGBILLSCURRENT_SubtreeEndId = 19;
        public const int ASKINGCREDIT_SubtreeEndId = 20;
        public const int ASKINGEV_SubtreeEndId = 21;
        public const int ASKINGOWNERSHIP_SubtreeEndId = 22;
        public const int ASKINGPANELSENOUGH_SubtreeEndId = 23;
        public const int ASKINGROOFCONDITION_SubtreeEndId = 24;
        public const int ASKINGROOFTYPE_SubtreeEndId = 25;
        public const int ASKINGSHADE_SubtreeEndId = 26;
        public const int ASKINGSOLAR_SubtreeEndId = 27;
        public const int ASKINGTRUEUP_SubtreeEndId = 28;
        public const int ASKINGTRUEUPAMOUNT_SubtreeEndId = 29;
        public const int STOPREQUESTED_SubtreeEndId = 30;

        public StateId stateId;

        public struct Vars
        {
            public bool relayMode;
            public int waitMs;
            public int answerWaitMs;
            public int question;
            public int line;
            public int amount;
            public int reasks;
            public int maxReasks;
            public int repeats;
            public int maxRepeats;
            public int silences;
            public int maxSilences;
            public int purposes;
            public int maxPurposes;
            public int path;
            public bool hasSolar;
            public int billBand;
            public int billAmount;
            public bool billUnder150;
            public bool billAbout150;
            public bool roofShingleOrTile;
            public bool roofOther;
            public bool roofGood;
            public bool roofNeedsWork;
            public bool shaded;
            public bool billsCurrent;
            public bool billsBehind;
            public bool creditOk;
            public bool ownsPanels;
            public bool leased;
            public bool trueUp;
            public int trueUpBand;
            public int trueUpAmount;
            public bool trueUpUnknown;
            public bool wantsBattery;
            public bool hasEv;
            public bool panelsEnough;
            public bool panelsShort;
            public bool qualified;
            public bool stopRequested;
            public bool dncAsked;
            public bool notInterested;
            public bool humanAsked;
            public bool callBack;
            public bool callBackAsked;
            public int notSuitable;
            public int unconfirmed;
        }

        public Vars vars;

        public void Start()
        {
            ROOT_enter();
            {



                {


                    QUALIFY_enter();

                    {


                        ASKING_enter();

                        {


                            ASKINGSOLAR_enter();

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

                case StateId.CALLBACKLATER:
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

                case StateId.NOTHINGTOOFFER:
                    break;

                case StateId.NOTHOMEOWNER:
                    break;

                case StateId.NOTINTERESTED:
                    break;

                case StateId.NOUTILITY:
                    break;

                case StateId.QUALIFIED:
                    break;

                case StateId.QUALIFY:
                    switch (eventId)
                    {
                        case EventId.UNCLEAR: QUALIFY_unclear(); break;
                        case EventId.GREETING: QUALIFY_greeting(); break;
                        case EventId.NUMBER: QUALIFY_number(); break;
                        case EventId.REPEAT: QUALIFY_repeat(); break;
                        case EventId.PURPOSE: QUALIFY_purpose(); break;
                        case EventId.SILENCE_TICK: QUALIFY_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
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
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                    }
                    break;

                case StateId.ASKINGBATTERY:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGBATTERY_yes(); break;
                        case EventId.NO: ASKINGBATTERY_no(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.ASKINGBILL:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGBILL_yes(); break;
                        case EventId.NUMBER: ASKINGBILL_number(); break;
                        case EventId.NO: ASKINGBILL_no(); break;
                        case EventId.UNCLEAR: ASKINGBILL_unclear(); break;
                        case EventId.GREETING: ASKINGBILL_greeting(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.ASKINGBILLOVER100:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGBILLOVER100_yes(); break;
                        case EventId.NUMBER: ASKINGBILLOVER100_number(); break;
                        case EventId.NO: ASKINGBILLOVER100_no(); break;
                        case EventId.UNCLEAR: ASKINGBILLOVER100_unclear(); break;
                        case EventId.GREETING: ASKINGBILLOVER100_greeting(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.ASKINGBILLSCURRENT:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGBILLSCURRENT_yes(); break;
                        case EventId.NO: ASKINGBILLSCURRENT_no(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.ASKINGCREDIT:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGCREDIT_yes(); break;
                        case EventId.NO: ASKINGCREDIT_no(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.ASKINGEV:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGEV_yes(); break;
                        case EventId.NO: ASKINGEV_no(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.ASKINGOWNERSHIP:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGOWNERSHIP_yes(); break;
                        case EventId.NO: ASKINGOWNERSHIP_no(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.ASKINGPANELSENOUGH:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGPANELSENOUGH_yes(); break;
                        case EventId.NO: ASKINGPANELSENOUGH_no(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.ASKINGROOFCONDITION:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGROOFCONDITION_yes(); break;
                        case EventId.NO: ASKINGROOFCONDITION_no(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.ASKINGROOFTYPE:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGROOFTYPE_yes(); break;
                        case EventId.NO: ASKINGROOFTYPE_no(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.ASKINGSHADE:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGSHADE_yes(); break;
                        case EventId.NO: ASKINGSHADE_no(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.ASKINGSOLAR:
                    switch (eventId)
                    {
                        case EventId.NO: ASKINGSOLAR_no(); break;
                        case EventId.YES: ASKINGSOLAR_yes(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.ASKINGTRUEUP:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGTRUEUP_yes(); break;
                        case EventId.NO: ASKINGTRUEUP_no(); break;
                        case EventId.UNCLEAR: ASKING_unclear(); break;
                        case EventId.GREETING: ASKING_greeting(); break;
                        case EventId.NUMBER: ASKING_number(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.ASKINGTRUEUPAMOUNT:
                    switch (eventId)
                    {
                        case EventId.YES: ASKINGTRUEUPAMOUNT_yes(); break;
                        case EventId.NUMBER: ASKINGTRUEUPAMOUNT_number(); break;
                        case EventId.NO: ASKINGTRUEUPAMOUNT_no(); break;
                        case EventId.UNCLEAR: ASKINGTRUEUPAMOUNT_unclear(); break;
                        case EventId.GREETING: ASKINGTRUEUPAMOUNT_greeting(); break;
                        case EventId.REPEAT: ASKING_repeat(); break;
                        case EventId.PURPOSE: ASKING_purpose(); break;
                        case EventId.SILENCE_TICK: ASKING_silence_tick(); break;
                        case EventId.STOP: QUALIFY_stop(); break;
                        case EventId.DO_NOT_CALL: QUALIFY_do_not_call(); break;
                        case EventId.NOT_INTERESTED: QUALIFY_not_interested(); break;
                        case EventId.HUMAN_ASKED: QUALIFY_human_asked(); break;
                        case EventId.CALL_BACK_LATER: QUALIFY_call_back_later(); break;
                        case EventId.HANGUP: QUALIFY_hangup(); break;
                        case EventId.RENTER: QUALIFY_renter(); break;
                        case EventId.NO_UTILITY: QUALIFY_no_utility(); break;
                        case EventId.CREDIT_UNDER_650: QUALIFY_credit_under_650(); break;
                        case EventId.BILL_UNDER_100: QUALIFY_bill_under_100(); break;
                        case EventId.BILLS_BEHIND: QUALIFY_bills_behind(); break;
                        case EventId.SPEECH_DONE: ASKING_speech_done(); break;
                    }
                    break;

                case StateId.STOPREQUESTED:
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

                    case StateId.CALLBACKLATER: CALLBACKLATER_exit(); break;

                    case StateId.COULDNOTCONFIRM: COULDNOTCONFIRM_exit(); break;

                    case StateId.CREDITTOOLOW: CREDITTOOLOW_exit(); break;

                    case StateId.HUMANASKED: HUMANASKED_exit(); break;

                    case StateId.HUNGUP: HUNGUP_exit(); break;

                    case StateId.NOANSWER: NOANSWER_exit(); break;

                    case StateId.NOTHINGTOOFFER: NOTHINGTOOFFER_exit(); break;

                    case StateId.NOTHOMEOWNER: NOTHOMEOWNER_exit(); break;

                    case StateId.NOTINTERESTED: NOTINTERESTED_exit(); break;

                    case StateId.NOUTILITY: NOUTILITY_exit(); break;

                    case StateId.QUALIFIED: QUALIFIED_exit(); break;

                    case StateId.QUALIFY: QUALIFY_exit(); break;

                    case StateId.ASKING: ASKING_exit(); break;

                    case StateId.ASKINGBATTERY: ASKINGBATTERY_exit(); break;

                    case StateId.ASKINGBILL: ASKINGBILL_exit(); break;

                    case StateId.ASKINGBILLOVER100: ASKINGBILLOVER100_exit(); break;

                    case StateId.ASKINGBILLSCURRENT: ASKINGBILLSCURRENT_exit(); break;

                    case StateId.ASKINGCREDIT: ASKINGCREDIT_exit(); break;

                    case StateId.ASKINGEV: ASKINGEV_exit(); break;

                    case StateId.ASKINGOWNERSHIP: ASKINGOWNERSHIP_exit(); break;

                    case StateId.ASKINGPANELSENOUGH: ASKINGPANELSENOUGH_exit(); break;

                    case StateId.ASKINGROOFCONDITION: ASKINGROOFCONDITION_exit(); break;

                    case StateId.ASKINGROOFTYPE: ASKINGROOFTYPE_exit(); break;

                    case StateId.ASKINGSHADE: ASKINGSHADE_exit(); break;

                    case StateId.ASKINGSOLAR: ASKINGSOLAR_exit(); break;

                    case StateId.ASKINGTRUEUP: ASKINGTRUEUP_exit(); break;

                    case StateId.ASKINGTRUEUPAMOUNT: ASKINGTRUEUPAMOUNT_exit(); break;

                    case StateId.STOPREQUESTED: STOPREQUESTED_exit(); break;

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
                this.vars.billsBehind = true; this.vars.notSuitable = 5; this.vars.callBack = false;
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



        private void CALLBACKLATER_enter()
        {
            this.stateId = StateId.CALLBACKLATER;

            {
                this.vars.callBackAsked = true; this.vars.callBack = true;
            }
        }

        private void CALLBACKLATER_exit()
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



        private void NOTHINGTOOFFER_enter()
        {
            this.stateId = StateId.NOTHINGTOOFFER;

            {
                this.vars.callBack = false;
            }
        }

        private void NOTHINGTOOFFER_exit()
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



        private void QUALIFIED_enter()
        {
            this.stateId = StateId.QUALIFIED;

            {
                this.vars.question = 0; this.vars.qualified = true;
            }
        }

        private void QUALIFIED_exit()
        {
            this.stateId = StateId.ROOT;
        }



        private void QUALIFY_enter()
        {
            this.stateId = StateId.QUALIFY;

            {
                this.vars.line = 0; this.vars.maxReasks = 1; this.vars.maxRepeats = 2; this.vars.maxSilences = 1; this.vars.maxPurposes = 2; this.vars.purposes = 0; this.vars.question = 0; this.vars.path = 0; this.vars.answerWaitMs = this.vars.relayMode ? 13500 : 4500;
            }
        }

        private void QUALIFY_exit()
        {
            this.stateId = StateId.ROOT;
        }

        private void QUALIFY_bill_under_100()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                BILLTOOLOW_enter();

                return;
            }

        }

        private void QUALIFY_bills_behind()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                BILLSBEHIND_enter();

                return;
            }

        }

        private void QUALIFY_call_back_later()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                CALLBACKLATER_enter();

                return;
            }

        }

        private void QUALIFY_credit_under_650()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                CREDITTOOLOW_enter();

                return;
            }

        }

        private void QUALIFY_do_not_call()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);

                this.vars.dncAsked = true;

                STOPREQUESTED_enter();

                return;
            }

        }

        private void QUALIFY_greeting()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                COULDNOTCONFIRM_enter();

                return;
            }

        }

        private void QUALIFY_hangup()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                HUNGUP_enter();

                return;
            }

        }

        private void QUALIFY_human_asked()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                HUMANASKED_enter();

                return;
            }

        }

        private void QUALIFY_no_utility()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                NOUTILITY_enter();

                return;
            }

        }

        private void QUALIFY_not_interested()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                NOTINTERESTED_enter();

                return;
            }

        }

        private void QUALIFY_number()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                COULDNOTCONFIRM_enter();

                return;
            }

        }

        private void QUALIFY_purpose()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                COULDNOTCONFIRM_enter();

                return;
            }

        }

        private void QUALIFY_renter()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                NOTHOMEOWNER_enter();

                return;
            }

        }

        private void QUALIFY_repeat()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                COULDNOTCONFIRM_enter();

                return;
            }

        }

        private void QUALIFY_silence_tick()
        {
            if (this.vars.waitMs > 0)
            {
                ExitUpToStateHandler(StateId.ROOT);


                NOANSWER_enter();

                return;
            }

        }

        private void QUALIFY_stop()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                STOPREQUESTED_enter();

                return;
            }

        }

        private void QUALIFY_unclear()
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
            this.stateId = StateId.QUALIFY;
        }

        private void ASKING_greeting()
        {
            bool consume_event = false;

            if (this.vars.reasks < this.vars.maxReasks)
            {
                consume_event = true;
                this.vars.reasks += 1; this.vars.waitMs = 0; this.vars.line += 1;
            }

            if (!consume_event)
            {
                QUALIFY_greeting();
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
                QUALIFY_number();
            }
        }

        private void ASKING_purpose()
        {
            bool consume_event = false;

            if (this.vars.purposes < this.vars.maxPurposes)
            {
                consume_event = true;
                this.vars.purposes += 1; this.vars.waitMs = 0; this.vars.line += 1;
            }

            if (!consume_event)
            {
                QUALIFY_purpose();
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
                QUALIFY_repeat();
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
                QUALIFY_silence_tick();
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
                QUALIFY_unclear();
            }
        }



        private void ASKINGBATTERY_enter()
        {
            this.stateId = StateId.ASKINGBATTERY;

            {
                this.vars.question = 15; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGBATTERY_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGBATTERY_no()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                NOTHINGTOOFFER_enter();

                return;
            }

        }

        private void ASKINGBATTERY_yes()
        {
            {
                ASKINGBATTERY_exit();

                this.vars.wantsBattery = true;

                ASKINGEV_enter();

                return;
            }

        }



        private void ASKINGBILL_enter()
        {
            this.stateId = StateId.ASKINGBILL;

            {
                this.vars.question = 5; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGBILL_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGBILL_greeting()
        {
            bool consume_event = false;

            {
                ASKINGBILL_exit();


                ASKINGBILLOVER100_enter();

                return;
            }

            if (!consume_event)
            {
                ASKING_greeting();
            }
        }

        private void ASKINGBILL_no()
        {
            {
                ASKINGBILL_exit();

                this.vars.billUnder150 = true;

                ASKINGBILLOVER100_enter();

                return;
            }

        }

        private void ASKINGBILL_number()
        {
            bool consume_event = false;

            if (this.vars.amount >= 150)
            {
                ASKINGBILL_exit();

                this.vars.billAmount = this.vars.amount; this.vars.billBand = 3;

                ASKINGROOFTYPE_enter();

                return;
            }

            if (this.vars.amount >= 100)
            {
                ASKINGBILL_exit();

                this.vars.billAmount = this.vars.amount; this.vars.billBand = 2;

                ASKINGROOFTYPE_enter();

                return;
            }

            {
                ExitUpToStateHandler(StateId.ROOT);

                this.vars.billAmount = this.vars.amount;

                BILLTOOLOW_enter();

                return;
            }

            if (!consume_event)
            {
                ASKING_number();
            }
        }

        private void ASKINGBILL_unclear()
        {
            bool consume_event = false;

            {
                ASKINGBILL_exit();


                ASKINGBILLOVER100_enter();

                return;
            }

            if (!consume_event)
            {
                ASKING_unclear();
            }
        }

        private void ASKINGBILL_yes()
        {
            {
                ASKINGBILL_exit();

                this.vars.billBand = 3;

                ASKINGROOFTYPE_enter();

                return;
            }

        }



        private void ASKINGBILLOVER100_enter()
        {
            this.stateId = StateId.ASKINGBILLOVER100;

            {
                this.vars.question = 6; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGBILLOVER100_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGBILLOVER100_greeting()
        {
            bool consume_event = false;

            {
                ASKINGBILLOVER100_exit();

                this.vars.billBand = 1; this.vars.billAbout150 = true;

                ASKINGROOFTYPE_enter();

                return;
            }

            if (!consume_event)
            {
                ASKING_greeting();
            }
        }

        private void ASKINGBILLOVER100_no()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                BILLTOOLOW_enter();

                return;
            }

        }

        private void ASKINGBILLOVER100_number()
        {
            bool consume_event = false;

            if (this.vars.amount >= 150)
            {
                ASKINGBILLOVER100_exit();

                this.vars.billAmount = this.vars.amount; this.vars.billBand = 3;

                ASKINGROOFTYPE_enter();

                return;
            }

            if (this.vars.amount >= 100)
            {
                ASKINGBILLOVER100_exit();

                this.vars.billAmount = this.vars.amount; this.vars.billBand = 2;

                ASKINGROOFTYPE_enter();

                return;
            }

            {
                ExitUpToStateHandler(StateId.ROOT);

                this.vars.billAmount = this.vars.amount;

                BILLTOOLOW_enter();

                return;
            }

            if (!consume_event)
            {
                ASKING_number();
            }
        }

        private void ASKINGBILLOVER100_unclear()
        {
            bool consume_event = false;

            {
                ASKINGBILLOVER100_exit();

                this.vars.billBand = 1; this.vars.billAbout150 = true;

                ASKINGROOFTYPE_enter();

                return;
            }

            if (!consume_event)
            {
                ASKING_unclear();
            }
        }

        private void ASKINGBILLOVER100_yes()
        {
            {
                ASKINGBILLOVER100_exit();

                this.vars.billBand = 2;

                ASKINGROOFTYPE_enter();

                return;
            }

        }



        private void ASKINGBILLSCURRENT_enter()
        {
            this.stateId = StateId.ASKINGBILLSCURRENT;

            {
                this.vars.question = 10; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGBILLSCURRENT_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGBILLSCURRENT_no()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                BILLSBEHIND_enter();

                return;
            }

        }

        private void ASKINGBILLSCURRENT_yes()
        {
            {
                ASKINGBILLSCURRENT_exit();

                this.vars.billsCurrent = true;

                ASKINGCREDIT_enter();

                return;
            }

        }



        private void ASKINGCREDIT_enter()
        {
            this.stateId = StateId.ASKINGCREDIT;

            {
                this.vars.question = 11; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGCREDIT_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGCREDIT_no()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);


                CREDITTOOLOW_enter();

                return;
            }

        }

        private void ASKINGCREDIT_yes()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);

                this.vars.creditOk = true;

                QUALIFIED_enter();

                return;
            }

        }



        private void ASKINGEV_enter()
        {
            this.stateId = StateId.ASKINGEV;

            {
                this.vars.question = 16; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGEV_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGEV_no()
        {
            {
                ASKINGEV_exit();


                ASKINGPANELSENOUGH_enter();

                return;
            }

        }

        private void ASKINGEV_yes()
        {
            {
                ASKINGEV_exit();

                this.vars.hasEv = true;

                ASKINGPANELSENOUGH_enter();

                return;
            }

        }



        private void ASKINGOWNERSHIP_enter()
        {
            this.stateId = StateId.ASKINGOWNERSHIP;

            {
                this.vars.question = 12; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGOWNERSHIP_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGOWNERSHIP_no()
        {
            {
                ASKINGOWNERSHIP_exit();

                this.vars.leased = true; this.vars.path = 3;

                ASKINGBATTERY_enter();

                return;
            }

        }

        private void ASKINGOWNERSHIP_yes()
        {
            {
                ASKINGOWNERSHIP_exit();

                this.vars.ownsPanels = true; this.vars.path = 2;

                ASKINGTRUEUP_enter();

                return;
            }

        }



        private void ASKINGPANELSENOUGH_enter()
        {
            this.stateId = StateId.ASKINGPANELSENOUGH;

            {
                this.vars.question = 17; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGPANELSENOUGH_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGPANELSENOUGH_no()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);

                this.vars.panelsShort = true;

                QUALIFIED_enter();

                return;
            }

        }

        private void ASKINGPANELSENOUGH_yes()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);

                this.vars.panelsEnough = true;

                QUALIFIED_enter();

                return;
            }

        }



        private void ASKINGROOFCONDITION_enter()
        {
            this.stateId = StateId.ASKINGROOFCONDITION;

            {
                this.vars.question = 8; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGROOFCONDITION_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGROOFCONDITION_no()
        {
            {
                ASKINGROOFCONDITION_exit();

                this.vars.roofNeedsWork = true;

                ASKINGSHADE_enter();

                return;
            }

        }

        private void ASKINGROOFCONDITION_yes()
        {
            {
                ASKINGROOFCONDITION_exit();

                this.vars.roofGood = true;

                ASKINGSHADE_enter();

                return;
            }

        }



        private void ASKINGROOFTYPE_enter()
        {
            this.stateId = StateId.ASKINGROOFTYPE;

            {
                this.vars.question = 7; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGROOFTYPE_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGROOFTYPE_no()
        {
            {
                ASKINGROOFTYPE_exit();

                this.vars.roofOther = true;

                ASKINGROOFCONDITION_enter();

                return;
            }

        }

        private void ASKINGROOFTYPE_yes()
        {
            {
                ASKINGROOFTYPE_exit();

                this.vars.roofShingleOrTile = true;

                ASKINGROOFCONDITION_enter();

                return;
            }

        }



        private void ASKINGSHADE_enter()
        {
            this.stateId = StateId.ASKINGSHADE;

            {
                this.vars.question = 9; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGSHADE_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGSHADE_no()
        {
            {
                ASKINGSHADE_exit();


                ASKINGBILLSCURRENT_enter();

                return;
            }

        }

        private void ASKINGSHADE_yes()
        {
            {
                ASKINGSHADE_exit();

                this.vars.shaded = true;

                ASKINGBILLSCURRENT_enter();

                return;
            }

        }



        private void ASKINGSOLAR_enter()
        {
            this.stateId = StateId.ASKINGSOLAR;

            {
                this.vars.question = 4; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGSOLAR_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGSOLAR_no()
        {
            {
                ASKINGSOLAR_exit();

                this.vars.hasSolar = false; this.vars.path = 1;

                ASKINGBILL_enter();

                return;
            }

        }

        private void ASKINGSOLAR_yes()
        {
            {
                ASKINGSOLAR_exit();

                this.vars.hasSolar = true;

                ASKINGOWNERSHIP_enter();

                return;
            }

        }



        private void ASKINGTRUEUP_enter()
        {
            this.stateId = StateId.ASKINGTRUEUP;

            {
                this.vars.question = 13; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGTRUEUP_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGTRUEUP_no()
        {
            {
                ASKINGTRUEUP_exit();

                this.vars.path = 3;

                ASKINGBATTERY_enter();

                return;
            }

        }

        private void ASKINGTRUEUP_yes()
        {
            {
                ASKINGTRUEUP_exit();

                this.vars.trueUp = true;

                ASKINGTRUEUPAMOUNT_enter();

                return;
            }

        }



        private void ASKINGTRUEUPAMOUNT_enter()
        {
            this.stateId = StateId.ASKINGTRUEUPAMOUNT;

            {
                this.vars.question = 14; this.vars.reasks = 0; this.vars.repeats = 0; this.vars.silences = 0; this.vars.waitMs = 0; this.vars.line += 1;
            }
        }

        private void ASKINGTRUEUPAMOUNT_exit()
        {
            this.stateId = StateId.ASKING;
        }

        private void ASKINGTRUEUPAMOUNT_greeting()
        {
            bool consume_event = false;

            {
                ExitUpToStateHandler(StateId.ROOT);

                this.vars.trueUpUnknown = true;

                QUALIFIED_enter();

                return;
            }

            if (!consume_event)
            {
                ASKING_greeting();
            }
        }

        private void ASKINGTRUEUPAMOUNT_no()
        {
            {
                ASKINGTRUEUPAMOUNT_exit();

                this.vars.trueUpBand = 1; this.vars.path = 3;

                ASKINGBATTERY_enter();

                return;
            }

        }

        private void ASKINGTRUEUPAMOUNT_number()
        {
            bool consume_event = false;

            if (this.vars.amount >= 1800)
            {
                ExitUpToStateHandler(StateId.ROOT);

                this.vars.trueUpAmount = this.vars.amount; this.vars.trueUpBand = 2;

                QUALIFIED_enter();

                return;
            }

            {
                ASKINGTRUEUPAMOUNT_exit();

                this.vars.trueUpAmount = this.vars.amount; this.vars.trueUpBand = 1; this.vars.path = 3;

                ASKINGBATTERY_enter();

                return;
            }

            if (!consume_event)
            {
                ASKING_number();
            }
        }

        private void ASKINGTRUEUPAMOUNT_unclear()
        {
            bool consume_event = false;

            {
                ExitUpToStateHandler(StateId.ROOT);

                this.vars.trueUpUnknown = true;

                QUALIFIED_enter();

                return;
            }

            if (!consume_event)
            {
                ASKING_unclear();
            }
        }

        private void ASKINGTRUEUPAMOUNT_yes()
        {
            {
                ExitUpToStateHandler(StateId.ROOT);

                this.vars.trueUpBand = 2;

                QUALIFIED_enter();

                return;
            }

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

        public static string StateIdToString(StateId id)
        {
            switch (id)
            {
                case StateId.ROOT: return "ROOT";
                case StateId.BILLSBEHIND: return "BILLSBEHIND";
                case StateId.BILLTOOLOW: return "BILLTOOLOW";
                case StateId.CALLBACKLATER: return "CALLBACKLATER";
                case StateId.COULDNOTCONFIRM: return "COULDNOTCONFIRM";
                case StateId.CREDITTOOLOW: return "CREDITTOOLOW";
                case StateId.HUMANASKED: return "HUMANASKED";
                case StateId.HUNGUP: return "HUNGUP";
                case StateId.NOANSWER: return "NOANSWER";
                case StateId.NOTHINGTOOFFER: return "NOTHINGTOOFFER";
                case StateId.NOTHOMEOWNER: return "NOTHOMEOWNER";
                case StateId.NOTINTERESTED: return "NOTINTERESTED";
                case StateId.NOUTILITY: return "NOUTILITY";
                case StateId.QUALIFIED: return "QUALIFIED";
                case StateId.QUALIFY: return "QUALIFY";
                case StateId.ASKING: return "ASKING";
                case StateId.ASKINGBATTERY: return "ASKINGBATTERY";
                case StateId.ASKINGBILL: return "ASKINGBILL";
                case StateId.ASKINGBILLOVER100: return "ASKINGBILLOVER100";
                case StateId.ASKINGBILLSCURRENT: return "ASKINGBILLSCURRENT";
                case StateId.ASKINGCREDIT: return "ASKINGCREDIT";
                case StateId.ASKINGEV: return "ASKINGEV";
                case StateId.ASKINGOWNERSHIP: return "ASKINGOWNERSHIP";
                case StateId.ASKINGPANELSENOUGH: return "ASKINGPANELSENOUGH";
                case StateId.ASKINGROOFCONDITION: return "ASKINGROOFCONDITION";
                case StateId.ASKINGROOFTYPE: return "ASKINGROOFTYPE";
                case StateId.ASKINGSHADE: return "ASKINGSHADE";
                case StateId.ASKINGSOLAR: return "ASKINGSOLAR";
                case StateId.ASKINGTRUEUP: return "ASKINGTRUEUP";
                case StateId.ASKINGTRUEUPAMOUNT: return "ASKINGTRUEUPAMOUNT";
                case StateId.STOPREQUESTED: return "STOPREQUESTED";
                default: return "?";
            }
        }

        public static string EventIdToString(EventId id)
        {
            switch (id)
            {
                case EventId.BILL_UNDER_100: return "BILL_UNDER_100";
                case EventId.BILLS_BEHIND: return "BILLS_BEHIND";
                case EventId.CALL_BACK_LATER: return "CALL_BACK_LATER";
                case EventId.CREDIT_UNDER_650: return "CREDIT_UNDER_650";
                case EventId.DO_NOT_CALL: return "DO_NOT_CALL";
                case EventId.GREETING: return "GREETING";
                case EventId.HANGUP: return "HANGUP";
                case EventId.HUMAN_ASKED: return "HUMAN_ASKED";
                case EventId.NO: return "NO";
                case EventId.NO_UTILITY: return "NO_UTILITY";
                case EventId.NOT_INTERESTED: return "NOT_INTERESTED";
                case EventId.NUMBER: return "NUMBER";
                case EventId.PURPOSE: return "PURPOSE";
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
                case StateId.CALLBACKLATER: return StateId.ROOT;
                case StateId.COULDNOTCONFIRM: return StateId.ROOT;
                case StateId.CREDITTOOLOW: return StateId.ROOT;
                case StateId.HUMANASKED: return StateId.ROOT;
                case StateId.HUNGUP: return StateId.ROOT;
                case StateId.NOANSWER: return StateId.ROOT;
                case StateId.NOTHINGTOOFFER: return StateId.ROOT;
                case StateId.NOTHOMEOWNER: return StateId.ROOT;
                case StateId.NOTINTERESTED: return StateId.ROOT;
                case StateId.NOUTILITY: return StateId.ROOT;
                case StateId.QUALIFIED: return StateId.ROOT;
                case StateId.QUALIFY: return StateId.ROOT;
                case StateId.ASKING: return StateId.QUALIFY;
                case StateId.ASKINGBATTERY: return StateId.ASKING;
                case StateId.ASKINGBILL: return StateId.ASKING;
                case StateId.ASKINGBILLOVER100: return StateId.ASKING;
                case StateId.ASKINGBILLSCURRENT: return StateId.ASKING;
                case StateId.ASKINGCREDIT: return StateId.ASKING;
                case StateId.ASKINGEV: return StateId.ASKING;
                case StateId.ASKINGOWNERSHIP: return StateId.ASKING;
                case StateId.ASKINGPANELSENOUGH: return StateId.ASKING;
                case StateId.ASKINGROOFCONDITION: return StateId.ASKING;
                case StateId.ASKINGROOFTYPE: return StateId.ASKING;
                case StateId.ASKINGSHADE: return StateId.ASKING;
                case StateId.ASKINGSOLAR: return StateId.ASKING;
                case StateId.ASKINGTRUEUP: return StateId.ASKING;
                case StateId.ASKINGTRUEUPAMOUNT: return StateId.ASKING;
                case StateId.STOPREQUESTED: return StateId.ROOT;
                default: return StateId.ROOT;
            }
        }
    }
}
