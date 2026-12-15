export function getDisplayedRunStatus(run) {
	const status = run.status.toLowerCase();
	if (status === 'succeeded' && run.steps.some((step) => step.status.toLowerCase() === 'failed')) {
		return 'failed';
	}
	return status;
}
