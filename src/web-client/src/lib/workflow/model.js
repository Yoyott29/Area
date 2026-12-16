// Pure helpers for workflow definitions (schemaVersion 2 graph). No UI here.
import { m } from '#lib/paraglide/messages.js';
import { catalog, CONDITION_TYPE, UNARY_OPERATORS } from '#lib/state/catalog.svelte.js';

export const ID_PATTERN = /^[a-z][a-z0-9_]{0,31}$/;
export const TRIGGER_ID = 'trigger';
export const CODE_TYPE = 'core.code';
export const COLUMN_WIDTH = 400;
export const BRANCH_OFFSET = 120;

export function newDefinition() {
	return { schemaVersion: 2, settings: { retryOnFailure: true, notifyOnFailure: true }, nodes: [], edges: [] };
}

/** "github.new_issue" -> "New issue". */
export function humanize(type) {
	const name = String(type ?? '').split('.').pop().replaceAll('_', ' ').trim();
	return name ? name.charAt(0).toUpperCase() + name.slice(1) : '';
}

/** Readable label of a param key: "issue_number" -> "Issue number". */
export function humanizeKey(key) {
	return humanize(`.${key}`);
}

/** Unique node id derived from the node type name ("discord.send_embed" -> "send_embed", "send_embed_2"). */
export function uid(type, taken = []) {
	const used = new Set(taken);
	let base = String(type ?? 'node').split('.').pop().toLowerCase().replace(/[^a-z0-9_]/g, '_');
	if (!/^[a-z]/.test(base)) base = `n_${base}`;
	base = base.slice(0, 26);
	if (!used.has(base) && base !== TRIGGER_ID) return base;
	for (let i = 2; ; i++) {
		const candidate = `${base}_${i}`;
		if (!used.has(candidate)) return candidate;
	}
}

export function referenceText(nodeId, key) {
	return `{{${nodeId}.${key}}}`;
}

export function cloneJson(value) {
	return value === undefined ? undefined : JSON.parse(JSON.stringify(value));
}

/* ---------- conditions ---------- */

export function newRule(left = '', operator = 'equals', right = '') {
	return { left, operator, right };
}

/** Condition params in the {match, rules, mode, expression} shape the editor works with. */
export function normalizeCondition(params = {}) {
	const out = { ...params };
	if (out.mode !== 'code') out.mode = 'rules';
	if (!Array.isArray(out.rules)) {
		out.rules = out.left !== undefined || out.operator ? [{ left: out.left ?? '', operator: out.operator ?? 'equals', right: out.right ?? '' }] : [];
	}
	out.match = out.match === 'any' ? 'any' : 'all';
	out.expression = typeof out.expression === 'string' ? out.expression : '';
	delete out.left;
	delete out.operator;
	delete out.right;
	return out;
}

/** Condition params as sent to the API. */
export function cleanCondition(params) {
	const p = normalizeCondition(params);
	if (p.mode === 'code') return { mode: 'code', expression: p.expression };
	return {
		match: p.match,
		rules: p.rules.map((rule) => (UNARY_OPERATORS.has(rule.operator) ? { left: rule.left, operator: rule.operator } : { left: rule.left, operator: rule.operator, right: rule.right ?? '' }))
	};
}

/* ---------- v1 -> v2 ---------- */

function layoutDefaults(nodes) {
	nodes.forEach((node, index) => {
		if (!node.position) node.position = { x: index * COLUMN_WIDTH, y: 0 };
	});
}

/** Accepts a v1 or v2 definition and returns a fresh v2 one (never mutates the input). */
export function fromAny(definition) {
	const src = cloneJson(definition) ?? {};
	const settings = { retryOnFailure: true, notifyOnFailure: true, ...(src.settings ?? {}) };
	if (src.schemaVersion === 2 || Array.isArray(src.nodes)) {
		const nodes = (src.nodes ?? []).map((node) => ({ ...node, params: node.params ?? {} }));
		layoutDefaults(nodes);
		return { schemaVersion: 2, settings, nodes, edges: (src.edges ?? []).map((edge) => ({ ...edge })) };
	}
	// v1: trigger, steps (chain), optional condition then/else.
	const nodes = [];
	const edges = [];
	const taken = [TRIGGER_ID];
	let column = 0;
	const push = (raw, fallbackType, x, y) => {
		let id = raw?.id && ID_PATTERN.test(raw.id) && !taken.includes(raw.id) ? raw.id : uid(raw?.type ?? fallbackType, taken);
		taken.push(id);
		nodes.push({ id, type: raw.type, params: raw.params ?? {}, position: { x, y } });
		return id;
	};
	nodes.push({ id: TRIGGER_ID, type: src.trigger?.type ?? '', params: src.trigger?.params ?? {}, position: { x: 0, y: 0 } });
	let prev = TRIGGER_ID;
	for (const step of src.steps ?? []) {
		column++;
		const id = push(step, 'step', column * COLUMN_WIDTH, 0);
		edges.push({ from: prev, to: id });
		prev = id;
	}
	if (src.condition) {
		column++;
		const condId = push({ ...src.condition, type: CONDITION_TYPE, params: normalizeCondition(src.condition.params) }, 'condition', column * COLUMN_WIDTH, 0);
		edges.push({ from: prev, to: condId });
		for (const [branch, list, y] of [['then', src.then ?? [], -BRANCH_OFFSET], ['else', src.else ?? [], BRANCH_OFFSET]]) {
			let from = condId;
			list.forEach((step, i) => {
				const id = push(step, 'step', (column + 1 + i) * COLUMN_WIDTH, y);
				edges.push(i === 0 ? { from, to: id, branch } : { from, to: id });
				from = id;
			});
		}
	}
	return { schemaVersion: 2, settings, nodes, edges };
}

/** The payload to send to the API. */
export function toDefinition(def) {
	return {
		schemaVersion: 2,
		settings: { retryOnFailure: !!def.settings?.retryOnFailure, notifyOnFailure: !!def.settings?.notifyOnFailure },
		nodes: def.nodes.map((node) => {
			const out = { id: node.id, type: node.type, params: node.type === CONDITION_TYPE ? cleanCondition(node.params) : cleanParams(node.params) };
			if (node.position) out.position = { x: Math.round(node.position.x), y: Math.round(node.position.y) };
			if (node.label) out.label = node.label;
			return out;
		}),
		edges: def.edges.map((edge) => (edge.branch ? { from: edge.from, to: edge.to, branch: edge.branch } : { from: edge.from, to: edge.to }))
	};
}

/** Drops empty optional values so the server applies its defaults. */
export function cleanParams(params = {}) {
	const out = {};
	for (const [key, value] of Object.entries(params)) {
		if (value === undefined || value === null || value === '') continue;
		out[key] = value;
	}
	return out;
}

/** Initial params from a node schema defaults. */
export function defaultParams(schema) {
	const out = {};
	for (const [key, prop] of Object.entries(schema?.properties ?? {})) {
		if (prop.default !== undefined && prop.default !== null) out[key] = prop.default;
	}
	return out;
}

/* ---------- graph ---------- */

export function topologicalOrder(def) {
	const indegree = new Map(def.nodes.map((node) => [node.id, 0]));
	for (const edge of def.edges) if (indegree.has(edge.to)) indegree.set(edge.to, indegree.get(edge.to) + 1);
	const queue = def.nodes.filter((node) => indegree.get(node.id) === 0).map((node) => node.id);
	const order = [];
	while (queue.length) {
		const id = queue.shift();
		order.push(id);
		for (const edge of def.edges) {
			if (edge.from !== id || !indegree.has(edge.to)) continue;
			indegree.set(edge.to, indegree.get(edge.to) - 1);
			if (indegree.get(edge.to) === 0) queue.push(edge.to);
		}
	}
	return order;
}

function ancestors(def, nodeId) {
	const found = new Set();
	const stack = [nodeId];
	while (stack.length) {
		const current = stack.pop();
		for (const edge of def.edges) {
			if (edge.to === current && !found.has(edge.from)) {
				found.add(edge.from);
				stack.push(edge.from);
			}
		}
	}
	return found;
}

/** Keys returned by a core.code body, found with a light scan of its last `return { ... }`. */
function codeKeys(code) {
	const match = /return\s*\{([^]*)\}\s*;?\s*$/.exec(String(code ?? '').trim());
	if (!match) return [];
	const keys = new Set();
	for (const part of match[1].split(/,(?![^({[]*[)}\]])/)) {
		const key = /^\s*(?:\.\.\.)?\s*['"]?([A-Za-z_$][\w$]*)['"]?\s*(?::|$)/.exec(part)?.[1];
		if (key) keys.add(key);
	}
	return [...keys];
}

export function nodeOutputs(node) {
	const info = catalog.findNode(node.type);
	if (node.type === CONDITION_TYPE) {
		return [
			{ key: 'result', type: 'boolean', description: m.wf_output_condition_result() },
			{ key: 'branch', type: 'string', description: m.wf_output_condition_branch() }
		];
	}
	const base = info?.node.outputs ?? [];
	if (node.type === CODE_TYPE) {
		const known = new Set(base.map((output) => output.key));
		const extra = codeKeys(node.params?.code).filter((key) => !known.has(key)).map((key) => ({ key, type: 'any', description: m.wf_output_code_key() }));
		return [...extra, ...base];
	}
	return base;
}

/** Nodes that run before `nodeId` (ancestors), in execution order, with their outputs. */
export function upstreamNodes(def, nodeId) {
	const before = ancestors(def, nodeId);
	const byId = new Map(def.nodes.map((node) => [node.id, node]));
	return topologicalOrder(def)
		.filter((id) => before.has(id))
		.map((id) => {
			const node = byId.get(id);
			const info = catalog.findNode(node.type);
			return {
				id,
				label: node.label || humanize(node.type),
				type: node.type,
				service: info?.service ?? null,
				outputs: nodeOutputs(node)
			};
		});
}

/* ---------- validation ---------- */

function propType(prop) {
	const type = Array.isArray(prop?.type) ? prop.type.find((t) => t !== 'null') : prop?.type;
	return type ?? 'string';
}

function isEmpty(value) {
	return value === undefined || value === null || (typeof value === 'string' && value.trim() === '');
}

/** Local checks before saving. Returns [{ nodeId, key?, message }]; nodeId null = whole workflow. */
export function validateLocal(def, cat = catalog) {
	const issues = [];
	const trigger = def.nodes.find((node) => node.id === TRIGGER_ID);
	if (!trigger || !trigger.type) issues.push({ nodeId: TRIGGER_ID, message: m.wf_error_trigger_missing() });
	if (def.nodes.filter((node) => node.id !== TRIGGER_ID).length === 0) issues.push({ nodeId: null, message: m.wf_error_no_action() });
	for (const node of def.nodes) {
		if (node.type === CONDITION_TYPE) {
			const p = normalizeCondition(node.params);
			if (p.mode === 'code') {
				if (isEmpty(p.expression)) issues.push({ nodeId: node.id, key: 'expression', message: m.wf_error_expression() });
			} else if (p.rules.length === 0) {
				issues.push({ nodeId: node.id, key: 'rules', message: m.wf_error_rules() });
			} else {
				p.rules.forEach((rule, index) => {
					if (isEmpty(rule.left)) issues.push({ nodeId: node.id, key: `rules.${index}.left`, message: m.wf_error_rule_left() });
					if (!UNARY_OPERATORS.has(rule.operator) && isEmpty(rule.right)) issues.push({ nodeId: node.id, key: `rules.${index}.right`, message: m.wf_error_rule_right() });
				});
			}
			continue;
		}
		if (!node.type) continue;
		const info = cat.findNode(node.type);
		if (!info) {
			issues.push({ nodeId: node.id, message: m.wf_error_unknown_node({ type: node.type }) });
			continue;
		}
		const schema = info.node.params ?? {};
		for (const key of schema.required ?? []) {
			if (isEmpty(node.params?.[key])) issues.push({ nodeId: node.id, key, message: m.wf_error_required() });
		}
		for (const [key, prop] of Object.entries(schema.properties ?? {})) {
			const value = node.params?.[key];
			if (isEmpty(value)) continue;
			const type = propType(prop);
			if ((type === 'integer' || type === 'number') && typeof value === 'number') {
				if (prop.minimum !== undefined && value < prop.minimum) issues.push({ nodeId: node.id, key, message: m.wf_error_min({ min: prop.minimum }) });
				else if (prop.maximum !== undefined && value > prop.maximum) issues.push({ nodeId: node.id, key, message: m.wf_error_max({ max: prop.maximum }) });
			}
			if (type === 'string' && typeof value === 'string' && prop.maxLength && value.length > prop.maxLength) {
				issues.push({ nodeId: node.id, key, message: m.wf_error_max_length({ max: prop.maxLength }) });
			}
		}
	}
	return issues;
}

/**
 * Maps API field errors ("definition.nodes[3].params.content", "definition.trigger.params.x")
 * to { [nodeId]: { general: string[], fields: { [paramKey]: string[] } }, '': { general: [...] } }.
 */
export function mapServerErrors(fieldErrors, def) {
	const out = {};
	const slot = (id) => (out[id] ??= { general: [], fields: {} });
	for (const [path, raw] of Object.entries(fieldErrors ?? {})) {
		const messages = Array.isArray(raw) ? raw : [String(raw)];
		let nodeId = '';
		let key = null;
		let match = /nodes\[(\d+)\](?:\.params\.(.+))?/i.exec(path);
		if (match) {
			nodeId = def.nodes[Number(match[1])]?.id ?? '';
			key = match[2] ?? null;
		} else if ((match = /trigger(?:\.params\.(.+))?$/i.exec(path))) {
			nodeId = TRIGGER_ID;
			key = match[1] ?? null;
		} else if ((match = /condition(?:\.params\.(.+))?$/i.exec(path))) {
			nodeId = def.nodes.find((node) => node.type === CONDITION_TYPE)?.id ?? '';
			key = match[1] ?? null;
		}
		const target = slot(nodeId);
		if (key) {
			const first = key.split(/[.[]/)[0];
			const snake = first.replace(/[A-Z]/g, (c, i) => (i ? '_' : '') + c.toLowerCase());
			(target.fields[snake] ??= []).push(...messages);
		} else {
			target.general.push(...messages);
		}
	}
	return out;
}
