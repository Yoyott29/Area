// Shared helpers for runs and workflow graphs.

export const ACTIVE_STATUSES = new Set(['queued', 'running', 'waiting_retry']);
export const FAILED_STATUSES = new Set(['failed', 'dead_letter']);

export const isActiveRun = (run) => ACTIVE_STATUSES.has(run?.status);
export const isFailedRun = (run) => FAILED_STATUSES.has(run?.status);

/** Duration in ms of a run or step, or null while unfinished. */
export function durationMs(item, fallbackStart) {
	const start = Date.parse(item?.startedAt ?? item?.createdAt ?? fallbackStart ?? '');
	const end = Date.parse(item?.finishedAt ?? '');
	if (Number.isNaN(start) || Number.isNaN(end)) return null;
	return Math.max(0, end - start);
}

/** First failed step of a run, if any. */
export const failedStep = (run) => run?.steps?.find((step) => step.status === 'failed') ?? null;

/** Reads the `trigger`, nodes and edges of a v1 or v2 definition as { nodes: Map, edges: [{from,to,branch}] }. */
export function normalizeDefinition(definition) {
	const nodes = new Map();
	const edges = [];
	if (!definition || typeof definition !== 'object') return { nodes, edges };
	if (definition.schemaVersion === 2 || Array.isArray(definition.nodes)) {
		for (const node of definition.nodes ?? []) nodes.set(node.id, node);
		for (const edge of definition.edges ?? []) edges.push({ from: edge.from, to: edge.to, branch: edge.branch ?? null });
		return { nodes, edges };
	}
	// v1: trigger -> steps -> condition -> then / else
	const trigger = definition.trigger ? { ...definition.trigger, id: definition.trigger.id ?? 'trigger' } : null;
	if (!trigger) return { nodes, edges };
	nodes.set(trigger.id, trigger);
	let previous = trigger.id;
	const chain = (list, from, branch) => {
		let last = from;
		let first = true;
		for (const step of list ?? []) {
			nodes.set(step.id, step);
			edges.push({ from: last, to: step.id, branch: first ? branch : null });
			last = step.id;
			first = false;
		}
		return last;
	};
	previous = chain(definition.steps, previous, null);
	if (definition.condition) {
		nodes.set(definition.condition.id, definition.condition);
		edges.push({ from: previous, to: definition.condition.id, branch: null });
		chain(definition.then, definition.condition.id, 'then');
		chain(definition.else, definition.condition.id, 'else');
	}
	return { nodes, edges };
}

/** Stable-ish JSON string check used to decide whether a value is worth showing. */
export function hasData(value) {
	if (value == null) return false;
	if (typeof value === 'object') return Object.keys(value).length > 0;
	return true;
}

