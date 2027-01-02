// The sentence of each validation code the API can send, in the order they are tried: the first variant
// whose params are all present (and equal to `match` when given) is used. The last variant of a code needs
// nothing, so a known code is always written in the user's language, even without params.
const VARIANTS = {
	unknown_node_type: [
		{ key: 'validation_unknown_node_type', needs: ['type'] },
		{ key: 'validation_unknown_node_type_generic' }
	],
	missing_field: [
		{ key: 'validation_missing_field', needs: ['field'] },
		{ key: 'validation_missing_field_generic' }
	],
	empty_value: [
		{ key: 'validation_empty_value', needs: ['field'] },
		{ key: 'validation_empty_value_generic' }
	],
	out_of_range: [
		{
			key: 'validation_out_of_range_number',
			needs: ['field', 'min', 'max'],
			match: { unit: 'number' }
		},
		{ key: 'validation_out_of_range_number_min', needs: ['field', 'min'], match: { unit: 'number' } },
		{
			key: 'validation_out_of_range_characters',
			needs: ['field', 'min', 'max'],
			match: { unit: 'characters' }
		},
		{
			key: 'validation_out_of_range_characters_max',
			needs: ['field', 'max'],
			match: { unit: 'characters' }
		},
		{ key: 'validation_out_of_range_generic' }
	],
	bad_format: [
		{ key: 'validation_bad_format_email', match: { field: 'email' } },
		{ key: 'validation_bad_format', needs: ['field'] },
		{ key: 'validation_bad_format_generic' }
	],
	not_allowed: [
		{ key: 'validation_not_allowed_values', needs: ['field', 'allowed'] },
		{ key: 'validation_not_allowed_value', needs: ['field', 'value'] },
		{ key: 'validation_not_allowed_generic' }
	],
	invalid_reference: [
		{ key: 'validation_invalid_reference', needs: ['field'] },
		{ key: 'validation_invalid_reference_generic' }
	],
	duplicate_node_id: [
		{ key: 'validation_duplicate_node_id', needs: ['id'] },
		{ key: 'validation_duplicate_node_id_generic' }
	],
	unsupported_schema_version: [
		{ key: 'validation_unsupported_schema_version', needs: ['supported'] },
		{ key: 'validation_unsupported_schema_version_generic' }
	],
	invalid_json: [
		{ key: 'validation_invalid_json', needs: ['field'] },
		{ key: 'validation_invalid_json_generic' }
	],
	invalid_params: [{ key: 'validation_invalid_params' }],
	name_length: [
		{ key: 'validation_name_length', needs: ['min', 'max'] },
		{ key: 'validation_name_length_generic' }
	],
	invalid_limit: [
		{ key: 'validation_invalid_limit', needs: ['min', 'max'] },
		{ key: 'validation_invalid_limit_generic' }
	],
	password_length: [
		{ key: 'validation_password_length', needs: ['min', 'max'] },
		{ key: 'validation_password_length_generic' }
	]
};

export const VALIDATION_CODES = Object.keys(VARIANTS);

/** Every dictionary key a validation code can be written with. */
export const VALIDATION_MESSAGE_KEYS = Object.values(VARIANTS).flatMap((variants) =>
	variants.map((variant) => variant.key)
);

function isText(value) {
	return typeof value === 'string' && value !== '';
}

/**
 * The errors of a 400 body, one entry per message: its path, its code, its params and the server's text.
 * "codes" and "params" have the keys of "errors" and the same order; a missing entry is left empty.
 */
export function readValidationErrors(body) {
	const errors = body?.errors;
	if (!errors || typeof errors !== 'object') return [];

	return Object.entries(errors).flatMap(([path, messages]) => {
		if (!Array.isArray(messages)) return [];
		const codes = body.codes?.[path];
		const params = body.params?.[path];
		return messages.map((message, index) => ({
			path,
			code: Array.isArray(codes) && isText(codes[index]) ? codes[index] : null,
			params:
				Array.isArray(params) && params[index] && typeof params[index] === 'object'
					? params[index]
					: {},
			message: isText(message) ? message : null
		}));
	});
}

/**
 * The sentence of one error in the user's language. `translate(key, values)` returns the dictionary
 * message `key` filled with `values`. An unknown code shows the server's own text; null when there is none.
 */
export function describeValidationError({ code, params = {}, message }, translate) {
	const variants = VARIANTS[code];
	if (!variants) return isText(message) ? message : null;

	const variant = variants.find(
		({ needs = [], match = {} }) =>
			needs.every((name) => isText(params[name])) &&
			Object.entries(match).every(([name, value]) => params[name] === value)
	);
	const values = Object.fromEntries((variant.needs ?? []).map((name) => [name, params[name]]));
	return translate(variant.key, values);
}

/**
 * The dictionary message of a refused sign-in, register or resend request that has its own sentence,
 * as { key, values }; null when the status alone does not name one.
 */
export function describeAuthRefusal({ response, error }) {
	if (response.status === 403 && error?.code === 'email_not_confirmed') {
		return { key: 'auth_email_not_confirmed', values: {} };
	}
	if (response.status === 429 && error?.code === 'rate_limited') {
		const seconds = response.headers.get('Retry-After')?.trim();
		return /^\d+$/.test(seconds ?? '')
			? { key: 'auth_rate_limited', values: { seconds } }
			: { key: 'auth_rate_limited_generic', values: {} };
	}
	return null;
}

/** What the "confirmed" query parameter of /login says: true, false, or null when it says nothing. */
export function readConfirmation(value) {
	if (value === 'true') return true;
	return value === 'false' ? false : null;
}

/** The sentences of every error of a 400 body, in the user's language when the code is known. */
export function describeValidationErrors(body, translate) {
	return readValidationErrors(body)
		.map((error) => describeValidationError(error, translate))
		.filter(isText);
}
