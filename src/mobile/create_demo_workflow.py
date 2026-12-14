#!/usr/bin/env python3
"""Creates the MVP workflow for an existing account, because the web wizard cannot express it yet
(it puts every reaction under the condition).

GitHub new issue -> Discord; if the title contains "urgent": Discord + ntfy.
Secrets are asked at run time and never written to disk.

Usage: python3 src/mobile/create_demo_workflow.py [server]   (default http://localhost:8080)
"""
import getpass
import json
import sys
import urllib.error
import urllib.request

BASE = (sys.argv[1] if len(sys.argv) > 1 else "http://localhost:8080").rstrip("/")


def call(path, body, token=None):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = "Bearer " + token
    request = urllib.request.Request(BASE + path, json.dumps(body).encode(), headers)
    try:
        with urllib.request.urlopen(request, timeout=20) as response:
            return json.load(response)
    except urllib.error.HTTPError as error:
        sys.exit(f"{path}: HTTP {error.code} {error.read().decode()}")


email = input("Account email (the one used in the app): ")
token = call("/auth/login", {"email": email, "password": getpass.getpass("Password: ")})["accessToken"]
owner = input("GitHub owner of the public test repository: ")
repo = input("Repository name: ")
webhook = getpass.getpass("Discord webhook URL (hidden): ")
topic = input("ntfy topic (long and hard to guess): ")


def discord(node_id, prefix):
    content = prefix + " #{{trigger.number}} {{trigger.title}}\n{{trigger.url}}"
    return {"id": node_id, "type": "discord.send_webhook_message",
            "params": {"content": content, "webhook_url": webhook}}


definition = {
    "schemaVersion": 1,
    "trigger": {"id": "trigger", "type": "github.new_issue", "params": {"owner": owner, "repo": repo}},
    "steps": [],
    "condition": {"id": "is_urgent", "type": "core.condition",
                  "params": {"left": "{{trigger.title}}", "operator": "contains", "right": "urgent"}},
    "then": [discord("discord_urgent", "URGENT"),
             {"id": "push", "type": "ntfy.send_notification",
              "params": {"topic": topic, "title": "Urgent issue", "message": "{{trigger.title}}"}}],
    "else": [discord("discord_info", "New issue")],
}
area = call("/areas", {"name": "MVP urgent issues", "definition": definition}, token)
print("Created and enabled:", area["id"])
