<script>
	import { SvelteFlowProvider } from '@xyflow/svelte';
	import FlowInner from './FlowInner.svelte';

	/** The xyflow canvas of the editor (needs the editor in context). */
</script>

<SvelteFlowProvider>
	<FlowInner />
</SvelteFlowProvider>
