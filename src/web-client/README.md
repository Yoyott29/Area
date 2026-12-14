# AREA web client

The MVP web client is a SvelteKit application built with Svelte 5, JavaScript, and Vite. Its home page shows the core automation flow and loads the available services from the API catalogue. The `/builder` route provides a schema-driven workflow wizard.

## Development

From this directory:

```sh
npm ci
PUBLIC_API_URL=http://localhost:8080 npm run dev
```

The home page fetches `GET /about.json` from `PUBLIC_API_URL` in the browser and displays the available services. In Docker Compose this URL is passed into the production build; configure it to the API address reachable by the user's browser.

The workflow builder reads trigger, reaction, and parameter schemas from `/about.json`, then submits validated workflows to `POST /areas`. Sign in at `/login` or create an account at `/register` before saving. The API requires a bearer token; the web client keeps it in `sessionStorage`, so a reload or an address typed in the same tab keeps you signed in, and closing the tab signs you out. A token the API refuses (expired, or signed with another key) is dropped at the first 401. The builder never invents nodes: if the live catalog has no reaction connector, it explains that a valid automation cannot yet be created.

The header shows sign-in and registration links while signed out. Once signed in, it shows the builder, automations, services, and a sign-out action.

The `/automations` page lists the signed-in user's automations, lets them enable or pause each one, and loads the 20 most recent runs on demand. Run status reflects failed steps even if the API's overall run status says `succeeded`.

The login and register pages also offer the identity providers the API lists at `GET /auth/oidc/providers` ("Continue with Google", once Google is configured on the API). The provider sends the browser back to `/login/callback`, which trades the one-time code for the access token and only accepts a code that carries the state this tab started with.

The `/services` page loads authentication requirements from `/about.json` and starts OAuth through `GET /connections/{serviceId}/start`. The current API cannot list existing connections, confirm their status, disconnect them, or redirect the callback back to the client, so the page reports those limitations instead of assuming a connection succeeded.

For a guided end-to-end browser demo, see [DEMO.md](./DEMO.md).

The dev server prints its local URL. Use these commands before opening a PR:

```sh
npm test
npm run check
npm run build
```

## Structure

- `src/routes/` contains SvelteKit routes (`/builder`, `/automations`, `/services`, login/register, `/login/callback`) and the global stylesheet.
- `src/lib/components/` contains shared UI components: the app header, language switcher, action button, and feature card.
- `messages/fr.json` and `messages/en.json` contain the French and English translations.
- `project.inlang/settings.json` configures Paraglide, which generates message functions in `src/lib/paraglide/`.

The generated Paraglide files are build output and are not committed. Add or update translation keys in both locale files, then use the generated functions from `#lib/paraglide/messages.js`. Application source stays in JavaScript; `svelte-check` is used for Svelte diagnostics.
