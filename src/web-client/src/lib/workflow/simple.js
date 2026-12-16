// Conversion between a v2 graph and the linear "when / if / then / else" shape of the simple builder.
import { BRANCH_OFFSET, COLUMN_WIDTH, TRIGGER_ID, normalizeCondition } from './model.js';
import { CONDITION_TYPE } from '#lib/state/catalog.svelte.js';

/** @returns {{ ok: true, state: any } | { ok: false, reason: 'conditions'|'merge'|'shape' }} */
export function defToSimple(def) {
	const byId = new Map(def.nodes.map((node) => [node.id, node]));
	const trigger = byId.get(TRIGGER_ID);
	if (!trigger) return { ok: false, reason: 'shape' };
	if (def.nodes.filter((node) => node.type === CONDITION_TYPE).length > 1) return { ok: false, reason: 'conditions' };
	const outs = (id) => def.edges.filter((edge) => edge.from === id);
	const incoming = (id) => def.edges.filter((edge) => edge.to === id).length;
	const seen = new Set([TRIGGER_ID]);
	const item = (node) => ({ id: node.id, type: node.type, params: node.params ?? {}, ...(node.label ? { label: node.label } : {}) });

	function chain(startId) {
		const list = [];
		let id = startId;
		while (id) {
			const node = byId.get(id);
			if (!node || seen.has(id) || incoming(id) !== 1) return null;
			if (node.type === CONDITION_TYPE) return { list, condition: node };
			seen.add(id);
			list.push(item(node));
			const next = outs(id);
			if (next.length > 1 || next[0]?.branch) return null;
			id = next[0]?.to ?? null;
		}
		return { list, condition: null };
	}

	const first = outs(TRIGGER_ID);
	if (first.length > 1 || first[0]?.branch) return { ok: false, reason: 'merge' };
	let pre = [];
	let condition = null;
	let thenList = [];
	let elseList = [];
	if (first[0]) {
		const result = chain(first[0].to);
		if (!result) return { ok: false, reason: 'merge' };
		pre = result.list;
		if (result.condition) {
			seen.add(result.condition.id);
			condition = { id: result.condition.id, params: normalizeCondition(result.condition.params) };
			const branches = outs(condition.id);
			if (branches.some((edge) => edge.branch !== 'then' && edge.branch !== 'else') || branches.filter((e) => e.branch === 'then').length > 1 || branches.filter((e) => e.branch === 'else').length > 1) {
				return { ok: false, reason: 'merge' };
			}
			for (const [branch, setList] of [['then', (l) => (thenList = l)], ['else', (l) => (elseList = l)]]) {
				const edge = branches.find((e) => e.branch === branch);
				if (!edge) continue;
				const sub = chain(edge.to);
				if (!sub || sub.condition) return { ok: false, reason: 'conditions' };
				setList(sub.list);
			}
		}
	}
	if (seen.size !== def.nodes.length) return { ok: false, reason: 'merge' };
	return {
		ok: true,
		state: { settings: { ...def.settings }, trigger: { id: TRIGGER_ID, type: trigger.type, params: trigger.params ?? {} }, pre, condition, thenList, elseList }
	};
}

/** Builds the v2 graph from the simple state, laid out left to right. */
export function simpleToDef(state) {
	const nodes = [];
	const edges = [];
	nodes.push({ id: TRIGGER_ID, type: state.trigger.type, params: state.trigger.params, position: { x: 0, y: 0 } });
	let prev = TRIGGER_ID;
	let column = 0;
	for (const step of state.pre) {
		column++;
		nodes.push({ id: step.id, type: step.type, params: step.params, position: { x: column * COLUMN_WIDTH, y: 0 }, ...(step.label ? { label: step.label } : {}) });
		edges.push({ from: prev, to: step.id });
		prev = step.id;
	}
	if (state.condition) {
		column++;
		const cond = state.condition;
		nodes.push({ id: cond.id, type: CONDITION_TYPE, params: cond.params, position: { x: column * COLUMN_WIDTH, y: 0 } });
		edges.push({ from: prev, to: cond.id });
		for (const [branch, list, y] of [['then', state.thenList, -BRANCH_OFFSET], ['else', state.elseList, BRANCH_OFFSET]]) {
			let from = cond.id;
			list.forEach((step, i) => {
				nodes.push({ id: step.id, type: step.type, params: step.params, position: { x: (column + 1 + i) * COLUMN_WIDTH, y }, ...(step.label ? { label: step.label } : {}) });
				edges.push(i === 0 ? { from, to: step.id, branch } : { from, to: step.id });
				from = step.id;
			});
		}
	}
	return { schemaVersion: 2, settings: state.settings, nodes, edges };
}
