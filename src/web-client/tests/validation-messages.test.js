import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import {
	describeValidationError,
	describeValidationErrors,
	readValidationErrors,
	VALIDATION_CODES,
	VALIDATION_MESSAGE_KEYS
} from '../src/lib/api/validation-messages.js';

const dictionaries = Object.fromEntries(
	['en', 'fr'].map((locale) => [
		locale,
		JSON.parse(readFileSync(new URL(`../messages/${locale}.json`, import.meta.url), 'utf8'))
	])
);

// The dictionary message filled with its values, the way the compiled messages do it.
function translator(locale) {
	return (key, values) => {
		const template = dictionaries[locale][key];
		assert.equal(typeof template, 'string', `${locale}.json has no message ${key}`);
		return template.replace(/\{(\w+)\}/g, (_, name) => {
			assert.ok(name in values, `${key} uses {${name}} but was given no ${name}`);
			return values[name];
		});
	};
}

const french = 'Texte du serveur, en français.';

// One error per code the builder and the login and register forms can receive, with the params the API sends.
const cases = [
	{
		code: 'unknown_node_type',
		params: { type: 'gmail.archive' },
		en: "The node type 'gmail.archive' does not exist: choose a type the server offers.",
		fr: 'Le type de nœud « gmail.archive » n’existe pas : choisissez un type proposé par le serveur.'
	},
	{
		code: 'missing_field',
		params: { field: 'owner' },
		en: 'The field owner is required.',
		fr: 'Le champ owner est obligatoire.'
	},
	{
		code: 'empty_value',
		params: { field: 'content' },
		en: 'The field content cannot be empty: enter a value.',
		fr: 'Le champ content ne peut pas être vide : saisissez une valeur.'
	},
	{
		code: 'out_of_range',
		params: { field: 'minutes', unit: 'number', min: '1', max: '1440' },
		en: 'The field minutes must be a number between 1 and 1440.',
		fr: 'Le champ minutes doit être un nombre compris entre 1 et 1440.'
	},
	{
		code: 'bad_format',
		params: { field: 'owner' },
		en: 'The field owner does not have the expected format.',
		fr: 'Le champ owner n’a pas le format attendu.'
	},
	{
		code: 'not_allowed',
		params: { field: 'operator', allowed: 'equals, contains' },
		en: 'The field operator must be one of these values: equals, contains.',
		fr: 'Le champ operator doit valoir l’une de ces valeurs : equals, contains.'
	},
	{
		code: 'invalid_reference',
		params: { field: 'left' },
		en: 'The field left must be a reference to a trigger output, such as trigger.title.',
		fr: 'Le champ left doit être une référence à une sortie du déclencheur, par exemple trigger.title.'
	},
	{
		code: 'duplicate_node_id',
		params: { id: 'send_mail' },
		en: "The identifier 'send_mail' is already used by another step: choose another one.",
		fr: 'L’identifiant « send_mail » est déjà utilisé par une autre étape : choisissez-en un autre.'
	},
	{
		code: 'unsupported_schema_version',
		params: { supported: '1' },
		en: 'The workflow version must be 1, the only one the server reads.',
		fr: 'La version du workflow doit valoir 1, la seule que le serveur sait lire.'
	},
	{
		code: 'invalid_json',
		params: { field: 'minutes' },
		en: 'The value of minutes does not have the expected type: check whether a number, a text, a true/false value or a list is needed.',
		fr: 'La valeur de minutes n’a pas le type attendu : vérifiez s’il faut un nombre, un texte, un booléen ou une liste.'
	},
	{
		code: 'invalid_params',
		params: { field: 'params' },
		en: 'The parameters of a step must be an object.',
		fr: 'Les paramètres d’une étape doivent être un objet.'
	},
	{
		code: 'name_length',
		params: { min: '1', max: '100' },
		en: 'The name must contain between 1 and 100 characters.',
		fr: 'Le nom doit contenir entre 1 et 100 caractères.'
	},
	{
		code: 'invalid_limit',
		params: { min: '1', max: '50' },
		en: 'The limit must be a whole number between 1 and 50.',
		fr: 'La limite doit être un nombre entier compris entre 1 et 50.'
	},
	{
		code: 'password_length',
		params: { min: '8', max: '128' },
		en: 'The password must contain between 8 and 128 characters.',
		fr: 'Le mot de passe doit contenir entre 8 et 128 caractères.'
	}
];

for (const { code, params, en, fr } of cases) {
	test(`writes ${code} in English and in French from its params`, () => {
		const error = { code, params, message: french };

		assert.equal(describeValidationError(error, translator('en')), en);
		assert.equal(describeValidationError(error, translator('fr')), fr);
	});
}

test('covers every code the client knows', () => {
	assert.deepEqual(cases.map(({ code }) => code).sort(), [...VALIDATION_CODES].sort());
});

test('has every message of every code in both dictionaries', () => {
	for (const key of VALIDATION_MESSAGE_KEYS) {
		assert.equal(typeof dictionaries.en[key], 'string', `en.json has no ${key}`);
		assert.equal(typeof dictionaries.fr[key], 'string', `fr.json has no ${key}`);
	}
});

test('writes the length variants of out_of_range', () => {
	const tooLong = { code: 'out_of_range', params: { field: 'text', unit: 'characters', max: '20' } };
	const between = {
		code: 'out_of_range',
		params: { field: 'body', unit: 'characters', min: '1', max: '998' }
	};
	const atLeast = { code: 'out_of_range', params: { field: 'issue_number', unit: 'number', min: '1' } };

	assert.equal(
		describeValidationError(tooLong, translator('en')),
		'The field text must not exceed 20 characters.'
	);
	assert.equal(
		describeValidationError(tooLong, translator('fr')),
		'Le champ text ne doit pas dépasser 20 caractères.'
	);
	assert.equal(
		describeValidationError(between, translator('en')),
		'The field body must contain between 1 and 998 characters.'
	);
	assert.equal(
		describeValidationError(atLeast, translator('fr')),
		'Le champ issue_number doit être un nombre supérieur ou égal à 1.'
	);
});

test('writes a refused node type and a bad email address with their own sentence', () => {
	const kind = { code: 'not_allowed', params: { field: 'type', value: 'timer.every_x_minutes' } };
	const email = { code: 'bad_format', params: { field: 'email' } };

	assert.equal(
		describeValidationError(kind, translator('en')),
		"'timer.every_x_minutes' cannot be used for the field type here."
	);
	assert.equal(
		describeValidationError(email, translator('en')),
		'Enter an email address, for example alice@example.com.'
	);
	assert.equal(
		describeValidationError(email, translator('fr')),
		'Saisissez une adresse e-mail, par exemple alice@example.com.'
	);
});

test('writes a known code without params in the user language, not the server text', () => {
	const error = { code: 'missing_field', params: {}, message: french };

	assert.equal(describeValidationError(error, translator('en')), 'A required field is missing.');
	assert.equal(describeValidationError(error, translator('fr')), 'Un champ obligatoire est manquant.');
});

test('shows the server text for a code it does not know', () => {
	const error = { code: 'quota_exceeded', params: { field: 'x' }, message: french };

	assert.equal(describeValidationError(error, translator('en')), french);
	assert.equal(describeValidationError({ code: null, params: {}, message: french }, translator('en')), french);
	assert.equal(describeValidationError({ code: 'quota_exceeded', message: null }, translator('en')), null);
});

test('reads errors, codes and params of a 400 body key by key and in order', () => {
	const body = {
		errors: {
			'definition.trigger.type': ['Le type de nœud…'],
			name: ['Le nom doit contenir…']
		},
		codes: { 'definition.trigger.type': ['unknown_node_type'], name: ['name_length'] },
		params: {
			'definition.trigger.type': [{ type: 'gmail.archive' }],
			name: [{ min: '1', max: '100' }]
		}
	};

	assert.deepEqual(readValidationErrors(body), [
		{
			path: 'definition.trigger.type',
			code: 'unknown_node_type',
			params: { type: 'gmail.archive' },
			message: 'Le type de nœud…'
		},
		{ path: 'name', code: 'name_length', params: { min: '1', max: '100' }, message: 'Le nom doit contenir…' }
	]);
	assert.deepEqual(describeValidationErrors(body, translator('en')), [
		"The node type 'gmail.archive' does not exist: choose a type the server offers.",
		'The name must contain between 1 and 100 characters.'
	]);
});

test('falls back to the server text when a body has no codes', () => {
	const body = { errors: { name: ['Le nom doit contenir…'] } };

	assert.deepEqual(describeValidationErrors(body, translator('en')), ['Le nom doit contenir…']);
});

test('reads nothing from a body that is not a validation problem', () => {
	assert.deepEqual(readValidationErrors(null), []);
	assert.deepEqual(readValidationErrors('Bad Request'), []);
	assert.deepEqual(describeValidationErrors({ errors: { name: 'not a list' } }, translator('en')), []);
});
