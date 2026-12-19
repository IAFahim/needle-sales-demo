// Profiles stay on this browser. Only the compiled voice prompt is sent on a custom call.
const $ = id => document.getElementById(id);
const fields = ['agentName', 'persona', 'person', 'relationship', 'situation'];
const levels = ['Sparse', 'Moderate', 'Frequent'];
const emma = {
  id: 'emma', name: 'Emma', introText: 'A solar rep calling a homeowner on Maple Court.',
  agentName: 'Emma', person: 'Sam Rivera', level: 'Sparse', variables: [], notes: '', image: '',
  persona: 'You’re Emma from the solar team. Speak in short, relaxed sentences. Ask one question at a time and give Sam room to answer. Listen for corrections, answer questions directly and avoid repeating details Sam has already given you.',
  relationship: 'You’re calling a homeowner to see if it makes sense to arrange a solar assessment.',
  situation: 'A phone conversation about a home on Maple Court. Find out if the house already has solar and what the electric bill looks like. Offer an appointment if it makes sense.',
};
const blank = { ...emma, id: '', name: '', introText: '', agentName: '', person: '', persona: '',
  relationship: '', situation: '', level: 'Moderate' };
const key = 'solerCharactersV1';
const value = id => $(id).value.trim();
const press = (el, flag) => el.setAttribute('aria-pressed', String(flag));
function button(title, action, cls = 'link') {
  const el = document.createElement('button');
  el.textContent = title;
  el.onclick = action;
  el.className = cls;
  return el;
}
function profiles() {
  try {
    const list = JSON.parse(localStorage.getItem(key));
    if (Array.isArray(list)) return list;
  } catch {}
  return [];
}
function expand(settings) {
  const vars = new Map();
  for (const [name, v] of settings.variables) {
    if (!/^[a-zA-Z_][\w]*$/.test(name) || !v || vars.has(name))
      throw Error('Each variable needs a unique name and a value.');
    vars.set(name, v);
  }
  const lines = [
    settings.persona, 'Your name is ' + (settings.agentName || value('name')) + '. Speak English.',
    settings.person && 'The person on this call is ' + settings.person + '.',
    settings.relationship, settings.situation,
    { Sparse:'Use listening cues sparingly. Avoid routine acknowledgements.',
      Moderate:'Use short listening cues occasionally when the person shares a detail.',
      Frequent:'Acknowledge what you hear frequently, varying your wording. Do not interrupt.' }[settings.level],
    'Make the opening line brief. Wait for their reply. Keep each turn to one or two natural sentences.'
  ];
  const text = lines.filter(Boolean).join('\n').replace(/\{\{\s*([\w]+)\s*\}\}/g, (_, k) => {
    if (!vars.has(k)) throw Error('Add a value for ' + k + '.');
    return vars.get(k);
  });
  if (text.length > 8000) throw Error('Shorten the prompt to 8,000 characters.');
  return text;
}

export function editor({ changeMode, available, updateCall }) {
  const builtIn = () => profiles().find(p => p.id === emma.id) || emma;
  let selected = builtIn(), custom = false, level, image, raw = false, locked = false;
  let changed = false, invalid = false, draft = null;
  function variables() {
    return [...$('vars').children].map(row => [...row.querySelectorAll('input')].map(el => el.value.trim()));
  }
  function addVariable([name, v] = ['', '']) {
    const row = document.createElement('div');
    for (const [label, text] of [['Variable name', name], ['Value', v]]) {
      const field = document.createElement('input');
      field.placeholder = label;
      field.setAttribute('aria-label', label);
      field.value = text;
      field.maxLength = label === 'Value' ? 250 : 48;
      row.append(field);
    }
    row.append(button('Remove', () => { row.remove(); edit(); }));
    $('vars').append(row);
  }
  function read() {
    return { ...Object.fromEntries(fields.map(id => [id, value(id)])), level, variables: variables() };
  }
  function populate(p) {
    for (const id of fields) $(id).value = p[id];
    level = p.level;
    $('vars').replaceChildren();
    p.variables.forEach(addVariable);
    for (const item of document.querySelectorAll('[data-level]')) press(item, item.dataset.level === level);
  }
  function snapshot() {
    return { ...read(), name: value('name'), introText: value('introText'), notes: value('notes'), image,
      id: selected.id, voice: $('speaker').value };
  }
  function notice(text, cls = '') {
    $('notice').textContent = text;
    $('notice').className = cls;
  }
  function buttons() {
    const editable = !locked && (changed || !selected.id);
    $('saveProfile').disabled = !editable || !!$('profileError').textContent;
    $('cancel').disabled = !editable;
  }
  function update() {
    const data = snapshot();
    $('title').textContent = data.id ? 'Edit character' : 'New character';
    $('displayName').textContent = data.name || 'New character';
    for (const id of ['picture', 'avatar']) {
      $(id).style.backgroundImage = image ? 'url("' + image + '")' : '';
      $(id).textContent = image ? '' : id === 'picture' ? '+' : (data.name || 'N')[0].toUpperCase();
    }
    $('removeImage').hidden = !image;
    $('countIntro').textContent = $('introText').value.length + ' / 100';
    $('countNotes').textContent = $('notes').value.length + ' / 5,000';
    let problem = '';
    try {
      if (invalid) throw Error('Fix the character JSON to use these settings.');
      if (!data.name || (custom && !data.persona)) throw Error('Fill in the required fields to save or call.');
      $('prompt').value = custom ? expand(data) : '';
    } catch (e) { problem = e.message; }
    $('profileError').textContent = problem;
    buttons();
    if (problem) notice(problem, 'error');
    else if (changed) notice('Unsaved changes', 'changed');
    else if (!selected.id) notice('Save to keep this character', 'changed');
    else notice('Saved in this browser');
    return !problem;
  }
  function edit() {
    changed = true;
    update();
    updateCall();
  }
  function format(showRaw) {
    raw = showRaw;
    press($('fields'), !raw);
    press($('raw'), raw);
    $('jsonEditor').hidden = !raw;
    $('characterFields').hidden = $('scene').hidden = raw;
    $('variables').hidden = raw || !custom;
    $('json').readOnly = !custom;
    if (raw) $('json').value = JSON.stringify(read(), null, 2);
  }
  function display(profile, {data: p = profile, dirty = false, bad = false, json = null, reset = true} = {}) {
    selected = profile;
    custom = profile.id !== emma.id;
    invalid = bad;
    changed = dirty;
    for (const id of ['name', 'introText', 'notes']) $(id).value = p[id];
    image = /^data:image\/jpeg;base64,[a-zA-Z0-9+/=]+$/.test(p.image) ? p.image : '';
    populate(p);
    format(json !== null);
    if (raw) $('json').value = json;
    $('backchannels').hidden = !custom;
    $('customHint').hidden = custom;
    $('characterFields').disabled = $('contextFields').disabled = !custom;
    if (p.voice && [...$('speaker').options].some(o => o.value === p.voice) && $('speaker').value !== p.voice) {
      $('speaker').value = p.voice;
      $('speaker').onchange();
    }
    if (reset) changeMode(custom);
    update();
    updateCall();
  }
  function select(p) {
    if (locked || (p.id !== emma.id && !available())) return;
    if ((changed || draft?.dirty) && !window.confirm('Discard all unsaved character changes?')) return;
    draft = null;
    $('library').close();
    display(p);
    window.scrollTo(0, 0);
    if (!p.id) $('name').focus();
  }
  $('json').oninput = () => {
    try {
      const p = JSON.parse($('json').value);
      if (fields.some(id => typeof p[id] !== 'string' || p[id].length > $(id).maxLength) ||
          !levels.includes(p.level) || !Array.isArray(p.variables) || p.variables.length > 30 ||
          p.variables.some(pair => !Array.isArray(pair) || pair.length !== 2 ||
            pair.some((x, i) => typeof x !== 'string' || x.length > (i ? 250 : 48))))
        throw Error('Invalid settings');
      populate(p);
      invalid = false;
    } catch { invalid = true; }
    edit();
  };
  $('raw').onclick = () => { if (!raw) format(true); };
  $('fields').onclick = () => {
    if (invalid && !window.confirm('Discard invalid JSON and use the last valid fields?')) return;
    invalid = false;
    format(false);
    update();
    updateCall();
  };
  // Keep the other mode's saved profile separate from its working copy.
  function switchMode(free) {
    if (locked || free === custom || (free && !available())) return;
    const other = draft;
    // An untouched copy should follow any later edits to its solar source.
    draft = custom && !selected.id && !changed && other ? null :
      { profile: selected, data: snapshot(), dirty: changed, bad: invalid, json: raw ? $('json').value : null };
    if (other) display(other.profile, other);
    else if (free) display({ ...draft.data, id: '' });
    else display(builtIn());
  }
  function discardCustom() {
    const solar = draft;
    draft = null;
    if (solar) display(solar.profile, solar);
    else display(builtIn());
  }
  $('talk').onclick = $('customize').onclick = () => switchMode(true);
  $('sales').onclick = () => switchMode(false);
  $('create').onclick = () => select(blank);
  $('cancel').onclick = () => {
    if (selected.id) display(selected, { reset: false });
    else discardCustom();
  };
  $('saveProfile').onclick = () => {
    if (!update() || locked) return;
    const p = snapshot();
    if (!p.id) p.id = crypto.randomUUID();
    const list = profiles().filter(e => e.id !== p.id);
    try { localStorage.setItem(key, JSON.stringify([p, ...list])); }
    catch { return notice('Storage full. Remove a saved image or character.', 'error'); }
    selected = p;
    changed = false;
    update();
  };
  function library() {
    const entries = [builtIn(), ...profiles().filter(p => p.id !== emma.id)];
    $('profiles').replaceChildren();
    for (const p of entries) {
      const row = document.createElement('div');
      const open = button(p.name, () => select(p));
      open.disabled = locked || (p.id !== emma.id && !available());
      const caption = document.createElement('small');
      caption.textContent = p.introText || (p.id === emma.id ? 'Solar assessment' : 'Free conversation');
      open.append(caption);
      row.append(open);
      if (p.id !== emma.id) {
        const remove = button('Delete', () => {
          if (!window.confirm('Delete this saved character from this browser?')) return;
          localStorage.setItem(key, JSON.stringify(profiles().filter(e => e.id !== p.id)));
          if (draft?.profile.id === p.id) draft = null;
          if (selected.id === p.id) discardCustom();
          library();
        });
        remove.disabled = locked;
        row.append(remove);
      }
      $('profiles').append(row);
    }
    $('create').disabled = locked || !available();
  }
  $('choose').onclick = $('picture').onclick = () => $('image').click();
  $('image').onchange = async () => {
    const file = $('image').files[0];
    $('image').value = '';
    if (!file) return;
    if (file.size > 8 * 1024 * 1024 || !['image/jpeg','image/png','image/webp'].includes(file.type))
      return notice('Choose a JPG, PNG or WebP up to 8 MB.', 'error');
    try {
      const bitmap = await createImageBitmap(file);
      const size = Math.min(bitmap.width, bitmap.height);
      const canvas = document.createElement('canvas');
      canvas.width = canvas.height = 192;
      canvas.getContext('2d').drawImage(bitmap,(bitmap.width-size)/2,(bitmap.height-size)/2,size,size,0,0,192,192);
      bitmap.close();
      image = canvas.toDataURL('image/jpeg', 0.87);
      edit();
    } catch { notice('Could not read that image.', 'error'); }
  };
  $('removeImage').onclick = () => { image = ''; edit(); };
  $('addVar').onclick = () => { if ($('vars').childElementCount < 30) { addVariable(); edit(); } };
  for (const el of document.querySelectorAll('[data-level]')) el.onclick = () => {
    level = el.dataset.level;
    for (const item of document.querySelectorAll('[data-level]')) press(item, item === el);
    edit();
  };
  for (const id of [...fields, 'name','notes','introText','vars']) $(id).addEventListener('input', edit);
  $('speaker').addEventListener('change', edit);
  for (const el of document.querySelectorAll('[data-dialog]')) el.onclick = () => {
    if (el.dataset.dialog === 'library') library();
    $(el.dataset.dialog).showModal();
  };
  for (const el of document.querySelectorAll('[data-close]')) el.onclick = () => el.closest('dialog').close();
  $('navSettings').onclick = () => {
    if ($('settings').hidden) $('options').click();
    $('trial').scrollIntoView({block:'nearest'});
  };
  $('options').onclick = () => {
    $('settings').hidden = !$('settings').hidden;
    $('options').setAttribute('aria-expanded', String(!$('settings').hidden));
  };
  function tab(events) {
    $('eventPanel').hidden = !events;
    $('chat').hidden = events;
    press($('events'), events);
    press($('transcript'), !events);
    if (!events) $('chat').scrollTop = $('chat').scrollHeight;
  }
  $('events').onclick = () => tab(true);
  $('transcript').onclick = () => tab(false);
  $('navEvents').onclick = () => { tab(true); $('trial').scrollIntoView({block:'nearest'}); };
  for (const id of ['name','introText','notes']) $(id).value = selected[id];
  image = selected.image || '';
  populate(selected);
  $('characterFields').disabled = $('contextFields').disabled = $('backchannels').hidden = true;
  update();
  return {
    valid: () => !$('profileError').textContent,
    preferredVoice: () => selected.voice,
    lock(active) {
      locked = active;
      // The first health response populates the voice options after editor startup.
      if (!selected.voice && $('speaker').value) selected = { ...selected, voice: $('speaker').value };
      $('characterFields').disabled = $('contextFields').disabled = !custom || locked;
      for (const id of ['name','introText','json','addVar','choose','picture','removeImage','customize'])
        $(id).disabled = locked || (id === 'customize' && !available());
      for (const el of $('vars').querySelectorAll('input,button')) el.disabled = locked;
      buttons();
    }
  };
}
