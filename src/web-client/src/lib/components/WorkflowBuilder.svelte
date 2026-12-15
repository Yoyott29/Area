<script>
	import { onMount } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';
	import {
		createWorkflow,
		getWorkflow,
		loadWorkflowCatalog,
		updateWorkflow,
		WorkflowApiError
	} from '#lib/api/workflows.js';
	import NodeParameterFields from './NodeParameterFields.svelte';
	import {
		CONDITION_OPERATORS,
		createWorkflowDefinition,
		defaultNodeParameters,
		parameterErrorsFromProblem,
		validateNodeParameters
	} from '#lib/workflows/workflow.js';

	let { workflowId = null } = $props();
	const isEditing = $derived(Boolean(workflowId));
	const emptyOperators = new Set(['is_empty', 'is_not_empty']);

	let catalog = $state(null);
	let catalogStatus = $state('loading');
	let catalogError = $state('');
	let currentStep = $state(0);
	let name = $state('');
	let triggerType = $state('');
	let triggerParams = $state({});
	let includeCondition = $state(false);
	const steps = $derived([
		m.builder_step_when(),
		m.builder_step_condition(),
		m.builder_step_then(),
		...(includeCondition ? [m.builder_step_else()] : [])
	]);
	let conditionLeft = $state('');
	let conditionOperator = $state('contains');
	let conditionRight = $state('');
	let conditionRightType = $state('string');
	let thenReactions = $state([]);
	let elseReactions = $state([]);
	let nextReactionKey = 1;
	let validationErrors = $state([]);
	let apiError = $state('');
	let apiErrorDetails = $state([]);
	let apiParameterErrors = $state([]);
	let authRequired = $state(false);
	let apiSuccess = $state('');
	let submitting = $state(false);

	const triggers = $derived(
		catalog?.services?.flatMap((service) =>
			(service.actions ?? []).map((node) => ({ ...node, serviceName: service.display_name }))
		) ?? []
	);
	const reactionOptions = $derived(
		catalog?.services?.flatMap((service) =>
			(service.reactions ?? []).map((node) => ({ ...node, serviceName: service.display_name }))
		) ?? []
	);
	const conditionLeftErrors = $derived(fieldErrors('condition', 0).left ?? []);
	const conditionOperators = $derived(catalog?.conditions?.operators ?? CONDITION_OPERATORS);
	const selectedTrigger = $derived(triggers.find((node) => node.type === triggerType));
	const workflowDefinition = $derived(
		selectedTrigger
			? createWorkflowDefinition({
					trigger: selectedTrigger,
					triggerParams,
					includeCondition,
					conditionLeft,
					conditionOperator,
					conditionRight,
					reactions: thenReactions,
					elseReactions
				})
			: null
	);

	onMount(() => {
		const controller = new AbortController();
		loadCatalog(controller.signal);
		return () => controller.abort();
	});

	async function loadCatalog(signal) {
		catalogStatus = 'loading';
		catalogError = '';
		authRequired = false;
		try {
			catalog = await loadWorkflowCatalog(signal);
			if (workflowId) {
				const workflow = await getWorkflow(workflowId, signal);
				loadWorkflowIntoBuilder(workflow);
			} else {
				const firstTrigger = triggers[0];
				if (firstTrigger) selectTrigger(firstTrigger.type);
			}
			catalogStatus = 'ready';
		} catch (error) {
			if (error instanceof Error && error.name === 'AbortError') return;
			console.error('Unable to load workflow builder data', error);
			catalogStatus = 'failed';
			authRequired = error instanceof WorkflowApiError && error.status === 401;
			catalogError = getApiErrorMessage(error);
		}
	}

	function loadWorkflowIntoBuilder(workflow) {
		const definition = workflow.definition;
		const trigger = definition.trigger;
		if (!trigger || !triggers.some((node) => node.type === trigger.type)) {
			throw new WorkflowApiError('invalid_response');
		}

		selectTrigger(trigger.type);
		name = workflow.name;
		triggerParams = { ...trigger.params };

		const condition = definition.condition;
		includeCondition = condition !== undefined;
		if (includeCondition) {
			if (!condition.params || typeof condition.params !== 'object') {
				throw new WorkflowApiError('invalid_response');
			}
			conditionLeft = condition.params.left;
			conditionOperator = condition.params.operator;
			conditionRight = condition.params.right ?? '';
			conditionRightType =
				typeof conditionRight === 'number'
					? 'number'
					: typeof conditionRight === 'boolean'
						? 'boolean'
						: 'string';
		}

		function toEditorReactions(reactions) {
			if (
				!Array.isArray(reactions) ||
				reactions.some(
					(reaction) =>
						!reaction ||
						typeof reaction.type !== 'string' ||
						!reaction.params ||
						typeof reaction.params !== 'object' ||
						!reactionOptions.some((node) => node.type === reaction.type)
				)
			) {
				throw new WorkflowApiError('invalid_response');
			}
			return reactions.map((reaction) => ({
				key: nextReactionKey++,
				type: reaction.type,
				params: { ...reaction.params }
			}));
		}

		thenReactions = toEditorReactions(
			includeCondition ? definition.then : definition.steps
		);
		elseReactions = includeCondition ? toEditorReactions(definition.else) : [];
	}

	function selectTrigger(type) {
		apiParameterErrors = [];
		triggerType = type;
		const trigger = triggers.find((node) => node.type === type);
		triggerParams = defaultNodeParameters(trigger);
		conditionLeft = trigger?.outputs?.[0]
			? `{{trigger.${trigger.outputs[0].key}}}`
			: '';
	}

	function selectConditionOperator(operator) {
		conditionOperator = operator;
		conditionRightType = ['greater_than', 'less_than'].includes(operator) ? 'number' : 'string';
		conditionRight = '';
	}

	function updateTriggerParam(name, value) {
		clearParameterErrors('trigger', 0, name);
		triggerParams = updateObjectValue(triggerParams, name, value);
	}

	function getBranchReactions(branch) {
		return branch === 'else' ? elseReactions : thenReactions;
	}

	function setBranchReactions(branch, reactions) {
		if (branch === 'else') {
			elseReactions = reactions;
		} else {
			thenReactions = reactions;
		}
	}

	function updateReactionParam(branch, key, name, value) {
		const reactions = getBranchReactions(branch);
		clearParameterErrors(branch, reactions.findIndex((reaction) => reaction.key === key), name);
		setBranchReactions(branch, reactions.map((reaction) =>
			reaction.key === key
				? { ...reaction, params: updateObjectValue(reaction.params, name, value) }
				: reaction
		));
	}

	function updateObjectValue(object, name, value) {
		const next = { ...object };
		if (value === undefined || value === '') {
			delete next[name];
		} else {
			next[name] = value;
		}
		return next;
	}

	function addReaction(branch) {
		if (!reactionOptions.length || thenReactions.length + elseReactions.length >= 20) return;
		const reactions = getBranchReactions(branch);
		clearBranchErrors(branch);
		setBranchReactions(branch, [
			...reactions,
			{
				key: nextReactionKey++,
				type: reactionOptions[0].type,
				params: defaultNodeParameters(reactionOptions[0])
			}
		]);
	}

	function removeReaction(branch, key) {
		clearBranchErrors(branch);
		setBranchReactions(
			branch,
			getBranchReactions(branch).filter((reaction) => reaction.key !== key)
		);
	}

	function updateReactionType(branch, key, type) {
		const node = reactionOptions.find((option) => option.type === type);
		clearBranchErrors(branch);
		setBranchReactions(branch, getBranchReactions(branch).map((reaction) =>
			reaction.key === key
				? { ...reaction, type, params: defaultNodeParameters(node) }
				: reaction
		));
	}

	function clearParameterErrors(branch, index, field) {
		apiParameterErrors = apiParameterErrors.filter(
			(error) => error.branch !== branch || error.index !== index || error.field !== field
		);
	}

	function clearBranchErrors(branch) {
		apiParameterErrors = apiParameterErrors.filter((error) => error.branch !== branch);
	}

	function fieldErrors(branch, index) {
		const errors = {};
		for (const error of apiParameterErrors) {
			if (error.branch !== branch || error.index !== index) continue;
			(errors[error.field] ??= []).push(describeParameterError(error));
		}
		return errors;
	}

	function describeParameterError(error) {
		if (error.code === 'invalid_reference') return m.builder_reference_invalid();
		if (error.code === 'unknown_reference') return m.builder_reference_unknown();
		return error.message ?? m.builder_parameter_invalid({ field: error.field });
	}

	function validateCurrentStep() {
		const errors = [];
		if (currentStep === 0) {
			if (!name.trim()) errors.push(m.builder_name_required());
			if (!selectedTrigger) {
				errors.push(m.builder_no_trigger_error());
			} else {
				errors.push(...formatParameterErrors(selectedTrigger, triggerParams));
			}
		} else if (currentStep === 1 && includeCondition) {
			if (!conditionLeft) errors.push(m.builder_condition_field_required());
			else if (!/^\{\{\s*[a-z][a-z0-9_]*(\.[A-Za-z0-9_]+)+\s*\}\}$/.test(conditionLeft)) {
				errors.push(m.builder_condition_field_invalid());
			}
			if (!conditionOperator) errors.push(m.builder_condition_operator_required());
			if (
				!emptyOperators.has(conditionOperator) &&
				(conditionRight === '' || conditionRight === undefined || conditionRight === null)
			) {
				errors.push(m.builder_condition_value_required());
			}
		} else if (currentStep === 2 || (includeCondition && currentStep === 3)) {
			const branch = currentStep === 3 ? 'else' : 'then';
			const reactions = getBranchReactions(branch);
			if (!includeCondition && !thenReactions.length) {
				errors.push(m.builder_reaction_required());
			} else if (
				includeCondition &&
				currentStep === 3 &&
				thenReactions.length + elseReactions.length === 0
			) {
				errors.push(m.builder_any_reaction_required());
			}
			for (const [index, reaction] of reactions.entries()) {
				const node = reactionOptions.find((option) => option.type === reaction.type);
				if (!node) {
					errors.push(m.builder_reaction_type_required({ number: index + 1 }));
				} else {
					errors.push(...formatParameterErrors(node, reaction.params, index + 1));
				}
			}
		}
		return errors;
	}

	function formatParameterErrors(node, values, index) {
		return validateNodeParameters(node, values).map(({ field, rule }) => {
			if (rule !== 'required') return m.builder_parameter_invalid({ field });
			return index
				? m.builder_parameter_required({ number: index, field })
				: m.builder_trigger_parameter_required({ field });
		});
	}

	async function submitStep(event) {
		event.preventDefault();
		if (submitting) return;

		validationErrors = validateCurrentStep();
		apiError = '';
		apiErrorDetails = [];
		authRequired = false;
		apiSuccess = '';
		if (validationErrors.length) return;

		if (currentStep < steps.length - 1) {
			currentStep += 1;
			return;
		}

		await submitWorkflow();
	}

	async function submitWorkflow() {
		if (!workflowDefinition) return;
		submitting = true;
		apiParameterErrors = [];
		try {
			const saved = isEditing
				? await updateWorkflow(workflowId, name.trim(), workflowDefinition)
				: await createWorkflow(name.trim(), workflowDefinition);
			apiSuccess = isEditing
				? m.builder_api_updated({ id: saved.id })
				: m.builder_api_accepted({ id: saved.id });
		} catch (error) {
			console.error('Unable to create workflow', error);
			authRequired = error instanceof WorkflowApiError && error.status === 401;
			apiError = getApiErrorMessage(error);
			apiErrorDetails = getApiErrorDetails(error);
			apiParameterErrors =
				error instanceof WorkflowApiError && error.status === 400
					? parameterErrorsFromProblem(error.body)
					: [];
		} finally {
			submitting = false;
		}
	}

	function getApiErrorMessage(error) {
		if (!(error instanceof WorkflowApiError)) return m.builder_unexpected_error();
		if (error.kind === 'network') return m.builder_network_error();
		if (error.kind === 'configuration') return m.builder_api_configuration_error();
		if (error.kind === 'invalid_catalog') return m.builder_catalog_invalid();
		if (error.kind === 'invalid_response') return m.builder_invalid_response();
		if (error.status === 401) return m.builder_auth_required();
		if (error.status === 404) return m.builder_edit_not_found();
		if (error.status === 400) return m.builder_api_validation_failed();
		if (error.status) return m.builder_server_error({ status: error.status });
		return m.builder_unexpected_error();
	}

	function getApiErrorDetails(error) {
		if (!(error instanceof WorkflowApiError) || error.status !== 400) return [];
		const validation = error.body?.errors;
		if (!validation || typeof validation !== 'object') return [];
		return Object.values(validation).flat().filter((message) => typeof message === 'string');
	}
</script>

{#snippet reactionEditor(branch, branchReactions)}
	<div class="reaction-list">
		{#each branchReactions as reaction, index (reaction.key)}
			{@const selectedReaction = reactionOptions.find((node) => node.type === reaction.type)}
			<fieldset class="reaction-card">
				<legend>{m.builder_reaction_legend({ number: index + 1 })}</legend>
				<div class="reaction-heading">
					<div class="form-field">
						<label for={`reaction-type-${reaction.key}`}>{m.builder_reaction_label()}</label>
						<select
							id={`reaction-type-${reaction.key}`}
							name={`reaction-type-${reaction.key}`}
							required
							value={reaction.type}
							onchange={(event) =>
								updateReactionType(branch, reaction.key, event.currentTarget.value)}
						>
							{#each reactionOptions as node (node.type)}
								<option value={node.type}>{node.serviceName} — {node.name}</option>
							{/each}
						</select>
					</div>
					<button
						class="remove-button"
						type="button"
						aria-label={m.builder_remove_reaction({ number: index + 1 })}
						onclick={() => removeReaction(branch, reaction.key)}
					>
						{m.builder_remove_button()}
					</button>
				</div>
				{#if selectedReaction}
					<p class="node-description">{selectedReaction.description}</p>
					<NodeParameterFields
						node={selectedReaction}
						values={reaction.params}
						fieldPrefix={`reaction-${reaction.key}`}
						errors={fieldErrors(branch, index)}
						onchange={(name, value) =>
							updateReactionParam(branch, reaction.key, name, value)}
					/>
				{/if}
			</fieldset>
		{/each}
	</div>

	<button
		class="secondary-button"
		type="button"
		disabled={!reactionOptions.length || thenReactions.length + elseReactions.length >= 20}
		onclick={() => addReaction(branch)}
	>
		{m.builder_add_reaction()}
	</button>
{/snippet}

<section class="builder" aria-labelledby="builder-title">
	<header class="builder-heading">
		<p class="eyebrow">{m.builder_eyebrow()}</p>
		<h1 id="builder-title">{isEditing ? m.builder_edit_title() : m.builder_title()}</h1>
		<p class="intro">
			{isEditing ? m.builder_edit_description() : m.builder_description()}
		</p>
		<p class="backend-note" role="note">{m.builder_backend_notice()}</p>
	</header>

	{#if catalogStatus === 'loading'}
		<p class="status" role="status" aria-live="polite">{m.builder_loading()}</p>
	{:else if catalogStatus === 'failed'}
		<div class="error-summary" role="alert">
			<p>{catalogError}</p>
			{#if authRequired}
				<a href="/login">{m.login_link()}</a>
			{/if}
			<button class="secondary-button" type="button" onclick={() => loadCatalog()}>
				{m.builder_retry()}
			</button>
		</div>
	{:else}
		<nav aria-label={m.builder_steps_label()} class="step-navigation">
			<ol>
				{#each steps as label, index (label)}
					<li>
						<button
							type="button"
							class:current={currentStep === index}
							aria-current={currentStep === index ? 'step' : undefined}
							disabled={index > currentStep}
							onclick={() => {
								currentStep = index;
								validationErrors = [];
								apiError = '';
								authRequired = false;
								apiSuccess = '';
							}}
						>
							<span class="step-number">{index + 1}</span>
							<span>{label}</span>
						</button>
					</li>
				{/each}
			</ol>
		</nav>

		<form class="builder-form" onsubmit={submitStep}>
			{#if currentStep === 0}
				<section aria-labelledby="when-title">
					<h2 id="when-title">{m.builder_step_when()}</h2>
					<p class="step-help">{m.builder_when_description()}</p>

					<div class="form-field">
						<label for="workflow-name">{m.builder_name_label()}</label>
						<input
							id="workflow-name"
							name="workflow-name"
							type="text"
							minlength="1"
							maxlength="80"
							required
							value={name}
							oninput={(event) => (name = event.currentTarget.value)}
						/>
					</div>

					{#if triggers.length === 0}
						<p class="notice" role="status">{m.builder_no_triggers()}</p>
					{:else}
						<div class="form-field">
							<label for="trigger-type">{m.builder_trigger_label()}</label>
							<select
								id="trigger-type"
								name="trigger-type"
								required
								value={triggerType}
								onchange={(event) => selectTrigger(event.currentTarget.value)}
							>
								{#each triggers as node (node.type)}
									<option value={node.type}>{node.serviceName} — {node.name}</option>
								{/each}
							</select>
						</div>

						{#if selectedTrigger}
							<p class="node-description">{selectedTrigger.description}</p>
							<NodeParameterFields
								node={selectedTrigger}
								values={triggerParams}
								fieldPrefix="trigger"
								errors={fieldErrors('trigger', 0)}
								onchange={updateTriggerParam}
							/>
						{/if}
					{/if}
				</section>
			{:else if currentStep === 1}
				<section aria-labelledby="condition-title">
					<h2 id="condition-title">{m.builder_step_condition()}</h2>
					<p class="step-help">{m.builder_condition_description()}</p>
					<label class="toggle-label" for="include-condition">
						<input id="include-condition" type="checkbox" bind:checked={includeCondition} />
						<span>{m.builder_add_condition()}</span>
					</label>

					{#if includeCondition}
						{#if selectedTrigger?.outputs?.length}
							<div class="form-field">
								<label for="condition-left">{m.builder_condition_field_label()}</label>
								<select
									id="condition-left"
									name="condition-left"
									required
									aria-describedby={conditionLeftErrors.length ? 'condition-left-error' : undefined}
									aria-invalid={conditionLeftErrors.length ? 'true' : undefined}
									bind:value={conditionLeft}
									onchange={() => clearParameterErrors('condition', 0, 'left')}
								>
									{#each selectedTrigger.outputs as output (output.key)}
										<option value={`{{trigger.${output.key}}}`}>
											{output.key}{output.description ? ` — ${output.description}` : ''}
										</option>
									{/each}
								</select>
							</div>
						{:else}
							<div class="form-field">
								<label for="condition-left">{m.builder_condition_field_label()}</label>
								<input
									id="condition-left"
									name="condition-left"
									type="text"
									required
									aria-describedby={conditionLeftErrors.length ? 'condition-left-error' : undefined}
									aria-invalid={conditionLeftErrors.length ? 'true' : undefined}
									bind:value={conditionLeft}
									oninput={() => clearParameterErrors('condition', 0, 'left')}
								/>
							</div>
						{/if}
						{#if conditionLeftErrors.length}
							<p id="condition-left-error" class="field-error">{conditionLeftErrors.join(' ')}</p>
						{/if}

						<div class="form-field">
							<label for="condition-operator">{m.builder_condition_operator_label()}</label>
							<select
								id="condition-operator"
								name="condition-operator"
								required
								value={conditionOperator}
								onchange={(event) => selectConditionOperator(event.currentTarget.value)}
							>
								{#each conditionOperators as operator (operator)}
									<option value={operator}>{m[`builder_operator_${operator}`]()}</option>
								{/each}
							</select>
						</div>

						{#if !emptyOperators.has(conditionOperator)}
							<div class="form-field">
								<label for="condition-right">{m.builder_condition_value_label()}</label>
								<div class="condition-value">
									<select
										id="condition-right-type"
										aria-label={m.builder_condition_value_type()}
										value={conditionRightType}
										onchange={(event) => {
											conditionRightType = event.currentTarget.value;
											conditionRight = '';
										}}
									>
										<option value="string">{m.builder_value_string()}</option>
										<option value="number">{m.builder_value_number()}</option>
										<option value="boolean">{m.builder_value_boolean()}</option>
									</select>
									{#if conditionRightType === 'boolean'}
										<select
											id="condition-right"
											name="condition-right"
											required
											value={conditionRight === true ? 'true' : conditionRight === false ? 'false' : ''}
											onchange={(event) => {
												conditionRight =
													event.currentTarget.value === '' ? '' : event.currentTarget.value === 'true';
											}}
										>
											<option value="">{m.builder_select_parameter()}</option>
											<option value="true">{m.builder_value_true()}</option>
											<option value="false">{m.builder_value_false()}</option>
										</select>
									{:else}
										<input
											id="condition-right"
											name="condition-right"
											type={conditionRightType === 'number' ? 'number' : 'text'}
											step={conditionRightType === 'number' ? 'any' : undefined}
											required
											value={conditionRight}
											oninput={(event) => {
												conditionRight =
													conditionRightType === 'number'
														? event.currentTarget.value === ''
															? ''
															: Number(event.currentTarget.value)
														: event.currentTarget.value;
											}}
										/>
									{/if}
								</div>
							</div>
						{/if}
					{/if}
				</section>
			{:else if currentStep === 2}
				<section aria-labelledby="then-title">
					<h2 id="then-title">{m.builder_step_then()}</h2>
					<p class="step-help">{m.builder_then_description()}</p>

					{#if reactionOptions.length === 0}
						<p class="notice" role="status">{m.builder_no_reactions()}</p>
					{/if}

					{@render reactionEditor('then', thenReactions)}
				</section>
			{:else}
				<section aria-labelledby="else-title">
					<h2 id="else-title">{m.builder_step_else()}</h2>
					<p class="step-help">{m.builder_else_description()}</p>

					{#if reactionOptions.length === 0}
						<p class="notice" role="status">{m.builder_no_reactions()}</p>
					{/if}

					{@render reactionEditor('else', elseReactions)}
				</section>
			{/if}

			{#if validationErrors.length}
				<div class="error-summary" role="alert" aria-labelledby="validation-title">
					<h3 id="validation-title">{m.builder_fix_errors()}</h3>
					<ul>
						{#each validationErrors as error, index (`${currentStep}-${index}`)}
							<li>{error}</li>
						{/each}
					</ul>
				</div>
			{/if}

			{#if apiError}
				<div class="error-summary" role="alert">
					<p>{apiError}</p>
					{#if authRequired}
						<a href="/login">{m.login_link()}</a>
					{/if}
					{#if apiErrorDetails.length}
						<ul>
							{#each apiErrorDetails as detail, index (`${index}-${detail}`)}
								<li>{detail}</li>
							{/each}
						</ul>
					{/if}
				</div>
			{/if}

			{#if apiSuccess}
				<p class="success-message" role="status" aria-live="polite">{apiSuccess}</p>
			{/if}

			{#if currentStep === steps.length - 1}
				<details class="definition-preview">
					<summary>{m.builder_preview_label()}</summary>
					{#if workflowDefinition}
						<pre><code>{JSON.stringify(workflowDefinition, null, 2)}</code></pre>
					{:else}
						<p>{m.builder_preview_incomplete()}</p>
					{/if}
				</details>
			{/if}

			<footer class="form-actions">
				{#if currentStep > 0}
					<button
						class="secondary-button"
						type="button"
						disabled={submitting}
						onclick={() => {
							currentStep -= 1;
							validationErrors = [];
							apiError = '';
							authRequired = false;
							apiSuccess = '';
						}}
					>
						{m.builder_previous()}
					</button>
				{/if}
				<button class="primary-button" type="submit" disabled={submitting || Boolean(apiSuccess)}>
					{#if submitting}
						{m.builder_submitting()}
					{:else if currentStep < steps.length - 1}
						{m.builder_next()}
					{:else if isEditing}
						{m.builder_save_changes()}
					{:else}
						{m.builder_create()}
					{/if}
				</button>
			</footer>
		</form>
	{/if}
</section>

<style>
	.builder {
		width: min(100% - 2rem, 52rem);
		margin: clamp(2rem, 7vw, 5rem) auto;
	}

	.builder-heading {
		margin-bottom: 2rem;
	}

	.eyebrow {
		margin: 0 0 0.65rem;
		color: #ff8a3d;
		font-family: var(--font-display);
		font-size: 0.8rem;
		letter-spacing: 0.16em;
		text-transform: uppercase;
	}

	h1,
	h2 {
		margin: 0;
		color: #f3f7f5;
		font-family: var(--font-display);
		line-height: 1.2;
	}

	h1 {
		font-size: clamp(2rem, 7vw, 3.25rem);
	}

	h2 {
		font-size: clamp(1.35rem, 4vw, 1.8rem);
	}

	.intro,
	.step-help,
	.node-description {
		color: #aab9b1;
		line-height: 1.65;
	}

	.backend-note,
	.notice {
		padding: 0.8rem 1rem;
		border-left: 3px solid #ffb17e;
		background: #18211d;
		color: #d8e4de;
		line-height: 1.55;
	}

	.status {
		color: #d8e4de;
	}

	.step-navigation {
		margin-bottom: 1rem;
	}

	.step-navigation ol {
		display: grid;
		grid-template-columns: repeat(auto-fit, minmax(8rem, 1fr));
		gap: 0.5rem;
		margin: 0;
		padding: 0;
		list-style: none;
	}

	.step-navigation button {
		display: flex;
		align-items: center;
		gap: 0.65rem;
		width: 100%;
		min-height: 3rem;
		padding: 0.5rem 0.65rem;
		border: 1px solid #29372f;
		border-radius: 0.55rem;
		background: #101914;
		color: #aab9b1;
		font: inherit;
		text-align: left;
	}

	.step-navigation button:enabled {
		cursor: pointer;
	}

	.step-navigation button:disabled {
		opacity: 0.55;
	}

	.step-navigation button.current {
		border-color: #ff8a3d;
		color: #f3f7f5;
	}

	.step-number {
		display: grid;
		flex: 0 0 1.6rem;
		place-items: center;
		width: 1.6rem;
		height: 1.6rem;
		border-radius: 50%;
		background: #29372f;
		color: #f3f7f5;
		font-weight: 700;
	}

	.current .step-number {
		background: #ff8a3d;
		color: #0d1210;
	}

	.builder-form {
		display: grid;
		gap: 1.5rem;
		padding: clamp(1rem, 4vw, 2rem);
		border: 1px solid #29372f;
		border-radius: 0.75rem;
		background: #101914;
	}

	.builder-form section {
		display: grid;
		gap: 1rem;
	}

	.builder-form h2 {
		margin-bottom: -0.5rem;
	}

	.form-field {
		display: grid;
		gap: 0.45rem;
	}

	.form-field label,
	.toggle-label {
		color: #d8e4de;
		font-weight: 600;
	}

	.form-field input,
	.form-field select,
	.condition-value select,
	.condition-value input {
		width: 100%;
		min-height: 2.75rem;
		padding: 0.65rem 0.75rem;
		border: 1px solid #53675e;
		border-radius: 0.5rem;
		background: #0d1210;
		color: #f3f7f5;
		font: inherit;
	}

	.form-field input:focus-visible,
	.form-field select:focus-visible,
	.condition-value select:focus-visible,
	.condition-value input:focus-visible,
	.toggle-label input:focus-visible,
	button:focus-visible,
	summary:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}

	.toggle-label {
		display: flex;
		align-items: center;
		gap: 0.65rem;
		min-height: 2.75rem;
	}

	.toggle-label input {
		width: 1.25rem;
		height: 1.25rem;
		accent-color: #ff8a3d;
	}

	.node-description {
		margin: -0.5rem 0 0;
		font-size: 0.92rem;
	}

	.condition-value {
		display: grid;
		grid-template-columns: minmax(7rem, 0.4fr) minmax(0, 1fr);
		gap: 0.5rem;
	}

	.reaction-list {
		display: grid;
		gap: 1rem;
	}

	.reaction-card {
		display: grid;
		gap: 1rem;
		min-width: 0;
		margin: 0;
		padding: 1rem;
		border: 1px solid #29372f;
		border-radius: 0.65rem;
	}

	.reaction-card legend {
		padding-inline: 0.4rem;
		color: #f3f7f5;
		font-weight: 700;
	}

	.reaction-heading {
		display: flex;
		align-items: end;
		gap: 0.75rem;
	}

	.reaction-heading .form-field {
		flex: 1;
	}

	.primary-button,
	.secondary-button,
	.remove-button {
		min-height: 2.75rem;
		padding: 0.65rem 1rem;
		border: 1px solid #ff8a3d;
		border-radius: 0.5rem;
		font: inherit;
		font-weight: 700;
		cursor: pointer;
	}

	.primary-button {
		background: #ff8a3d;
		color: #0d1210;
	}

	.secondary-button,
	.remove-button {
		background: #18211d;
		color: #ffb17e;
	}

	button:disabled {
		cursor: not-allowed;
		opacity: 0.55;
	}

	.form-actions {
		display: flex;
		justify-content: flex-end;
		gap: 0.75rem;
		padding-top: 0.25rem;
	}

	.field-error {
		margin: 0;
		color: #ffb2a7;
		font-size: 0.9rem;
		line-height: 1.5;
	}

	.error-summary {
		padding: 0.85rem 1rem;
		border: 1px solid #813d35;
		border-radius: 0.55rem;
		background: #291a18;
		color: #ffb2a7;
	}

	.error-summary p,
	.error-summary h3 {
		margin: 0;
	}

	.error-summary ul {
		margin-bottom: 0;
	}

	.success-message {
		padding: 0.85rem 1rem;
		border: 1px solid #426d50;
		border-radius: 0.55rem;
		background: #15241a;
		color: #9de0b5;
		line-height: 1.55;
	}

	.definition-preview {
		color: #d8e4de;
	}

	.definition-preview summary {
		width: fit-content;
		cursor: pointer;
		font-weight: 700;
	}

	.definition-preview pre {
		max-height: 24rem;
		overflow: auto;
		padding: 1rem;
		border-radius: 0.5rem;
		background: #0d1210;
		color: #c4d2cb;
		font-size: 0.85rem;
		line-height: 1.5;
		white-space: pre-wrap;
		overflow-wrap: anywhere;
	}

	@media (max-width: 34rem) {
		.step-navigation ol {
			grid-template-columns: 1fr;
		}

		.step-navigation button {
			min-height: 2.75rem;
		}

		.reaction-heading {
			align-items: stretch;
			flex-direction: column;
		}
	}
</style>
