import { m } from '#lib/paraglide/messages.js';
import { fetchAbout } from '#lib/api/catalog.js';

/** Display order of the categories; unknown ones go to "other". */
export const CATEGORY_ORDER = [
	'developer',
	'communication',
	'productivity',
	'google',
	'social',
	'media',
	'data',
	'finance',
	'time',
	'utility',
	'logic',
	'other'
];

const CATEGORY_LABELS = {
	time: () => m.common_category_time(),
	developer: () => m.common_category_developer(),
	communication: () => m.common_category_communication(),
	productivity: () => m.common_category_productivity(),
	social: () => m.common_category_social(),
	media: () => m.common_category_media(),
	data: () => m.common_category_data(),
	finance: () => m.common_category_finance(),
	utility: () => m.common_category_utility(),
	logic: () => m.common_category_logic(),
	google: () => m.common_category_google(),
	other: () => m.common_category_other()
};

export function categoryLabel(id) {
	return (CATEGORY_LABELS[id] ?? CATEGORY_LABELS.other)();
}

const OPERATOR_LABELS = {
	equals: () => m.common_operator_equals(),
	not_equals: () => m.common_operator_not_equals(),
	contains: () => m.common_operator_contains(),
	not_contains: () => m.common_operator_not_contains(),
	starts_with: () => m.common_operator_starts_with(),
	ends_with: () => m.common_operator_ends_with(),
	greater_than: () => m.common_operator_greater_than(),
	less_than: () => m.common_operator_less_than(),
	is_empty: () => m.common_operator_is_empty(),
	is_not_empty: () => m.common_operator_is_not_empty(),
	is_true: () => m.common_operator_is_true(),
	is_false: () => m.common_operator_is_false()
};

/** Operators that take no right-hand value. */
export const UNARY_OPERATORS = new Set(['is_empty', 'is_not_empty', 'is_true', 'is_false']);

export function operatorLabel(operator) {
	return OPERATOR_LABELS[operator]?.() ?? operator.replaceAll('_', ' ');
}

export const CONDITION_TYPE = 'core.condition';

/**
 * about.json, loaded once and cached for the whole session.
 * `await catalog.load()` anywhere; read `catalog.services` etc. reactively.
 */
class Catalog {
	/** Normalized services (see api/catalog.js): { name, display_name, auth, category, color, icon, description, auth_help, auth_help_url, credential_fields, connection_service, connectable, actions, reactions } */
	services = $state.raw([]);
	operators = $state.raw([]);
	modes = $state.raw(['rules', 'code']);
	/** 'idle' | 'loading' | 'ready' | 'error' */
	status = $state('idle');
	/** ApiError when status is 'error' */
	error = $state.raw(null);

	#promise = null;

	#byName = $derived(new Map(this.services.map((service) => [service.name, service])));
	#byType = $derived.by(() => {
		const index = new Map();
		for (const service of this.services) {
			for (const node of service.actions) index.set(node.type, { service, node, kind: 'trigger' });
			for (const node of service.reactions) index.set(node.type, { service, node, kind: 'reaction' });
		}
		return index;
	});

	get ready() {
		return this.status === 'ready';
	}

	/** Loads about.json once; concurrent calls share the request. Resolves even on error (check `status`). */
	load({ force = false } = {}) {
		if (this.#promise && !force) return this.#promise;
		if (this.status === 'ready' && !force) return Promise.resolve(this);
		this.status = 'loading';
		this.error = null;
		this.#promise = fetchAbout()
			.then((about) => {
				this.services = about.services;
				this.operators = about.operators;
				this.modes = about.modes;
				this.status = 'ready';
			})
			.catch((error) => {
				this.error = error;
				this.status = 'error';
			})
			.then(() => {
				this.#promise = null;
				return this;
			});
		return this.#promise;
	}

	/** @param {string} name service id, e.g. 'github' */
	service(name) {
		return this.#byName.get(name) ?? null;
	}

	/**
	 * Finds a node by its type ('github.new_issue'). core.condition is synthesized (it is not in about.json).
	 * @returns {{ service: any, node: any, kind: 'trigger'|'reaction'|'condition' } | null}
	 */
	findNode(type) {
		if (type === CONDITION_TYPE) {
			return {
				service: this.service('core') ?? { name: 'core', display_name: 'Logic', category: 'logic', icon: null, color: null },
				node: { name: m.common_kind_condition(), type, description: '', params: { properties: {} }, outputs: [] },
				kind: 'condition'
			};
		}
		return this.#byType.get(type) ?? null;
	}

	/** Every trigger as { service, node }. */
	triggers() {
		return this.services.flatMap((service) => service.actions.map((node) => ({ service, node })));
	}

	/** Every reaction as { service, node } (core.code, core.delay… included). */
	reactions() {
		return this.services.flatMap((service) => service.reactions.map((node) => ({ service, node })));
	}

	/** Categories present in the catalog, in display order: [{ id, label, services }]. */
	get categories() {
		const groups = new Map();
		for (const service of this.services) {
			const id = CATEGORY_LABELS[service.category] ? service.category : 'other';
			if (!groups.has(id)) groups.set(id, []);
			groups.get(id).push(service);
		}
		return CATEGORY_ORDER.filter((id) => groups.has(id)).map((id) => ({
			id,
			label: categoryLabel(id),
			services: groups.get(id)
		}));
	}

	/** Condition operators from about.json with labels: [{ value, label, unary }]. */
	get conditionOperators() {
		return this.operators.map((value) => ({ value, label: operatorLabel(value), unary: UNARY_OPERATORS.has(value) }));
	}
}

export const catalog = new Catalog();
