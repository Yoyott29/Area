# MVP demo script

A new issue on a public GitHub repository posts a Discord message and, only if its title contains `urgent`, also sends an ntfy push notification. The workflow is followed from the Android app. About 5 minutes once everything is installed.

## Before the demo

1. A public GitHub repository of yours, with issues enabled.
2. A Discord webhook: channel settings, Integrations, Webhooks, copy the URL.
3. An ntfy topic: a long name nobody can guess (`echo "area-$(openssl rand -hex 8)"`). Install the ntfy app on the phone and subscribe to it.
4. A GitHub token without any scope, in `.env` as `GITHUB_TOKEN`: without one GitHub allows 60 requests per hour, which one workflow spends.
5. Phone and computer on the same network. Some networks and phone hotspots block device-to-device traffic: the phone's own hotspot works.
6. A screen recording of a successful run, in case GitHub, Discord or ntfy is down.

## Start

From the repository root:

Create `.env` if there is none (it keeps an existing one), add `GITHUB_TOKEN` to it, then start the stack:

```bash
cp -n .env.example .env
docker compose --profile mobile up --build
```

In a second terminal, the address of the computer, `<IP>` below:

```bash
hostname -I | awk '{print $1}'
```

On the phone, open `http://<IP>:8082/client.apk` and install it. If an AREA app signed with another key is already there, uninstall it first.

## Account and workflow

1. In the app, enter `http://<IP>:8080`, then create an account (password of 8 characters or more).
2. Create the workflow, once per account, from the repository root on the computer. The web wizard cannot express "Discord always, ntfy only if urgent" yet (it puts every reaction under the condition), so this script sends it to the API. It asks for the email and password of the account, the repository owner and name, the Discord webhook URL and the ntfy topic; secrets are typed hidden and written nowhere.

```bash
python3 mobile/create_demo_workflow.py
```

Keep a single enabled automation per repository and webhook: each one posts its own message, so switch off those left on other accounts. `Created and enabled:` means it worked. Wait about one minute before the first issue, so the server has recorded the issues that already exist.

## Show

| Step | Do | The audience sees |
| --- | --- | --- |
| 1 | In the app, tap Refresh | "MVP urgent issues", On |
| 2 | Open the issue `Login page is slow` on GitHub | |
| 3 | In the app, open the automation and tap **Check now** | "Done: the automation ran.", a Discord message |
| 4 | Open the execution | Trigger, condition, Discord, with their status |
| 5 | Open the issue `urgent: server is down`, tap **Check now** | Discord `URGENT` and the ntfy notification on the phone |
| 6 | Go back, switch the automation off, open a third issue | Nothing is sent: the server no longer checks it |

"Check now" also works on a switched-off automation: do not tap it at step 6. The server also checks by itself every minute, so an issue may already be handled when you tap: "No new event found" then appears and the execution is just below.

## If something fails

| Symptom | Look at |
| --- | --- |
| The app cannot reach the server | Is the stack up? Same network? Open `http://<IP>:8080/health` on the phone |
| An execution is "Failed" | Open it: the failed step gives the reason |
| Nothing happens | `docker compose logs server --tail 40` |

After the demo, switch the automation off. Switching it on again handles the issues opened while it was off.
