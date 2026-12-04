import { allPages } from '$lib/pages.js';

export const prerender = false;

export function GET({ url }) {
  const paths = ['/', ...allPages.map((page) => page.path)];
  const urls = paths.map((path) => `  <url><loc>${url.origin}${path}</loc></url>`).join('\n');
  const body = `<?xml version="1.0" encoding="UTF-8"?>
<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">
${urls}
</urlset>
`;

  return new Response(body, { headers: { 'Content-Type': 'application/xml' } });
}
