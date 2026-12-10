<script>
	import { m } from '#lib/paraglide/messages.js';
	import AppHeader from '#lib/components/AppHeader.svelte';
	import AuthForm from '#lib/components/AuthForm.svelte';
</script>

<svelte:head>
	<title>{m.register_title()} — AREA</title>
</svelte:head>

<AppHeader />
<main>
	<AuthForm mode="register" />
</main>
