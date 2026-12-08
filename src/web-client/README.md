# AREA web client

The MVP web client is a SvelteKit application built with Svelte 5, JavaScript, and Vite. Its current page is a starter UI showing the core automation flow: trigger, optional condition, and action. API integration, authentication, and workflow editing are not implemented yet.

## Development

From this directory:

```sh
npm ci
npm run dev
```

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
