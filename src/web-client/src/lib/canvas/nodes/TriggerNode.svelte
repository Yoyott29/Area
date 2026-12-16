<script>
	import NodeShell from '../NodeShell.svelte';
	let { id, selected = false } = $props();
</script>

<NodeShell {id} {selected} kind="trigger" target={false} />
