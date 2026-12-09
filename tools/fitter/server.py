"""Armor fitter for Company Armor (built 2026-12-09): a page outside the game for fitting each armor piece to the
player's bones by hand. Runs on a home PC, reached over Tailscale; its own server and port.

Run:   pythonw server.py            (listens on 127.0.0.1:8596 only)
Then:  tailscale serve --bg --https=8444 http://127.0.0.1:8596   (once)
Page:  https://<machine>.<tailnet>.ts.net:8444/

Only the Tailscale logins in config.json (not in git) get in: Tailscale Serve adds a Tailscale-User-Login header.
Files:
  index.html                the page
  data/                     fitdata.json + body*.mesh/png (the game's own player model, dumped by the mod's Debug
                            preview with --armor-fitdump: private, never published) and the pieces (*.mesh, *.png)
  saves/fits-edit.json      what the page saved last (it reopens from this), plus fits.txt for the mod
  saves/old/                every earlier save, timestamped
"""
import datetime as dt
import json
import mimetypes
import shutil
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

HERE = Path(__file__).resolve().parent
DATA, SAVES = HERE / "data", HERE / "saves"
CONFIG = json.loads((HERE / "config.json").read_text(encoding="utf-8"))
ALLOWED = {x.lower() for x in CONFIG["allowed_logins"]}
PORT = CONFIG.get("port", 8596)
MAX_BODY = 2 * 1024 * 1024
mimetypes.add_type("application/octet-stream", ".mesh")


class H(BaseHTTPRequestHandler):
    server_version = "armor-fitter"

    def log_message(self, *a):
        pass

    def send(self, code, body, ctype="application/json; charset=utf-8"):
        b = body if isinstance(body, bytes) else body.encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", ctype)
        self.send_header("Content-Length", str(len(b)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(b)

    def allowed(self):
        if self.headers.get("Tailscale-User-Login", "").lower() in ALLOWED:
            return True
        self.send(403, "Not for you, sorry.", "text/plain; charset=utf-8")
        return False

    def do_GET(self):
        if not self.allowed():
            return
        path = self.path.split("?")[0]
        if path in ("/", "/index.html"):
            return self.send(200, (HERE / "index.html").read_bytes(), "text/html; charset=utf-8")
        if path == "/api/fits":
            f = SAVES / "fits-edit.json"
            return self.send(200, f.read_bytes() if f.exists() else b"null")
        if path.startswith("/data/"):
            name = path[len("/data/"):]
            f = (DATA / name).resolve()
            if f.parent != DATA.resolve() or not f.is_file():
                return self.send(404, "no such file", "text/plain; charset=utf-8")
            return self.send(200, f.read_bytes(), mimetypes.guess_type(f.name)[0] or "application/octet-stream")
        self.send(404, "no such page", "text/plain; charset=utf-8")

    def do_PUT(self):
        if not self.allowed():
            return
        if self.path.split("?")[0] != "/api/fits":
            return self.send(404, '{"error":"no such api"}')
        n = int(self.headers.get("Content-Length") or 0)
        if n <= 0 or n > MAX_BODY:
            return self.send(413, '{"error":"too big"}')
        try:
            body = json.loads(self.rfile.read(n).decode("utf-8"))
            edit, txt = body["edit"], body["txt"]
            assert isinstance(edit, dict) and isinstance(txt, str)
        except Exception:
            return self.send(400, '{"error":"bad request"}')
        SAVES.mkdir(exist_ok=True)
        (SAVES / "old").mkdir(exist_ok=True)
        stamp = dt.datetime.now().strftime("%Y-%m-%d--%H-%M-%S")
        for name in ("fits-edit.json", "fits.txt"):
            if (SAVES / name).exists():
                shutil.copy2(SAVES / name, SAVES / "old" / f"{stamp}-{name}")
        (SAVES / "fits-edit.json").write_text(json.dumps(edit, indent=1), encoding="utf-8")
        (SAVES / "fits.txt").write_text(txt, encoding="utf-8")
        self.send(200, json.dumps({"saved": stamp}))


if __name__ == "__main__":
    ThreadingHTTPServer(("127.0.0.1", PORT), H).serve_forever()
