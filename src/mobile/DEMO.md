# MVP demo script

**Story:** a new issue on a GitHub repository posts a Discord message; if its title contains `urgent`, a push notification is sent too. The workflow is followed from the Android app. About 5 minutes once everything is installed.

## The day before

- [ ] A public GitHub repository of yours, with issues enabled.
- [ ] A Discord webhook: channel settings, Integrations, Webhooks, copy the URL.
- [ ] An ntfy topic with a name nobody can guess (`echo "area-$(openssl rand -hex 8)"`). Install the ntfy app on the phone and subscribe to it.
- [ ] A GitHub token without any scope, in `.env` as `GITHUB_TOKEN`. Without one, GitHub allows 60 requests per hour, which a single workflow spends.
- [ ] One full rehearsal on the network of the demo room if possible.
- [ ] A screen recording of a successful run, in case GitHub, Discord or ntfy is down.

## Start the stack

From the repository root. The first command keeps an existing `.env`; add `GITHUB_TOKEN` to it before the second.

```bash
cp -n .env.example .env
docker compose --profile mobile up -d --build
```

Find the address of the computer, `<IP>` below:

```bash
hostname -I | awk '{print $1}'
```

Phone and computer must be on the same network. Some networks and hotspots block traffic between devices; the hotspot of the phone itself works.

On the phone, open `http://<IP>:8082/client.apk` and install it. If an AREA app signed with another key is already there, uninstall it first.

## Prepare the account and the workflow

Once per account. The session lasts 24 hours, so log in again on the day of the demo.

1. In the app, enter `http://<IP>:8080`, then create an account (password of 8 characters or more).
2. From the repository root on the computer, create the workflow:

```bash
python3 src/mobile/create_demo_workflow.py
```

The script asks for the email and password of the account, the owner and name of the repository, the Discord webhook URL and the ntfy topic. Secrets are typed hidden and are not written to disk by the script. `Created and enabled:` means it worked.

The script is needed because the web wizard puts every reaction under the condition, so it cannot express "Discord always, ntfy only if urgent".

Then:

- keep **one** enabled automation per repository and webhook, since each one posts its own message;
- wait about one minute before opening the first issue, so that the server records the issues that already exist.

## Show

The texts quoted below are the English ones: tap **EN** before starting.

| Step | Do | The audience sees |
| --- | --- | --- |
| 1 | In the app, tap Refresh | "MVP urgent issues", On |
| 2 | On GitHub, open the issue `Login page is slow` | |
| 3 | In the app, open the automation and tap **Check now** | "Done: the automation ran." and a Discord message |
| 4 | Open the execution | Trigger, condition and Discord, each with its status |
| 5 | Open the issue `urgent: server is down`, tap **Check now** | A Discord message marked `URGENT` and the ntfy notification on the phone |
| 6 | Tap **FR** | The screen switches to French |
| 7 | Go back, switch the automation off, open a third issue | Nothing is sent: the server no longer checks it |

The server also checks by itself every minute. An issue may already be handled when you tap: "No new event found" appears, and the execution is in the list below. This shows that no client needs to be open.

"Check now" also works on a switched-off automation: do not tap it at step 7.

## Likely questions

| Question | Answer |
| --- | --- |
| Can the same issue fire twice? | Not for one automation: each event has a unique key in the database. Two automations on the same repository both react |
| What if a service is down? | The check of the trigger is tried 4 times, then the execution is kept as failed. A failed reaction is reported in the execution and is not retried |
| Why can't the app create a workflow? | The subject asks for the builder on the web client only |

## If something fails

| Symptom | Look at |
| --- | --- |
| The app cannot reach the server | Is the stack up? Same network? Open `http://<IP>:8080/health` on the phone |
| An execution is "Failed" | Open it: the failed step gives the reason |
| Nothing happens | `docker compose logs server --tail 40` |

## After the demo

Switch the automation off. When it is switched on again, the issues opened in the meantime are handled.
