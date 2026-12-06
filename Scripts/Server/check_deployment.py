#!/usr/bin/env python3
"""Root-only integration check: TLS login and forced IRC disconnection, without email."""
import base64
import http.client
import json
import secrets
import socket
import ssl
import sys
import time

sys.path.insert(0, "/opt/wod-api")
import accounts_api as api


def main():
    name = "SecurityCheck"
    device = secrets.token_hex(32)
    password = secrets.token_urlsafe(24)
    context = ssl.create_default_context()
    connection = None
    created = False

    def post(path, body):
        client = http.client.HTTPSConnection("1.13.193.56", context=context, timeout=12)
        # Connect to loopback, while validating the publicly issued IP certificate normally.
        client._create_connection = lambda address, timeout, source_address: socket.create_connection(("127.0.0.1", 443), timeout)
        try:
            client.request("POST", "/api" + path, json.dumps(body), {"Content-Type": "application/json"})
            response = client.getresponse()
            return response.status, json.loads(response.read())
        finally:
            client.close()

    try:
        with api.db() as conn:
            if api.account(conn, name):
                raise RuntimeError("The dedicated test account name is already used")
            conn.execute("INSERT INTO accounts(username,email,pass_hash,created_at,hwid,reg_ip) VALUES(?,?,?,?,?,?)",
                         (name, "security-check@example.invalid", api.make_hash(password), api.now(), device, "127.0.0.1"))
            conn.execute("INSERT INTO hwid_used VALUES(?,?,?)", (device, name, api.now()))
        created = True
        status, result = post("/login", {"account": name, "password": password, "hwid": device})
        assert status == 200, ("HTTPS login", status)
        token = result["token"]
        print("HTTPS login verified")
        assert post("/session/info", {"token": token})[0] == 400
        print("Missing-device session rejected")
        connection = context.wrap_socket(socket.create_connection(("127.0.0.1", 7000), timeout=12), server_hostname="1.13.193.56")
        connection.settimeout(12)
        buffer = b""

        def send(line):
            connection.sendall((line + "\r\n").encode())

        def until(needle):
            nonlocal buffer
            deadline = time.time() + 12
            while time.time() < deadline:
                while b"\r\n" in buffer:
                    raw, buffer = buffer.split(b"\r\n", 1)
                    line = raw.decode(errors="replace")
                    if line.startswith("PING "):
                        send("PONG " + line[5:])
                    if needle in line:
                        return
                    if " 904 " in line or " 905 " in line:
                        raise RuntimeError("SASL rejected")
                chunk = connection.recv(8192)
                if not chunk:
                    raise RuntimeError("IRC closed before the expected response")
                buffer += chunk
            raise TimeoutError("IRC response was not received")

        send("CAP REQ :sasl")
        until(" ACK ")
        send("AUTHENTICATE PLAIN")
        until("AUTHENTICATE +")
        payload = base64.b64encode(("\0" + name + "\0" + token + "." + device).encode()).decode()
        send("AUTHENTICATE " + payload)
        until(" 903 ")
        send("CAP END")
        send("USER SecurityCheck 0 * :Security integration check")
        send("NICK " + name)
        until(" 001 ")
        print("TLS SASL authentication verified")
        assert post("/logout", {"token": token, "hwid": device})[0] == 200
        until("ERROR ")
        print("Server logout and active IRC disconnection verified")
    finally:
        if connection:
            connection.close()
        if created:
            with api.db() as conn:
                conn.execute("DELETE FROM tokens WHERE account=?", (name,))
                conn.execute("DELETE FROM hwid_used WHERE username=?", (name,))
                conn.execute("DELETE FROM accounts WHERE username=?", (name,))
                conn.execute("DELETE FROM disconnect_queue WHERE account=?", (name,))
            print("Temporary API test account and sessions removed")


if __name__ == "__main__":
    main()
