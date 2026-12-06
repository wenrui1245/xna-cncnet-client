"""Loopback-only service bot: presence and privileged session disconnection."""
import base64
import logging
import re
import socket
import threading
import time


class IrcBridge:
    def __init__(self, token, oper_password):
        self.token = token
        self.oper_password = oper_password
        self.lock = threading.Lock()
        self.sock = None
        self.ready = False
        self.names = set()

    def send(self, line):
        # Authentication commands must never be logged, even at debug level.
        self.sock.sendall((line + "\r\n").encode())

    def player_count(self):
        with self.lock:
            return len(self.names - {"wodstat"}) if self.ready else -1

    def disconnect(self, name):
        if not re.fullmatch(r"[A-Za-z][A-Za-z0-9_]{2,31}", name) or name.lower() == "wodstat":
            return True
        with self.lock:
            if not self.ready or self.sock is None:
                return False
            try:
                self.send("KILL " + name + " :Account session revoked")
                return True
            except OSError:
                return False

    def run(self):
        while True:
            try:
                with socket.create_connection(("127.0.0.1", 6667), timeout=15) as sock:
                    sock.settimeout(120)
                    with self.lock:
                        self.sock = sock
                        self.ready = False
                        self.names.clear()
                        self.send("CAP REQ :sasl")
                    buffer = b""
                    while True:
                        packet = sock.recv(8192)
                        if not packet:
                            raise ConnectionError()
                        buffer += packet
                        if len(buffer) > 65536:
                            raise ConnectionError()
                        while b"\r\n" in buffer:
                            raw, buffer = buffer.split(b"\r\n", 1)
                            line = raw.decode("utf-8", "replace")
                            with self.lock:
                                self.handle(line)
            except (OSError, ConnectionError):
                logging.warning("IRC service connection unavailable; retrying")
            finally:
                with self.lock:
                    self.ready = False
                    self.sock = None
            time.sleep(5)

    def handle(self, line):
        if line.startswith("PING "):
            self.send("PONG " + line[5:])
            return
        parts = line.split(" ")
        command = parts[1] if line.startswith(":") and len(parts) > 1 else parts[0]
        if command == "CAP" and " ACK " in line:
            self.send("AUTHENTICATE PLAIN")
        elif line.endswith("AUTHENTICATE +"):
            self.send("AUTHENTICATE " + base64.b64encode(("\0wodstat\0" + self.token).encode()).decode())
        elif command == "903":
            self.send("CAP END")
            self.send("NICK wodstat")
            self.send("USER wodstat 0 * :War of Dawn service")
        elif command == "001":
            self.send("OPER wodservice " + self.oper_password)
        elif command == "381":
            self.ready = True
            self.send("JOIN #cncnet-wod")
            self.send("JOIN #cncnet-wod-games")
        elif command in ("904", "905", "464", "491"):
            raise ConnectionError()
        elif command == "366" and "#cncnet-wod" in line:
            self.send("PRIVMSG ChanServ :REGISTER #cncnet-wod")
            self.send("PRIVMSG ChanServ :REGISTER #cncnet-wod-games")
        elif command == "353" and len(parts) > 5 and parts[4].lower() == "#cncnet-wod":
            self.names.update(n.lstrip(":~&@%+").lower() for n in parts[5:])
        elif line.startswith(":"):
            nick = parts[0][1:].split("!")[0].lower()
            if command == "JOIN" and parts[-1].lstrip(":").lower() == "#cncnet-wod":
                self.names.add(nick)
            elif command in ("QUIT", "PART"):
                self.names.discard(nick)
            elif command == "KICK" and len(parts) > 3 and parts[2].lower() == "#cncnet-wod":
                self.names.discard(parts[3].lower())
            elif command == "NICK" and nick in self.names:
                self.names.discard(nick)
                self.names.add(parts[-1].lstrip(":").lower())
