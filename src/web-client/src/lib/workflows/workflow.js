export const CONDITION_OPERATORS = [
	'equals',
	'not_equals',
	'contains',
	'not_contains',
	'starts_with',
	'ends_with',
	'greater_than',
	'less_than',
	'is_empty',
	'is_not_empty'
];

export function defaultNodeParameters(node) {
	return Object.fromEntries(
		Object.entries(node?.params?.properties ?? {})
			.filter(([, schema]) => schema.default !== undefined)
			.map(([name, schema]) => [name, schema.default])
	);
}

export function createWorkflowDefinition({
	trigger,
	triggerParams,
	includeCondition,
	conditionLeft,
	conditionOperator,
	conditionRight,
	reactions,
	elseReactions = []
}) {
	const createReactionNodes = (nodes, prefix) =>
		nodes.map(({ type, params }, index) => ({
			id: `${prefix}_${index + 1}`,
		type,
		params
		}));
	const definition = {
		schemaVersion: 1,
		trigger: {
			id: 'trigger',
			type: trigger.type,
			params: triggerParams
		}
	};

	if (includeCondition) {
		definition.steps = [];
		definition.condition = {
			id: 'condition',
			type: 'core.condition',
			params: {
				left: conditionLeft,
				operator: conditionOperator,
				...(conditionOperator === 'is_empty' || conditionOperator === 'is_not_empty'
					? {}
					: { right: conditionRight })
			}
		};
		definition.then = createReactionNodes(reactions, 'reaction');
		definition.else = createReactionNodes(elseReactions, 'else_reaction');
	} else {
		definition.steps = createReactionNodes(reactions, 'reaction');
	}

	return definition;
}

export function fromDefinition(definition) {
	if (!definition || typeof definition !== 'object') {
		throw new TypeError('Invalid workflow definition');
	}

	const nodes = [];
	const edges = [];
	if (definition.trigger) {
		nodes.push({
			id: definition.trigger.id || 'trigger',
			type: definition.trigger.type,
			params: { ...(definition.trigger.params ?? {}) },
			x: 80,
			y: 80,
			role: 'trigger'
		});
	}

	let previousId = definition.trigger?.id || 'trigger';
	if (definition.condition) {
		const conditionId = definition.condition.id || 'condition';
		nodes.push({
			id: conditionId,
			type: definition.condition.type,
			params: { ...(definition.condition.params ?? {}) },
			x: 80,
			y: 220,
			role: 'condition'
		});
		edges.push({ id: `${previousId}-${conditionId}`, source: previousId, target: conditionId });
		previousId = conditionId;
	}

	function addBranch(reactions, branch, startX) {
		let parentId = previousId;
		for (const [index, reaction] of (reactions ?? []).entries()) {
			const id = reaction.id || `${branch === 'else' ? 'else_reaction' : 'reaction'}_${index + 1}`;
			nodes.push({
				id,
				type: reaction.type,
				params: { ...(reaction.params ?? {}) },
				x: startX + index * 220,
				y: branch === 'else' ? 420 : 360,
				role: 'reaction',
				branch
			});
			edges.push({
				id: `${parentId}-${id}`,
				source: parentId,
				target: id,
				branch
			});
			parentId = id;
		}
	}

	if (definition.condition) {
		addBranch(definition.then ?? [], 'then', 80);
		addBranch(definition.else ?? [], 'else', 80);
	} else {
		addBranch(definition.steps ?? [], 'then', 80);
	}

	return { schemaVersion: 2, nodes, edges };
}

export function toDefinition(graph) {
	if (!graph || !Array.isArray(graph.nodes)) {
		throw new TypeError('Invalid workflow graph');
	}

	const ordered = (a, b) =>
		(Number(a.x) - Number(b.x)) || (Number(a.y) - Number(b.y));
	const trigger = graph.nodes.find((node) => node.role === 'trigger' || node.type?.startsWith?.('timer.') || node.type?.includes?.('.trigger'));
	const condition = graph.nodes.find((node) => node.role === 'condition' || node.type === 'core.condition');
	const reactions = graph.nodes
		.filter((node) => node.role === 'reaction' || (node !== trigger && node !== condition && node.type))
		.filter((node) => node.id !== trigger?.id && node.id !== condition?.id)
		.sort(ordered);

	if (!trigger) throw new TypeError('A trigger node is required');

	const definition = {
		schemaVersion: 1,
		trigger: {
			id: trigger.id,
			type: trigger.type,
			params: { ...(trigger.params ?? {}) }
		}
	};

	if (condition) {
		definition.steps = [];
		definition.condition = {
			id: condition.id,
			type: 'core.condition',
			params: { ...(condition.params ?? {}) }
		};
		const thenNodes = reactions.filter((node) => node.branch !== 'else');
		const elseNodes = reactions.filter((node) => node.branch === 'else');
		definition.then = thenNodes.map((node) => ({
			id: node.id,
			type: node.type,
			params: { ...(node.params ?? {}) }
		}));
		definition.else = elseNodes.map((node) => ({
			id: node.id,
			type: node.type,
			params: { ...(node.params ?? {}) }
		}));
	} else {
		definition.steps = reactions.map((node) => ({
			id: node.id,
			type: node.type,
			params: { ...(node.params ?? {}) }
		}));
	}

	return definition;
}

const PARAMETER_ERROR_PATH = /^definition\.(trigger|condition|steps|then|else)(?:\[(\d+)\])?\.params\.([^.[]+)/;

// Turns a 400 body ({ errors, codes } keyed by path) into the parameter each error belongs to.
// Reactions saved in "steps" are the builder's "then" list, since steps are only used without a condition.
export function parameterErrorsFromProblem(body) {
	const codes = body?.codes;
	if (!codes || typeof codes !== 'object') return [];
	return Object.entries(codes).flatMap(([path, pathCodes]) => {
		const match = PARAMETER_ERROR_PATH.exec(path);
		if (!match || !Array.isArray(pathCodes)) return [];
		const [, list, index, field] = match;
		const messages = body.errors?.[path];
		return pathCodes.map((code, position) => ({
			branch: list === 'steps' ? 'then' : list,
			index: index === undefined ? 0 : Number(index),
			field,
			code,
			message: Array.isArray(messages) ? messages[position] : undefined
		}));
	});
}

export function validateNodeParameters(node, values) {
	const errors = [];
	validateValue(values, node?.params, '', errors);
	return errors;
}

function validateValue(value, schema = {}, path, errors) {
	if (value === undefined) return;
	const field = path || '$';
	const allowedTypes = Array.isArray(schema?.type) ? schema.type : [schema?.type];
	if (schema?.type && !allowedTypes.some((type) => matchesType(value, type))) {
		errors.push({ field, rule: 'type' });
		return;
	}

	if (typeof value === 'number') {
		if (schema.minimum !== undefined && value < schema.minimum) {
			errors.push({ field, rule: 'minimum' });
		}
		if (schema.maximum !== undefined && value > schema.maximum) {
			errors.push({ field, rule: 'maximum' });
		}
	}

	if (typeof value === 'string') {
		if (schema.minLength !== undefined && value.length < schema.minLength) {
			errors.push({ field, rule: 'minLength' });
		}
		if (schema.maxLength !== undefined && value.length > schema.maxLength) {
			errors.push({ field, rule: 'maxLength' });
		}
		if (schema.pattern && !new RegExp(schema.pattern).test(value)) {
			errors.push({ field, rule: 'pattern' });
		}
	}

	if (schema.enum && !schema.enum.includes(value)) {
		errors.push({ field, rule: 'enum' });
	}

	if (Array.isArray(value)) {
		if (schema.minItems !== undefined && value.length < schema.minItems) {
			errors.push({ field, rule: 'minItems' });
		}
		if (schema.maxItems !== undefined && value.length > schema.maxItems) {
			errors.push({ field, rule: 'maxItems' });
		}
		if (schema.items) {
			value.forEach((item, index) => validateValue(item, schema.items, `${field}[${index}]`, errors));
		}
	}

	if (value && typeof value === 'object' && !Array.isArray(value)) {
		const properties = schema.properties ?? {};
		const required = new Set(schema.required ?? []);
		for (const name of schema.required ?? []) {
			if (value[name] === undefined || value[name] === '') {
				errors.push({ field: `${field === '$' ? '' : `${field}.`}${name}`, rule: 'required' });
			}
		}
		if (schema.additionalProperties === false) {
			for (const name of Object.keys(value)) {
				if (!(name in properties)) {
					errors.push({ field: `${field === '$' ? '' : `${field}.`}${name}`, rule: 'additionalProperties' });
				}
			}
		}
		for (const [name, property] of Object.entries(properties)) {
			const childPath = field === '$' ? name : `${field}.${name}`;
			if (required.has(name) && (value[name] === undefined || value[name] === '')) continue;
			validateValue(value[name], property, childPath, errors);
		}
	}
}

function matchesType(value, type) {
	if (!type) return true;
	if (type === 'integer') return Number.isInteger(value);
	if (type === 'number') return typeof value === 'number' && Number.isFinite(value);
	if (type === 'object') return value !== null && typeof value === 'object' && !Array.isArray(value);
	if (type === 'array') return Array.isArray(value);
	return typeof value === type;
}
