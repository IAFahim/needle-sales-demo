# Merge PR 10's Boundary.cs with the experiment hooks: split Classify at the answer reader into Front (verbatim) + rest.
import sys, re
s = open(sys.argv[1]).read()
def rep(old, new):
    global s
    assert s.count(old) == 1, (old[:80], s.count(old)); s = s.replace(old, new)
rep('Reason is "confirm_target" or "unresolved_global" or', 'Reason is "confirm_target" or "unresolved_global" or "safety_words" or')
rep('    public static class Boundary', '    public static partial class Boundary')
sig = '''        public static VoiceDecision Classify(string text, bool final, double quality, Func<string, VoicePass, VoiceProposal> infer,
            AnswerSlot slot = AnswerSlot.None, AnswerTopic topic = AnswerTopic.None)
        {
'''
i = s.index(sig); body_start = i + len(sig)
cut = '            if (slot is AnswerSlot.YesNo or AnswerSlot.Dollars or AnswerSlot.PanelOwnership)\n            {\n                // The answer reader'
c = s.index(cut, body_start)
tail = '            return new(VoiceEvent.Unclear, "no_label");\n        }\n'
end = s.index(tail, c) + len(tail)
front_body = s[body_start:c]
rest = s[c:end]
# locals declared in Front that the rest uses
decls = re.findall(r'^\s{12}(string|bool|int\?) (\w+) =', front_body, re.M)
names = [(t, n) for t, n in decls if re.search(r'\b' + n + r'\b', rest)]
assert ('string', 'words') in names
for t, n in names: assert t in ('string', 'bool', 'int?'), (t, n)
front_body = front_body.replace('            if (topic != AnswerTopic.None) slot = Topics.Slot(topic);\n', '')
state_fields = ', '.join(f'{t} {(n[0].upper()+n[1:])}' for t, n in names)
pack = ', '.join(n for _, n in names)
unpack = ''.join(f'            {t} {n} = st.{(n[0].upper()+n[1:])};\n' for t, n in names)
def r(old, new):
    global rest
    assert rest.count(old) == 1, (old[:80], rest.count(old)); rest = rest.replace(old, new)
r('VoiceDecision? reading = ReadAnswer(', 'VoiceDecision? reading = !wordRules ? null : ReadAnswer(')
r('                if (slot != AnswerSlot.None)\n                {\n                    VoiceDecision? worded = WordAnswer', '                if (slot != AnswerSlot.None && wordRules)\n                {\n                    VoiceDecision? worded = WordAnswer')
r('Good(proposal.Confidence, NeedleFloor)', 'Good(proposal.Confidence, floor)')
new = f'''        public static VoiceDecision Classify(string text, bool final, double quality, Func<string, VoicePass, VoiceProposal> infer,
            AnswerSlot slot = AnswerSlot.None, AnswerTopic topic = AnswerTopic.None, bool wordRules = true, double floor = NeedleFloor, bool scan = false)
        {{
            if (topic != AnswerTopic.None) slot = Topics.Slot(topic);
            VoiceDecision? front = Front(text, final, quality, slot, topic, scan, out FrontState st);
            if (front.HasValue) return front.Value;
            text = st.Text;
{unpack}{rest}
        // What Front read from the turn, for the answer reader and the Needle passes.
        internal sealed record FrontState(string Text, {state_fields});

        // Everything decided before the answer reader and any Needle pass (PR 10's code, unchanged). Null means "go on".
        // scan (experiment, off by default) adds the wide safety word scan of Experiment/SafetyScan.cs.
        internal static VoiceDecision? Front(string text, bool final, double quality, AnswerSlot slot, AnswerTopic topic, bool scan, out FrontState st)
        {{
            st = null!;
{front_body}            if (scan && ScanSafety(words, text) != null) return new(VoiceEvent.Unclear, "safety_words");
            st = new(text, {pack});
            return null;
        }}

        // Experiment: Front plus the old privacy and length checks, for arms that read the words their own way.
        internal static VoiceDecision? Guard(string text, bool final, double quality, AnswerSlot slot,
            out string cleanText, out string words, out string modelText, out int? number, bool scan = false)
        {{
            VoiceDecision? front = Front(text, final, quality, slot, AnswerTopic.None, scan, out FrontState st);
            cleanText = st?.Text ?? text; words = st?.Words ?? ""; modelText = st?.ModelText ?? text; number = st?.Number;
            if (front.HasValue) return front;
            if (cleanText.Contains('@') || number == null && Array.Exists(cleanText.ToCharArray(), char.IsDigit)) return new(VoiceEvent.Unclear, "private_or_numeric_turn");
            if (words.Length < 3) return new(VoiceEvent.Unclear, "no_words");
            return null;
        }}
'''
s = s[:i] + new + s[end:]
open(sys.argv[2], 'w').write(s)
print('state:', names)
