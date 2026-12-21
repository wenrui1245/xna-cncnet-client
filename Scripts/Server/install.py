#!/usr/bin/env python3
"""Install the reviewed server bundle as root; credentials never leave this host."""
import datetime
import json
import os
from pathlib import Path
import pwd
import re
import secrets
import shutil
import sqlite3
import subprocess

import bcrypt


def run(*args):
    subprocess.run(args, check=True)


def install(source, destination, mode=0o644):
    dest = Path(destination)
    shutil.copyfile(source, dest)
    os.chown(dest, 0, 0)
    dest.chmod(mode)


def main():
    if os.geteuid() != 0:
        raise SystemExit("Run this installer as root")
    bundle = Path(__file__).resolve().parent
    backup = Path("/var/backups") / ("wod-deploy-" + datetime.datetime.now().strftime("%Y%m%d-%H%M%S"))
    backup.mkdir(mode=0o700)
    for name in ("/home/ergo/ircd.yaml", "/etc/nginx/sites-available/warofdawn", "/etc/systemd/system/wod-api.service"):
        if Path(name).exists():
            install(name, backup / Path(name).name, 0o600)
    run("python3", "-m", "unittest", "discover", "-s", str(bundle), "-p", "test_*.py", "-q")
    try:
        user = pwd.getpwnam("wod-api")
    except KeyError:
        run("useradd", "--system", "--home-dir", "/var/lib/wod-api", "--shell", "/usr/sbin/nologin", "wod-api")
        user = pwd.getpwnam("wod-api")
    ergo = pwd.getpwnam("ergo")
    config = Path("/etc/wod-api")
    config.mkdir(exist_ok=True)
    config.chmod(0o751)
    secret_path = config / "secrets.json"
    secret = json.loads(secret_path.read_text())
    for name in ("CODE_KEY", "BOT_TOKEN", "IRC_OPER_PASSWORD", "INTERNAL_KEY"):
        secret.setdefault(name, secrets.token_urlsafe(48))
    tmp = config / "secrets.new"
    tmp.write_text(json.dumps(secret))
    tmp.chmod(0o600)
    tmp.replace(secret_path)
    auth = config / "irc-auth.json"
    auth.write_text(json.dumps({"INTERNAL_KEY": secret["INTERNAL_KEY"]}))
    auth.chmod(0o640)
    os.chown(auth, 0, ergo.pw_gid)
    install("/opt/wod-api/banned_words.txt", config / "banned_words.txt")
    tls = Path("/etc/wod-tls")
    tls.mkdir(exist_ok=True)
    tls.chmod(0o750)
    os.chown(tls, 0, ergo.pw_gid)
    for filename, mode in (("fullchain.pem", 0o644), ("privkey.pem", 0o640)):
        install(Path("/etc/letsencrypt/live/wod-ip") / filename, tls / filename, mode)
        os.chown(tls / filename, 0, ergo.pw_gid)
    irc_path = Path("/home/ergo/ircd.yaml")
    irc = irc_path.read_text()
    listeners = '    listeners:\n        "127.0.0.1:6667":\n'
    for port in (7000, 8088):
        listeners += f'        ":{port}":\n            tls:\n                cert: /etc/wod-tls/fullchain.pem\n                key: /etc/wod-tls/privkey.pem\n            min-tls-version: 1.2\n'
    irc, count = re.subn(r"(?ms)^    listeners:\n.*?(?=^\S)", listeners + "\n", irc, count=1)
    if count != 1:
        raise SystemExit("IRC listener section was not found; configuration left unchanged")
    irc = re.sub(r"(?ms)^# BEGIN WOD SECURITY\n.*?^# END WOD SECURITY\n?", "", irc)
    oper_hash = bcrypt.hashpw(secret["IRC_OPER_PASSWORD"].encode(), bcrypt.gensalt(rounds=12)).decode()
    irc += '\n# BEGIN WOD SECURITY\noper-classes:\n    wod-revocation:\n        title: Account security service\n        capabilities: ["kill"]\nopers:\n    wodservice:\n        class: wod-revocation\n        hidden: true\n        password: "' + oper_hash + '"\nlogging:\n    - method: stderr\n      level: info\n      type: "* -userinput -useroutput"\n# END WOD SECURITY\n'
    candidate = Path("/home/ergo/ircd.security.yaml")
    candidate.write_text(irc)
    candidate.chmod(0o600)
    os.chown(candidate, ergo.pw_uid, ergo.pw_gid)
    # --smoke actually binds listeners; use ephemeral loopback ports and a disposable datastore.
    check_config = Path("/home/ergo/ircd.security-check.yaml")
    check_db = Path("/home/ergo/ircd.security-check.db")
    shutil.copyfile("/home/ergo/ircd.db", check_db)
    check_db.chmod(0o600)
    os.chown(check_db, ergo.pw_uid, ergo.pw_gid)
    check = irc.replace('"127.0.0.1:6667"', '"127.0.0.3:0"').replace('\":7000\"', '\"127.0.0.1:0\"').replace('\":8088\"', '\"127.0.0.2:0\"').replace('/home/ergo/ircd.db', str(check_db))
    check_config.write_text(check)
    check_config.chmod(0o600)
    os.chown(check_config, ergo.pw_uid, ergo.pw_gid)
    try:
        subprocess.run(["sudo", "-u", "ergo", "/home/ergo/ergo", "run", "--conf", str(check_config), "--smoke"], cwd="/home/ergo", check=True)
    finally:
        check_config.unlink(missing_ok=True)
        check_db.unlink(missing_ok=True)
    install(bundle / "nginx.conf", "/etc/nginx/sites-available/warofdawn")
    run("nginx", "-t")
    # Only stop the application after all code tests and both configuration checks passed.
    run("systemctl", "stop", "wod-api")
    state = Path("/var/lib/wod-api")
    state.mkdir(exist_ok=True)
    state.chmod(0o700)
    os.chown(state, user.pw_uid, user.pw_gid)
    database = state / "accounts.db"
    source = database if database.exists() else Path("/opt/wod-api/accounts.db")
    with sqlite3.connect(source) as old, sqlite3.connect(backup / "accounts.db") as dest:
        old.backup(dest)
    (backup / "accounts.db").chmod(0o600)
    if not database.exists():
        shutil.copyfile(source, database)
    database.chmod(0o600)
    os.chown(database, user.pw_uid, user.pw_gid)
    for filename in ("accounts_api.py", "registration_mail.py", "captcha.py", "irc_bridge.py", "schema.sql", "irc-auth.py"):
        install(bundle / filename, Path("/opt/wod-api") / filename)
    # Remove exposed copies of old credentials while preserving restricted rollback copies.
    for old in Path("/opt/wod-api").glob("*"):
        if old.is_file() and (old.name.startswith("accounts.db") or ".bak" in old.name or old.name in ("bot_token.txt", "api.py")):
            if old.name in ("api.py", "bot_token.txt") or ".bak" in old.name:
                install(old, backup / old.name, 0o600)
            os.chown(old, 0, 0)
            old.chmod(0o600)
    candidate.replace(irc_path)
    install(bundle / "wod-api.service", "/etc/systemd/system/wod-api.service")
    for filename in ("wod-certificates.service", "wod-certificates.timer"):
        install(bundle / filename, Path("/etc/systemd/system") / filename)
    install(bundle / "wod-refresh-certificates", "/usr/local/sbin/wod-refresh-certificates", 0o750)
    run("systemctl", "daemon-reload")
    run("systemctl", "restart", "wod-api")
    run("systemctl", "restart", "ergo")
    run("systemctl", "reload", "nginx")
    run("systemctl", "disable", "--now", "certbot.timer")
    run("systemctl", "enable", "--now", "wod-certificates.timer")
    print("Server security deployment completed; backup:", backup)


if __name__ == "__main__":
    main()
