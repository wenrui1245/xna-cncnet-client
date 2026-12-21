import smtplib
import unittest
from email.message import EmailMessage
from unittest.mock import Mock, patch

import accounts_api as api
import registration_mail as mail


class RegistrationDeliveryTests(unittest.TestCase):
    recipient = "player@example.invalid"
    marker = "WOD123456789abcdef01234"

    def report(self, diagnosis, sender="PostMaster@qq.com"):
        message = EmailMessage()
        message["From"] = sender
        message.set_content(f"<p>主题：War of Dawn 注册验证码 [{self.marker}]</p>"
                            f"<p>无法发送到 {self.recipient}</p><div>{diagnosis}</div>", subtype="html")
        original = EmailMessage()
        original.set_content("5.1.1 user unknown")
        message.add_attachment(original)
        return message.as_bytes()

    def test_domain_routing(self):
        with patch.object(mail, "_lookup") as query:
            for invalid in ("bad..com", "invalid", "mail.12", "a-.com", "a.com\n", "-not-an-option.com"):
                self.assertFalse(mail.accepts_mail(invalid))
            query.assert_not_called()
            for answers, expected in (([[["0", "."]]], False), ([[["10", "mx.example."]]], True),
                                      ([[], [], []], False), ([[], [], [["::1"]]], True),
                                      ([None], True), ([[], None], True)):
                query.side_effect = answers
                self.assertEqual(mail.accepts_mail("example.org"), expected)

    def test_report_must_match_registration_and_not_original_attachment(self):
        raw = self.report("550-5.1.1 The email account that you tried to reach does not exist.")
        self.assertEqual(mail.parse_report(raw, self.marker, self.recipient), "user_unknown")
        self.assertIsNone(mail.parse_report(raw, self.marker + "a", self.recipient))
        self.assertIsNone(mail.parse_report(raw, self.marker, "different@example.invalid"))
        self.assertIsNone(mail.parse_report(raw, self.marker, "layer@example.invalid"))
        self.assertIsNone(mail.parse_report(self.report("5.1.1", "someone@example.invalid"), self.marker, self.recipient))
        for detail, expected in (("550 5.7.1 blocked", None), ("421 4.7.0 timeout", None),
                                 ("No Mx Record Found", "domain_invalid"), ("552 5.2.2", "mailbox_full")):
            self.assertEqual(mail.parse_report(self.report(detail), self.marker, self.recipient), expected)

    def test_only_fetch_matching_reports_without_marking_read(self):
        mailbox = Mock()
        mailbox.uid.side_effect = [("OK", [b"42"]), ("OK", [(b"", self.report("550 5.1.1"))])]
        self.assertEqual(mail._find_report(mailbox, self.marker, self.recipient), "user_unknown")
        search, fetch = mailbox.uid.call_args_list
        self.assertIn('"' + self.marker + '"', search.args)
        self.assertIn('"postmaster@qq.com"', search.args)
        self.assertIn("BODY.PEEK[]", fetch.args[-1])

    def test_opaque_delivery_status_expires_and_exposes_no_address(self):
        monitor = mail.DeliveryMonitor({})
        ticket = monitor.track(self.marker, self.recipient)
        with patch.object(api, "delivery", monitor):
            def status(key):
                return api.api_register_delivery(None, {"deliveryId": key}, None)[1]

            self.assertEqual(status(self.marker)["deliveryStatus"], "unavailable")
            self.assertEqual(status(ticket)["deliveryStatus"], "pending")
            monitor.pending[ticket]["reason"] = "user_unknown"
            self.assertEqual(status(ticket), {"ok": True, "deliveryError": "user_unknown"})
            monitor.pending[ticket]["expires"] = 0
            self.assertEqual(status(ticket)["deliveryStatus"], "unavailable")

    def test_immediate_refusal_only_reports_known_registration_errors(self):
        with patch.dict(api.SECRETS, SMTP_USER="sender@example.invalid", SMTP_PASS="test"), \
                patch.object(smtplib, "SMTP_SSL") as smtp:
            send = smtp.return_value.__enter__.return_value.send_message
            for code, detail, marker, expected in ((550, b"5.1.1 unknown", self.marker, "user_unknown"),
                                                   (550, b"5.7.1 blocked", self.marker, None),
                                                   (450, b"temporary error", self.marker, None),
                                                   (550, b"5.1.1 unknown", None, None)):
                send.side_effect = smtplib.SMTPRecipientsRefused({self.recipient: (code, detail)})
                with self.assertRaises(api.ApiError) as result:
                    api.send_code_mail(self.recipient, "000000", "Test", "Test", marker)
                self.assertEqual(result.exception.payload.get("deliveryError"), expected)
