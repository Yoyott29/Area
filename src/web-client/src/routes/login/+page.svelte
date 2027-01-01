<script>
	import { page } from '$app/state';
	import { m } from '#lib/paraglide/messages.js';
	import AppHeader from '#lib/components/AppHeader.svelte';
	import AuthForm from '#lib/components/AuthForm.svelte';
	import { readConfirmation } from '#lib/api/validation-messages.js';

	const confirmed = $derived(readConfirmation(page.url.searchParams.get('confirmed')));
</script>

<svelte:head>
	<title>{m.login_title()} — AREA</title>
</svelte:head>

<AppHeader />
<main>
	<AuthForm mode="login" {confirmed} />
</main>
