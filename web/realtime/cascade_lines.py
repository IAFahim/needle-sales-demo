"""Allow Qwen to phrase an approved step without changing the question or its polarity."""
import re

ALTERNATIVES = {
    'Do you own or co-own the home?': 'Are you an owner or co-owner of the home?',
    'Is PG&E your electric utility?': 'Does PG&E supply your electricity?',
    'Are there solar panels on the house today?': 'Do you already have solar panels on the house?',
    'Do you own the panels? Some people lease them.': 'Do you own the panels, or are they leased?',
    'Do you get a yearly True-Up bill?': 'Do you get a True-Up bill once a year?',
    'Does the home have a shingle roof?': 'Is your roof made of shingles?',
    'Is the roof in good condition?': 'Is your roof in good shape?',
    'Does the roof get much shade during the day?': 'Is the roof shaded for much of the day?',
    'Are you up to date on your PG&E bills?': 'Are your PG&E payments up to date?',
    'Would you be interested in battery storage?': 'Are you interested in a battery for storing solar power?',
    'Do you have an electric vehicle?': 'Do you have an electric car?',
    'Do the existing panels cover your electricity use?': 'Do your panels cover all the electricity you use?',
}
# A short backchannel, never a new factual claim, recommendation or call to action.
ACK = re.compile(
    r"(?:(?:okay|oh|ah|alright|great|right|sure|perfect|got it|i see|i understand|understood|"
    r"that helps|that makes sense|thanks|thank you|no problem|fair enough|good to know|"
    r"thanks for (?:that|checking|clarifying|letting me know|confirming|explaining)|"
    r"i appreciate (?:it|that|you checking))(?:, (?:thanks|thank you|got it|that helps|sam))?)[.!]", re.I)


def scripts(turn):
    """Leave bookings, exits, responses to concerns, disclosures and cutoffs intact."""
    line = turn['reply']
    if (turn['before'] == turn['after'] or turn['applied'] not in ('Yes', 'No', 'Number')
            or not turn['after'].startswith(('Opening.', 'Qualify.')) or '$' in line
            or any(c.isdigit() for c in line)):
        return []
    for ask, alternative in ALTERNATIVES.items():
        if line.endswith(ask):
            return [line, line[:-len(ask)] + alternative]
    return []


def validate(text, options):
    text = ' '.join(text.split()).replace('’', "'")
    for line in options:
        if text.endswith(line):
            prefix = text[:-len(line)].strip()
            if not prefix or (line in ALTERNATIVES or line in ALTERNATIVES.values()) and ACK.fullmatch(prefix):
                return text
            # Keep only the model's selected question if it added a redundant lead-in.
            if len(prefix) < 60 and ACK.fullmatch(prefix):
                return line
    return None
