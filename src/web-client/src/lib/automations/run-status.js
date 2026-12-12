export function getDisplayedRunStatus(run) {
	return run.steps.some((step) => step.status.toLowerCase() === 'failed')
		? 'failed'
		: run.status;
}
