<script>
	import { m } from '#lib/paraglide/messages.js';
	import AuthForm from '#lib/components/AuthForm.svelte';
</script>

<svelte:head>
	<title>{m.register_title()} · AREA</title>
</svelte:head>

<AuthForm mode="register" />
