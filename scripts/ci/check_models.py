#!/usr/bin/env python3
"""The OpenRouter models a new setup starts with are still there, and will be for a while.

    python3 scripts/ci/check_models.py

Reads the defaults from both apps' source and OpenRouter's public model lists (no key), and fails when a default is
missing from them or goes (`expiration_date`) within 60 days. When the lists can't be fetched it says that, as a warning,
and passes: nothing was found out about the models, and the next run asks again. A list in a form this can't read fails,
in those words: it would be unreadable next time too.
"""
import datetime
import http.client
import json
from pathlib import Path
import re
import time
import urllib.error
import urllib.request

ROOT = Path(__file__).resolve().parents[2]
MACOS = "macos/Sources/TypelessCore/Providers.swift"
WINDOWS = "windows/src/TypelessCore/Providers.cs"
LIST = "https://openrouter.ai/api/v1/models"
# OpenRouter lists its speech-to-text models apart from the others.
LISTS = (LIST, LIST + "?output_modalities=transcription")
NOTICE_DAYS = 60

# What each default is for, its name in Swift and in C#.
DEFAULTS = (
    ("speech-to-text", "defaultSTTModel", "DefaultSttModel"),
    ("speech-to-text backup", "defaultBackupSTTModel", "DefaultBackupSttModel"),
    ("clean-up", "defaultChatModel", "DefaultChatModel"),
    ("clean-up backup", "defaultBackupChatModel", "DefaultBackupChatModel"),
)


class Unreachable(Exception):
    """The lists couldn't be fetched: the network, or OpenRouter itself."""


class Unreadable(Exception):
    """Something answered, or is in the source, in a form this script doesn't know."""


def defaults(root=ROOT):
    """(what for, app, model) for every OpenRouter default of both apps."""
    swift = (root / MACOS).read_text(encoding="utf-8")
    csharp = (root / WINDOWS).read_text(encoding="utf-8")
    found = []
    for use, swift_name, csharp_name in DEFAULTS:
        # From the property's head to its OpenRouter line, without running into the next property.
        for app, path, text, pattern in (
            ("macOS", MACOS, swift, rf'var {swift_name}: String \{{(?:(?!\bvar ).)*?case \.openrouter: return "([^"]+)"'),
            ("Windows", WINDOWS, csharp,
             rf'string {csharp_name}\(this ProviderId id\)(?:(?!\bstatic ).)*?ProviderId\.OpenRouter => "([^"]+)"'),
        ):
            match = re.search(pattern, text, re.DOTALL)
            if not match:
                raise Unreadable(f"no OpenRouter model for {use} in {path}: did it move? Look for it in scripts/ci/check_models.py")
            found.append((use, app, match[1]))
    return found


def read_list(body):
    """{model: its expiration_date or None} from a /models answer."""
    try:
        rows = json.loads(body)["data"]
        models = {row["id"]: row.get("expiration_date") for row in rows}
    except (ValueError, KeyError, TypeError, AttributeError) as error:
        raise Unreadable(f"OpenRouter's model list isn't in the form this script reads ({error!r})") from error
    if not models:
        raise Unreadable("OpenRouter's model list is empty")
    return models


def fetch(url, attempts=3, wait=20, open_url=urllib.request.urlopen, sleep=time.sleep):
    for attempt in range(1, attempts + 1):
        try:
            with open_url(url, timeout=30) as response:
                return response.read()
        except urllib.error.HTTPError as error:
            # Turned down rather than in trouble: the list has moved, and would be missing every time.
            if error.code not in (403, 408, 425, 429) and error.code < 500:
                raise Unreadable(f"{url} answered HTTP {error.code}: has the list moved?") from error
            reason = f"HTTP {error.code}"
        except (OSError, http.client.HTTPException) as error:
            reason = str(error) or type(error).__name__
        if attempt < attempts:
            sleep(wait * attempt)
    raise Unreachable(f"{url}: {reason}, {attempts} times")


def problems(found, models, today):
    """One line per model that is gone or goes soon, with what it's used for."""
    uses = {}
    for use, app, model in found:
        uses.setdefault(model, {}).setdefault(use, []).append(app)
    errors = []
    for model, by_use in uses.items():
        what = ", ".join(f"{use} ({' and '.join(apps)})" for use, apps in by_use.items())
        if model not in models:
            errors.append(f"{model}, the default for {what}, is not in OpenRouter's model list any more")
            continue
        date = models[model]
        if date is None:
            continue
        try:
            day = datetime.date.fromisoformat(str(date)[:10])
        except ValueError as error:
            raise Unreadable(f"{model} has an expiration_date this script can't read: {date!r}") from error
        left = (day - today).days
        if left <= NOTICE_DAYS:
            when = f"in {left} days" if left > 0 else "today" if left == 0 else f"{-left} days ago"
            errors.append(f"{model}, the default for {what}, goes on {day} ({when})")
    return errors


def main(today=None, root=ROOT, get=fetch):
    today = today or datetime.datetime.now(datetime.timezone.utc).date()
    try:
        found = defaults(root)
        models = {}
        for url in LISTS:
            models.update(read_list(get(url)))
        errors = problems(found, models, today)
    except Unreachable as error:
        print(f"::warning::Not checked, OpenRouter's model list couldn't be fetched. This says nothing about the models. {error}")
        return 0
    except Unreadable as error:
        print(f"::error::Not checked, this check needs mending. This says nothing about the models. {error}")
        return 2
    for error in errors:
        print(f"::error::{error}. Measure another one (eval/README.md, \"Default model\") and change it in both apps.")
    if errors:
        return 1
    for model in dict.fromkeys(model for _, _, model in found):
        print(f"{model}: listed, " + (f"goes on {models[model]}" if models[model] else "no end date"))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
