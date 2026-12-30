"""Check the packaged helper without reaching any external service."""
from http.server import BaseHTTPRequestHandler, HTTPServer
import json
import subprocess
from threading import Thread

class Handler(BaseHTTPRequestHandler):
    def do_POST(self):
        payload = self.rfile.read(int(self.headers['Content-Length']))
        if self.headers.get_content_type() == 'application/json':
            assert json.loads(payload)['text'] == 'Hello!'
        else:
            assert payload == b'Hello!'
        self.send_response(302 if self.path == '/redirect' else 200)
        if self.path == '/redirect':
            self.send_header('Location', '/unexpected')
        self.end_headers()
        self.wfile.write(b'{"translation":"OK"}')

def request(endpoint, plain=False):
    profile = dict(name='Test', endpoint=endpoint, key='', headers='', enabled=True,
                   body='{{text}}' if plain else '{"text":"{{text}}"}', path='translation',
                   sourcePath='', target='auto', allowHTTP=False, plain=plain)
    payload = json.dumps(dict(profile=profile, text='Hello!')).encode()
    return json.loads(subprocess.check_output(
        ['build/Chark Gestures.app/Contents/MacOS/HTTPTranslation'], input=payload, timeout=10))

with HTTPServer(('127.0.0.1', 0), Handler) as server:
    Thread(target=server.serve_forever, daemon=True).start()
    base = f'http://127.0.0.1:{server.server_port}'
    assert '明文' in request('http://example.invalid/translate')['error']
    assert 'HTTP' in request('https://example.invalid/translate')['error']
    for plain in [True, False]:
        assert request(base, plain)['result']['text'] == 'OK'
    assert '重定向' in request(base + '/redirect')['result']['error']
    server.shutdown()
print('Packaged HTTP translation checks passed')
