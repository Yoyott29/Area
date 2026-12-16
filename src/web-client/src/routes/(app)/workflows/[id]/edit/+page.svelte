<script>
	import { page } from '$app/state';
	import SimpleBuilder from '#lib/workflow/SimpleBuilder.svelte';
</script>

{#key page.params.id}
	<SimpleBuilder id={page.params.id} />
{/key}
