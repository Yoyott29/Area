<script>
	import { page } from '$app/state';
	import CanvasEditor from '#lib/canvas/CanvasEditor.svelte';
</script>

{#key page.params.id}
	<CanvasEditor id={page.params.id} />
{/key}
