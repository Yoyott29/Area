<script>
	import { m } from '#lib/paraglide/messages.js';
	import AuthForm from '../AuthForm.svelte';
</script>

<svelte:head>
	<title>{m.auth_login_title()} · AREA</title>
</svelte:head>

<AuthForm mode="login" />
