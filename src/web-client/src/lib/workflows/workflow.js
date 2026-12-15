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
