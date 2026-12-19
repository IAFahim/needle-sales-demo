"""Offline browser checks for Soler Studio. Run with uv run --with playwright python studio_check.py."""
import json
import shutil
from pathlib import Path
from urllib.parse import urlsplit

from playwright.sync_api import expect, sync_playwright

ROOT = Path(__file__).parent


def check(page):
    """Serve the local UI with a simulated session and a silent microphone."""
    health = {'soler': True, 'brain': 'qwen', 'auto': True, 'models': ['cascade'],
              'voices': {'piper': 'Piper', 'kokoro': 'Kokoro'}, 'machines': []}
    commands, errors, sessions = [], [], []

    def serve(route):
        path = urlsplit(route.request.url).path
        if path == '/health':
            return route.fulfill(json=health)
        if path in ('/', '/character.js', '/studio.css', '/nunito.woff2'):
            return route.fulfill(path=ROOT / (path[1:] or 'index.html'))
        route.abort()

    def session(socket):
        sessions.append(socket)

        def opening():
            socket.send(json.dumps({'kind': 'opening', 'text': 'Hi, is this Sam?', 'state': 'Opening'}))
            socket.send(json.dumps({'kind': 'status', 'text': 'Ready'}))

        def receive(message):
            if isinstance(message, str):
                command = json.loads(message)
                commands.append(command)
                if command['action'] == 'reset':
                    opening()
                elif command['action'] == 'listen':
                    socket.send('{"kind":"listening","auto":true,"streamRate":24000}')
                elif command['action'] == 'stop':
                    socket.send('{"kind":"stop"}')

        socket.on_message(receive)
        opening()

    page.set_default_timeout(4000)
    page.route('**/*', serve)
    page.route_web_socket('**/session', session)
    page.on('pageerror', lambda error: errors.append(str(error)))
    # Chromium fetches worklets outside Playwright's page routes.
    page.add_init_script("""navigator.mediaDevices.getUserMedia = async () =>
        new AudioContext({{sampleRate: 16000}}).createMediaStreamDestination().stream;
        const add = Worklet.prototype.addModule;
        const source = new Blob([{}], {{type: 'text/javascript'}});
        Worklet.prototype.addModule = function() {{ return add.call(this, URL.createObjectURL(source)); }};
    """.format(json.dumps((ROOT / 'mic.js').read_text())))
    page.goto('http://localhost/')
    page.wait_for_selector('#record:enabled')
    page.uncheck('#save')
    assert page.evaluate('document.body.scrollWidth <= innerWidth')
    page.select_option('#speaker', 'kokoro')
    page.click('#cancel')
    assert page.input_value('#speaker') == 'piper'
    assert not any(c['action'] == 'reset' for c in commands)
    page.fill('#message', 'Draft from an earlier call')
    page.click('#reset')
    expect(page.locator('#message')).to_have_value('')
    page.click('#talk')
    assert page.is_enabled('#saveProfile')
    page.click('#sales')
    page.fill('#introText', 'An updated description')
    page.click('#saveProfile')
    page.click('#talk')
    assert page.input_value('#introText') == 'An updated description'
    page.click('#sales')
    page.click('nav [data-dialog=library]')
    page.click('#create')
    assert page.input_value('#name') == ''
    page.click('#cancel')

    page.select_option('#recognizer', 'whistle')
    page.fill('#notes', 'Keep solar notes')
    page.click('#talk')
    page.fill('#name', 'Vanessa')
    page.fill('#persona', 'A detective in {{city}}.')
    page.click('#raw')
    fields = json.loads(page.input_value('#json'))
    fields.update(variables=[['city', 'Dhaka']])
    page.fill('#json', json.dumps(fields))
    assert 'A detective in Dhaka.' in page.input_value('#prompt')
    page.click('#saveProfile')
    page.fill('#json', '{"unfinished":')
    page.click('#sales')
    expect(page.locator('#notes')).to_have_value('Keep solar notes')
    page.click('#saveProfile')
    page.click('#talk')
    expect(page.locator('#json')).to_be_visible()
    assert page.input_value('#json') == '{"unfinished":'
    assert page.is_disabled('#saveProfile') and page.is_disabled('#record')
    assert 'JSON' in page.inner_text('#profileError')
    page.click('#cancel')
    assert page.input_value('#persona') == 'A detective in {{city}}.'
    page.fill('#persona', 'Unsaved change')
    page.click('#sales')
    page.click('#talk')
    assert page.input_value('#persona') == 'Unsaved change'
    page.click('#cancel')
    assert page.input_value('#persona') == 'A detective in {{city}}.'
    page.select_option('#speaker', 'kokoro')
    page.click('#saveProfile')

    page.reload()
    page.wait_for_selector('#record:enabled')
    assert page.input_value('#speaker') == 'piper'
    page.click('nav [data-dialog=library]')
    page.locator('#profiles button', has_text='Vanessa').click()
    assert page.input_value('#speaker') == 'kokoro'
    page.click('#sales')
    page.click('nav [data-dialog=library]')
    page.once('dialog', lambda dialog: dialog.accept())
    page.get_by_role('button', name='Delete', exact=True).click()
    page.click('#library [data-close]')
    page.click('#talk')
    assert page.input_value('#name') == 'Emma'
    page.fill('#name', 'Ada')
    page.fill('#persona', 'A librarian.')
    page.click('#saveProfile')

    # A single unavailable poll must never silently route a custom call to the solar script.
    health['models'] = []
    page.evaluate("document.dispatchEvent(new Event('visibilitychange'))")
    expect(page.locator('#record')).to_be_disabled()
    assert page.is_disabled('#send') and page.is_disabled('#message')
    assert page.input_value('#persona') == 'A librarian.'
    health['models'] = ['cascade']
    page.evaluate("document.dispatchEvent(new Event('visibilitychange'))")
    page.click('#record')
    page.wait_for_selector('#send:enabled')
    listen = next(c for c in commands if c['action'] == 'listen')
    assert listen['chat'] and 'A librarian.' in listen['prompt']
    assert 'Keep solar notes' not in listen['prompt']
    page.click('#record')
    page.click('#sales')
    assert page.input_value('#recognizer') == 'whistle'

    # A user may accept a permission dialog long after the call went away.
    # The late grant must never start another session or leave a live track.
    page.select_option('#recognizer', 'cascade')
    page.evaluate("""() => {
        navigator.mediaDevices.getUserMedia = () => new Promise(resolve => {
            window.lateMic = new AudioContext().createMediaStreamDestination().stream;
            window.grant = () => resolve(lateMic);
        });
    }""")
    page.click('#record')
    page.wait_for_function("() => !!window.grant")
    expect(page.locator('#send')).to_be_disabled()
    sessions[-1].close()
    expect(page.locator('#event')).to_have_text('Reconnecting')
    page.evaluate('grant()')
    page.wait_for_function("() => lateMic.getAudioTracks()[0].readyState === 'ended'")
    page.wait_for_selector('#record:enabled')
    assert sum(c['action'] == 'listen' for c in commands) == 1
    assert not errors, errors


if __name__ == '__main__':
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(executable_path=shutil.which('chromium'),
                                             args=['--mute-audio', '--disable-gpu'])
        for width, height in [(1366, 768), (390, 844)]:
            page = browser.new_page(viewport={'width': width, 'height': height},
                                    is_mobile=width < 600, has_touch=width < 600)
            check(page)
            page.close()
            print(f'Studio checks passed at {width} × {height}')
        browser.close()
