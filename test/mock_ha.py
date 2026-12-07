"""Nachgebautes Home Assistant (nur Standardbibliothek) zum Testen ohne echte Anmeldung.
Start: py test/mock_ha.py [port]   Gueltiges Token: test-token   Browser-Anmeldung wird sofort bestaetigt."""
import base64, colorsys, hashlib, json, math, socketserver, struct, sys, threading, time, zlib
from http.server import BaseHTTPRequestHandler
from urllib.parse import parse_qs, urlparse


def e(s, unit=None, name=None):
    a = {}
    if unit: a["unit_of_measurement"] = unit
    if name: a["friendly_name"] = name
    return {"s": s, "a": a}


S = {
    "sensor.temperatur_in_der_wohnung": e("22.57", "°C", "Temperatur in der Wohnung"),
    "sensor.openweathermap_temperature": e("-1.83", "°C", "OpenWeatherMap Temperatur"),
    "sensor.alpstuga_air_quality_monitor_kohlendioxid": e("1676.0", "ppm", "CO2"),
    "sensor.strombezug_vom_netz_watt": e("150.882", "W", "Strombezug"),
    "sensor.solar_leistung_watt": e("0.0", "W", "Solar"),
    "sensor.balkonkraftwerk_kwh_tag": e("0.418035", "kWh", "Balkonkraftwerk kWh Tag"),
    "sensor.temperatur_schlafzimmer_temperature": e("21.7", "°C", "Schlafzimmer"),
    "sensor.temperatur_bad_temperature": e("22.7", "°C", "Bad"),
    "sensor.temperatur_wintergarten_temperature": e("14.9", "°C", "Wintergarten"),
    "light.ambientelicht": e("on", None, "Ambientelicht"),
    "light.wand": e("on", None, "Wand"),
    "light.defekt": e("off", None, "Defekt"),  # lehnt jeden Befehl ab
    "light.regal": e("unavailable", None, "Regal"),
    "light.kuche_deckenlicht": e("off", None, "Küche Deckenlicht"),
    "climate.bad": {"s": "heat", "a": {"friendly_name": "Bad Heizung", "current_temperature": 22.7, "temperature": 21}},
    "binary_sensor.tuer": {"s": "on", "a": {"friendly_name": "Tür", "device_class": "door"}},
    "sensor.waschmaschine_power": e("1840", "W", "Waschmaschine Leistung"),
}


S["climate.bad"]["a"].update(target_temp_step=0.5, min_temp=5, max_temp=30, hvac_modes=["off", "heat", "auto"])
for _i in ("light.wand", "light.ambientelicht"):
    S[_i]["a"].update(supported_color_modes=["color_temp", "xy"], brightness=128, color_mode="xy", hs_color=[48.4, 78.8], rgb_color=[255, 216, 54], min_color_temp_kelvin=2000, max_color_temp_kelvin=6666)
S["light.kuche_deckenlicht"]["a"]["supported_color_modes"] = ["onoff"]
for _i, _v in S.items():
    if _v["a"].get("unit_of_measurement") and _i != "sensor.temperatur_bad_temperature":
        _v["a"]["state_class"] = "measurement"
    _c = {"°C": "temperature", "W": "power", "ppm": "carbon_dioxide"}.get(_v["a"].get("unit_of_measurement"))
    if _c: _v["a"]["device_class"] = _c
# negativ = Einspeisung
S["sensor.netz_gesamt"] = {"s": "-370", "a": {"friendly_name": "Netz gesamt", "unit_of_measurement": "W", "device_class": "power"}}
S["sensor.einspeisung_kw"] = {"s": "0.4", "a": {"friendly_name": "Einspeisung", "unit_of_measurement": "kW", "device_class": "power"}}
S["weather.forecast_home"] = {"s": "cloudy", "a": {"friendly_name": "Forecast Home", "temperature": 3.4, "temperature_unit": "°C"}}
S["sensor.nas_cpu"] = {"s": "51", "a": {"friendly_name": "NAS CPU", "unit_of_measurement": "°C", "device_class": "temperature"}}
S["sensor.relais_temperatur"] = {"s": "44", "a": {"friendly_name": "Relais Temperatur", "unit_of_measurement": "°C", "device_class": "temperature"}}  # Diagnose
S["camera.test"] = {"s": "idle", "a": {"friendly_name": "Testkamera", "entity_picture": "/api/camera_proxy/camera.test?token=abc"}}
S["camera.kaputt"] = {"s": "idle", "a": {"friendly_name": "Kaputte Kamera", "entity_picture": "/api/camera_proxy/camera.kaputt?token=abc"}}
# meldet Video, kann es aber nicht starten
S["camera.ohne_video"] = {"s": "idle", "a": {"friendly_name": "Kamera ohne Video", "supported_features": 2, "entity_picture": "/api/camera_proxy/camera.ohne_video?token=abc"}}
S["binary_sensor.bewegung"] = {"s": "off", "a": {"friendly_name": "Bewegung", "device_class": "motion"}}


def dev(s, name, features=0, **a): return {"s": s, "a": dict(a, friendly_name=name, supported_features=features)}


S["cover.rollladen"] = dev("open", "Rollladen", 15, current_position=60)
S["cover.tor"] = dev("closed", "Tor", 11, device_class="garage")
S["fan.decke"] = dev("off", "Deckenventilator", 1 + 8, percentage=0, percentage_step=100 / 3, preset_mode="auto", preset_modes=["auto", "sleep", "natural_wind"])
S["scene.abend"] = e("2026-12-01T18:00:00+00:00", None, "Abend")
S["media_player.radio"] = dev("playing", "Radio", 1 + 4 + 32 + 128 + 256 + 16384, volume_level=0.35, media_title="Testlied", media_artist="Testband")
S["media_player.tv"] = dev("off", "Fernseher", 4 + 128 + 256)
S["lock.haustuer"] = dev("locked", "Haustür")
S["vacuum.robbi"] = dev("docked", "Robbi", 4 + 8 + 16 + 8192)
S["input_select.modus"] = dev("Tag", "Modus", options=["Tag", "Nacht", "Urlaub"])
S["input_number.grenze"] = dev("21.5", "Grenze", min=10, max=30, step=0.5, unit_of_measurement="°C")
S["number.leistung"] = dev("2500", "Leistung", min=0, max=10000, step=1, unit_of_measurement="W")
# Aktion -> neuer Zustand
TO = {"turn_on": "on", "turn_off": "off", "open_cover": "open", "close_cover": "closed", "stop_cover": "open", "lock": "locked", "unlock": "unlocked",
      "media_play": "playing", "media_pause": "paused", "media_next_track": "playing", "start": "cleaning", "pause": "paused", "return_to_base": "returning"}
CLIENTS = set()


def png():
    """640x360 mit wanderndem Balken, damit man das Erneuern sieht"""
    x0 = int(time.time() * 60) % 600
    row = b"\0" + b"".join(bytes((255, 180, 60)) if x0 <= x < x0 + 40 else bytes((30, 70 + x // 8, 120)) for x in range(640))
    c = lambda t, d: struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    return b"\x89PNG\r\n\x1a\n" + c(b"IHDR", struct.pack(">IIBBBBB", 640, 360, 8, 2, 0, 0, 0)) + c(b"IDAT", zlib.compress(row * 360)) + c(b"IEND", b"")


class H(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, f, *a): print(f % a, flush=True)

    def reply(self, code, body, **h):
        b = json.dumps(body).encode()
        self.send_response(code)
        for k, v in h.items(): self.send_header(k, v)
        self.send_header("Content-Length", str(len(b)))
        self.end_headers()
        self.wfile.write(b)

    def do_POST(self):
        raw = self.rfile.read(int(self.headers["Content-Length"])).decode()
        if self.path == "/api/mobile_app/registrations":
            ok = self.headers.get("Authorization") == "Bearer test-token"
            print("PC-Anmeldung", ok, raw, flush=True)
            return self.reply(201 if ok else 401, {"webhook_id": "hook1", "secret": None})
        if self.path.startswith("/api/webhook/"):
            print("PC", raw, flush=True)
            return self.reply(410 if self.server.gone else 200, {})
        f = parse_qs(raw)
        ok = f.get("code") == ["code1"] or f.get("refresh_token") == ["r1"]
        self.reply(200 if ok else 400, {"access_token": "test-token", "refresh_token": "r1"} if ok else {"error": "invalid_request"})

    def do_GET(self):
        u = urlparse(self.path)
        q = parse_qs(u.query)
        if u.path == "/auth/authorize":
            return self.reply(302, {}, Location=q["redirect_uri"][0] + "?code=code1&state=" + q["state"][0])
        if u.path in ("/api/camera_proxy/camera.test", "/api/camera_proxy/camera.ohne_video") and q.get("token") == ["abc"]:
            b = png()
            self.send_response(200)
            self.send_header("Content-Type", "image/png")
            self.send_header("Content-Length", str(len(b)))
            self.end_headers()
            return self.wfile.write(b)
        if u.path.startswith("/api/camera_proxy"):
            return self.reply(500, {})
        if u.path == "/test/push":  # /test/push?m={"message":"Hallo","data":{...}}
            m = json.loads(q["m"][0])
            m["hass_confirm_id"] = "c%d" % time.time_ns()
            c = self.server.push
            if c is None: return self.reply(500, "kein Kanal")
            c.tx({"id": c.push_id, "type": "event", "event": m})
            return self.reply(200, "ok")
        if u.path == "/test/old_energy":
            self.server.old_energy = True
            return self.reply(200, "ok")
        if u.path == "/test/gone":
            self.server.gone = True
            return self.reply(200, "ok")
        if u.path == "/test/set":  # /test/set?e=binary_sensor.bewegung&s=on
            i, v = q["e"][0], q["s"][0]
            S[i]["s"] = v
            for c in list(CLIENTS):
                try: c.ev({"c": {i: {"+": {"s": v}}}})
                except (OSError, ValueError): CLIENTS.discard(c)  # App wurde hart beendet
            return self.reply(200, "ok")
        if u.path == "/manifest.json":
            return self.reply(200, {"name": "Home Assistant"})
        if u.path != "/api/websocket":
            return self.reply(200, "mock")
        key = self.headers["Sec-WebSocket-Key"] + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"
        self.send_response(101)
        self.send_header("Upgrade", "websocket")
        self.send_header("Connection", "Upgrade")
        self.send_header("Sec-WebSocket-Accept", base64.b64encode(hashlib.sha1(key.encode()).digest()).decode())
        self.end_headers()
        self.close_connection = True
        self.lock = threading.Lock()
        self.tx({"type": "auth_required"})
        if self.rx()["access_token"] != "test-token":
            return self.tx({"type": "auth_invalid", "message": "x"})
        self.tx({"type": "auth_ok"})
        last = 0
        while True:
            m = self.rx()
            if m is None:
                CLIENTS.discard(self)
                return
            print("WS", json.dumps(m)[:160], flush=True)
            assert m["id"] > last, "IDs muessen steigen"
            last = m["id"]
            t = m["type"]
            if t == "ping":
                self.tx({"id": m["id"], "type": "pong"})
                continue
            if t == "camera/stream" or t == "call_service" and m["target"]["entity_id"] == "light.defekt":
                self.tx({"id": m["id"], "type": "result", "success": False, "error": {"code": "x", "message": "Testfehler"}})
                continue
            if t == "mobile_app/push_notification_channel":
                self.push_id, self.server.push = m["id"], self
            if t == "unsubscribe_events" and m["subscription"] == getattr(self, "push_id", None):
                self.server.push = None
            r = None
            now = time.time()
            if t == "recorder/statistics_during_period":
                n = 288 if m["period"] == "5minute" else 72
                r = {i: [{"start": int((now - 86400 + k * 86400 / n) * 1000), "end": 0, "mean": 20 + 5 * math.sin(k / n * 9)} for k in range(n)] for i in m["statistic_ids"]}
                if "change" in m.get("types", []):
                    r = {i: [{"start": 0, "end": 0, "change": {"sensor.solar_kwh": 1.5, "sensor.bezug_kwh": 2.25}[i]}] * 2 for i in m["statistic_ids"]}
            if t == "energy/get_prefs":
                r = {"energy_sources": [
                    {"type": "grid", "stat_energy_from": "sensor.bezug_kwh", "stat_energy_to": "sensor.zurueck_kwh", "stat_rate": "sensor.netz_gesamt"},
                    {"type": "solar", "stat_energy_from": "sensor.solar_kwh", "stat_rate": "sensor.solar_leistung_watt"}, {"type": "gas", "stat_energy_from": "sensor.gas"}]}
                if self.server.old_energy:  # Aufbau aelterer Versionen
                    r["energy_sources"][0] = {"type": "grid", "flow_from": [{"stat_energy_from": "sensor.bezug_kwh"}], "flow_to": [], "power": [{"stat_rate": "sensor.netz_gesamt"}]}
            if t == "history/history_during_period":
                r = {i: [{"s": "unavailable" if k == 5 else str(20 + k % 7), "lu": now - 86400 + k * 1700.5} for k in range(50)] for i in m["entity_ids"]}
            if t == "config/area_registry/list":
                r = [{"area_id": "kueche", "name": "Küche"}, {"area_id": "wohnen", "name": "Wohnzimmer"}]
            if t == "config/device_registry/list":
                r = [{"id": "d1", "area_id": "wohnen"}, {"id": "d2", "area_id": None}]
            if t == "config/entity_registry/list_for_display":
                r = {"entity_categories": {}, "entities": [{"ei": "light.wand", "di": "d1"}, {"ei": "light.ambientelicht", "di": "d1", "ai": "kueche"}, {"ei": "media_player.radio", "ai": "kueche"}, {"ei": "lock.haustuer", "di": "d2"}, {"ei": "sensor.temperatur_schlafzimmer_temperature", "ai": "wohnen"}, {"ei": "sensor.relais_temperatur", "ai": "wohnen", "ec": 1}]}
            if t == "get_states":
                r = [{"entity_id": i, "state": v["s"], "attributes": v["a"]} for i, v in S.items()]
            self.tx({"id": m["id"], "type": "result", "success": True, "result": r})
            if t == "subscribe_entities":
                self.sub = m["id"]
                CLIENTS.add(self)
                self.ev({"a": {i: S[i] for i in m["entity_ids"] if i in S}})
                threading.Thread(target=self.ticker, daemon=True).start()
            if t == "call_service":
                i = m["target"]["entity_id"]
                d = m.get("service_data", {})
                if m["service"] == "set_temperature":
                    S[i]["a"]["temperature"] = d["temperature"]
                elif m["service"] == "set_hvac_mode":
                    S[i]["s"] = d["hvac_mode"]
                elif m["service"] == "set_percentage":
                    S[i]["s"] = "on"
                    S[i]["a"]["percentage"] = d["percentage"]
                elif m["service"] == "set_preset_mode":
                    S[i]["a"]["preset_mode"] = d["preset_mode"]
                elif m["service"] == "toggle":
                    S[i]["s"] = "off" if S[i]["s"] == "on" else "on"
                elif m["service"] == "set_cover_position":
                    S[i]["a"]["current_position"] = d["position"]
                    S[i]["s"] = "open" if d["position"] else "closed"
                elif m["service"] == "volume_set":
                    S[i]["a"]["volume_level"] = d["volume_level"]
                elif m["service"] in ("select_option", "set_value"):
                    S[i]["s"] = str(d.get("option", d.get("value")))
                else:
                    S[i]["s"] = TO[m["service"]]
                    if "current_position" in S[i]["a"]: S[i]["a"]["current_position"] = {"open_cover": 100, "close_cover": 0}.get(m["service"], 60)
                if "brightness_pct" in d: S[i]["a"]["brightness"] = round(d["brightness_pct"] * 2.55)
                if "hs_color" in d:
                    h, s = d["hs_color"]
                    S[i]["a"].update(hs_color=[h, s], color_mode="xy", color_temp_kelvin=None, rgb_color=[round(c * 255) for c in colorsys.hsv_to_rgb(h / 360, s / 100, 1)])
                if "color_temp_kelvin" in d: S[i]["a"].update(color_temp_kelvin=d["color_temp_kelvin"], color_mode="color_temp", hs_color=[28, 55], rgb_color=[255, 180, 115])
                self.ev({"c": {i: {"+": {"s": S[i]["s"], "a": S[i]["a"]}}}})

    def ticker(self):
        w = 150
        try:
            while True:
                time.sleep(2)
                w = 1250 if w == 150 else 150
                self.ev({"c": {"sensor.strombezug_vom_netz_watt": {"+": {"s": str(w)}}}})
        except (OSError, ValueError):
            pass

    def ev(self, x): self.tx({"id": self.sub, "type": "event", "event": x})

    def tx(self, o):
        b = json.dumps(o).encode()
        n = len(b)
        h = bytes([0x81, n]) if n < 126 else bytes([0x81, 126]) + struct.pack(">H", n) if n < 65536 else bytes([0x81, 127]) + struct.pack(">Q", n)
        with self.lock:
            self.wfile.write(h + b)

    def rx(self):
        while True:
            h = self.rfile.read(2)
            if len(h) < 2 or h[0] & 15 == 8: return None
            n = h[1] & 127
            if n == 126: n = struct.unpack(">H", self.rfile.read(2))[0]
            k = self.rfile.read(4)
            d = bytes(c ^ k[i % 4] for i, c in enumerate(self.rfile.read(n)))
            if h[0] & 15 == 1: return json.loads(d)


socketserver.ThreadingTCPServer.allow_reuse_address = True
socketserver.ThreadingTCPServer.daemon_threads = True
socketserver.ThreadingTCPServer.gone = False
socketserver.ThreadingTCPServer.push = None
socketserver.ThreadingTCPServer.old_energy = False
socketserver.ThreadingTCPServer(("127.0.0.1", int(sys.argv[1]) if len(sys.argv) > 1 else 8199), H).serve_forever()
