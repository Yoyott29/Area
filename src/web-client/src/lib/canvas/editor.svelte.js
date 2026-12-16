// State and operations of the canvas editor. The model (nodes/edges) is the source of truth;
// `flowNodes` / `flowEdges` are what @xyflow/svelte renders and mutates (drag, selection).
import { getContext, setContext } from 'svelte';
import { m } from '#lib/paraglide/messages.js';
import { listWorkflowRuns, runWorkflowNow } from '#lib/api/workflows.js';
import { errorMessage } from '#lib/api/client.js';
import { catalog, CONDITION_TYPE } from '#lib/state/catalog.svelte.js';
import { toast } from '#lib/state/toasts.svelte.js';
import { isActiveRun } from '#lib/runs/helpers.js';
import {
	CODE_TYPE,
	TRIGGER_ID,
	cloneJson,
	defaultParams,
	fromAny,
	humanize,
	mapServerErrors,
	newDefinition,
	newRule,
	nodeOutputs,
	normalizeCondition,
	toDefinition,
	uid,
	upstreamNodes,
	validateLocal
} from '#lib/workflow/model.js';
import { COL_W, ROW_H, autoLayout } from './layout.js';

const KEY = Symbol('canvas-editor');
export const setEditor = (editor) => setContext(KEY, editor);
export const getEditor = () => getContext(KEY);

export const edgeId = (edge) => `${edge.from}:${edge.branch ?? 'out'}>${edge.to}`;

/** Node component kind: 'trigger' | 'condition' | 'code' | 'action'. */
export function kindOf(node) {
	if (node.id === TRIGGER_ID) return 'trigger';
	if (node.type === CONDITION_TYPE) return 'condition';
	if (node.type === CODE_TYPE) return 'code';
	return 'action';
}

/** Node title: custom label, else the humanized type ("If / Else" for conditions). */
export function titleOf(node) {
	if (node.label) return node.label;
	if (node.type === CONDITION_TYPE) return m.editor_if_else();
	return node.type ? humanize(node.type) : m.editor_node_empty();
}

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

export class CanvasEditor {
	id = $state(null);
	name = $state('');
	enabled = $state(false);
	settings = $state({ ...newDefinition().settings });
	nodes = $state([]);
	edges = $state([]);
	flowNodes = $state.raw([]);
	flowEdges = $state.raw([]);
	savedJson = $state('');
	showIssues = $state(false);
	serverErrors = $state.raw({});
	run = $state.raw(null);
	testing = $state(false);
	runOpen = $state(false);
	settingsOpen = $state(false);
	picker = $state({ open: false, kind: 'action', from: null, branch: null });
	/** Set by the canvas: { fitView, screenToFlowPosition, reveal } */
	flow = null;
	lastAdded = null;
	disposed = false;

	byId = $derived(new Map(this.nodes.map((node) => [node.id, node])));
	definition = $derived.by(() => {
		const positions = new Map(this.flowNodes.map((node) => [node.id, node.position]));
		return {
			settings: this.settings,
			nodes: this.nodes.map((node) => ({ ...node, position: positions.get(node.id) ?? node.position })),
			edges: this.edges
		};
	});
	payload = $derived(toDefinition(this.definition));
	json = $derived(JSON.stringify([this.name, this.payload]));
	dirty = $derived(this.json !== this.savedJson);
	issues = $derived(validateLocal(this.definition, catalog));
	hasTrigger = $derived(this.nodes.some((node) => node.id === TRIGGER_ID));
	selectedIds = $derived(this.flowNodes.filter((node) => node.selected).map((node) => node.id));
	selectedId = $derived(this.selectedIds.length === 1 ? this.selectedIds[0] : null);
	selected = $derived(this.selectedId ? (this.byId.get(this.selectedId) ?? null) : null);
	stepsById = $derived(new Map((this.run?.steps ?? []).map((step) => [step.nodeId, step])));

	openPicker(kind = 'action', from = null, branch = null) {
		this.picker = { open: true, kind, from, branch };
	}

	/* ---------- load ---------- */

	/** Replaces the whole model from an API definition (v1 or v2). */
	load(definition, { name = '', enabled = false, id = null } = {}) {
		const needsLayout = Array.isArray(definition?.nodes) && definition.nodes.some((node) => !node.position);
		const def = fromAny(definition ?? newDefinition());
		if (needsLayout) {
			const raw = new Set(definition.nodes.filter((node) => !node.position).map((node) => node.id));
			for (const node of def.nodes) if (raw.has(node.id)) delete node.position;
			autoLayout(def.nodes, def.edges);
			// Nodes that already had positions keep them only if all had; otherwise lay out all.
			if (raw.size !== def.nodes.length) autoLayout(def.nodes, def.edges, { force: true });
		}
		this.id = id;
		this.name = name;
		this.enabled = enabled;
		this.settings = def.settings;
		this.nodes = def.nodes;
		this.edges = def.edges;
		this.flowNodes = [];
		this.flowEdges = [];
		this.run = null;
		this.showIssues = false;
		this.serverErrors = {};
		this.sync([]);
		this.savedJson = this.json;
	}

	markSaved() {
		this.savedJson = this.json;
	}

	dispose() {
		this.disposed = true;
	}

	/* ---------- flow sync ---------- */

	/** Rebuilds the xyflow arrays from the model. `select`: ids to select (default: keep selection). */
	sync(select, { reposition = false } = {}) {
		const keep = new Set(select ?? this.selectedIds);
		const keepEdges = new Set(this.flowEdges.filter((edge) => edge.selected).map((edge) => edge.id));
		const old = new Map(this.flowNodes.map((node) => [node.id, node]));
		this.flowNodes = this.nodes.map((node) => {
			const prev = reposition ? null : old.get(node.id);
			const position = prev ? prev.position : { ...(node.position ?? { x: 0, y: 0 }) };
			return { ...(prev ?? {}), id: node.id, type: kindOf(node), position, data: {}, selected: keep.has(node.id), ariaLabel: titleOf(node) };
		});
		this.flowEdges = this.edges.map((edge) => {
			const id = edgeId(edge);
			return { id, source: edge.from, target: edge.to, sourceHandle: edge.branch ?? 'out', type: 'signal', data: { branch: edge.branch ?? null }, selected: keepEdges.has(id) };
		});
		for (const node of this.flowNodes) {
			const model = this.byId.get(node.id);
			if (model) model.position = { ...node.position };
		}
	}

	select(id) {
		this.flowNodes = this.flowNodes.map((node) => ({ ...node, selected: node.id === id }));
		this.flowEdges = this.flowEdges.map((edge) => (edge.selected ? { ...edge, selected: false } : edge));
	}

	deselect() {
		if (!this.selectedIds.length && !this.flowEdges.some((edge) => edge.selected)) return;
		this.flowNodes = this.flowNodes.map((node) => (node.selected ? { ...node, selected: false } : node));
		this.flowEdges = this.flowEdges.map((edge) => (edge.selected ? { ...edge, selected: false } : edge));
	}

	/* ---------- graph queries ---------- */

	outgoing(id, branch = null) {
		return this.edges.filter((edge) => edge.from === id && (branch === null || edge.branch === branch)).length;
	}

	reaches(from, to) {
		const seen = new Set();
		const stack = [from];
		while (stack.length) {
			const current = stack.pop();
			if (current === to) return true;
			if (seen.has(current)) continue;
			seen.add(current);
			for (const edge of this.edges) if (edge.from === current) stack.push(edge.to);
		}
		return false;
	}

	upstream(id) {
		return upstreamNodes(this.definition, id);
	}

	outputsOf(id) {
		const node = this.byId.get(id);
		return node ? nodeOutputs(node) : [];
	}

	/* ---------- editing ---------- */

	firstRef() {
		const trigger = this.byId.get(TRIGGER_ID);
		const output = trigger?.type ? catalog.findNode(trigger.type)?.node.outputs?.[0] : null;
		return output ? `{{trigger.${output.key}}}` : '';
	}

	freeBranch(sourceId) {
		return this.outgoing(sourceId, 'then') === 0 ? 'then' : this.outgoing(sourceId, 'else') === 0 ? 'else' : 'then';
	}

	defaultSource() {
		if (this.selectedId && this.byId.has(this.selectedId)) return this.selectedId;
		if (this.lastAdded && this.byId.has(this.lastAdded)) return this.lastAdded;
		return this.hasTrigger ? TRIGGER_ID : null;
	}

	/** Adds a node. `from`/`branch`: connect from this node. `position`: flow coordinates (top-left). */
	addNode(type, { position, from, branch, connect = true } = {}) {
		const info = catalog.findNode(type);
		if (!info) return null;
		const isTrigger = info.kind === 'trigger';
		if (isTrigger && this.hasTrigger) return null;
		const id = isTrigger ? TRIGGER_ID : uid(type, this.nodes.map((node) => node.id));
		const params = type === CONDITION_TYPE ? normalizeCondition({ rules: [newRule(this.firstRef(), 'contains', '')] }) : defaultParams(info.node.params);

		let source = null;
		if (!isTrigger && connect) {
			source = from ?? (position ? null : this.defaultSource());
			if (source && !this.byId.has(source)) source = null;
		}
		let edgeBranch = null;
		if (source && this.byId.get(source).type === CONDITION_TYPE) edgeBranch = branch ?? this.freeBranch(source);

		let at = position;
		if (!at) {
			const origin = source ? this.flowNodes.find((node) => node.id === source)?.position : null;
			if (origin) {
				const siblings = this.outgoing(source);
				const shift = edgeBranch === 'then' ? -70 : edgeBranch === 'else' ? 70 : 0;
				at = { x: origin.x + COL_W, y: origin.y + shift + (edgeBranch ? 0 : siblings * ROW_H) };
			} else if (this.flowNodes.length) {
				at = { x: Math.max(...this.flowNodes.map((node) => node.position.x)) + COL_W, y: 0 };
			} else {
				at = { x: 0, y: 0 };
			}
		}
		at = this.freeSpot(at);

		this.nodes.push({ id, type, params, position: at });
		if (source) this.edges.push(edgeBranch ? { from: source, to: id, branch: edgeBranch } : { from: source, to: id });
		this.lastAdded = id;
		this.sync([id]);
		this.flow?.reveal(id);
		return id;
	}

	freeSpot(at) {
		const taken = this.flowNodes.map((node) => ({ x: node.position.x, y: node.position.y, w: node.measured?.width ?? 300, h: node.measured?.height ?? 120 }));
		const point = { ...at };
		const hits = (p) => point.x < p.x + p.w + 20 && p.x < point.x + 300 && point.y < p.y + p.h + 20 && p.y < point.y + 210;
		for (let i = 0; i < 30 && taken.some(hits); i++) point.y += 40;
		return point;
	}

	/** Validates and adds an edge. Returns an error message or null. */
	checkConnection({ source, target, sourceHandle }) {
		if (!source || !target) return m.editor_conn_invalid();
		if (source === target) return m.editor_conn_self();
		if (target === TRIGGER_ID) return m.editor_conn_into_trigger();
		const from = this.byId.get(source);
		if (!from || !this.byId.has(target)) return m.editor_conn_invalid();
		if (from.type === CONDITION_TYPE && sourceHandle !== 'then' && sourceHandle !== 'else') return m.editor_conn_branch();
		if (from.type !== CONDITION_TYPE && sourceHandle && sourceHandle !== 'out') return m.editor_conn_invalid();
		if (this.edges.some((edge) => edge.from === source && edge.to === target)) return m.editor_conn_duplicate();
		if (this.reaches(target, source)) return m.editor_conn_cycle();
		return null;
	}

	connect(connection) {
		const problem = this.checkConnection(connection);
		if (problem) {
			toast.error(problem);
			return false;
		}
		const from = this.byId.get(connection.source);
		const branch = from.type === CONDITION_TYPE ? connection.sourceHandle : null;
		this.edges.push(branch ? { from: connection.source, to: connection.target, branch } : { from: connection.source, to: connection.target });
		this.sync();
		return true;
	}

	removeEdge(id) {
		this.edges = this.edges.filter((edge) => edgeId(edge) !== id);
		this.sync();
	}

	removeNodes(ids) {
		const gone = new Set(ids);
		if (!gone.size) return;
		this.nodes = this.nodes.filter((node) => !gone.has(node.id));
		this.edges = this.edges.filter((edge) => !gone.has(edge.from) && !gone.has(edge.to));
		if (gone.has(this.lastAdded)) this.lastAdded = null;
		this.sync([]);
	}

	/** xyflow `ondelete`. */
	applyDeletion(nodes, edges) {
		const gone = new Set((edges ?? []).map((edge) => edge.id));
		this.edges = this.edges.filter((edge) => !gone.has(edgeId(edge)));
		this.removeNodes((nodes ?? []).map((node) => node.id));
	}

	deleteSelection() {
		const nodes = this.selectedIds;
		const edges = this.flowEdges.filter((edge) => edge.selected).map((edge) => edge.id);
		if (!nodes.length && !edges.length) return;
		this.applyDeletion(nodes.map((id) => ({ id })), edges.map((id) => ({ id })));
	}

	duplicate(id = this.selectedId) {
		const node = id ? this.byId.get(id) : null;
		if (!node || node.id === TRIGGER_ID) return null;
		const position = this.flowNodes.find((n) => n.id === id)?.position ?? node.position;
		const copyId = uid(node.type, this.nodes.map((n) => n.id));
		this.nodes.push({ id: copyId, type: node.type, params: cloneJson($state.snapshot(node.params)), label: node.label, position: this.freeSpot({ x: position.x + 40, y: position.y + 110 }) });
		this.lastAdded = copyId;
		this.sync([copyId]);
		this.flow?.reveal(copyId);
		return copyId;
	}

	tidy() {
		for (const node of this.nodes) delete node.position;
		autoLayout(this.nodes, this.edges, { force: true });
		this.sync(undefined, { reposition: true });
		queueMicrotask(() => this.flow?.fitView());
	}

	/* ---------- issues ---------- */

	issuesOf(id) {
		return this.issues.filter((issue) => issue.nodeId === id);
	}

	/** Per-field messages of a node: local (after a save attempt) + server. */
	fieldErrors(id) {
		const out = {};
		if (this.showIssues) for (const issue of this.issuesOf(id)) if (issue.key) (out[issue.key] ??= []).push(issue.message);
		for (const [key, messages] of Object.entries(this.serverErrors[id]?.fields ?? {})) (out[key] ??= []).push(...messages);
		return out;
	}

	generalErrors(id) {
		const local = this.showIssues ? this.issuesOf(id).filter((issue) => !issue.key).map((issue) => issue.message) : [];
		return [...local, ...(this.serverErrors[id]?.general ?? [])];
	}

	/** Red ring: flagged after a save attempt or by the server. */
	nodeInvalid(id) {
		if (this.serverErrors[id]) return true;
		return this.showIssues && this.issuesOf(id).length > 0;
	}

	applyServerErrors(fieldErrors, sent) {
		this.serverErrors = mapServerErrors(fieldErrors, sent);
		const first = Object.keys(this.serverErrors).find((key) => key && this.byId.has(key));
		return first ?? null;
	}

	/* ---------- test run ---------- */

	runStatus(id) {
		if (!this.run) return null;
		if (id === TRIGGER_ID) return this.run.status === 'queued' ? 'running' : 'succeeded';
		return this.stepsById.get(id)?.status ?? (isActiveRun(this.run) ? 'pending' : 'skipped');
	}

	async runTest() {
		if (!this.id || this.testing) return null;
		this.testing = true;
		this.run = null;
		try {
			const started = await runWorkflowNow(this.id);
			const deadline = Date.now() + 20_000;
			while (!this.disposed && Date.now() < deadline) {
				await sleep(1500);
				const [latest] = await listWorkflowRuns(this.id, { limit: 1 });
				if (latest && latest.id === started.id) {
					this.run = latest;
					if (!isActiveRun(latest)) return latest;
				}
			}
			if (!this.disposed) toast.info(m.editor_test_slow());
		} catch (error) {
			toast.error(m.wf_test_failed(), { description: errorMessage(error) });
		} finally {
			this.testing = false;
		}
		return this.run;
	}

	clearRun() {
		this.run = null;
	}
}
