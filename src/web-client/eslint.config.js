import js from '@eslint/js';
import svelte from 'eslint-plugin-svelte';
import globals from 'globals';

export default [
	{ ignores: ['.svelte-kit/', 'build/', 'src/lib/paraglide/', 'project.inlang/cache/'] },
	js.configs.recommended,
	...svelte.configs.recommended,
	{
		languageOptions: {
			globals: { ...globals.browser, ...globals.node }
		},
		rules: {
			// The app is served from the root (no paths.base), where resolve() returns its argument unchanged
			'svelte/no-navigation-without-resolve': 'off'
		}
	}
];
