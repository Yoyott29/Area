// Merges messages/parts/<area>.<locale>.json into messages/<locale>.json, then compiles Paraglide.
// Fails on a duplicate key or invalid JSON; warns when a key exists in one locale only.
// Usage: npm run i18n

import { execFileSync } from 'node:child_process';
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const partsDir = join(root, 'messages', 'parts');
const settings = JSON.parse(readFileSync(join(root, 'project.inlang', 'settings.json'), 'utf8'));
const locales = settings.locales;
const KEY = /^[a-z][a-z0-9_]*$/;

const files = readdirSync(partsDir).filter((file) => file.endsWith('.json')).sort();
const merged = Object.fromEntries(locales.map((locale) => [locale, {}]));
const origin = Object.fromEntries(locales.map((locale) => [locale, {}]));
const errors = [];

for (const file of files) {
	const match = /^([a-z0-9-]+)\.([a-zA-Z-]+)\.json$/.exec(file);
	if (!match || !locales.includes(match[2])) {
		errors.push(`${file}: expected <area>.<${locales.join('|')}>.json`);
		continue;
	}
	const locale = match[2];
	let content;
	try {
		content = JSON.parse(readFileSync(join(partsDir, file), 'utf8'));
	} catch (error) {
		errors.push(`${file}: invalid JSON (${error.message})`);
		continue;
	}
	for (const [key, value] of Object.entries(content)) {
		if (key === '$schema') continue;
		if (!KEY.test(key)) errors.push(`${file}: invalid key "${key}" (snake_case expected)`);
		if (typeof value !== 'string') errors.push(`${file}: "${key}" must be a string`);
		if (key in merged[locale]) {
			errors.push(`${file}: duplicate key "${key}" (already in ${origin[locale][key]})`);
			continue;
		}
		merged[locale][key] = value;
		origin[locale][key] = file;
	}
}

if (errors.length) {
	console.error(`i18n: ${errors.length} error(s)\n  ${errors.join('\n  ')}`);
	process.exit(1);
}

const base = settings.baseLocale;
for (const locale of locales) {
	if (locale === base) continue;
	const missing = Object.keys(merged[base]).filter((key) => !(key in merged[locale]));
	const extra = Object.keys(merged[locale]).filter((key) => !(key in merged[base]));
	if (missing.length) console.warn(`i18n: ${locale} is missing ${missing.length} key(s): ${missing.join(', ')}`);
	if (extra.length) console.warn(`i18n: ${locale} has ${extra.length} key(s) not in ${base}: ${extra.join(', ')}`);
}

for (const locale of locales) {
	const sorted = { $schema: 'https://inlang.com/schema/inlang-message-format' };
	for (const key of Object.keys(merged[locale]).sort()) sorted[key] = merged[locale][key];
	writeFileSync(join(root, 'messages', `${locale}.json`), JSON.stringify(sorted, null, '\t') + '\n');
	console.log(`i18n: messages/${locale}.json (${Object.keys(merged[locale]).length} keys)`);
}

// Same options as paraglideVitePlugin in vite.config.js; the strategy is Paraglide's default.
execFileSync(
	'npx',
	[
		'@inlang/paraglide-js',
		'compile',
		'--project',
		'./project.inlang',
		'--outdir',
		'./src/lib/paraglide',
		'--strategy',
		'cookie',
		'globalVariable',
		'baseLocale',
		'--output-structure',
		'message-modules',
		'--no-emit-ts-declarations',
		'--silent'
	],
	{ cwd: root, stdio: 'inherit' }
);
console.log('i18n: paraglide compiled');
