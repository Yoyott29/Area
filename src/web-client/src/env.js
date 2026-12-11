import { defineEnvVars } from '@sveltejs/kit/env';

export const variables = defineEnvVars({
	PUBLIC_API_URL: {
		public: true,
		static: true,
		description: 'The API URL reachable by the browser.',
		schema: (value) => value || 'http://localhost:8080'
	}
});
