"""Disposable loopback-only exercise. No persistence or request logging."""
from http.server import BaseHTTPRequestHandler, HTTPServer
import json


class PilotApi(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_POST(self):
        if self.path != "/items":
            self.send_error(404)
            return
        try:
            size = int(self.headers.get("Content-Length", "0"))
            if not 0 < size <= 4096:
                self.send_error(413)
                return
            payload = json.loads(self.rfile.read(size))
        except (ValueError, RecursionError):
            self.send_error(400)
            return
        valid = isinstance(payload, dict) and payload.get("name") == "sample"
        data = {"id": 7, "state": "ready"} if valid else {"error": "Expected name sample"}
        body = json.dumps(data).encode()
        self.send_response(201 if valid else 422)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)


if __name__ == "__main__":
    with HTTPServer(("127.0.0.1", 18765), PilotApi) as server:
        print("POST http://127.0.0.1:18765/items   Ctrl+C to stop")
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            pass
