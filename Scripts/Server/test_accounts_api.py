"""Security regressions use temporary databases and a stub mail transport."""
import contextlib
import hashlib
import io
import json
from pathlib import Path
import sqlite3
import tempfile
import unittest
from unittest.mock import patch

import accounts_api as api


class FakeBridge:
    def __init__(self):
        self.disconnected = []

    def disconnect(self, name):
        self.disconnected.append(name)
        return True


class AccountsSecurityTests(unittest.TestCase):
    def setUp(self):
        dns = patch.object(api.registration_mail, "accepts_mail", return_value=True)
        self.accepts_mail = dns.start()
        self.addCleanup(dns.stop)
        self.temp = tempfile.TemporaryDirectory()
        self.saved = (api.DB, api.SECRETS, api.now, api.send_code_mail, api.bridge)
        api.DB = str(Path(self.temp.name) / "accounts.db")
        api.SECRETS = {"CODE_KEY": "unit-test-key", "BOT_TOKEN": "unit-test-bot"}
        self.clock = 1_800_000_000
        api.now = lambda: self.clock
        self.mail = []
        api.send_code_mail = lambda *args: self.mail.append(args)
        api.bridge = FakeBridge()
        api.init_db()
        self.device = "a" * 64
        self.password = "Test-password-12345"
        with api.db() as conn:
            conn.execute("INSERT INTO accounts(username,email,pass_hash,created_at,hwid) VALUES(?,?,?,?,?)",
                         ("TestUser", "test@example.invalid", api.make_hash(self.password), self.clock, self.device))
            conn.execute("INSERT INTO hwid_used VALUES(?,?,?)", (self.device, "TestUser", self.clock))

    def tearDown(self):
        api.DB, api.SECRETS, api.now, api.send_code_mail, api.bridge = self.saved
        self.temp.cleanup()

    def post(self, path, body, ip="192.0.2.1"):
        try:
            with api.db() as conn:
                conn.execute("BEGIN IMMEDIATE")
                return api.ROUTES[path](conn, body, ip)
        except api.ApiError as error:
            return error.status, error.payload

    def login(self):
        status, result = self.post("/login", {"account": "TestUser", "password": self.password, "hwid": self.device})
        self.assertEqual(status, 200)
        return result["token"]

    def verify(self, token, name="TestUser", device=None, ip="192.0.2.1"):
        with api.db() as conn:
            return api.irc_verify(conn, {"accountName": name, "passphrase": token + "." + (device or self.device), "ip": ip})["success"]

    def test_password_lock_is_shared_with_unbinding(self):
        for _ in range(5):
            status, _ = self.post("/unbind/confirm", {"account": "TestUser", "password": "wrong", "code": "000000"})
            self.assertEqual(status, 401)
        for path in ("/login", "/unbind/confirm"):
            self.assertEqual(self.post(path, {"account": "TestUser", "password": self.password, "hwid": self.device, "code": "000000"})[0], 429)

    def test_mail_limit_survives_code_replacement(self):
        self.assertEqual(self.post("/unbind/init", {"account": "TestUser"})[0], 200)
        self.assertEqual(self.post("/unbind/init", {"account": "TestUser"})[0], 429)
        self.clock += 61
        self.assertEqual(self.post("/unbind/init", {"account": "TestUser"})[0], 200)
        self.clock += 61
        self.assertEqual(self.post("/unbind/init", {"account": "TestUser"})[0], 429)
        self.assertEqual(len(self.mail), 2)

    def test_recovery_codes_are_single_use_and_purpose_bound(self):
        self.post("/password/reset/init", {"account": "TestUser"})
        code = self.mail[-1][1]
        self.assertEqual(self.post("/unbind/confirm", {"account": "TestUser", "password": self.password, "code": code})[0], 400)
        body = {"account": "TestUser", "code": code, "newPassword": "Replacement-password-123"}
        self.assertEqual(self.post("/password/reset/confirm", body)[0], 200)
        self.assertEqual(self.post("/password/reset/confirm", body)[0], 400)

    def test_reset_password_revokes_old_sessions(self):
        token = self.login()
        self.post("/password/reset/init", {"account": "TestUser"})
        self.assertEqual(self.post("/password/reset/confirm", {"account": "TestUser", "code": self.mail[-1][1], "newPassword": "Replacement-password-123"})[0], 200)
        self.assertFalse(self.verify(token))
        api.sweep_once()
        self.assertIn("TestUser", api.bridge.disconnected)

    def test_unbind_revokes_old_sessions_and_requires_a_code(self):
        token = self.login()
        self.post("/unbind/init", {"account": "TestUser"})
        self.assertEqual(self.post("/unbind/confirm", {"account": "TestUser", "password": self.password, "code": self.mail[-1][1]})[0], 200)
        self.assertFalse(self.verify(token))
        self.assertEqual(self.post("/unbind/confirm", {"account": "TestUser", "password": self.password, "code": ""})[0], 400)

    def test_missing_or_wrong_device_cannot_use_a_session(self):
        token = self.login()
        for body in ({"token": token}, {"token": token, "hwid": "b" * 64}):
            self.assertNotEqual(self.post("/session/info", body)[0], 200)
        self.assertTrue(self.verify(token))  # An attacker cannot revoke the victim by reporting a wrong HWID.
        self.assertFalse(self.verify(token, device="b" * 64))
        self.assertFalse(self.verify(token, ip="192.0.2.99"))

    def test_tokens_and_codes_are_not_stored_in_plaintext(self):
        token = self.login()
        self.post("/unbind/init", {"account": "TestUser"})
        with api.db() as conn:
            self.assertIsNone(conn.execute("SELECT 1 FROM tokens WHERE token=?", (token,)).fetchone())
            stored = conn.execute("SELECT code FROM recovery_codes").fetchone()[0]
            self.assertNotEqual(stored, self.mail[-1][1])

    def test_logout_and_revoke_all_invalidate_tokens(self):
        for route in ("/logout", "/session/revoke-all"):
            token = self.login()
            self.assertEqual(self.post(route, {"token": token, "hwid": self.device})[0], 200)
            self.assertFalse(self.verify(token))

    def test_guest_expiry_is_enforced_without_heartbeats(self):
        status, guest = self.post("/guest/start", {"hwid": self.device})
        self.assertEqual(status, 200)
        self.assertTrue(self.verify(guest["token"], guest["nickname"]))
        self.clock += 7201
        self.assertFalse(self.verify(guest["token"], guest["nickname"]))
        self.assertNotEqual(self.post("/guest/start", {"hwid": self.device})[0], 200)
        api.sweep_once()
        self.assertIn(guest["nickname"], api.bridge.disconnected)

    def test_logout_only_revokes_the_current_token(self):
        first = self.login()
        second = self.login()
        self.post("/logout", {"token": first, "hwid": self.device})
        self.assertFalse(self.verify(first))
        self.assertTrue(self.verify(second))
        self.post("/session/revoke-all", {"token": second, "hwid": self.device})
        self.assertFalse(self.verify(second))

    def test_restarting_guest_does_not_reset_elapsed_time(self):
        self.post("/guest/start", {"hwid": self.device})
        self.clock += 1000
        _, second = self.post("/guest/start", {"hwid": self.device})
        self.assertEqual(second["remaining"], 6200)
        self.clock += 1000
        _, status = self.post("/guest/status", {"hwid": self.device})
        self.assertEqual(status["remaining"], 5200)

    def test_guest_device_quota_cannot_be_omitted(self):
        self.assertNotEqual(self.post("/guest/start", {})[0], 200)
        self.post("/guest/start", {"hwid": self.device})
        self.clock += 7201
        self.assertNotEqual(self.post("/guest/start", {"hwid": self.device}, "192.0.2.99")[0], 200)

    def test_legacy_password_hashes_are_upgraded_on_login(self):
        salt = "legacy-salt"
        digest = hashlib.pbkdf2_hmac("sha256", self.password.encode(), salt.encode(), 120_000).hex()
        with api.db() as conn:
            conn.execute("UPDATE accounts SET pass_hash=? WHERE username='TestUser'", (salt + "$" + digest,))
        self.login()
        with api.db() as conn:
            self.assertTrue(conn.execute("SELECT pass_hash FROM accounts").fetchone()[0].startswith("600000$"))

    def test_regular_user_cannot_ban_and_banned_users_cannot_reauthenticate(self):
        token = self.login()
        self.assertEqual(self.post("/admin/ban", {"token": token, "hwid": self.device, "target": "TestUser"})[0], 403)
        with api.db() as conn:
            conn.execute("UPDATE accounts SET banned=1 WHERE username='TestUser'")
        self.assertFalse(self.verify(token))

    def test_expiry_sweep_disconnects_regular_accounts(self):
        self.login()
        self.clock += api.USER_TOKEN_TTL + 1
        api.sweep_once()
        self.assertIn("TestUser", api.bridge.disconnected)

    def test_signing_in_again_does_not_move_the_fourteen_day_deadline(self):
        deadline = self.clock + 14 * 86400
        first = self.login()
        self.clock += 10 * 86400
        body = {"token": first, "hwid": self.device}
        self.assertEqual(self.post("/session/info", body)[1]["expires_at"], deadline)
        self.assertEqual(self.post("/logout", body)[0], 200)
        second = self.login()
        self.assertEqual(self.post("/session/info", {"token": second, "hwid": self.device})[1]["expires_at"], deadline)
        self.clock = deadline
        self.assertFalse(self.verify(second))
        self.assertEqual(self.post("/session/info", {"token": second, "hwid": self.device})[0], 401)

        # Reauthentication at the deadline must survive cleanup of the old token.
        new_token = self.login()
        api.sweep_once()
        self.assertTrue(self.verify(new_token))
        self.assertEqual(self.post("/session/info", {"token": new_token, "hwid": self.device})[1]["expires_at"],
                         deadline + 14 * 86400)

    def test_existing_valid_tokens_keep_the_oldest_login_as_the_start(self):
        with api.db() as conn:
            conn.execute("DELETE FROM security_migrations WHERE version=6")
            self.clock -= 3600
            start = self.clock
            for token in ("first-legacy-token", "second-legacy-token", "expired-legacy-token"):
                expiry = self.clock if token.startswith("expired") else self.clock + 86400
                with patch.object(api.secrets, "token_urlsafe", return_value=token):
                    api.issue_token(conn, "TestUser", "user", "192.0.2.1", self.device, expiry)
                self.clock += 600
        api.init_db()
        for raw in ("first-legacy-token", "second-legacy-token", self.login()):
            self.assertEqual(self.post("/session/info", {"token": raw, "hwid": self.device})[1]["expires_at"],
                             start + 14 * 86400)
        self.assertFalse(self.verify("expired-legacy-token"))

    def test_banned_account_cannot_release_its_device_binding(self):
        self.post("/unbind/init", {"account": "TestUser"})
        with api.db() as conn:
            conn.execute("UPDATE accounts SET banned=1 WHERE username='TestUser'")
        status, _ = self.post("/unbind/confirm", {"account": "TestUser", "password": self.password, "code": self.mail[-1][1]})
        self.assertEqual(status, 403)
        with api.db() as conn:
            self.assertIsNotNone(conn.execute("SELECT 1 FROM hwid_used WHERE hwid=?", (self.device,)).fetchone())

    def test_service_token_only_works_on_loopback(self):
        with api.db() as conn:
            for ip, expected in (("127.0.0.1", True), ("192.0.2.1", False)):
                result = api.irc_verify(conn, {"accountName": "wodstat", "passphrase": "unit-test-bot", "ip": ip})
                self.assertEqual(result["success"], expected)

    def test_bot_does_not_log_credentials(self):
        from irc_bridge import IrcBridge
        class FakeSocket:
            def sendall(self, data):
                pass
        bot = IrcBridge("SECRET_TOKEN", "SECRET_OPER")
        bot.sock = FakeSocket()
        output = io.StringIO()
        with contextlib.redirect_stdout(output), contextlib.redirect_stderr(output):
            bot.send("AUTHENTICATE SECRET_TOKEN")
            bot.send("OPER wodservice SECRET_OPER")
        self.assertEqual(output.getvalue(), "")

    def test_registration_password_boundaries(self):
        for size, accepted in [(5, False), (6, True), (12, True), (13, False)]:
            with self.subTest(size=size):
                if accepted:
                    self.assertEqual(api.new_password({"password": "x"*size}, minimum=6, maximum=12), "x"*size)
                else:
                    with self.assertRaises(api.ApiError):
                        api.new_password({"password": "x"*size}, minimum=6, maximum=12)

    def test_registration_expired_code_is_explicit(self):
        body = {"username": "NewUser", "email": "new@example.invalid", "password": "New-pass-123", "hwid": "b"*64}
        with patch.object(api, "check_captcha"):
            self.assertEqual(self.post("/register/init", body)[0], 200)
        confirmation = {"username": "NewUser", "code": self.mail[-1][1], "hwid": "b"*64}
        self.clock += 601
        status, result = self.post("/register/confirm", confirmation)
        self.assertEqual(status, 400)
        self.assertTrue(result["code_expired"])

    def test_invalid_domain_does_not_consume_captcha_or_mail_limit(self):
        body = {"username": "NewUser", "email": "user@example.invalid", "password": "New-pass-123",
                "hwid": "b" * 64, "captchaId": "sample", "captchaCode": "ABCDE"}
        with api.db() as conn:
            conn.execute("INSERT INTO captchas VALUES(?,?,?,0,?)", ("sample", api.code_hash("sample", "captcha", "ABCDE"),
                                                                    self.clock, "192.0.2.1"))
        self.accepts_mail.return_value = False
        status, response = self.post("/register/init", body)
        self.assertEqual((status, response["deliveryError"]), (400, "domain_invalid"))
        self.assertFalse(self.mail)
        with api.db() as conn:
            self.assertFalse(conn.execute("SELECT 1 FROM mail_events").fetchone())
        self.accepts_mail.return_value = True
        self.assertEqual(self.post("/register/init", body)[0], 200)
        self.assertEqual(len(self.mail), 1)
        self.assertEqual(self.post("/register/init", body)[0], 400)

    def test_registration_mail_limit_is_not_based_on_pending_rows(self):
        body = {"username": "NewUser", "email": "new@example.invalid", "password": "New-pass-123", "hwid": "b" * 64}
        for expected in (200, 200, 429):
            with patch.object(api, "check_captcha"):
                self.assertEqual(self.post("/register/init", body)[0], expected)
            self.clock += 61

    def test_registration_confirmation_uses_email_code_and_prevents_duplicate_emails(self):
        body = {"username": "NewUser", "email": "new@example.invalid", "password": "New-pass-123", "hwid": "b" * 64}
        with patch.object(api, "check_captcha"):
            self.assertEqual(self.post("/register/init", body)[0], 200)
        confirmation = {"username": "NewUser", "code": self.mail[-1][1], "hwid": "b" * 64}
        self.assertEqual(self.post("/register/confirm", confirmation)[0], 200)
        self.assertEqual(self.post("/register/confirm", confirmation)[0], 400)


if __name__ == "__main__":
    unittest.main()
