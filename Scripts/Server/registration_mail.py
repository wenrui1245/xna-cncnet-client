"""Registration-only mail routing and delivery notices. No SMTP mailbox probes."""
import html
import imaplib
import logging
import re
import secrets
import ssl
import subprocess
import threading
import time
from email import policy
from email.parser import BytesParser
from email.utils import parseaddr


def _lookup(domain, kind):
    # Only query absolute, validated host names via the system resolver.
    try:
        result = subprocess.run(
            ["dig", "-r", "+time=1", "+tries=1", "+noall", "+comments", "+answer",
             "-t", kind, "-q", domain + "."], capture_output=True, timeout=2)
    except (OSError, subprocess.TimeoutExpired):
        return None
    if result.returncode:
        return None
    output = result.stdout.decode("ascii", errors="replace")
    if "status: NXDOMAIN," in output:
        return False
    if "status: NOERROR," not in output:
        return None
    return [fields[4:] for line in output.splitlines()
            if len(fields := line.split()) >= 5 and fields[2:4] == ["IN", kind]]


def accepts_mail(domain):
    """Reject definitive failures only. No MX can still mean implicit delivery to A/AAAA."""
    if (len(domain) > 253 or "." not in domain or domain.rsplit(".", 1)[1].isdigit()
            or not all(re.fullmatch(r"[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?", label)
                       for label in domain.split("."))):
        return False
    mx = _lookup(domain, "MX")
    if mx is None:
        return True
    if mx is False:
        return False
    if mx:
        return any(record[-1] != "." for record in mx)
    for kind in ("A", "AAAA"):
        addresses = _lookup(domain, kind)
        if addresses is False:
            return False
        if addresses is None or addresses:
            return True
    return False


def failure_reason(text):
    # A bare 550 may also mean spam policy, quota or other delivery restrictions.
    if re.search(r"\b5\.1\.1\b|\bno such user\b|\buser unknown\b|收件人(?:邮件地址|邮箱|用户)不存在", text, re.I):
        return "user_unknown"
    if re.search(r"\b5\.1\.2\b|\bno mx record found\b|所属域名不存在", text, re.I):
        return "domain_invalid"
    if re.search(r"\b5\.2\.2\b|\bmailbox full\b|邮箱已满", text, re.I):
        return "mailbox_full"
    return None


def _report_text(part):
    # Never use the attached original verification message as a diagnosis.
    if part.get_content_type() == "message/rfc822" or part.get_content_disposition() == "attachment":
        return
    if part.get_content_type() == "message/delivery-status":
        for block in part.get_payload():
            for key in ("Final-Recipient", "Status", "Diagnostic-Code"):
                yield str(block.get(key, ""))
    elif part.is_multipart():
        for child in part.iter_parts():
            yield from _report_text(child)
    elif part.get_content_type() in ("text/plain", "text/html"):
        text = part.get_content(errors="replace")
        if part.get_content_type() == "text/html":
            text = html.unescape(re.sub(r"<[^>]*>", " ", text))
        yield text


def parse_report(raw, marker, recipient):
    message = BytesParser(policy=policy.default).parsebytes(raw)
    if parseaddr(str(message.get("From", "")))[1].lower() != "postmaster@qq.com":
        return None
    report = "\n".join(_report_text(message))
    target = r"(?<![\w.!#$%&'*+/=?^`{|}~-])" + re.escape(recipient) + r"(?![\w.-])"
    if marker not in report or not re.search(target, report, re.I | re.ASCII):
        return None
    # Exclude the recipient itself (a local part may contain a status-like string).
    return failure_reason(re.sub(re.escape(recipient), "", report, flags=re.I))


def _find_report(mailbox, marker, recipient):
    status, data = mailbox.uid("search", None, "FROM", '"postmaster@qq.com"', "BODY", '"' + marker + '"')
    if status != "OK" or not data or not data[0]:
        return None
    for uid in data[0].split()[-3:]:
        status, parts = mailbox.uid("fetch", uid, "(BODY.PEEK[]<0.131072>)")
        if status == "OK":
            for part in parts:
                if isinstance(part, tuple):
                    reason = parse_report(part[1], marker, recipient)
                    if reason:
                        return reason
    return None


class DeliveryMonitor:
    """Keep short-lived lookup tickets separate from the public mail reference."""

    def __init__(self, config):
        self.config = config
        self.lock = threading.Lock()
        self.pending = {}
        self.wake = threading.Event()

    def track(self, marker, recipient):
        ticket = secrets.token_urlsafe(24)
        with self.lock:
            self.pending[ticket] = dict(marker=marker, recipient=recipient, expires=time.monotonic() + 600,
                                        reason=None, requested=False, next_check=0)
        return ticket

    def status(self, ticket):
        with self.lock:
            entry = self.pending.get(ticket)
            if not entry or entry["expires"] <= time.monotonic():
                return "unavailable"
            if entry["reason"]:
                return entry["reason"]
            if entry["next_check"] <= time.monotonic():
                entry["requested"] = True
                self.wake.set()
            return "pending"

    def _take_batch(self):
        self.wake.clear()
        with self.lock:
            now = time.monotonic()
            self.pending = {k: v for k, v in self.pending.items() if v["expires"] > now}
            batch = [v for v in self.pending.values() if v["requested"] and not v["reason"]]
            for entry in batch:
                entry.update(requested=False, next_check=now + 20)
            return batch

    def run(self):
        while True:
            self.wake.wait(30)
            batch = self._take_batch()
            if not batch:
                continue
            try:
                with imaplib.IMAP4_SSL("imap.qq.com", ssl_context=ssl.create_default_context(), timeout=8) as mailbox:
                    mailbox.login(self.config["SMTP_USER"], self.config["SMTP_PASS"])
                    # Reuse one read-only session for concurrent registrations.
                    while batch and mailbox.select("INBOX", readonly=True)[0] == "OK":
                        for entry in batch:
                            reason = _find_report(mailbox, entry["marker"], entry["recipient"])
                            if reason:
                                with self.lock:
                                    entry["reason"] = reason
                        self.wake.wait(40)
                        batch = self._take_batch()
            except Exception:
                # Never log IMAP responses, addresses, messages or credentials.
                logging.warning("Registration delivery check unavailable")
                time.sleep(10)
