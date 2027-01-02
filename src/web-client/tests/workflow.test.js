import assert from 'node:assert/strict';
import test from 'node:test';
import {
	createWorkflowDefinition,
	defaultNodeParameters,
	fromDefinition,
	parameterErrorsFromProblem,
	toDefinition,
	validateNodeParameters
} from '../src/lib/workflows/workflow.js';

const trigger = { type: 'timer.every_x_minutes' };
const reactions = [{ type: 'discord.send_message', params: { content: 'A new event occurred' } }];

test('builds the version 1 workflow shape without an optional condition', () => {
	const definition = createWorkflowDefinition({
		trigger,
		triggerParams: { minutes: 5 },
		includeCondition: false,
		reactions
	});

	assert.equal(definition.schemaVersion, 1);
	assert.deepEqual(definition.trigger, {
		id: 'trigger',
		type: 'timer.every_x_minutes',
		params: { minutes: 5 }
	});
	assert.deepEqual(definition.steps, [
		{
			id: 'reaction_1',
			type: 'discord.send_message',
			params: { content: 'A new event occurred' }
		}
	]);
	assert.equal('condition' in definition, false);
});

test('places reactions in the true branch when a condition is enabled', () => {
	const definition = createWorkflowDefinition({
		trigger,
		triggerParams: { minutes: 5 },
		includeCondition: true,
		conditionLeft: '{{trigger.fired_at}}',
		conditionOperator: 'contains',
		conditionRight: 'T',
		reactions
	});

	assert.deepEqual(definition.steps, []);
	assert.deepEqual(definition.condition, {
		id: 'condition',
		type: 'core.condition',
		params: {
			left: '{{trigger.fired_at}}',
			operator: 'contains',
			right: 'T'
		}
	});
	assert.equal(definition.then.length, 1);
	assert.deepEqual(definition.else, []);
});

test('places conditional false-branch reactions in else with unique node ids', () => {
	const definition = createWorkflowDefinition({
		trigger,
		triggerParams: { minutes: 5 },
		includeCondition: true,
		conditionLeft: '{{trigger.fired_at}}',
		conditionOperator: 'contains',
		conditionRight: 'T',
		reactions,
		elseReactions: [{ type: 'ntfy.send_notification', params: { message: 'No match' } }]
	});

	assert.equal(definition.then[0].id, 'reaction_1');
	assert.deepEqual(definition.else, [
		{
			id: 'else_reaction_1',
			type: 'ntfy.send_notification',
			params: { message: 'No match' }
		}
	]);
	assert.notEqual(definition.then[0].id, definition.else[0].id);
});

test('validates required fields and node schema constraints', () => {
	const node = {
		params: {
			type: 'object',
			required: ['minutes', 'repository'],
			properties: {
				minutes: { type: 'integer', minimum: 1, maximum: 60 },
				repository: { type: 'string', pattern: '^[\\w.-]+/[\\w.-]+$' }
			}
		}
	};

	assert.deepEqual(validateNodeParameters(node, {}), [
		{ field: 'minutes', rule: 'required' },
		{ field: 'repository', rule: 'required' }
	]);
	assert.deepEqual(validateNodeParameters(node, { minutes: 61, repository: 'invalid' }), [
		{ field: 'minutes', rule: 'maximum' },
		{ field: 'repository', rule: 'pattern' }
	]);
	assert.deepEqual(validateNodeParameters(node, { minutes: 5, repository: 'area-team/area' }), []);
});

test('round trips server definitions through the canvas graph for Then and Else branches', () => {
	const original = createWorkflowDefinition({
		trigger,
		triggerParams: { minutes: 5 },
		includeCondition: true,
		conditionLeft: '{{trigger.fired_at}}',
		conditionOperator: 'contains',
		conditionRight: 'T',
		reactions,
		elseReactions: [{ type: 'ntfy.send_notification', params: { message: '{{trigger.title}}' } }]
	});

	const graph = fromDefinition(original);
	assert.equal(graph.schemaVersion, 2);
	assert.equal(graph.nodes.some((node) => node.role === 'trigger'), true);
	assert.equal(graph.nodes.some((node) => node.role === 'condition'), true);

	const roundTrip = toDefinition(graph);
	assert.deepEqual(roundTrip.trigger, original.trigger);
	assert.deepEqual(roundTrip.condition, original.condition);
	assert.deepEqual(roundTrip.then, original.then);
	assert.deepEqual(roundTrip.else, original.else);
});

test('supports four or more reactions in the canvas graph round trip', () => {
	const original = createWorkflowDefinition({
		trigger,
		triggerParams: { minutes: 5 },
		includeCondition: false,
		reactions: Array.from({ length: 4 }, (_, index) => ({
			type: 'discord.send_message',
			params: { content: `Reaction ${index + 1}` }
		}))
	});

	const roundTrip = toDefinition(fromDefinition(original));
	assert.equal(roundTrip.steps.length, 4);
	assert.equal(roundTrip.steps[3].params.content, 'Reaction 4');
});

test('uses catalog defaults for the initial parameter values', () => {
	assert.deepEqual(
		defaultNodeParameters({
			params: {
				properties: {
					enabled: { type: 'boolean', default: true },
					name: { type: 'string' }
				}
			}
		}),
		{ enabled: true }
	);
});

test('validates nested object and array parameter schemas', () => {
	const node = {
		params: {
			type: 'object',
			properties: {
				options: {
					type: 'object',
					required: ['enabled'],
					properties: {
						enabled: { type: 'boolean' }
					}
				},
				labels: {
					type: 'array',
					items: { type: 'string', minLength: 2 }
				}
			}
		}
	};

	assert.deepEqual(
		validateNodeParameters(node, { options: {}, labels: ['a'] }),
		[
			{ field: 'options.enabled', rule: 'required' },
			{ field: 'labels[0]', rule: 'minLength' }
		]
	);
});

test('places API parameter errors on the node and parameter they name', () => {
	const body = {
		errors: {
			name: ['Le nom est trop long.'],
			'definition.trigger.params.minutes': ['Le champ minutes doit être un nombre compris entre 1 et 1440.'],
			'definition.steps[0].params.content': ["La référence '{{ trigger.titre }}' lit 'trigger.titre'."],
			'definition.else[1].params.tags[0]': ["La référence '{{ trigger }}' est mal écrite."],
			'definition.condition.params.left': ["La référence '{{ loud.text }}' lit le nœud 'loud'."]
		},
		codes: {
			name: ['name_length'],
			'definition.trigger.params.minutes': ['out_of_range'],
			'definition.steps[0].params.content': ['unknown_reference'],
			'definition.else[1].params.tags[0]': ['invalid_reference'],
			'definition.condition.params.left': ['unknown_reference']
		}
	};

	assert.deepEqual(parameterErrorsFromProblem(body), [
		{
			branch: 'trigger',
			index: 0,
			field: 'minutes',
			code: 'out_of_range',
			message: 'Le champ minutes doit être un nombre compris entre 1 et 1440.'
		},
		{
			branch: 'then',
			index: 0,
			field: 'content',
			code: 'unknown_reference',
			message: "La référence '{{ trigger.titre }}' lit 'trigger.titre'."
		},
		{
			branch: 'else',
			index: 1,
			field: 'tags',
			code: 'invalid_reference',
			message: "La référence '{{ trigger }}' est mal écrite."
		},
		{
			branch: 'condition',
			index: 0,
			field: 'left',
			code: 'unknown_reference',
			message: "La référence '{{ loud.text }}' lit le nœud 'loud'."
		}
	]);
	assert.deepEqual(parameterErrorsFromProblem({ errors: { name: ['x'] } }), []);
	assert.deepEqual(parameterErrorsFromProblem('Bad Request'), []);
});
