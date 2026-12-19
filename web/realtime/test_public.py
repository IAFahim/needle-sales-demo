"""Exercise the tunnel-only listener with disposable auth and no running models."""
import asyncio
import json
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import AsyncMock, patch

import aiohttp

from public_site import COOKIE, start_public
from server import Conversation


class SiteTests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        directory = TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        path = Path(directory.name) / 'password'
        path.write_text('synthetic-test-value\n')
        (path.parent / 'minggpu0.wav').write_bytes(b'RIFFpreview')
        for name in ('mika', 'caramel'):
            (path.parent / (name + '.wav')).write_bytes(b'RIFFpair')
        self.host = 'sales.example.test'
        self.headers = {'Host': self.host, 'Origin': 'https://' + self.host}

        async def session(socket, public=False):
            self.assertTrue(public)
            async for packet in socket:
                await socket.send(packet)

        with patch.dict(os.environ, SOLER_PUBLIC_HOST=self.host, SOLER_PUBLIC_PASSWORD_FILE=str(path), SOLER_PUBLIC_PORT='0', SOLER_VOICE_SAMPLES=directory.name):
            self.runner = await start_public(session, AsyncMock(return_value={'soler': True}), AsyncMock(return_value=b'pcm'))
        self.addAsyncCleanup(self.runner.cleanup)
        self.url = 'http://127.0.0.1:' + str(self.runner.addresses[0][1])
        self.client = aiohttp.ClientSession(base_url=self.url, headers=self.headers, cookie_jar=aiohttp.DummyCookieJar())
        self.addAsyncCleanup(self.client.close)

    async def login(self):
        async with self.client.post('/login', data={'password': 'synthetic-test-value'}, allow_redirects=False) as response:
            self.assertEqual(response.status, 303)
            cookie = response.cookies[COOKIE]
            self.assertTrue(cookie['httponly'] and cookie['secure'])
            self.assertEqual(cookie['samesite'], 'Strict')
            self.client.headers['Cookie'] = COOKIE + '=' + cookie.value

    async def test_gate_origin_and_logout(self):
        async with self.client.get('/') as page:
            self.assertIn('Sign in', await page.text())
            self.assertEqual(page.headers['Referrer-Policy'], 'same-origin')
            self.assertIn('no-store', page.headers['Cache-Control'])
        for path in ['/api/session', '/health', '/mic.js', '/session', '/voice-samples/minggpu0.wav', '/voice-samples/mika.wav']:
            async with self.client.get(path) as r:
                self.assertEqual(r.status, 401)
        async with self.client.post('/login', headers={'Origin': 'null'}) as r:
            self.assertEqual(r.status, 403)
        await self.login()
        async with self.client.get('/health') as r:
            self.assertTrue((await r.json())['soler'])
        async with self.client.get('/api/session') as r:
            self.assertEqual(r.status, 404)
        async with self.client.get('/session', headers={'Origin': 'https://unrelated.test'}) as r:
            self.assertEqual(r.status, 403)
        async with self.client.ws_connect('/session') as ws:
            await ws.send_bytes(b'pcm')
            self.assertEqual(await ws.receive_bytes(), b'pcm')
            async with self.client.post('/logout', allow_redirects=False) as r:
                self.assertEqual(r.status, 303)
            self.assertEqual((await asyncio.wait_for(ws.receive(), 3)).type, aiohttp.WSMsgType.CLOSE)
        async with self.client.get('/health') as r:
            self.assertEqual(r.status, 401)

    async def test_studio_assets_follow_login(self):
        for path in ['/nunito.woff2', '/character.js', '/studio.css', '/takes/hello', '/takes/intro']:
            async with self.client.get(path) as r:
                self.assertEqual(r.status, 401)
        await self.login()
        for path, kind in [('/nunito.woff2','font/woff2'),('/character.js','text/javascript'),('/studio.css','text/css')]:
            async with self.client.get(path) as r:
                self.assertEqual(r.status, 200)
                self.assertEqual(r.content_type, kind)
                self.assertGreater(len(await r.read()), 1000)
        async with self.client.get('/takes/intro') as r:
            self.assertEqual(await r.read(), b'pcm')
        async with self.client.get('/takes/other') as r:
            self.assertEqual(r.status, 404)
        async with self.client.get('/server.py') as r:
            self.assertEqual(r.status, 404)

    async def test_sample_whitelist(self):
        async with self.client.get('/voices') as r:
            self.assertIn('Sign in', await r.text())
        await self.login()
        async with self.client.get('/voice-samples/minggpu0.wav') as r:
            self.assertEqual(await r.read(), b'RIFFpreview')
        for name in ('mika', 'caramel'):
            async with self.client.get('/voice-samples/' + name + '.wav') as r:
                self.assertEqual(await r.read(), b'RIFFpair')
        for path in ['/voice-samples/password', '/voice-samples/else.wav', '/voice-samples/minggpu3.wav']:
            async with self.client.get(path) as r:
                self.assertEqual(r.status, 404)

    async def test_rate_limit(self):
        for code in [401] * 6 + [429]:
            async with self.client.post('/login', data={'password': 'wrong'}) as r:
                self.assertEqual(r.status, code)

    async def test_archive_tracks_browser_choice_and_does_not_log_credentials(self):
        chat = Conversation(AsyncMock(), public=True)
        with patch('server.CallArchive') as create:
            chat.configure_archive({'action': 'listen'})
            create.assert_not_called()
            chat.configure_archive({'action': 'listen', 'archive': 'full-call', 'password': 'ignored'})
            create.assert_called_once_with(chat.call_id)
            archive = create.return_value
            self.assertNotIn('password', archive.event.call_args.kwargs)
            await chat.send('turn', turn={'caller': 'A synthetic reply'})
            archive.event.assert_called_with('turn', turn={'caller': 'A synthetic reply'})
            chat.configure_archive({'action': 'listen'})
            archive.close.assert_called_once()
            archive.event.reset_mock()
            await chat.send('turn', turn={'caller': 'Unrecorded'})
            archive.event.assert_not_called()

    async def test_public_session_cannot_touch_recordings(self):
        chat = Conversation(AsyncMock(), public=True)
        chat.listen = AsyncMock()
        with patch('server.CLIPS') as store:
            await chat.command(json.dumps({'action': 'listen', 'save': True}))
            self.assertFalse(chat.save_clips)
            for action in ['clips', 'play_clip', 'delete_clip', 'clear_clips']:
                await chat.command(json.dumps({'action': action, 'id': 'sample'}))
            self.assertFalse(store.mock_calls)
            chat.socket.send.assert_not_called()


if __name__ == '__main__':
    unittest.main()
