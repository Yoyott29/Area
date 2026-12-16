// Left-to-right auto layout by depth (longest path from the roots).
export const COL_W = 312;
export const ROW_H = 150;
const BRANCH_SHIFT = 70;

/** Writes `position` on every node that needs one (all nodes when `force`). */
export function autoLayout(nodes, edges, { force = false } = {}) {
	const ids = new Set(nodes.map((node) => node.id));
	const incoming = new Map(nodes.map((node) => [node.id, []]));
	for (const edge of edges) if (ids.has(edge.from) && ids.has(edge.to)) incoming.get(edge.to).push(edge);

	const depth = new Map();
	const visiting = new Set();
	const depthOf = (id) => {
		if (depth.has(id)) return depth.get(id);
		if (visiting.has(id)) return 0;
		visiting.add(id);
		const parents = incoming.get(id) ?? [];
		const value = parents.length ? Math.max(...parents.map((edge) => depthOf(edge.from))) + 1 : 0;
		visiting.delete(id);
		depth.set(id, value);
		return value;
	};
	for (const node of nodes) depthOf(node.id);

	const columns = new Map();
	for (const node of nodes) {
		const d = depth.get(node.id);
		if (!columns.has(d)) columns.set(d, []);
		columns.get(d).push(node);
	}
	const placed = new Map();
	for (const d of [...columns.keys()].sort((a, b) => a - b)) {
		const list = columns.get(d);
		const wanted = new Map();
		for (const node of list) {
			const parents = incoming.get(node.id) ?? [];
			const ys = parents.map((edge) => (placed.get(edge.from) ?? 0) + (edge.branch === 'then' ? -BRANCH_SHIFT : edge.branch === 'else' ? BRANCH_SHIFT : 0));
			wanted.set(node.id, ys.length ? ys.reduce((a, b) => a + b, 0) / ys.length : 0);
		}
		list.sort((a, b) => wanted.get(a.id) - wanted.get(b.id));
		let floor = -Infinity;
		for (const node of list) {
			const y = Math.max(wanted.get(node.id), floor);
			floor = y + ROW_H;
			placed.set(node.id, y);
			if (force || !node.position) node.position = { x: d * COL_W, y };
		}
	}
	return nodes;
}
