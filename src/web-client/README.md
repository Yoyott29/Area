# AREA web client

The MVP web client is a SvelteKit application built with Svelte 5, JavaScript, and Vite. Its home page shows the core automation flow and loads the available services from the API catalogue. The `/builder` route provides a schema-driven workflow wizard.

## Development

From this directory:

```sh
npm ci
PUBLIC_API_URL=http://localhost:8080 npm run dev
```

The home page fetches `GET /about.json` from `PUBLIC_API_URL` in the browser and displays the available services. In Docker Compose this URL is passed into the production build; configure it to the API address reachable by the user's browser.

The workflow builder reads trigger, reaction, and parameter schemas from `/about.json`, then submits the workflow to `POST /areas`. Until backend issue #6 is complete, the API may return placeholder responses and not persist workflows; the builder reports this limitation and validates required node parameters locally.

The dev server prints its local URL. Use these commands before opening a PR:

```sh
npm test
npm run check
npm run build
```

## Structure

- `src/routes/` contains SvelteKit routes and the global stylesheet.
- `src/lib/components/` contains shared UI components: the app header, language switcher, action button, and feature card.
- `messages/fr.json` and `messages/en.json` contain the French and English translations.
- `project.inlang/settings.json` configures Paraglide, which generates message functions in `src/lib/paraglide/`.

The generated Paraglide files are build output and are not committed. Add or update translation keys in both locale files, then use the generated functions from `#lib/paraglide/messages.js`. Application source stays in JavaScript; `svelte-check` is used for Svelte diagnostics.
