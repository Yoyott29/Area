# Web demo script

Build and save a GitHub automation in the browser, trigger it with a new urgent issue, then inspect its execution. About 5 minutes once everything is installed.

> **Same backend, different builder capabilities:** web and Android automations are executed by the same server. The Android app does not create workflows; its demo workflow is created by `python3 src/mobile/create_demo_workflow.py`. The web builder supports both `Then` and `Else` branches. In this demo, Discord and ntfy reactions are in `Then`, so they run only when the issue title contains `urgent`; `Else` is left empty.

## Before the demo

1. A public GitHub repository of yours, with issues enabled.
2. A Discord webhook for a test channel.
3. An ntfy topic that is long and hard to guess; subscribe to it in the ntfy app on a phone if you want to show the push notification live.
4. A GitHub token with no permissions for public repositories. Put it in `.env` as `GITHUB_TOKEN`; without it, GitHub limits the whole stack to 60 requests per hour, which one automation polling every minute already uses.
5. Docker Compose and about 10 GB of free disk space for the first build.

## Start

From the repository root, create `.env` if needed and set `GITHUB_TOKEN` in it. The example values work on your own machine; `cp -n` preserves an existing `.env`:

```bash
cp -n .env.example .env
```

Then start the API, database and web client:

```bash
docker compose up --build
```

Open <http://localhost:8081>. The UI is bilingual; the steps below use English labels, so switch to EN in the header if needed. The API health check is at <http://localhost:8080/health>. Keep the terminal open to see container logs.

To preview the interface with simulated color-vision deficiencies, choose a mode from **Color vision simulation** in the header. The setting is remembered by the browser. These are approximate simulations for evaluation, not accessibility fixes or medical tools.

## Create the automation

1. In the web client, create an account or sign in.
2. Open **Build an automation**.
3. In **When**, name it `Web urgent issue demo`. Choose **GitHub — New issue** and enter the public repository's owner and name.
4. In **Only if**, enable the condition. Select the trigger output `title`, operator **contains**, and value `urgent`.
5. In **Then**, add a Discord webhook reaction. Enter the test webhook URL and a message such as:

   ```text
   URGENT #{{trigger.number}} {{trigger.title}}
   {{trigger.url}}
   ```

6. Add an ntfy notification reaction. Enter your topic, title `Urgent issue`, and message `{{trigger.title}}`.
7. Create the automation and confirm the success message.

Before continuing, open **My automations**, refresh the list, and confirm `Web urgent issue demo` is enabled. This verifies that the workflow was saved from the web builder.

To show editing, choose **Edit** beside the automation. The wizard reopens on **When** with the saved name, trigger, condition, and reactions filled in. Keep the name (the rest of this script looks for it), change a reaction field such as the ntfy title, continue through the steps, and choose **Save changes**. The message `Changes saved for automation …` confirms that the existing automation was updated; its enabled state does not change.

The web client has no manual **Check now** button: the GitHub trigger polls once a minute. Its first poll establishes a baseline and deliberately ignores issues that were already open; a baseline poll with no new issue does not create a run in history. After creating the automation, wait at least one minute before opening a **new** issue titled, for example, `urgent: web demo notification`.

## Show

| Step | Do | The audience sees |
| --- | --- | --- |
| 1 | Create and save the automation in **Build an automation** | The success message confirms it was created |
| 2 | Open **My automations** and refresh the list | `Web urgent issue demo`, enabled |
| 3 | Wait at least one minute for the initial baseline poll | No run yet; existing issues are intentionally ignored |
| 4 | Open a new urgent issue on GitHub | The test issue is created |
| 5 | Wait for the next poll (about one minute) | A Discord message, an ntfy notification, and a recorded run |
| 6 | Choose **View runs** for that automation | The latest run, its status, and each step's result |
| 7 | Pause the automation | Its status changes to paused; later issues are no longer polled for it |

The run history loads on demand. Choose **Refresh history** after the poll if the new execution is not listed yet. The page reflects failed steps in the displayed run status.

## If something fails

| Symptom | Look at |
| --- | --- |
| The web client cannot reach the API | Check <http://localhost:8080/health> and that the stack is running |
| No event appears | Confirm the repository is public, wait for the next poll, and check `GITHUB_TOKEN` and GitHub's rate limit |
| A Discord or ntfy message is missing | Open the run history and inspect the failed step and its error |
| The stack has an error | Run `docker compose logs server --tail 40` |

After the demo, pause the automation so it does not continue sending notifications, or delete it from **My automations** if you no longer need it. Deletion also removes its run history.
