<script>
	import { m } from '#lib/paraglide/messages.js';
	import RunStatus from './RunStatus.svelte';

	/** @type {{ steps: any[] }} The steps of a run, in the order the API gives: the one they started in. */
	let { steps } = $props();
</script>

{#if steps.length}
	<ol>
		{#each steps as step (step.nodeId)}
			<li class:failed={step.status === 'failed'} class:successful={step.status === 'succeeded'}>
				<div class="step-heading">
					<strong>{step.nodeType}</strong>
					<RunStatus status={step.status} />
				</div>
				<code>{step.nodeId}</code>
				{#if step.attempts > 1}
					<p class="muted">{m.automations_attempts({ count: step.attempts })}</p>
				{/if}
				{#if step.errorCode}
					<p class="step-error">
						<strong>{m.automations_error_code({ code: step.errorCode })}</strong>
					</p>
				{/if}
				{#if step.errorMessage}
					<p class="step-error">{step.errorMessage}</p>
				{/if}
			</li>
		{/each}
	</ol>
{:else}
	<p class="muted">{m.automations_no_steps()}</p>
{/if}

<style>
	ol {
		margin: 0;
		padding: 0 0 0 0.4rem;
		list-style: none;
	}

	li {
		position: relative;
		padding: 0 0 1.25rem 1.25rem;
		border-left: 2px solid #53675e;
	}

	li:last-child {
		padding-bottom: 0;
		border-left-color: transparent;
	}

	li::before {
		position: absolute;
		top: 0.3rem;
		left: calc(-0.4rem - 1px);
		width: 0.8rem;
		height: 0.8rem;
		border-radius: 50%;
		background: #e7d59b;
		content: '';
	}

	li.failed::before {
		background: #ff9a8b;
	}

	li.successful::before {
		background: #9de0b5;
	}

	.step-heading {
		display: flex;
		flex-wrap: wrap;
		justify-content: space-between;
		gap: 0.25rem 1rem;
		margin-bottom: 0.25rem;
		overflow-wrap: anywhere;
	}

	code {
		font-family: var(--font-display);
		font-size: 0.85em;
		overflow-wrap: anywhere;
	}

	.muted {
		margin: 0.4rem 0 0;
		color: #aab9b1;
		font-size: 0.9rem;
	}

	.step-error {
		margin: 0.5rem 0 0;
		color: #ff9a8b;
		overflow-wrap: anywhere;
	}
</style>
