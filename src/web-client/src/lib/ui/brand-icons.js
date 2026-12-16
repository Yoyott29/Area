// Lazy simple-icons lookup: each brand SVG becomes its own tiny chunk, fetched only when shown.
const loaders = import.meta.glob('/node_modules/simple-icons/icons/*.svg', {
	query: '?raw',
	import: 'default'
});

/** @type {Map<string, Promise<string|null>>} */
const cache = new Map();

/** Resolves the SVG path `d` of a simple-icons slug (e.g. "github"), or null if unknown. */
export function loadBrandPath(slug) {
	if (!slug) return Promise.resolve(null);
	const key = `/node_modules/simple-icons/icons/${slug.toLowerCase()}.svg`;
	if (!cache.has(key)) {
		const load = loaders[key];
		cache.set(
			key,
			load
				? load()
						.then((svg) => /\sd="([^"]+)"/.exec(String(svg))?.[1] ?? null)
						.catch(() => null)
				: Promise.resolve(null)
		);
	}
	return cache.get(key);
}

/** Relative luminance (0–1) of a "#RRGGBB" color, used to keep dark brand marks visible on dark themes. */
export function luminance(hex) {
	const match = /^#?([0-9a-f]{6})$/i.exec(hex ?? '');
	if (!match) return 0.5;
	const [r, g, b] = [0, 2, 4].map((index) => {
		const channel = parseInt(match[1].slice(index, index + 2), 16) / 255;
		return channel <= 0.03928 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4;
	});
	return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}
