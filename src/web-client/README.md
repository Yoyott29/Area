# AREA web client

The MVP web client is a SvelteKit application built with Svelte 5, JavaScript, and Vite. Its home page shows the core automation flow and loads the available services from the API catalogue. Registration and login screens are available; workflow editing is not implemented yet.

## Development

From this directory:

```sh
npm ci
PUBLIC_API_URL=http://localhost:8080 npm run dev
```

The home page fetches `GET /about.json` from `PUBLIC_API_URL` in the browser and displays the available services. In Docker Compose this URL is passed into the production build; configure it to the API address reachable by the user's browser.

The `/login` and `/register` forms call the API's `/auth/login` and `/auth/register` endpoints from JavaScript. Authentication endpoints are placeholders until server issue S3 is complete; the forms display a warning and do not persist a real account or session.

The dev server prints its local URL. Use these commands before opening a PR:

```sh
npm run check
npm run build
```

## Structure

- `src/routes/` contains SvelteKit routes and the global stylesheet.
- `src/lib/components/` contains shared UI components: the app header, language switcher, action button, and feature card.
- `messages/fr.json` and `messages/en.json` contain the French and English translations.
- `project.inlang/settings.json` configures Paraglide, which generates message functions in `src/lib/paraglide/`.

The generated Paraglide files are build output and are not committed. Add or update translation keys in both locale files, then use the generated functions from `#lib/paraglide/messages.js`. Application source stays in JavaScript; `svelte-check` is used for Svelte diagnostics.
