#!/usr/bin/env python3
r"""
Light Orbs LAN smoke test - run on a PC on the SAME Wi-Fi as the Quest (Windows/macOS/Linux, Python 3.8+, stdlib only).

Checks that the home devices answer the exact protocols the Quest app uses.
Default is READ-ONLY: nothing changes state unless you pass an action flag (--roku-key, --color, --govee-on/off,
--deako-toggle, --deako-set).

Examples (Windows: use "py" instead of "python3"):
  py tools\lan_smoke_test.py --roku 192.0.2.126
  py tools\lan_smoke_test.py --roku 192.0.2.126 --roku-key VolumeMute
  py tools\lan_smoke_test.py --govee-scan
  py tools\lan_smoke_test.py --govee-ip 192.0.2.50 --status
  py tools\lan_smoke_test.py --govee-ip 192.0.2.50 --color 255,80,0
  py tools\lan_smoke_test.py --deako 192.0.2.60
  py tools\lan_smoke_test.py --deako-discover            (needs: py -m pip install zeroconf)
  py tools\lan_smoke_test.py --deako 192.0.2.60 --deako-toggle <uuid>
  py tools\lan_smoke_test.py --self-test                 (offline: runs everything against local fake devices)

Protocol sources:
  Govee LAN API   https://app-h5.govee.com/user-manual/wlan-guide
  Roku ECP        https://developer.roku.com/docs/developer-program/dev-tools/external-control-api.md
  Deako local API https://github.com/DeakoLights/local-integrations/blob/master/API.md (+ pydeako 0.6.0)
"""
import argparse
import json
import socket
import struct
import sys
import threading
import time
import urllib.error
import urllib.request
import uuid
import xml.etree.ElementTree as ET

# ----------------------------------------------------------------------------------------------
# Govee
GOVEE_MCAST = "239.255.255.250"
GOVEE_SCAN_PORT = 4001
GOVEE_RESP_PORT = 4002
GOVEE_CTRL_PORT = 4003


def govee_msg(cmd, data=None):
    return json.dumps({"msg": {"cmd": cmd, "data": data if data is not None else {}}}, separators=(",", ":"))


def govee_scan_msg():
    return govee_msg("scan", {"account_topic": "reserve"})


def govee_turn_msg(on):
    return govee_msg("turn", {"value": 1 if on else 0})


def govee_brightness_msg(pct):
    return govee_msg("brightness", {"value": max(1, min(100, int(pct)))})


def govee_color_msg(r, g, b, kelvin=0):
    k = 0 if kelvin <= 0 else max(2000, min(9000, int(kelvin)))
    return govee_msg("colorwc", {"color": {"r": int(r), "g": int(g), "b": int(b)}, "colorTemInKelvin": k})


def parse_govee(data):
    try:
        m = json.loads(data.decode("utf-8", "replace"))["msg"]
        return m.get("cmd"), m.get("data") or {}
    except Exception:
        return None, None


def open_govee_listener(port=GOVEE_RESP_PORT, bind_ip=""):
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM, socket.IPPROTO_UDP)
    s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    s.bind((bind_ip, port))
    try:
        mreq = struct.pack("4s4s", socket.inet_aton(GOVEE_MCAST), socket.inet_aton("0.0.0.0"))
        s.setsockopt(socket.IPPROTO_IP, socket.IP_ADD_MEMBERSHIP, mreq)
    except OSError:
        pass  # unicast replies still work
    return s


def govee_scan(timeout=3.0, target=(GOVEE_MCAST, GOVEE_SCAN_PORT), listen_port=GOVEE_RESP_PORT):
    rx = open_govee_listener(listen_port)
    rx.settimeout(0.25)
    tx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM, socket.IPPROTO_UDP)
    tx.setsockopt(socket.IPPROTO_IP, socket.IP_MULTICAST_TTL, 2)
    found = {}
    try:
        tx.sendto(govee_scan_msg().encode(), target)
        end = time.time() + timeout
        while time.time() < end:
            try:
                data, addr = rx.recvfrom(4096)
            except socket.timeout:
                continue
            cmd, d = parse_govee(data)
            if cmd == "scan" and d.get("ip"):
                found[d.get("device") or d["ip"]] = d
    finally:
        rx.close()
        tx.close()
    return list(found.values())


def govee_send(ip, payload, port=GOVEE_CTRL_PORT):
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    try:
        s.sendto(payload.encode(), (ip, port))
    finally:
        s.close()


def govee_status(ip, timeout=2.0, port=GOVEE_CTRL_PORT, listen_port=GOVEE_RESP_PORT):
    rx = open_govee_listener(listen_port)
    rx.settimeout(0.25)
    try:
        govee_send(ip, govee_msg("devStatus"), port)
        end = time.time() + timeout
        while time.time() < end:
            try:
                data, _ = rx.recvfrom(4096)
            except socket.timeout:
                continue
            cmd, d = parse_govee(data)
            if cmd == "devStatus" and "onOff" in d:
                return d
    finally:
        rx.close()
    return None


# ----------------------------------------------------------------------------------------------
# Roku
ROKU_KEYS = {
    "Home", "Rev", "Fwd", "Play", "Select", "Left", "Right", "Down", "Up", "Back", "InstantReplay", "Info",
    "Backspace", "Search", "Enter", "VolumeDown", "VolumeUp", "VolumeMute", "PowerOff", "PowerOn", "Power",
    "ChannelUp", "ChannelDown", "InputTuner", "InputHDMI1", "InputHDMI2", "InputHDMI3", "InputHDMI4", "InputAV1",
    "FindRemote",
}


def roku_device_info(host, port=8060, timeout=3):
    with urllib.request.urlopen("http://%s:%d/query/device-info" % (host, port), timeout=timeout) as r:
        root = ET.fromstring(r.read())
    return {child.tag: (child.text or "").strip() for child in root}


def roku_keypress(host, key, port=8060, timeout=3):
    if key not in ROKU_KEYS:
        raise ValueError("Unknown Roku key %r. Known: %s" % (key, ", ".join(sorted(ROKU_KEYS))))
    req = urllib.request.Request("http://%s:%d/keypress/%s" % (host, port, key), data=b"", method="POST")
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return r.status


# ----------------------------------------------------------------------------------------------
# Deako
DEAKO_PORT = 23
DEAKO_MDNS = "_deako._tcp.local."


def deako_request(rtype, src="light_orbs_smoke", data=None, tx=None):
    m = {"transactionId": tx or str(uuid.uuid4()), "type": rtype, "dst": "deako", "src": src}
    if data is not None:
        m["data"] = data
    return json.dumps(m, separators=(",", ":"))


def deako_control(target, power, dim=None, src="light_orbs_smoke"):
    state = {"power": bool(power)}
    if dim is not None:
        state["dim"] = max(0, min(100, int(dim)))
    return deako_request("CONTROL", src, {"target": target, "state": state})


class DeakoClient:
    def __init__(self, host, port=DEAKO_PORT, timeout=5.0):
        self.sock = socket.create_connection((host, port), timeout=timeout)
        self.sock.settimeout(0.3)
        self.buf = b""
        self.last_send = 0.0

    def send(self, line):
        wait = 0.8 - (time.time() - self.last_send)  # >= 800 ms between messages (API.md 1.1)
        if wait > 0:
            time.sleep(wait)
        self.sock.sendall((line + "\r\n").encode("utf-8"))
        self.last_send = time.time()

    def read_messages(self, until, stop=None):
        out = []
        while time.time() < until:
            try:
                chunk = self.sock.recv(4096)
                if not chunk:
                    break
                self.buf += chunk
            except socket.timeout:
                pass
            while b"\n" in self.buf:
                line, self.buf = self.buf.split(b"\n", 1)
                line = line.strip()
                if not line:
                    continue
                try:
                    out.append(json.loads(line.decode("utf-8")))
                except ValueError:
                    pass
            if stop and stop(out):
                break
        return out

    def list_devices(self, timeout=6.0):
        self.send(deako_request("DEVICE_LIST"))
        expected = [None]

        def done(msgs):
            for m in msgs:
                if m.get("type") == "DEVICE_LIST" and m.get("status") == "ok":
                    expected[0] = (m.get("data") or {}).get("number_of_devices")
            n = sum(1 for m in msgs if m.get("type") == "DEVICE_FOUND")
            return expected[0] is not None and n >= expected[0]

        msgs = self.read_messages(time.time() + timeout, done)
        return expected[0], [m["data"] for m in msgs if m.get("type") == "DEVICE_FOUND" and m.get("data")]

    def control(self, target, power, dim=None, timeout=4.0):
        self.send(deako_control(target, power, dim))
        return self.read_messages(time.time() + timeout,
                                  lambda ms: any(m.get("type") == "EVENT" and (m.get("data") or {}).get("target") == target for m in ms))

    def close(self):
        try:
            self.sock.close()
        except OSError:
            pass


def deako_discover(timeout=4.0):
    try:
        from zeroconf import ServiceBrowser, Zeroconf  # optional dependency
    except ImportError:
        print("  zeroconf not installed (py -m pip install zeroconf). Pass --deako <ip> instead.")
        return []
    found = []

    class L:
        def add_service(self, zc, t, name):
            info = zc.get_service_info(t, name)
            if info:
                for a in info.addresses:
                    found.append((socket.inet_ntoa(a), info.port, name))

        def update_service(self, *a):
            pass

        def remove_service(self, *a):
            pass

    zc = Zeroconf()
    try:
        ServiceBrowser(zc, DEAKO_MDNS, L())
        time.sleep(timeout)
    finally:
        zc.close()
    return found


# ----------------------------------------------------------------------------------------------
# CLI
def ok(msg):
    print("  [OK]  " + msg)


def fail(msg):
    print("  [FAIL] " + msg)


def run(args):
    failures = 0
    any_mode = False

    if args.roku:
        any_mode = True
        print("Roku ECP @ %s:%d" % (args.roku, args.roku_port))
        try:
            info = roku_device_info(args.roku, args.roku_port)
            ok("device-info: %s %s '%s' power-mode=%s" % (info.get("vendor-name"), info.get("model-name"),
                                                          info.get("user-device-name") or info.get("friendly-device-name"),
                                                          info.get("power-mode")))
            if info.get("is-tv") != "true":
                print("        note: is-tv is not true; is this the TV?")
        except urllib.error.HTTPError as e:
            failures += 1
            fail("HTTP %s. If 403: TV Settings > System > Advanced system settings > Control by mobile apps > Network access = Default/Permissive" % e.code)
        except Exception as e:
            failures += 1
            fail("no answer (%s). Check IP, same Wi-Fi, TV on or Fast TV start enabled." % e)
        if args.roku_key:
            try:
                st = roku_keypress(args.roku, args.roku_key, args.roku_port)
                ok("keypress %s -> HTTP %s" % (args.roku_key, st))
            except Exception as e:
                failures += 1
                fail("keypress %s: %s" % (args.roku_key, e))

    if args.govee_scan:
        any_mode = True
        print("Govee scan (multicast %s:%d, listening :%d)..." % (GOVEE_MCAST, GOVEE_SCAN_PORT, args.govee_listen_port))
        try:
            target = (args.govee_scan_target or GOVEE_MCAST, args.govee_scan_port)
            devs = govee_scan(args.timeout, target, args.govee_listen_port)
            if devs:
                for d in devs:
                    ok("%s  %s  ip=%s  wifi=%s" % (d.get("sku"), d.get("device"), d.get("ip"), d.get("wifiVersionSoft")))
            else:
                failures += 1
                fail("no replies. Turn on LAN Control per device in Govee Home; allow Python through Windows Firewall (UDP 4002); check AP isolation.")
        except OSError as e:
            failures += 1
            fail("socket error: %s (is another app using UDP 4002?)" % e)

    if args.govee_ip:
        any_mode = True
        print("Govee device @ %s" % args.govee_ip)
        if args.status or not (args.color or args.govee_on or args.govee_off or args.brightness):
            st = govee_status(args.govee_ip, args.timeout, args.govee_ctrl_port, args.govee_listen_port)
            if st:
                ok("devStatus: on=%s brightness=%s color=%s kelvin=%s" % (st.get("onOff"), st.get("brightness"), st.get("color"), st.get("colorTemInKelvin")))
            else:
                failures += 1
                fail("no devStatus reply")
        if args.govee_on or args.govee_off:
            govee_send(args.govee_ip, govee_turn_msg(bool(args.govee_on)), args.govee_ctrl_port)
            ok("sent turn %s" % ("on" if args.govee_on else "off"))
        if args.brightness:
            govee_send(args.govee_ip, govee_brightness_msg(args.brightness), args.govee_ctrl_port)
            ok("sent brightness %d" % args.brightness)
        if args.color:
            r, g, b = [max(0, min(255, int(x))) for x in args.color.split(",")]
            govee_send(args.govee_ip, govee_color_msg(r, g, b), args.govee_ctrl_port)
            ok("sent colorwc %d,%d,%d" % (r, g, b))

    deako_host = args.deako
    if args.deako_discover:
        any_mode = True
        print("Deako mDNS discovery (%s)..." % DEAKO_MDNS)
        hits = deako_discover(args.timeout)
        for ip, port, name in hits:
            ok("%s:%s  %s" % (ip, port, name))
        if hits and not deako_host:
            deako_host = hits[0][0]
        if not hits:
            print("  nothing found via mDNS")

    if deako_host:
        any_mode = True
        print("Deako bridge @ %s:%d" % (deako_host, args.deako_port))
        try:
            c = DeakoClient(deako_host, args.deako_port, args.timeout)
        except OSError as e:
            failures += 1
            fail("cannot connect: %s. Is a Deako switch online in the app, and is this its IP?" % e)
            c = None
        if c:
            try:
                n, devs = c.list_devices(max(args.timeout, 6))
                if n is None:
                    failures += 1
                    fail("no DEVICE_LIST response")
                else:
                    ok("bridge reports %s devices, received %d" % (n, len(devs)))
                for d in devs:
                    st = d.get("state") or {}
                    print("        %-24s uuid=%s caps=%s power=%s dim=%s" % (d.get("name"), d.get("uuid"), d.get("capabilities"), st.get("power"), st.get("dim")))
                if args.deako_toggle or args.deako_set:
                    target = args.deako_toggle or args.deako_set[0]
                    cur = next((d for d in devs if d.get("uuid") == target), None)
                    if args.deako_toggle:
                        power = not bool(((cur or {}).get("state") or {}).get("power"))
                        dim = None
                    else:
                        power = args.deako_set[1].lower() in ("1", "on", "true")
                        dim = int(args.deako_set[2]) if len(args.deako_set) > 2 else None
                    msgs = c.control(target, power, dim)
                    resp = next((m for m in msgs if m.get("type") == "CONTROL"), None)
                    if resp and resp.get("status") == "ok":
                        ok("CONTROL %s power=%s dim=%s accepted" % (target, power, dim))
                    else:
                        failures += 1
                        fail("CONTROL response: %s" % resp)
            finally:
                c.close()

    if not any_mode:
        print("Nothing to do. See --help (try --roku 192.0.2.126 --govee-scan --deako <ip>).")
        return 2
    print("\nDone: %s" % ("all checks passed" if failures == 0 else "%d check(s) failed" % failures))
    return 0 if failures == 0 else 1


def build_parser():
    p = argparse.ArgumentParser(description="Light Orbs LAN smoke test (read-only unless an action flag is given).")
    p.add_argument("--timeout", type=float, default=3.0)
    g = p.add_argument_group("Roku")
    g.add_argument("--roku", metavar="IP")
    g.add_argument("--roku-port", type=int, default=8060)
    g.add_argument("--roku-key", metavar="KEY", help="ACTION: send one ECP key, e.g. VolumeMute, Home, PowerOn")
    g = p.add_argument_group("Govee")
    g.add_argument("--govee-scan", action="store_true")
    g.add_argument("--govee-ip", metavar="IP")
    g.add_argument("--status", action="store_true", help="query devStatus (default when no action given)")
    g.add_argument("--color", metavar="R,G,B", help="ACTION: set color")
    g.add_argument("--brightness", type=int, metavar="1-100", help="ACTION: set brightness")
    g.add_argument("--govee-on", action="store_true", help="ACTION")
    g.add_argument("--govee-off", action="store_true", help="ACTION")
    g.add_argument("--govee-scan-target", help=argparse.SUPPRESS)
    g.add_argument("--govee-scan-port", type=int, default=GOVEE_SCAN_PORT, help=argparse.SUPPRESS)
    g.add_argument("--govee-ctrl-port", type=int, default=GOVEE_CTRL_PORT, help=argparse.SUPPRESS)
    g.add_argument("--govee-listen-port", type=int, default=GOVEE_RESP_PORT, help=argparse.SUPPRESS)
    g = p.add_argument_group("Deako")
    g.add_argument("--deako", metavar="HOST")
    g.add_argument("--deako-port", type=int, default=DEAKO_PORT)
    g.add_argument("--deako-discover", action="store_true", help="find the bridge via mDNS (needs zeroconf)")
    g.add_argument("--deako-toggle", metavar="UUID", help="ACTION: flip one switch")
    g.add_argument("--deako-set", nargs="+", metavar=("UUID", "ON|OFF"), help="ACTION: UUID on|off [dim 0-100]")
    p.add_argument("--self-test", action="store_true", help="run against built-in fake devices on 127.0.0.1")
    return p


# ----------------------------------------------------------------------------------------------
# Self test with fake local devices
def _free_port(kind=socket.SOCK_STREAM):
    s = socket.socket(socket.AF_INET, kind)
    s.bind(("127.0.0.1", 0))
    port = s.getsockname()[1]
    s.close()
    return port


def self_test():
    import http.server

    results = []

    def check(name, cond):
        results.append((name, bool(cond)))
        print("  [%s] %s" % ("PASS" if cond else "FAIL", name))

    # Fake Roku
    seen = {"posts": []}

    class RokuHandler(http.server.BaseHTTPRequestHandler):
        def do_GET(self):
            if self.path == "/query/device-info":
                body = (b'<?xml version="1.0" encoding="UTF-8" ?><device-info><vendor-name>Hisense</vendor-name>'
                        b'<model-name>65R6</model-name><is-tv>true</is-tv><user-device-name>Living Room TV</user-device-name>'
                        b'<power-mode>PowerOn</power-mode></device-info>')
                self.send_response(200)
                self.send_header("Content-Type", "text/xml")
                self.send_header("Content-Length", str(len(body)))
                self.end_headers()
                self.wfile.write(body)
            else:
                self.send_response(404)
                self.end_headers()

        def do_POST(self):
            n = int(self.headers.get("Content-Length") or 0)
            seen["posts"].append((self.path, self.rfile.read(n)))
            self.send_response(200)
            self.send_header("Content-Length", "0")
            self.end_headers()

        def log_message(self, *a):
            pass

    roku_srv = http.server.HTTPServer(("127.0.0.1", 0), RokuHandler)
    threading.Thread(target=roku_srv.serve_forever, daemon=True).start()
    rport = roku_srv.server_address[1]

    # Fake Govee: scan listener + control listener (replies to client's listen port)
    listen_port = _free_port(socket.SOCK_DGRAM)
    scan_port = _free_port(socket.SOCK_DGRAM)
    ctrl_port = _free_port(socket.SOCK_DGRAM)
    govee_got = []

    def fake_govee(port, kind):
        s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        s.bind(("127.0.0.1", port))
        s.settimeout(0.2)
        end = time.time() + 30
        while time.time() < end:
            try:
                data, addr = s.recvfrom(4096)
            except socket.timeout:
                continue
            cmd, d = parse_govee(data)
            govee_got.append((cmd, d))
            reply = None
            if kind == "scan" and cmd == "scan" and d.get("account_topic") == "reserve":
                reply = {"msg": {"cmd": "scan", "data": {"ip": "127.0.0.1", "device": "AA:BB:CC:DD:EE:FF:00:11", "sku": "H6199",
                                                         "bleVersionHard": "3.01.01", "bleVersionSoft": "1.03.01",
                                                         "wifiVersionHard": "1.00.10", "wifiVersionSoft": "1.02.03"}}}
            elif kind == "ctrl" and cmd == "devStatus":
                reply = {"msg": {"cmd": "devStatus", "data": {"onOff": 1, "brightness": 40, "color": {"r": 255, "g": 80, "b": 0}, "colorTemInKelvin": 0}}}
            if reply:
                s.sendto(json.dumps(reply).encode(), ("127.0.0.1", listen_port))

    threading.Thread(target=fake_govee, args=(scan_port, "scan"), daemon=True).start()
    threading.Thread(target=fake_govee, args=(ctrl_port, "ctrl"), daemon=True).start()

    # Fake Deako bridge
    deako_srv = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    deako_srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    deako_srv.bind(("127.0.0.1", 0))
    deako_srv.listen(5)
    dport = deako_srv.getsockname()[1]
    deako_rx = []
    state = {"k1": {"power": True, "dim": 50}, "p1": {"power": False}}

    def deako_conn(conn):
        buf = b""
        conn.settimeout(10)
        try:
            while True:
                chunk = conn.recv(4096)
                if not chunk:
                    return
                buf += chunk
                while b"\r\n" in buf:
                    line, buf = buf.split(b"\r\n", 1)
                    m = json.loads(line)
                    deako_rx.append((time.time(), m))
                    out = []
                    base = {"transactionId": m["transactionId"], "type": m["type"], "dst": m["src"], "src": "deako", "timestamp": 1, "status": "ok"}
                    if m["type"] == "DEVICE_LIST":
                        out.append(dict(base, data={"number_of_devices": 2}))
                        out.append({"type": "DEVICE_FOUND", "src": "deako", "timestamp": 1, "data": {"name": "Kitchen", "uuid": "k1", "capabilities": "power+dim", "state": state["k1"]}})
                        out.append({"type": "DEVICE_FOUND", "src": "deako", "timestamp": 1, "data": {"name": "Porch", "uuid": "p1", "capabilities": "power", "state": state["p1"]}})
                    elif m["type"] == "CONTROL":
                        t = m["data"]["target"]
                        state[t] = m["data"]["state"]
                        out.append(base)
                        out.append({"type": "EVENT", "src": "deako", "timestamp": 1, "data": {"eventType": "DEVICE_STATE_CHANGE", "target": t, "state": state[t]}})
                    for o in out:
                        conn.sendall((json.dumps(o) + "\r\n").encode())
        except (OSError, ValueError):
            return
        finally:
            conn.close()

    def deako_accept():
        while True:
            try:
                c, _ = deako_srv.accept()
            except OSError:
                return
            threading.Thread(target=deako_conn, args=(c,), daemon=True).start()

    threading.Thread(target=deako_accept, daemon=True).start()

    print("Self-test: message builders")
    check("govee scan JSON matches spec", govee_scan_msg() == '{"msg":{"cmd":"scan","data":{"account_topic":"reserve"}}}')
    check("govee brightness clamps", json.loads(govee_brightness_msg(0))["msg"]["data"]["value"] == 1)
    check("govee color RGB mode kelvin=0", json.loads(govee_color_msg(1, 2, 3))["msg"]["data"]["colorTemInKelvin"] == 0)
    check("deako control omits dim when None", "dim" not in json.loads(deako_control("u", True))["data"]["state"])
    check("deako request dst=deako", json.loads(deako_request("DEVICE_LIST"))["dst"] == "deako")
    try:
        roku_keypress("127.0.0.1", "Nuke", rport)
        check("roku rejects unknown key", False)
    except ValueError:
        check("roku rejects unknown key", True)

    print("Self-test: CLI against fakes (read-only default)")
    p = build_parser()
    rc = run(p.parse_args(["--roku", "127.0.0.1", "--roku-port", str(rport)]))
    check("roku device-info read-only rc=0", rc == 0)
    check("read-only mode sent no keypress", seen["posts"] == [])
    rc = run(p.parse_args(["--roku", "127.0.0.1", "--roku-port", str(rport), "--roku-key", "VolumeMute"]))
    check("roku keypress rc=0", rc == 0)
    check("roku got empty POST /keypress/VolumeMute", seen["posts"] == [("/keypress/VolumeMute", b"")])

    rc = run(p.parse_args(["--govee-scan", "--govee-scan-target", "127.0.0.1", "--govee-scan-port", str(scan_port),
                           "--govee-listen-port", str(listen_port), "--timeout", "1.5"]))
    check("govee scan found fake device rc=0", rc == 0)
    n_before = len(govee_got)
    rc = run(p.parse_args(["--govee-ip", "127.0.0.1", "--govee-ctrl-port", str(ctrl_port), "--govee-listen-port", str(listen_port), "--timeout", "1.5"]))
    check("govee devStatus rc=0", rc == 0)
    check("govee read-only sent only devStatus", [c for c, _ in govee_got[n_before:]] == ["devStatus"])
    rc = run(p.parse_args(["--govee-ip", "127.0.0.1", "--govee-ctrl-port", str(ctrl_port), "--govee-listen-port", str(listen_port), "--color", "10,20,30"]))
    time.sleep(0.3)
    check("govee color command delivered", govee_got[-1] == ("colorwc", {"color": {"r": 10, "g": 20, "b": 30}, "colorTemInKelvin": 0}))

    rc = run(p.parse_args(["--deako", "127.0.0.1", "--deako-port", str(dport), "--timeout", "2"]))
    check("deako list rc=0", rc == 0)
    check("deako read-only sent only DEVICE_LIST", [m["type"] for _, m in deako_rx] == ["DEVICE_LIST"])
    deako_rx.clear()
    rc = run(p.parse_args(["--deako", "127.0.0.1", "--deako-port", str(dport), "--deako-toggle", "p1", "--timeout", "2"]))
    check("deako toggle rc=0", rc == 0)
    check("deako toggle flipped porch on", state["p1"].get("power") is True)
    times = [t for t, _ in deako_rx]
    check("deako commands >= 800 ms apart", len(times) == 2 and times[1] - times[0] >= 0.79)

    roku_srv.shutdown()
    deako_srv.close()
    passed = sum(1 for _, okk in results if okk)
    print("\nSelf-test: %d/%d passed" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    a = build_parser().parse_args()
    sys.exit(self_test() if a.self_test else run(a))
