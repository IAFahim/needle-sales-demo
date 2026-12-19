"""Optional authenticated loopback listener for a TLS-terminating Cloudflare tunnel."""
import asyncio
from collections import deque
import os
from pathlib import Path
import re
import secrets
from time import monotonic

from aiohttp import WSMsgType, web

ROOT = Path(__file__).resolve().parent
COOKIE = '__Host-soler'
LIFETIME = 12 * 3600
LOGIN = """<!doctype html><html lang="en"><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>Soler · Sign in</title>
<style>
*{box-sizing:border-box}body{margin:0;display:grid;min-height:100svh;place-items:center;background:#fffbeb;color:#2c2924;font:16px system-ui}
main{width:min(90vw,416px);padding:34px;border:1px solid #dfdbc9;border-radius:20px;background:#f5efd9}
h1{letter-spacing:-.05em;font-size:2rem;margin:0;color:#db1a79}p{color:#635d54;line-height:1.5}
input,button{display:block;width:100%;background:#fffbeb;border:1px solid #9f998a;color:inherit;font:inherit;border-radius:9px;padding:12px;margin:8px 0 18px}
button{background:#2c2924;color:#fffbeb;font-weight:700;cursor:pointer;border-radius:30px;margin-bottom:0}
</style><main><h1>Soler Studio</h1><p>Sign in to try a voice, edit a character or practice a solar call with Emma.</p>
<form action="/login" method="post"><label for="password">Password</label>
<input id="password" name="password" type="password" autocomplete="current-password" required>
<button>Sign in</button></form>MESSAGE</main></html>"""


class Socket:
    def __init__(self, ws):
        self.ws = ws

    async def send(self, data):
        if isinstance(data, bytes):
            await self.ws.send_bytes(data)
        else:
            await self.ws.send_str(data)

    async def __aiter__(self):
        async for message in self.ws:
            if message.type in (WSMsgType.BINARY, WSMsgType.TEXT):
                yield message.data
            else:
                break


async def start_public(session, health, starter=None):
    host = os.environ['SOLER_PUBLIC_HOST']
    password = Path(os.environ['SOLER_PUBLIC_PASSWORD_FILE']).read_bytes().rstrip(b'\r\n')
    if not password:
        raise ValueError('Public password required')
    sessions, active, attempts = {}, {}, deque()
    samples = os.environ.get('SOLER_VOICE_SAMPLES')

    async def headers(request, response):
        response.headers.update({
            'Cache-Control': 'private, no-store',
            'Referrer-Policy': 'same-origin',
            'X-Content-Type-Options': 'nosniff',
            'Permissions-Policy': 'microphone=(self), camera=(), geolocation=()',
            'Content-Security-Policy': "default-src 'self'; script-src 'self' 'unsafe-inline'; "
                "style-src 'self' 'unsafe-inline'; img-src 'self' data:; media-src 'self' blob:; frame-ancestors 'none'; "
                f"form-action 'self'; base-uri 'none'; connect-src 'self' wss://{host}",
        })

    async def expire(token):
        sessions.pop(token, None)
        for ws, owner in list(active.items()):
            if token == owner:
                await ws.close(code=1008)

    async def handle(request):
        path = request.path
        if request.headers.get('Host') != host:
            raise web.HTTPForbidden()
        if request.method == 'POST' or path == '/session':
            if request.headers.get('Origin') != 'https://' + host:
                raise web.HTTPForbidden()
        token = request.cookies.get(COOKIE)
        now = monotonic()
        for key, deadline in list(sessions.items()):
            if deadline <= now:
                await expire(key)
        if request.method == 'POST' and path == '/login':
            ip = request.headers.get('CF-Connecting-IP', request.remote)
            while attempts and attempts[0][0] < now - 60:
                attempts.popleft()
            if len(attempts) >= 60 or sum(x[1] == ip for x in attempts) >= 6:
                raise web.HTTPTooManyRequests(text='Try again in a minute.')
            if request.content_type != 'application/x-www-form-urlencoded':
                raise web.HTTPUnsupportedMediaType()
            form = await request.post()
            if not secrets.compare_digest(form.get('password', '').encode(), password):
                attempts.append((now, ip))
                return web.Response(text=LOGIN.replace('MESSAGE', '<p>Incorrect password.</p>'),
                                    content_type='text/html', status=401)
            if token in sessions:
                await expire(token)
            if len(sessions) >= 128:
                await expire(next(iter(sessions)))
            token = secrets.token_urlsafe(32)
            sessions[token] = now + LIFETIME
            response = web.HTTPSeeOther('/voices' if samples and request.query.get('go') == 'voices' else '/')
            response.set_cookie(COOKIE, token, secure=True, httponly=True, samesite='Strict',
                                max_age=LIFETIME, path='/')
            raise response
        if request.method == 'POST' and path == '/logout':
            await expire(token)
            response = web.HTTPSeeOther('/')
            response.set_cookie(COOKIE, '', secure=True, httponly=True, samesite='Strict', max_age=0, path='/')
            raise response
        if request.method not in ('GET', 'HEAD'):
            raise web.HTTPNotFound()
        if token not in sessions:
            if samples and path == '/voices':
                return web.Response(text=LOGIN.replace('MESSAGE', '').replace('action="/login"', 'action="/login?go=voices"'),
                                    content_type='text/html')
            if path == '/':
                return web.Response(text=LOGIN.replace('MESSAGE', ''), content_type='text/html')
            raise web.HTTPUnauthorized()
        if starter and path in ('/takes/hello', '/takes/intro'):
            body = await starter(path.split('/')[-1])
            if not body:
                raise web.HTTPNotFound()
            return web.Response(body=body, content_type='application/octet-stream')
        if path in ('/nunito.woff2', '/studio.css', '/character.js'):
            kind = {'/nunito.woff2': 'font/woff2', '/studio.css': 'text/css', '/character.js': 'text/javascript'}[path]
            return web.FileResponse(ROOT / path[1:], headers={'Content-Type': kind})
        if path in ('/', '/mic.js'):
            filename, content = ('index.html', 'text/html') if path == '/' else ('mic.js', 'text/javascript')
            return web.Response(text=(ROOT / filename).read_text(), content_type=content)
        if path == '/health':
            return web.json_response({**await health(), 'samples': bool(samples)})
        if samples and path == '/voices':
            page = (ROOT / 'voices.html').read_text()
            if all((Path(samples) / n).is_file() for n in ('mika.wav', 'caramel.wav')):
                page = page.replace('id="pair" hidden', 'id="pair"')
            return web.Response(text=page, content_type='text/html')
        if samples and re.fullmatch(r'/voice-samples/(?:(?:minggpu|qwenfast|qwenbase|kokoro|pocket|s2pro)[0-2]|mika|caramel)\.wav', path):
            sample = Path(samples) / Path(path).name
            if not sample.is_file() or sample.is_symlink():
                raise web.HTTPNotFound()
            return web.FileResponse(sample)
        if path != '/session' or request.method != 'GET':
            raise web.HTTPNotFound()
        if len(active) >= 4:
            raise web.HTTPServiceUnavailable()
        ws = web.WebSocketResponse(heartbeat=25, max_msg_size=2**18, compress=False)
        active[ws] = token
        try:
            await ws.prepare(request)
            await asyncio.wait_for(session(Socket(ws), public=True), max(0, sessions.get(token, 0) - monotonic()))
        except (ConnectionError, asyncio.TimeoutError):
            await ws.close()
        finally:
            active.pop(ws, None)
        return ws

    app = web.Application(client_max_size=2048)
    app.on_response_prepare.append(headers)
    app.router.add_route('*', '/{path:.*}', handle)
    runner = web.AppRunner(app, access_log=None)
    await runner.setup()
    await web.TCPSite(runner, '127.0.0.1', int(os.environ.get('SOLER_PUBLIC_PORT', '8790'))).start()
    return runner
