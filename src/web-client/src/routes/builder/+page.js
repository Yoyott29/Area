import { redirect } from '@sveltejs/kit';
import { href } from '#lib/nav.js';

export const load = () => redirect(308, href('/workflows/new'));
