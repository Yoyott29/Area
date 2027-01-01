import { m } from '#lib/paraglide/messages.js';
import { WorkflowApiError } from '#lib/api/workflows.js';

/** The sentence shown when the runs could not be read. */
export function getErrorMessage(error) {
	if (error instanceof WorkflowApiError) {
		if (error.kind === 'configuration') return m.automations_api_configuration_error();
		if (error.kind === 'network') return m.automations_network_error();
		if (error.kind === 'invalid_response') return m.automations_invalid_response();
		if (error.status === 401) return m.logs_auth_required();
		if (error.status === 404) return m.logs_run_not_found();
		if (error.kind === 'http') return m.automations_server_error({ status: error.status });
	}
	return m.automations_unexpected_error();
}
