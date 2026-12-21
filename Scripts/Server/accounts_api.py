#!/usr/bin/env python3
"""War of Dawn accounts API. Run behind the HTTPS nginx configuration in this directory."""
import base64
import hashlib
import hmac
import ipaddress
import json
import logging
import os
from pathlib import Path
import re
import secrets
import smtplib
import sqlite3
import ssl
import threading
import time
from email.message import EmailMessage
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

from captcha import CAPTCHA_CHARS, render_captcha
from irc_bridge import IrcBridge
import achievement_cloud
import registration_mail

DB = os.environ.get("WOD_DATABASE", "/var/lib/wod-api/accounts.db")
secret_path = Path(os.environ.get("CREDENTIALS_DIRECTORY", "/etc/wod-api")) / "secrets.json"
SECRETS = json.loads(secret_path.read_text()) if secret_path.exists() else {}
delivery = registration_mail.DeliveryMonitor(SECRETS)
DELIVERY_ERRORS = {
    "user_unknown": "未找到此邮箱用户，请核对邮箱地址",
    "domain_invalid": "邮箱域名不存在或不接收邮件，请核对域名",
    "mailbox_full": "收件邮箱已满，请清理空间或更换邮箱",
}
GUEST_TOTAL = 7200
USER_TOKEN_TTL = 14 * 24 * 60 * 60
LOGIN_MAX_FAIL = 5
LOCK_SECONDS = 900
NICK_RE = re.compile(r"[A-Za-z][A-Za-z0-9_]{2,15}\Z")
HWID_RE = re.compile(r"[0-9a-f]{64}\Z")
EMAIL_RE = re.compile(r"[^@\s]+@[^@\s]+\.[^@\s]+\Z")
AUTH_ERROR = "验证失败或已过期，请核对信息后重试"
MAIL_MESSAGE = "若账号存在且符合发送条件，验证码将发送至绑定邮箱；请检查收件箱和垃圾邮件"
BOT_NAME = "wodstat"
bridge = IrcBridge(SECRETS.get("BOT_TOKEN", ""), SECRETS.get("IRC_OPER_PASSWORD", ""))
_rate = {}
_rate_lock = threading.Lock()
words_path = Path(os.environ.get("WOD_BANNED_WORDS", "/etc/wod-api/banned_words.txt"))
BANNED_WORDS = sorted({s.strip().lower() for s in words_path.read_text().splitlines()
                       if s.strip() and not s.startswith("#")}, key=len, reverse=True) if words_path.exists() else []


class ApiError(Exception):
    def __init__(self, status, message, **data):
        self.status = status
        self.payload = {"ok": False, "error": message, **data}


def now():
    return int(time.time())


class ClosingConnection(sqlite3.Connection):
    def __exit__(self, *args):
        try:
            return super().__exit__(*args)
        finally:
            self.close()


def db():
    conn = sqlite3.connect(DB, timeout=15, factory=ClosingConnection)
    conn.row_factory = sqlite3.Row
    return conn


def text(body, key, maximum=256):
    value = body.get(key, "")
    if not isinstance(value, str) or len(value) > maximum:
        raise ApiError(400, "请求格式或长度不正确")
    return value


def hwid(body):
    value = text(body, "hwid", 64).strip().lower()
    if not HWID_RE.fullmatch(value):
        raise ApiError(400, "设备标识无效，请重启客户端")
    return value


def token_hash(token):
    return hashlib.sha256(token.encode()).hexdigest()


def code_hash(email, purpose, code):
    key = SECRETS.get("CODE_KEY")
    if not key:
        raise ApiError(503, "邮件验证服务尚未配置")
    return hmac.new(key.encode(), (email + "\0" + purpose + "\0" + code).encode(), hashlib.sha256).hexdigest()


def make_hash(password):
    salt = secrets.token_hex(16)
    value = hashlib.pbkdf2_hmac("sha256", password.encode(), salt.encode(), 600_000).hex()
    return "600000$" + salt + "$" + value


def verify_hash(stored, password):
    try:
        parts = stored.split("$")
        iterations, salt, expected = (120_000, *parts) if len(parts) == 2 else (int(parts[0]), *parts[1:])
        if iterations < 1 or iterations > 2_000_000:
            return False
        actual = hashlib.pbkdf2_hmac("sha256", password.encode(), salt.encode(), iterations).hex()
        return hmac.compare_digest(actual, expected)
    except (ValueError, TypeError):
        return False


def new_password(body, key="password", minimum=12, maximum=128):
    value = text(body, key, 128)
    if not minimum <= len(value) <= maximum:
        raise ApiError(400, f"密码需为 {minimum}–{maximum} 个字符")
    return value


def account(conn, value):
    return conn.execute("SELECT * FROM accounts WHERE lower(username)=? OR lower(email)=?",
                        (value.lower(), value.lower())).fetchone()


def password_check(conn, row, password):
    if row and row["locked_until"] > now():
        raise ApiError(429, "验证暂时受限，请 15 分钟后重试")
    if not row or not verify_hash(row["pass_hash"], password):
        if row:
            count = row["failed"] + 1
            conn.execute("UPDATE accounts SET failed=?,locked_until=? WHERE id=?",
                         (count, now() + LOCK_SECONDS if count >= LOGIN_MAX_FAIL else 0, row["id"]))
            conn.commit()
        else:
            # Unknown accounts use the same password derivation cost.
            hashlib.pbkdf2_hmac("sha256", password.encode(), b"unknown-account", 600_000)
        raise ApiError(401, AUTH_ERROR)


def mask_email(email):
    name, _, domain = email.partition("@")
    return (name[:1] + "***" + name[-1:] + "@" + domain) if domain else ""


def validate_name(value):
    if not NICK_RE.fullmatch(value) or value.lower().startswith("guest"):
        raise ApiError(400, "昵称需为 3–16 位字母、数字或下划线，字母开头，不能以 Guest 开头")
    lowered = value.lower().replace("_", "")
    if any(word in lowered for word in BANNED_WORDS):
        raise ApiError(400, "昵称包含不允许使用的内容")


def issue_token(conn, name, kind, ip, device, expires_at):
    token = secrets.token_urlsafe(32)
    issued_at = now()
    conn.execute("INSERT INTO tokens(token,account,kind,created_at,expires_at,ip,hwid,last_seen) VALUES(?,?,?,?,?,?,?,?)",
                 (token_hash(token), name, kind, issued_at, expires_at, ip, device, issued_at))
    return token


def issue_user_session(conn, owner, ip, device):
    issued_at = now()
    expires_at = owner["session_expires_at"]
    if expires_at <= issued_at:
        expires_at = issued_at + USER_TOKEN_TTL
        conn.execute("UPDATE accounts SET session_expires_at=? WHERE id=?", (expires_at, owner["id"]))
    token = issue_token(conn, owner["username"], "user", ip, device, expires_at)
    return {"ok": True, "token": token, "nickname": owner["username"], "account_id": owner["id"],
            "is_admin": bool(owner["is_admin"]), "email_masked": mask_email(owner["email"]),
            "expires_at": expires_at}


def session(conn, body, kind=None):
    raw = text(body, "token", 128)
    row = conn.execute("SELECT * FROM tokens WHERE token=?", (token_hash(raw),)).fetchone()
    device = hwid(body)
    if not row or row["expires_at"] <= now() or row["kind"] == "service" or (kind and row["kind"] != kind):
        raise ApiError(401, "会话已失效，请重新登录")
    if not row["hwid"] or not hmac.compare_digest(row["hwid"], device):
        raise ApiError(403, "会话与设备不匹配，请重新登录", hwid_mismatch=True)
    if row["kind"] == "user":
        owner = account(conn, row["account"])
        if not owner or owner["banned"] or owner["hwid"] != device:
            raise ApiError(403, "会话已失效，请重新登录")
    return row


def revoke(conn, name):
    conn.execute("DELETE FROM tokens WHERE lower(account)=lower(?) AND kind!='service'", (name,))
    conn.execute("INSERT INTO disconnect_queue(account,created_at) VALUES(?,?)", (name, now()))


def check_rate(ip, limit=30, window=60):
    with _rate_lock:
        t = now()
        for key, (start, _) in list(_rate.items()):
            if t - start >= window:
                del _rate[key]
        start, count = _rate.get(ip, (t, 0))
        if count >= limit or (ip not in _rate and len(_rate) >= 10_000):
            return False
        _rate[ip] = (start, count + 1)
        return True


def reserve_mail(conn, email, purpose, ip):
    rows = conn.execute("SELECT email,ip,created_at FROM mail_events WHERE created_at>?", (now() - 3600,)).fetchall()
    by_email = [r for r in rows if r["email"] == email]
    if (by_email and now() - max(r["created_at"] for r in by_email) < 60) or len(by_email) >= 2:
        raise ApiError(429, "验证码发送过于频繁，请稍后再试")
    if sum(r["ip"] == ip for r in rows) >= 10:
        raise ApiError(429, "验证码发送过于频繁，请稍后再试")
    conn.execute("INSERT INTO mail_events(email,purpose,ip,created_at) VALUES(?,?,?,?)", (email, purpose, ip, now()))


def send_code_mail(to, code, subject, intro, marker=None):
    if not SECRETS.get("SMTP_PASS"):
        raise ApiError(503, "邮件服务暂不可用，请稍后重试", captcha=bool(marker))
    msg = EmailMessage()
    msg["From"] = SECRETS["SMTP_USER"]
    msg["To"] = to
    msg["Subject"] = subject + (f" [{marker}]" if marker else "")
    msg.set_content(f"{intro}：{code}\n10 分钟内有效。如非本人操作，请忽略，勿向他人提供验证码。")
    try:
        with smtplib.SMTP_SSL(SECRETS.get("SMTP_HOST", "smtp.qq.com"), SECRETS.get("SMTP_PORT", 465),
                              timeout=15, context=ssl.create_default_context()) as smtp:
            smtp.login(SECRETS["SMTP_USER"], SECRETS["SMTP_PASS"])
            smtp.send_message(msg)
    except smtplib.SMTPRecipientsRefused as error:
        status, detail = error.recipients.get(to, (0, b""))
        if marker and 500 <= status < 600:
            reason = registration_mail.failure_reason(detail.decode(errors="replace").lower().replace(to, ""))
            if reason:
                raise ApiError(400, DELIVERY_ERRORS[reason], deliveryError=reason, captcha=True) from None
        raise ApiError(503, "邮件发送失败，请核对地址或稍后重试", captcha=bool(marker)) from None
    except (smtplib.SMTPException, OSError):
        logging.warning("Verification email delivery failed")
        raise ApiError(503, "邮件发送失败，请稍后重试", captcha=bool(marker)) from None


def api_captcha_new(conn, body, ip):
    code = "".join(secrets.choice(CAPTCHA_CHARS) for _ in range(5))
    cid = secrets.token_urlsafe(24)
    conn.execute("INSERT INTO captchas(cid,code,created_at,attempts,ip) VALUES(?,?,?,0,?)", (cid, code_hash(cid, "captcha", code), now(), ip))
    return 200, {"ok": True, "captchaId": cid, "image": "data:image/png;base64," + base64.b64encode(render_captcha(code)).decode()}


def check_captcha(conn, body, ip):
    cid = text(body, "captchaId", 64)
    row = conn.execute("SELECT * FROM captchas WHERE cid=?", (cid,)).fetchone()
    if not row or row["ip"] != ip or row["created_at"] + 300 <= now():
        raise ApiError(400, "图形验证码已过期，请刷新后重试", captcha=True, code_expired=True)
    if row["attempts"] >= 4:
        raise ApiError(400, "图形验证码错误或已过期", captcha=True)
    answer = text(body, "captchaCode", 16).strip().upper()
    if not hmac.compare_digest(row["code"], code_hash(cid, "captcha", answer)):
        conn.execute("UPDATE captchas SET attempts=attempts+1 WHERE cid=?", (cid,)); conn.commit()
        raise ApiError(400, "图形验证码错误或已过期", captcha=True)
    conn.execute("DELETE FROM captchas WHERE cid=?", (cid,))


def api_register_init(conn, body, ip):
    name = text(body, "username", 16).strip()
    email = text(body, "email", 254).strip().lower()
    password = new_password(body, minimum=6, maximum=12)
    device = hwid(body)
    validate_name(name)
    local, _, domain = email.partition("@")
    if (not EMAIL_RE.fullmatch(email) or len(local) > 64 or local.startswith(".") or local.endswith(".")
            or ".." in local or not re.fullmatch(r"[a-z0-9.!#$%&'*+/=?^_`{|}~-]+", local)):
        raise ApiError(400, "邮箱格式不正确")
    check_captcha(conn, body, ip)
    # No network I/O while holding SQLite's writer lock. Recheck the captcha
    # after resolving, so a rejected domain doesn't consume it or a mail quota.
    conn.rollback()
    if not registration_mail.accepts_mail(domain):
        raise ApiError(400, DELIVERY_ERRORS["domain_invalid"], deliveryError="domain_invalid")
    conn.execute("BEGIN IMMEDIATE")
    check_captcha(conn, body, ip)
    if account(conn, name) or account(conn, email):
        raise ApiError(409, "昵称或邮箱已被使用")
    if conn.execute("SELECT 1 FROM hwid_used WHERE hwid=?", (device,)).fetchone():
        raise ApiError(403, "该设备已绑定账号")
    reserve_mail(conn, email, "register", ip)
    code = f"{secrets.randbelow(1000000):06d}"
    conn.execute("DELETE FROM pending_regs WHERE lower(username)=lower(?)", (name,))
    conn.execute("INSERT INTO pending_regs(username,email,pass_hash,reg_ip,code,created_at,expires_at,attempts,hwid) VALUES(?,?,?,?,?,?,?,0,?)",
                 (name, email, make_hash(password), ip, code_hash(email, "register", code), now(), now() + 600, device))
    conn.commit()
    marker = "WOD" + secrets.token_hex(10)
    try:
        send_code_mail(email, code, "War of Dawn 注册验证码", "你的注册验证码", marker)
    except ApiError:
        conn.execute("DELETE FROM pending_regs WHERE username=? AND code=?", (name, code_hash(email, "register", code)))
        conn.commit()
        raise
    result = {"ok": True, "message": "验证码已发送，10 分钟内有效"}
    if SECRETS.get("SMTP_HOST", "smtp.qq.com") == "smtp.qq.com" and SECRETS.get("SMTP_PASS"):
        result["deliveryId"] = delivery.track(marker, email)
    return 200, result


def api_register_delivery(conn, body, ip):
    reason = delivery.status(text(body, "deliveryId", 64))
    if reason in DELIVERY_ERRORS:
        return 200, {"ok": True, "deliveryError": reason}
    return 200, {"ok": True, "deliveryStatus": reason}


def api_register_confirm(conn, body, ip):
    name = text(body, "username", 16).strip()
    device = hwid(body)
    row = conn.execute("SELECT * FROM pending_regs WHERE username=?", (name,)).fetchone()
    if not row or (row["hwid"] == device and row["expires_at"] <= now()):
        raise ApiError(400, "邮箱验证码已过期，请重新获取", code_expired=True)
    if row["attempts"] >= 5 or row["hwid"] != device:
        raise ApiError(400, AUTH_ERROR)
    if not hmac.compare_digest(row["code"], code_hash(row["email"], "register", text(body, "code", 16).strip())):
        conn.execute("UPDATE pending_regs SET attempts=attempts+1 WHERE username=?", (name,)); conn.commit()
        raise ApiError(400, AUTH_ERROR)
    if account(conn, name) or account(conn, row["email"]) or conn.execute("SELECT 1 FROM hwid_used WHERE hwid=?", (device,)).fetchone():
        raise ApiError(409, "账号信息已被使用，请重新注册")
    conn.execute("INSERT INTO accounts(username,email,pass_hash,reg_ip,hwid,created_at) VALUES(?,?,?,?,?,?)",
                 (name, row["email"], row["pass_hash"], ip, device, now()))
    conn.execute("INSERT INTO hwid_used VALUES(?,?,?)", (device, name, now()))
    conn.execute("DELETE FROM pending_regs WHERE username=?", (name,))
    return 200, issue_user_session(conn, account(conn, name), ip, device)


def api_login(conn, body, ip):
    device = hwid(body)
    row = account(conn, text(body, "account", 254).strip())
    password = text(body, "password", 128)
    password_check(conn, row, password)
    if row["banned"]:
        raise ApiError(403, "账号已被封禁，请联系管理员")
    if row["hwid"] and row["hwid"] != device:
        raise ApiError(403, "账号绑定在其他电脑，请使用登录窗口的换机解绑", unbind=True)
    if not row["hwid"]:
        if conn.execute("SELECT 1 FROM hwid_used WHERE hwid=?", (device,)).fetchone():
            raise ApiError(403, "该设备已绑定其他账号")
        conn.execute("UPDATE accounts SET hwid=? WHERE id=?", (device, row["id"]))
        conn.execute("INSERT INTO hwid_used VALUES(?,?,?)", (device, row["username"], now()))
    if not row["pass_hash"].startswith("600000$"):
        conn.execute("UPDATE accounts SET pass_hash=? WHERE id=?", (make_hash(password), row["id"]))
    conn.execute("UPDATE accounts SET failed=0,locked_until=0 WHERE id=?", (row["id"],))
    return 200, issue_user_session(conn, row, ip, device)


def recovery_init(conn, body, ip, purpose):
    row = account(conn, text(body, "account", 254).strip())
    if row:
        reserve_mail(conn, row["email"], purpose, ip)
        code = f"{secrets.randbelow(1000000):06d}"
        conn.execute("INSERT OR REPLACE INTO recovery_codes(email,purpose,code,expires_at,attempts) VALUES(?,?,?,?,0)",
                     (row["email"], purpose, code_hash(row["email"], purpose, code), now() + 600))
        conn.commit()
        send_code_mail(row["email"], code, "War of Dawn 账户安全验证码", "你的" + ("换机解绑" if purpose == "unbind" else "密码重置") + "验证码")
    return 200, {"ok": True, "message": MAIL_MESSAGE}


def recovery_check(conn, owner, body, purpose):
    email = owner["email"] if owner else ""
    row = conn.execute("SELECT * FROM recovery_codes WHERE email=? AND purpose=?", (email, purpose)).fetchone()
    if not row or row["expires_at"] <= now() or row["attempts"] >= 5:
        raise ApiError(400, AUTH_ERROR)
    if not hmac.compare_digest(row["code"], code_hash(email, purpose, text(body, "code", 16).strip())):
        conn.execute("UPDATE recovery_codes SET attempts=attempts+1 WHERE email=? AND purpose=?", (email, purpose)); conn.commit()
        raise ApiError(400, AUTH_ERROR)
    conn.execute("DELETE FROM recovery_codes WHERE email=? AND purpose=?", (email, purpose))


def api_unbind_confirm(conn, body, ip):
    row = account(conn, text(body, "account", 254).strip())
    password_check(conn, row, text(body, "password", 128))
    if row["banned"]:
        raise ApiError(403, "账号已被封禁，请联系管理员")
    recovery_check(conn, row, body, "unbind")
    conn.execute("DELETE FROM hwid_used WHERE username=?", (row["username"],))
    conn.execute("UPDATE accounts SET hwid=NULL,failed=0,locked_until=0 WHERE id=?", (row["id"],))
    revoke(conn, row["username"])
    return 200, {"ok": True, "message": "解绑成功，旧会话已撤销，请在新电脑重新登录"}


def api_reset_confirm(conn, body, ip):
    password = new_password(body, "newPassword")
    row = account(conn, text(body, "account", 254).strip())
    recovery_check(conn, row, body, "reset")
    conn.execute("UPDATE accounts SET pass_hash=?,failed=0,locked_until=0 WHERE id=?", (make_hash(password), row["id"]))
    revoke(conn, row["username"])
    return 200, {"ok": True, "message": "密码已更新，旧会话已撤销，请重新登录"}


def api_password_change(conn, body, ip):
    sess = session(conn, body, "user")
    row = account(conn, sess["account"])
    password_check(conn, row, text(body, "password", 128))
    password = new_password(body, "newPassword")
    conn.execute("UPDATE accounts SET pass_hash=?,failed=0,locked_until=0 WHERE id=?", (make_hash(password), row["id"]))
    revoke(conn, row["username"])
    return 200, {"ok": True, "message": "密码已更新，请重新登录"}


def api_rename(conn, body, ip):
    sess = session(conn, body, "user")
    row = account(conn, sess["account"])
    name = text(body, "newName", 16).strip()
    validate_name(name)
    if name.lower() != row["username"].lower() and account(conn, name):
        raise ApiError(409, "昵称已被使用")
    month = time.strftime("%Y%m", time.gmtime())
    used = row["rename_count"] if row["rename_month"] == month else 0
    if name.lower() != row["username"].lower():
        if used >= 2:
            raise ApiError(429, "本月改名次数已用完")
        used += 1
    conn.execute("UPDATE accounts SET username=?,rename_month=?,rename_count=? WHERE id=?", (name, month, used, row["id"]))
    conn.execute("UPDATE tokens SET account=? WHERE account=?", (name, row["username"]))
    conn.execute("UPDATE hwid_used SET username=? WHERE username=?", (name, row["username"]))
    conn.execute("INSERT INTO disconnect_queue VALUES(?,?)", (row["username"], now()))
    return 200, {"ok": True, "nickname": name, "renamesLeft": 2 - used}


def admin_ban(conn, body, ip, banned):
    sess = session(conn, body, "user")
    if not account(conn, sess["account"])["is_admin"]:
        raise ApiError(403, "需要管理员权限")
    target = account(conn, text(body, "target", 16).strip())
    if not target or target["is_admin"]:
        raise ApiError(400, "无法操作该账号")
    conn.execute("UPDATE accounts SET banned=? WHERE id=?", (int(banned), target["id"]))
    if banned:
        revoke(conn, target["username"])
    logging.info("Account moderation: actor=%s target=%s banned=%s", sess["account"], target["username"], banned)
    return 200, {"ok": True}


def _usage_used(row):
    return min(GUEST_TOTAL, row["seconds_used"] + max(0, now() - row["last_start"]) if row and row["last_start"] else row["seconds_used"] if row else 0)


def guest_used(conn, ip, device):
    return max(_usage_used(conn.execute("SELECT * FROM guest_ip_usage WHERE ip=?", (ip,)).fetchone()),
               _usage_used(conn.execute("SELECT * FROM guest_hwid_usage WHERE hwid=?", (device,)).fetchone()))


def guest_remaining(conn, sess):
    return max(0, min(sess["expires_at"] - now(), GUEST_TOTAL - guest_used(conn, sess["ip"], sess["hwid"])))


def api_guest_status(conn, body, ip):
    used = guest_used(conn, ip, hwid(body))
    return 200, {"ok": True, "used": used, "remaining": GUEST_TOTAL - used, "ever_used": used > 0}


def api_guest_start(conn, body, ip):
    device = hwid(body)
    if conn.execute("SELECT 1 FROM accounts WHERE hwid=? AND banned=1", (device,)).fetchone():
        raise ApiError(403, "该设备无法使用游客服务")
    remaining = GUEST_TOTAL - guest_used(conn, ip, device)
    if remaining <= 0:
        raise ApiError(403, "试玩时间已到", remaining=0)
    for table, column, key in (("guest_ip_usage", "ip", ip), ("guest_hwid_usage", "hwid", device)):
        conn.execute(f"INSERT INTO {table}({column},seconds_used,last_start) VALUES(?,0,?) ON CONFLICT({column}) DO UPDATE SET last_start=CASE WHEN last_start=0 THEN excluded.last_start ELSE last_start END", (key, now()))
    name = "Guest_" + secrets.token_hex(5)
    token = issue_token(conn, name, "guest", ip, device, now() + remaining)
    return 200, {"ok": True, "token": token, "nickname": name, "remaining": remaining}


def api_guest_heartbeat(conn, body, ip):
    sess = session(conn, body, "guest")
    remaining = guest_remaining(conn, sess)
    if remaining <= 0:
        revoke(conn, sess["account"])
        return 200, {"ok": False, "error": "试玩时间已到", "remaining": 0}
    conn.execute("UPDATE tokens SET last_seen=? WHERE token=?", (now(), sess["token"]))
    return 200, {"ok": True, "remaining": remaining}


def api_session_info(conn, body, ip):
    sess = session(conn, body)
    if sess["kind"] == "guest":
        status, payload = api_guest_heartbeat(conn, body, ip)
        if payload["ok"]:
            payload.update(nickname=sess["account"], kind="guest", is_admin=False)
        return status, payload
    row = account(conn, sess["account"])
    conn.execute("UPDATE tokens SET ip=?,last_seen=? WHERE token=?", (ip, now(), sess["token"]))
    return 200, {"ok": True, "nickname": row["username"], "account_id": row["id"], "kind": "user",
                 "is_admin": bool(row["is_admin"]), "email_masked": mask_email(row["email"]),
                 "expires_at": sess["expires_at"]}


def api_achievements_sync(conn, body, ip):
    sess = session(conn, body, "user")
    owner = account(conn, sess["account"])
    return 200, achievement_cloud.sync(conn, owner["id"], body)


def api_logout(conn, body, ip):
    sess = session(conn, body)
    conn.execute("DELETE FROM tokens WHERE token=?", (sess["token"],))
    conn.execute("INSERT INTO disconnect_queue VALUES(?,?)", (sess["account"], now()))
    return 200, {"ok": True}


def api_revoke_all(conn, body, ip):
    sess = session(conn, body)
    revoke(conn, sess["account"])
    return 200, {"ok": True}


def api_sessions(conn, body, ip):
    sess = session(conn, body, "user")
    rows = conn.execute("SELECT * FROM tokens WHERE account=? AND expires_at>? AND kind='user' ORDER BY created_at DESC", (sess["account"], now())).fetchall()
    return 200, {"ok": True, "sessions": [{"created_at": r["created_at"], "expires_at": r["expires_at"], "ip": r["ip"], "current": r["token"] == sess["token"]} for r in rows]}


def irc_verify(conn, body):
    name = text(body, "accountName", 32).strip()
    password = text(body, "passphrase", 256).strip()
    ip = text(body, "ip", 64)
    token, _, device = password.partition(".")
    row = conn.execute("SELECT * FROM tokens WHERE token=?", (token_hash(token),)).fetchone()
    if not row or row["expires_at"] <= now() or row["account"].lower() != name.lower():
        return {"success": False}
    if row["kind"] == "service":
        return {"success": ip in ("127.0.0.1", "::1") and name == BOT_NAME, "accountName": name}
    if not HWID_RE.fullmatch(device) or not hmac.compare_digest(device, row["hwid"] or "") or row["ip"] != ip:
        return {"success": False}
    if row["kind"] == "user":
        owner = account(conn, name)
        valid = owner is not None and not owner["banned"] and owner["hwid"] == device
    else:
        valid = row["kind"] == "guest" and guest_remaining(conn, row) > 0
    return {"success": bool(valid), "accountName": name}


ROUTES = {
    "/achievements/sync": api_achievements_sync,
    "/captcha/new": api_captcha_new, "/register/init": api_register_init,
    "/register/delivery": api_register_delivery,
    "/register/confirm": api_register_confirm, "/login": api_login,
    "/session/info": api_session_info, "/session/list": api_sessions,
    "/logout": api_logout, "/session/revoke-all": api_revoke_all,
    "/unbind/init": lambda c, b, i: recovery_init(c, b, i, "unbind"),
    "/unbind/confirm": api_unbind_confirm,
    "/password/reset/init": lambda c, b, i: recovery_init(c, b, i, "reset"),
    "/password/reset/confirm": api_reset_confirm, "/password/change": api_password_change,
    "/rename": api_rename, "/admin/ban": lambda c, b, i: admin_ban(c, b, i, True),
    "/admin/unban": lambda c, b, i: admin_ban(c, b, i, False),
    "/guest/status": api_guest_status, "/guest/start": api_guest_start,
    "/guest/heartbeat": api_guest_heartbeat,
    "/guest/game/start": api_guest_heartbeat, "/guest/game/end": api_guest_heartbeat,
}


class Handler(BaseHTTPRequestHandler):
    server_version = "WodAPI"

    def setup(self):
        super().setup()
        self.connection.settimeout(20)

    def reply(self, code, body):
        data = json.dumps(body, ensure_ascii=False).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        path = self.path.split("?")[0]
        if path == "/status":
            return self.reply(200, {"cncnet5_wod": bridge.player_count()})
        if path == "/bannedwords":
            return self.reply(200, {"ok": True, "words": BANNED_WORDS})
        self.reply(200, {"ok": True, "service": "wod-accounts", "version": 4})

    def do_POST(self):
        try:
            if self.client_address[0] not in ("127.0.0.1", "::1"):
                raise ApiError(403, "forbidden")
            length = int(self.headers.get("Content-Length", "0"))
            path = self.path.split("?")[0]
            if not 0 < length <= (65_536 if path == "/achievements/sync" else 16_384):
                raise ApiError(413, "请求过大或缺少内容")
            body = json.loads(self.rfile.read(length))
            if not isinstance(body, dict):
                raise ApiError(400, "请求格式不正确")
            if path == "/internal/verify":
                key = self.headers.get("X-Wod-Internal-Key", "")
                if not key or not hmac.compare_digest(key, SECRETS.get("INTERNAL_KEY", "")):
                    raise ApiError(403, "forbidden")
                with db() as conn:
                    return self.reply(200, irc_verify(conn, body))
            ip = self.headers.get("X-Real-IP", self.client_address[0])
            ip = str(ipaddress.ip_address(ip))
            route = ROUTES.get(path)
            if route is None:
                raise ApiError(404, "not found")
            if not check_rate(ip):
                raise ApiError(429, "请求过于频繁，请稍后重试")
            with db() as conn:
                conn.execute("BEGIN IMMEDIATE")
                status, payload = route(conn, body, ip)
            self.reply(status, payload)
        except ApiError as error:
            self.reply(error.status, error.payload)
        except (ValueError, UnicodeError):
            self.reply(400, {"ok": False, "error": "请求格式不正确"})
        except Exception:
            logging.exception("Account API request failed")
            self.reply(500, {"ok": False, "error": "服务器暂时无法处理请求"})

    def log_message(self, fmt, *args):
        # Never write headers, bodies, credentials, or authentication payloads.
        pass


def init_db():
    with db() as conn:
        conn.execute("PRAGMA journal_mode=WAL")
        conn.executescript(Path(__file__).with_name("schema.sql").read_text())
        conn.execute("BEGIN IMMEDIATE")
        if "tanks_produced" not in {row[1] for row in conn.execute("PRAGMA table_info(achievement_matches)")}:
            conn.execute("ALTER TABLE achievement_matches ADD COLUMN tanks_produced INTEGER NOT NULL DEFAULT 0")
        if not conn.execute("SELECT 1 FROM security_migrations WHERE version=4").fetchone():
            # Legacy tokens and OTPs may already have leaked; require fresh authentication.
            conn.execute("DELETE FROM tokens")
            conn.execute("DELETE FROM pending_regs")
            conn.execute("DELETE FROM captchas")
            conn.execute("DELETE FROM unbind_codes")
            for table in ("guest_ip_usage", "guest_hwid_usage"):
                conn.execute(f"UPDATE {table} SET seconds_used=min(7200,seconds_used+CASE WHEN last_start>0 THEN min(120,max(0,?-last_start)) ELSE 0 END),last_start=0", (now(),))
            conn.execute("INSERT INTO security_migrations VALUES(4)")
        # The old administrator bootstrap wrote its password into journald.
        if not conn.execute("SELECT 1 FROM security_migrations WHERE version=5").fetchone():
            conn.execute("UPDATE accounts SET pass_hash=?,failed=0,locked_until=0 WHERE is_admin=1", (make_hash(secrets.token_urlsafe(48)),))
            conn.execute("INSERT INTO security_migrations VALUES(5)")
        if not conn.execute("SELECT 1 FROM security_migrations WHERE version=6").fetchone():
            if "session_expires_at" not in {row[1] for row in conn.execute("PRAGMA table_info(accounts)")}:
                conn.execute("ALTER TABLE accounts ADD COLUMN session_expires_at INTEGER NOT NULL DEFAULT 0")
            # Keep currently valid sessions, starting their window at the earliest surviving login.
            cutoff = now()
            conn.execute("""UPDATE accounts SET session_expires_at=COALESCE((
                SELECT MIN(created_at) + ? FROM tokens
                WHERE account=accounts.username AND kind='user' AND expires_at>?
            ), 0)""", (USER_TOKEN_TTL, cutoff))
            conn.execute("""UPDATE tokens SET expires_at=(
                SELECT session_expires_at FROM accounts WHERE username=tokens.account
            ) WHERE kind='user' AND expires_at>? AND account IN (SELECT username FROM accounts)""", (cutoff,))
            conn.execute("INSERT INTO security_migrations VALUES(6)")
        conn.execute("DELETE FROM tokens WHERE kind='service'")
        if SECRETS.get("BOT_TOKEN"):
            conn.execute("INSERT INTO tokens(token,account,kind,created_at,expires_at,ip,hwid) VALUES(?,?,?,?,?,?,?)",
                         (token_hash(SECRETS["BOT_TOKEN"]), BOT_NAME, "service", now(), now() + 315_360_000, "127.0.0.1", ""))


def sweep_once():
    with db() as conn:
        conn.execute("BEGIN IMMEDIATE")
        cutoff = now()
        # An expired token can coexist with one issued after the account authenticated again.
        expired_users = conn.execute(
            "SELECT DISTINCT account FROM tokens WHERE kind='user' AND expires_at<=?", (cutoff,)).fetchall()
        conn.execute("DELETE FROM tokens WHERE kind='user' AND expires_at<=?", (cutoff,))
        for row in expired_users:
            if not conn.execute("SELECT 1 FROM tokens WHERE account=? AND kind='user'",
                                (row["account"],)).fetchone():
                conn.execute("INSERT INTO disconnect_queue(account,created_at) VALUES(?,?)",
                             (row["account"], cutoff))
        rows = conn.execute("SELECT * FROM tokens WHERE kind='guest'").fetchall()
        for row in rows:
            if row["expires_at"] <= cutoff or guest_remaining(conn, row) <= 0:
                revoke(conn, row["account"])
        for table, column in (("guest_ip_usage", "ip"), ("guest_hwid_usage", "hwid")):
            rows = conn.execute(f"SELECT * FROM {table} WHERE last_start>0").fetchall()
            for row in rows:
                if not conn.execute(f"SELECT 1 FROM tokens WHERE kind='guest' AND {column}=? AND expires_at>?", (row[column], now())).fetchone():
                    conn.execute(f"UPDATE {table} SET seconds_used=?,last_start=0 WHERE {column}=?", (_usage_used(row), row[column]))
        for table, column, age in (("captchas", "created_at", 600), ("pending_regs", "expires_at", 0), ("recovery_codes", "expires_at", 0), ("mail_events", "created_at", 86400)):
            conn.execute(f"DELETE FROM {table} WHERE {column}<?", (now() - age,))
        pending = conn.execute("SELECT rowid,account FROM disconnect_queue").fetchall()
    for row in pending:
        if bridge.disconnect(row["account"]):
            with db() as conn:
                conn.execute("DELETE FROM disconnect_queue WHERE rowid=?", (row["rowid"],))


def sweep_loop():
    while True:
        try:
            sweep_once()
        except Exception:
            logging.exception("Session maintenance failed")
        time.sleep(5)


if __name__ == "__main__":
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s")
    os.umask(0o077)
    init_db()
    threading.Thread(target=delivery.run, daemon=True).start()
    threading.Thread(target=bridge.run, daemon=True).start()
    threading.Thread(target=sweep_loop, daemon=True).start()
    ThreadingHTTPServer(("127.0.0.1", 8090), Handler).serve_forever()
