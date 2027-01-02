<script>
	import { onMount } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';
	import {
		createWorkflow,
		getWorkflow,
		loadWorkflowCatalog,
		triggerWorkflowRun,
		updateWorkflow,
		WorkflowApiError
	} from '#lib/api/workflows.js';
	import { describeValidationErrors } from '#lib/api/validation-messages.js';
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
	let editorMode = $state('simple');
	let testRunState = $state('');
	let testRunError = $state('');
	let testRunBusy = $state(false);
	let canvasViewport = $state(null);
	let canvasZoom = $state(1);
	let canvasPan = $state({ x: 40, y: 40 });
	let canvasDrag = $state(null);
	let connectionSource = $state(null);
	let connectionPosition = $state(null);
	let selectedCanvasNode = $state(null);
	let canvasTriggerPosition = $state({ x: 80, y: 280 });
	let canvasConditionPosition = $state({ x: 360, y: 280 });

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
	const conditionOperatorErrors = $derived(fieldErrors('condition', 0).operator ?? []);
	const conditionRightErrors = $derived(fieldErrors('condition', 0).right ?? []);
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
		clearParameterErrors('condition', 0, 'operator');
		clearParameterErrors('condition', 0, 'right');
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
		const x = 640 + reactions.length * 260;
		const y = branch === 'else' ? 500 : 180;
		setBranchReactions(branch, [
			...reactions,
			{
				key: nextReactionKey++,
				type: reactionOptions[0].type,
				params: defaultNodeParameters(reactionOptions[0]),
				x,
				y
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
		return describeValidationErrors(error.body, (key, values) => m[key](values));
	}

	function switchEditorMode(mode) {
		editorMode = mode;
		if (mode === 'canvas' && !selectedCanvasNode) {
			selectedCanvasNode = { kind: 'trigger' };
		}
		validationErrors = [];
		apiError = '';
		apiSuccess = '';
		authRequired = false;
		testRunError = '';
		testRunState = '';
	}

	function validateCanvas() {
		const errors = [];
		if (!name.trim()) errors.push(m.builder_name_required());
		if (!selectedTrigger) errors.push(m.builder_no_trigger_error());
		else errors.push(...formatParameterErrors(selectedTrigger, triggerParams));
		if (includeCondition) {
			if (!conditionLeft) errors.push(m.builder_condition_field_required());
			if (!conditionOperator) errors.push(m.builder_condition_operator_required());
			if (
				!emptyOperators.has(conditionOperator) &&
				(conditionRight === '' || conditionRight === undefined || conditionRight === null)
			) {
				errors.push(m.builder_condition_value_required());
			}
		}
		if (!includeCondition && !thenReactions.length) {
			errors.push(m.builder_reaction_required());
		}
		if (includeCondition && thenReactions.length + elseReactions.length === 0) {
			errors.push(m.builder_any_reaction_required());
		}
		for (const reactions of [thenReactions, elseReactions]) {
			for (const [index, reaction] of reactions.entries()) {
				const node = reactionOptions.find((option) => option.type === reaction.type);
				if (!node) errors.push(m.builder_reaction_type_required({ number: index + 1 }));
				else errors.push(...formatParameterErrors(node, reaction.params, index + 1));
			}
		}
		return errors;
	}

	function getAvailableReferences(branch, reactionIndex) {
		const references = (selectedTrigger?.outputs ?? []).map(
			(output) => `{{trigger.${output.key}}}`
		);
		const reactions = getBranchReactions(branch);
		for (const [index, reaction] of reactions.slice(0, reactionIndex).entries()) {
			const node = reactionOptions.find((option) => option.type === reaction.type);
			for (const output of node?.outputs ?? []) {
				const nodeId = branch === 'else'
					? `else_reaction_${index + 1}`
					: `reaction_${index + 1}`;
				references.push(`{{${nodeId}.${output.key}}}`);
			}
		}
		return references;
	}

	function addPaletteReaction(branch, type, position = null) {
		if (
			!type ||
			thenReactions.length + elseReactions.length >= 20 ||
			!reactionOptions.some((node) => node.type === type)
		) {
			return;
		}
		const node = reactionOptions.find((option) => option.type === type);
		clearBranchErrors(branch);
		const reactions = getBranchReactions(branch);
		const previous = reactions.at(-1);
		const fallbackPosition = previous
			? {
					x: (previous.x ?? 640 + (reactions.length - 1) * 260) + 260,
					y: previous.y ?? (branch === 'else' ? 500 : 180)
				}
			: {
					x: includeCondition ? canvasConditionPosition.x + 300 : canvasTriggerPosition.x + 300,
					y: includeCondition
						? branch === 'else'
							? canvasConditionPosition.y + 180
							: canvasConditionPosition.y - 100
						: canvasTriggerPosition.y
				};
		const newReaction = {
			key: nextReactionKey++,
			type,
			params: defaultNodeParameters(node),
			x: position?.x ?? fallbackPosition.x,
			y: position?.y ?? fallbackPosition.y
		};
		setBranchReactions(branch, [
			...reactions,
			newReaction
		]);
		selectedCanvasNode = { kind: 'reaction', key: newReaction.key, branch };
		if (!position) fitCanvas();
	}

	function startPaletteDrag(event, kind, value) {
		const payload = JSON.stringify({ kind, value });
		event.dataTransfer?.setData('application/x-area-node', payload);
		event.dataTransfer?.setData('text/plain', payload);
		event.dataTransfer.effectAllowed = 'copy';
	}

	function dropPaletteReaction(event) {
		event.preventDefault();
		let payload;
		try {
			payload = JSON.parse(event.dataTransfer?.getData('application/x-area-node') ?? '');
		} catch {
			return;
		}
		const rect = canvasViewport?.getBoundingClientRect();
		if (!rect || !payload || typeof payload.value !== 'string') return;
		const position = {
			x: Math.max(20, (event.clientX - rect.left - canvasPan.x) / canvasZoom - 110),
			y: Math.max(20, (event.clientY - rect.top - canvasPan.y) / canvasZoom - 56)
		};
		if (payload.kind === 'trigger') {
			if (triggers.some((node) => node.type === payload.value)) {
				selectTrigger(payload.value);
				canvasTriggerPosition = position;
				selectedCanvasNode = { kind: 'trigger' };
			}
			return;
		}
		if (payload.kind === 'condition') {
			canvasConditionPosition = position;
			setConditionEnabled(true);
			return;
		}
		if (payload.kind !== 'reaction') return;
		const branch = includeCondition && position.y > canvasConditionPosition.y + 120 ? 'else' : 'then';
		addPaletteReaction(branch, payload.value, {
			x: position.x,
			y: includeCondition ? (branch === 'else' ? Math.max(420, position.y) : Math.min(380, position.y)) : position.y
		});
	}

	function addConditionNode() {
		setConditionEnabled(true);
	}

	function setConditionEnabled(enabled) {
		if (enabled === includeCondition) {
			if (enabled) selectedCanvasNode = { kind: 'condition' };
			fitCanvas();
			return;
		}
		includeCondition = enabled;
		if (enabled) {
			thenReactions = thenReactions.map((reaction, index) => ({
				...reaction,
				x: canvasConditionPosition.x + 300 + index * 260,
				y: canvasConditionPosition.y - 100
			}));
			elseReactions = elseReactions.map((reaction, index) => ({
				...reaction,
				x: canvasConditionPosition.x + 300 + index * 260,
				y: canvasConditionPosition.y + 180
			}));
			selectedCanvasNode = { kind: 'condition' };
		} else {
			thenReactions = [...thenReactions, ...elseReactions].map((reaction, index) => ({
				...reaction,
				x: canvasTriggerPosition.x + 300 + index * 260,
				y: canvasTriggerPosition.y
			}));
			elseReactions = [];
			selectedCanvasNode = { kind: 'trigger' };
		}
		fitCanvas();
	}

	function reactionPosition(reaction, index, branch) {
		return {
			x: reaction.x ?? 640 + index * 260,
			y: reaction.y ?? (includeCondition ? (branch === 'else' ? 500 : 180) : 280)
		};
	}

	function connectionPath(x1, y1, x2, y2) {
		const curve = Math.max(50, Math.abs(x2 - x1) * 0.45);
		return `M ${x1} ${y1} C ${x1 + curve} ${y1}, ${x2 - curve} ${y2}, ${x2} ${y2}`;
	}

	function connectionSourcePoint() {
		if (!connectionSource) return null;
		if (connectionSource.kind === 'trigger') {
			return { x: canvasTriggerPosition.x + 220, y: canvasTriggerPosition.y + 56 };
		}
		if (connectionSource.kind === 'condition') {
			return {
				x: canvasConditionPosition.x + 220,
				y: canvasConditionPosition.y + (connectionSource.branch === 'else' ? 78 : 50)
			};
		}
		const reactions = getBranchReactions(connectionSource.branch);
		const index = reactions.findIndex((reaction) => reaction.key === connectionSource.key);
		if (index < 0) return null;
		const position = reactionPosition(reactions[index], index, connectionSource.branch);
		return { x: position.x + 220, y: position.y + 56 };
	}

	function setCanvasZoom(nextZoom, clientX = null, clientY = null) {
		const zoom = Math.min(1.8, Math.max(0.1, nextZoom));
		if (clientX === null || clientY === null) {
			canvasZoom = zoom;
			return;
		}
		const rect = canvasViewport?.getBoundingClientRect();
		if (!rect) {
			canvasZoom = zoom;
			return;
		}
		const worldX = (clientX - rect.left - canvasPan.x) / canvasZoom;
		const worldY = (clientY - rect.top - canvasPan.y) / canvasZoom;
		canvasPan = {
			x: clientX - rect.left - worldX * zoom,
			y: clientY - rect.top - worldY * zoom
		};
		canvasZoom = zoom;
	}

	function onCanvasWheel(event) {
		event.preventDefault();
		setCanvasZoom(canvasZoom * (event.deltaY < 0 ? 1.1 : 0.9), event.clientX, event.clientY);
	}

	function onCanvasPointerDown(event) {
		if (event.button !== 0) return;
		if (event.target.closest('button, input, select, textarea, a')) return;
		if (event.target !== event.currentTarget && event.target.closest('.canvas-node')) return;
		selectedCanvasNode = null;
		canvasDrag = {
			kind: 'pan',
			startX: event.clientX,
			startY: event.clientY,
			panX: canvasPan.x,
			panY: canvasPan.y
		};
		event.currentTarget.setPointerCapture(event.pointerId);
	}

	function onCanvasPointerMove(event) {
		if (connectionSource && canvasViewport) {
			const rect = canvasViewport.getBoundingClientRect();
			connectionPosition = {
				x: (event.clientX - rect.left - canvasPan.x) / canvasZoom,
				y: (event.clientY - rect.top - canvasPan.y) / canvasZoom
			};
		}
		if (!canvasDrag) return;
		if (canvasDrag.kind === 'pan') {
			canvasPan = {
				x: canvasDrag.panX + event.clientX - canvasDrag.startX,
				y: canvasDrag.panY + event.clientY - canvasDrag.startY
			};
		} else {
			const deltaX = (event.clientX - canvasDrag.startX) / canvasZoom;
			const deltaY = (event.clientY - canvasDrag.startY) / canvasZoom;
			const position = {
				x: Math.max(20, canvasDrag.x + deltaX),
				y: Math.max(20, canvasDrag.y + deltaY)
			};
			if (canvasDrag.kind === 'trigger') {
				canvasTriggerPosition = position;
			} else if (canvasDrag.kind === 'condition') {
				canvasConditionPosition = position;
			} else {
				const reactions = getBranchReactions(canvasDrag.branch);
				setBranchReactions(
					canvasDrag.branch,
					reactions.map((reaction) =>
						reaction.key === canvasDrag.key ? { ...reaction, ...position } : reaction
					)
				);
			}
		}
	}

	function onCanvasPointerUp(event) {
		if (canvasDrag && event.currentTarget.hasPointerCapture?.(event.pointerId)) {
			event.currentTarget.releasePointerCapture(event.pointerId);
		}
		canvasDrag = null;
		connectionSource = null;
		connectionPosition = null;
	}

	function startNodeDrag(event, kind, key = null, branch = null) {
		if (event.button !== 0) return;
		if (event.target.closest('.node-port, button, input, select, textarea')) return;
		event.stopPropagation();
		selectedCanvasNode = { kind, key, branch };
		const position =
			kind === 'trigger'
				? canvasTriggerPosition
				: kind === 'condition'
					? canvasConditionPosition
					: getBranchReactions(branch).find((reaction) => reaction.key === key);
		canvasDrag = {
			kind,
			key,
			branch,
			startX: event.clientX,
			startY: event.clientY,
			x: position?.x ?? 640,
			y: position?.y ?? 180
		};
		event.currentTarget.setPointerCapture(event.pointerId);
	}

	function startConnection(event, sourceKind, key = null, branch = null) {
		event.preventDefault();
		event.stopPropagation();
		if (
			connectionSource?.kind === sourceKind &&
			connectionSource?.key === key &&
			connectionSource?.branch === branch
		) {
			return;
		}
		connectionSource = { kind: sourceKind, key, branch };
		const rect = canvasViewport?.getBoundingClientRect();
		if (rect) {
			connectionPosition = {
				x: (event.clientX - rect.left - canvasPan.x) / canvasZoom,
				y: (event.clientY - rect.top - canvasPan.y) / canvasZoom
			};
		}
	}

	function finishConnection(event, targetKind, key = null) {
		if (!connectionSource) return;
		event.preventDefault();
		event.stopPropagation();
		if (targetKind === 'condition' && connectionSource.kind === 'trigger') {
			setConditionEnabled(true);
		} else if (targetKind === 'reaction') {
			const targetBranch = getBranchReactions('then').some((item) => item.key === key)
				? 'then'
				: 'else';
			const targetList = getBranchReactions(targetBranch);
			const targetIndex = targetList.findIndex((item) => item.key === key);
			if (connectionSource.kind === 'condition') {
				const branch = connectionSource.branch;
				if (branch === 'else' && !includeCondition) {
					connectionSource = null;
					return;
				}
				const moving = targetList[targetIndex];
				const sourceList = getBranchReactions(branch);
				const nextSource = sourceList.filter((item) => item.key !== key);
				const nextTarget = branch === targetBranch
					? [moving, ...nextSource.filter((item) => item.key !== moving.key)]
					: [
							{
								...moving,
								x: canvasConditionPosition.x + 300,
								y: branch === 'else' ? canvasConditionPosition.y + 180 : canvasConditionPosition.y - 100
							},
							...targetList.filter((item) => item.key !== key)
						];
				setBranchReactions(branch, nextTarget);
				if (branch !== targetBranch) setBranchReactions(targetBranch, targetList.filter((item) => item.key !== key));
				selectedCanvasNode = { kind: 'reaction', key, branch };
			} else if (connectionSource.kind === 'reaction' && connectionSource.branch === targetBranch) {
				const sourceIndex = targetList.findIndex((item) => item.key === connectionSource.key);
				if (sourceIndex >= 0 && targetIndex >= 0 && sourceIndex !== targetIndex) {
					const next = targetList.filter((item) => item.key !== key);
					const nextSourceIndex = next.findIndex((item) => item.key === connectionSource.key);
					next.splice(nextSourceIndex + 1, 0, targetList[targetIndex]);
					setBranchReactions(targetBranch, next);
				}
				selectedCanvasNode = { kind: 'reaction', key, branch: targetBranch };
			} else if (connectionSource.kind === 'trigger' && !includeCondition) {
				const next = targetList.filter((item) => item.key !== key);
				next.unshift(targetList[targetIndex]);
				setBranchReactions(targetBranch, next);
				selectedCanvasNode = { kind: 'reaction', key, branch: targetBranch };
			}
		}
		connectionSource = null;
		connectionPosition = null;
	}

	function onCanvasKeydown(event) {
		const targetTag = event.target?.tagName?.toLowerCase();
		const typing = targetTag === 'input' || targetTag === 'select' || targetTag === 'textarea';
		if ((event.key === '+' || event.key === '=') && !typing) {
			event.preventDefault();
			setCanvasZoom(canvasZoom * 1.1);
		} else if (event.key === '-' && !typing) {
			event.preventDefault();
			setCanvasZoom(canvasZoom * 0.9);
		} else if (event.key === '0' && !typing) {
			event.preventDefault();
			fitCanvas();
		} else if (event.key.toLowerCase() === 'f' && !typing) {
			event.preventDefault();
			fitCanvas();
		} else if (['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown'].includes(event.key) && selectedCanvasNode && !typing) {
			event.preventDefault();
			const delta = event.shiftKey ? 20 : 5;
			const dx = event.key === 'ArrowLeft' ? -delta : event.key === 'ArrowRight' ? delta : 0;
			const dy = event.key === 'ArrowUp' ? -delta : event.key === 'ArrowDown' ? delta : 0;
			if (selectedCanvasNode.kind === 'trigger') {
				canvasTriggerPosition = {
					x: Math.max(20, canvasTriggerPosition.x + dx),
					y: Math.max(20, canvasTriggerPosition.y + dy)
				};
			} else if (selectedCanvasNode.kind === 'condition') {
				canvasConditionPosition = {
					x: Math.max(20, canvasConditionPosition.x + dx),
					y: Math.max(20, canvasConditionPosition.y + dy)
				};
			} else {
				const reactions = getBranchReactions(selectedCanvasNode.branch);
				setBranchReactions(
					selectedCanvasNode.branch,
					reactions.map((reaction) =>
						reaction.key === selectedCanvasNode.key
							? { ...reaction, x: Math.max(20, (reaction.x ?? 640) + dx), y: Math.max(20, (reaction.y ?? 180) + dy) }
							: reaction
					)
				);
			}
		} else if (
			(event.key === 'Delete' || event.key === 'Backspace') &&
			selectedCanvasNode?.kind === 'condition' &&
			!typing
		) {
			event.preventDefault();
			setConditionEnabled(false);
		} else if ((event.key === 'Delete' || event.key === 'Backspace') && selectedCanvasNode?.kind === 'reaction' && !typing) {
			event.preventDefault();
			removeReaction(selectedCanvasNode.branch, selectedCanvasNode.key);
			selectedCanvasNode = null;
		}
	}

	function fitCanvas() {
		const positions = [
			canvasTriggerPosition,
			...(includeCondition ? [canvasConditionPosition] : []),
			...thenReactions.map((reaction, index) => reactionPosition(reaction, index, 'then')),
			...elseReactions.map((reaction, index) => reactionPosition(reaction, index, 'else'))
		];
		const rect = canvasViewport?.getBoundingClientRect();
		if (rect && positions.length) {
			const minX = Math.min(...positions.map((position) => position.x));
			const minY = Math.min(...positions.map((position) => position.y));
			const maxX = Math.max(...positions.map((position) => position.x + 220));
			const maxY = Math.max(...positions.map((position) => position.y + 112));
			canvasZoom = Math.min(1.35, Math.max(0.1, Math.min((rect.width - 80) / (maxX - minX), (rect.height - 80) / (maxY - minY))));
			canvasPan = {
				x: (rect.width - (maxX - minX) * canvasZoom) / 2 - minX * canvasZoom,
				y: (rect.height - (maxY - minY) * canvasZoom) / 2 - minY * canvasZoom
			};
		}
		selectedCanvasNode = null;
	}

	async function testWorkflowRun() {
		if (!isEditing || testRunBusy) return;
		testRunBusy = true;
		testRunError = '';
		testRunState = '';
		try {
			const run = await triggerWorkflowRun(workflowId);
			testRunState = m.builder_test_run_queued({ id: run.id });
		} catch (error) {
			console.error('Unable to queue workflow test run', error);
			testRunError =
				error instanceof WorkflowApiError
					? getApiErrorMessage(error)
					: m.builder_unexpected_error();
		} finally {
			testRunBusy = false;
		}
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
						references={getAvailableReferences(branch, index)}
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

<section class="builder" class:canvas-active={editorMode === 'canvas'} aria-labelledby="builder-title">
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
		<div class="mode-switch" role="group" aria-label={m.builder_mode_label()}>
			<button
				type="button"
				class:active={editorMode === 'simple'}
				aria-pressed={editorMode === 'simple'}
				onclick={() => switchEditorMode('simple')}
			>
				{m.builder_mode_simple()}
			</button>
			<button
				type="button"
				class:active={editorMode === 'canvas'}
				aria-pressed={editorMode === 'canvas'}
				onclick={() => switchEditorMode('canvas')}
			>
				{m.builder_mode_canvas()}
			</button>
		</div>

		{#if editorMode === 'canvas'}
			<div class="canvas-editor" aria-label={m.builder_canvas_label()}>
				<aside class="node-palette" aria-label={m.builder_palette_label()}>
					<div class="palette-heading">
						<h2>{m.builder_palette_label()}</h2>
						<input
							id="canvas-workflow-name"
							aria-label={m.builder_name_label()}
							value={name}
							placeholder={m.builder_name_label()}
							oninput={(event) => (name = event.currentTarget.value)}
						/>
					</div>
					<h3>{m.builder_events_label()}</h3>
					{#each triggers as node (node.type)}
						<button
							type="button"
							draggable="true"
							ondragstart={(event) => startPaletteDrag(event, 'trigger', node.type)}
							onclick={() => {
								selectTrigger(node.type);
								selectedCanvasNode = { kind: 'trigger' };
							}}
						>
							<span class="palette-node-icon event-icon" aria-hidden="true">◉</span>
							<span>
								<strong>{node.name}</strong>
								<small>{node.serviceName}</small>
							</span>
						</button>
					{/each}
					<h3>{m.builder_conditions_label()}</h3>
					<button
						type="button"
						draggable="true"
						ondragstart={(event) => startPaletteDrag(event, 'condition', 'core.condition')}
						onclick={addConditionNode}
					>
						<span class="palette-node-icon condition-icon" aria-hidden="true">◇</span>
						<span>
							<strong>{m.builder_step_condition()}</strong>
							<small>{m.builder_condition_description()}</small>
						</span>
					</button>
					<h3>{m.builder_actions_label()}</h3>
					{#each reactionOptions as node (node.type)}
						<button
							type="button"
							draggable="true"
							ondragstart={(event) => startPaletteDrag(event, 'reaction', node.type)}
							onclick={() => addPaletteReaction('then', node.type)}
						>
							<span class="palette-node-icon" aria-hidden="true">+</span>
							<span>
								<strong>{node.name}</strong>
								<small>{node.serviceName}</small>
							</span>
						</button>
					{/each}
				</aside>

				<!-- svelte-ignore a11y_no_noninteractive_tabindex -->
				<!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
				<div
					bind:this={canvasViewport}
					class="canvas-viewport"
					role="application"
					tabindex="0"
					aria-label={m.builder_canvas_flow()}
					onpointerdown={onCanvasPointerDown}
					onpointermove={onCanvasPointerMove}
					onpointerup={onCanvasPointerUp}
					onpointercancel={onCanvasPointerUp}
					onwheel={onCanvasWheel}
					onkeydown={onCanvasKeydown}
					ondragover={(event) => event.preventDefault()}
					ondrop={dropPaletteReaction}
				>
					<p class="canvas-help">{m.builder_canvas_help()}</p>
					<div
						class="canvas-stage"
						style={`transform: translate(${canvasPan.x}px, ${canvasPan.y}px) scale(${canvasZoom});`}
					>
						<svg class="canvas-links" width="6000" height="1600" aria-hidden="true">
							<defs>
								<marker id="canvas-arrow" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
									<path d="M 0 0 L 10 5 L 0 10 z" />
								</marker>
							</defs>
							{#if connectionSource && connectionPosition && connectionSourcePoint()}
								{@const source = connectionSourcePoint()}
								<path
									d={connectionPath(source.x, source.y, connectionPosition.x, connectionPosition.y)}
									class="pending-link"
								/>
							{/if}
							{#if includeCondition}
								<path
									d={connectionPath(
										canvasTriggerPosition.x + 220,
										canvasTriggerPosition.y + 56,
										canvasConditionPosition.x,
										canvasConditionPosition.y + 56
									)}
									marker-end="url(#canvas-arrow)"
								/>
								{#each [thenReactions, elseReactions] as branchReactions, branchIndex (branchIndex)}
									{@const branch = branchIndex === 0 ? 'then' : 'else'}
									{#each branchReactions as reaction, index (reaction.key)}
										{@const target = reactionPosition(reaction, index, branch)}
										{@const source = index === 0
											? { x: canvasConditionPosition.x + 220, y: canvasConditionPosition.y + (branch === 'else' ? 78 : 50) }
											: reactionPosition(branchReactions[index - 1], index - 1, branch)}
										<path
											d={connectionPath(
												index === 0 ? source.x : source.x + 220,
												index === 0 ? source.y : source.y + 56,
												target.x,
												target.y + 56
											)}
											class={branch === 'else' ? 'false-link' : 'true-link'}
											marker-end="url(#canvas-arrow)"
										/>
										{#if index === 0}
											<text
												x={Math.min(source.x + 25, target.x - 20)}
												y={source.y + (branch === 'else' ? 22 : -8)}
												class={branch === 'else' ? 'false-label' : 'true-label'}
											>{branch === 'else' ? m.builder_step_else() : m.builder_step_then()}</text>
										{/if}
									{/each}
								{/each}
							{:else}
								{#each thenReactions as reaction, index (reaction.key)}
									{@const target = reactionPosition(reaction, index, 'then')}
									{@const source = index === 0
										? canvasTriggerPosition
										: reactionPosition(thenReactions[index - 1], index - 1, 'then')}
									<path
										d={connectionPath(
											source.x + 220,
											source.y + 56,
											target.x,
											target.y + 56
										)}
										marker-end="url(#canvas-arrow)"
									/>
								{/each}
							{/if}
						</svg>

						<article
							class="canvas-node canvas-trigger"
							class:selected={selectedCanvasNode?.kind === 'trigger'}
							style={`left:${canvasTriggerPosition.x}px;top:${canvasTriggerPosition.y}px;`}
							onpointerdown={(event) => startNodeDrag(event, 'trigger')}
							onpointermove={onCanvasPointerMove}
							onpointerup={onCanvasPointerUp}
						>
							<span class="canvas-node-kind">{m.builder_step_when()}</span>
							<strong>{selectedTrigger?.name ?? m.builder_trigger_label()}</strong>
							<small>{selectedTrigger?.serviceName ?? ''}</small>
							<button
								type="button"
								class="node-inspect"
								aria-label={m.builder_trigger_label()}
								onclick={() => (selectedCanvasNode = { kind: 'trigger' })}
							>•••</button>
							<button
								type="button"
								class="node-port node-port-out"
								aria-label={m.builder_connect_from({ node: m.builder_step_when() })}
								onpointerdown={(event) => startConnection(event, 'trigger')}
								onclick={(event) => startConnection(event, 'trigger')}
							></button>
						</article>

						{#if includeCondition}
							<article
								class="canvas-node canvas-condition-node"
								class:selected={selectedCanvasNode?.kind === 'condition'}
								style={`left:${canvasConditionPosition.x}px;top:${canvasConditionPosition.y}px;`}
								onpointerdown={(event) => startNodeDrag(event, 'condition')}
								onpointermove={onCanvasPointerMove}
								onpointerup={onCanvasPointerUp}
							>
								<span class="canvas-node-kind">{m.builder_step_condition()}</span>
									<small>{conditionLeft}</small>
								<strong>{conditionOperator}</strong>
								<small>{conditionRight === '' ? m.builder_condition_value_label() : conditionRight}</small>
								<button
									type="button"
									class="node-inspect"
									aria-label={m.builder_step_condition()}
									onclick={() => (selectedCanvasNode = { kind: 'condition' })}
								>•••</button>
								<button
									type="button"
									class="node-port node-port-in"
									aria-label={m.builder_connect_to({ node: m.builder_step_condition() })}
									onpointerup={(event) => finishConnection(event, 'condition')}
									onclick={(event) => finishConnection(event, 'condition')}
								></button>
								<button
									type="button"
									class="node-port node-port-out true-port"
									aria-label={m.builder_connect_then()}
									onpointerdown={(event) => startConnection(event, 'condition', null, 'then')}
									onclick={(event) => startConnection(event, 'condition', null, 'then')}
								></button>
								<button
									type="button"
									class="node-port node-port-false"
									aria-label={m.builder_connect_else()}
									onpointerdown={(event) => startConnection(event, 'condition', null, 'else')}
									onclick={(event) => startConnection(event, 'condition', null, 'else')}
								></button>
							</article>
						{/if}

						{#each thenReactions as reaction, index (reaction.key)}
							{@const selectedReaction = reactionOptions.find((node) => node.type === reaction.type)}
							<article
								class="canvas-node canvas-reaction"
								class:selected={selectedCanvasNode?.kind === 'reaction' &&
									selectedCanvasNode?.key === reaction.key}
								style={`left:${reaction.x ?? (640 + index * 260)}px;top:${reaction.y ?? 180}px;`}
								onpointerdown={(event) => startNodeDrag(event, 'reaction', reaction.key, 'then')}
								onpointermove={onCanvasPointerMove}
								onpointerup={onCanvasPointerUp}
							>
								<span class="canvas-node-kind">{m.builder_step_then()}</span>
								<strong>{selectedReaction?.name ?? reaction.type}</strong>
								<small>{selectedReaction?.serviceName ?? ''}</small>
								<button
									type="button"
									class="node-inspect"
									aria-label={m.builder_reaction_legend({ number: index + 1 })}
									onclick={() => (selectedCanvasNode = { kind: 'reaction', key: reaction.key, branch: 'then' })}
								>•••</button>
								<button
									type="button"
									class="node-port node-port-in"
									aria-label={m.builder_connect_to({ node: selectedReaction?.name ?? reaction.type })}
									onpointerup={(event) => finishConnection(event, 'reaction', reaction.key)}
									onclick={(event) => finishConnection(event, 'reaction', reaction.key)}
								></button>
								<button
									type="button"
									class="node-port node-port-out"
									aria-label={m.builder_connect_from({ node: selectedReaction?.name ?? reaction.type })}
									onpointerdown={(event) => startConnection(event, 'reaction', reaction.key, 'then')}
									onclick={(event) => startConnection(event, 'reaction', reaction.key, 'then')}
								></button>
							</article>
						{/each}

						{#if includeCondition}
							{#each elseReactions as reaction, index (reaction.key)}
								{@const selectedReaction = reactionOptions.find((node) => node.type === reaction.type)}
								<article
									class="canvas-node canvas-reaction false-node"
									class:selected={selectedCanvasNode?.kind === 'reaction' &&
										selectedCanvasNode?.key === reaction.key}
									style={`left:${reaction.x ?? (640 + index * 260)}px;top:${reaction.y ?? 500}px;`}
									onpointerdown={(event) => startNodeDrag(event, 'reaction', reaction.key, 'else')}
									onpointermove={onCanvasPointerMove}
									onpointerup={onCanvasPointerUp}
								>
									<span class="canvas-node-kind">{m.builder_step_else()}</span>
									<strong>{selectedReaction?.name ?? reaction.type}</strong>
									<small>{selectedReaction?.serviceName ?? ''}</small>
									<button
										type="button"
										class="node-inspect"
										aria-label={m.builder_reaction_legend({ number: index + 1 })}
										onclick={() => (selectedCanvasNode = { kind: 'reaction', key: reaction.key, branch: 'else' })}
									>•••</button>
									<button
										type="button"
										class="node-port node-port-in"
										aria-label={m.builder_connect_to({ node: selectedReaction?.name ?? reaction.type })}
										onpointerup={(event) => finishConnection(event, 'reaction', reaction.key)}
										onclick={(event) => finishConnection(event, 'reaction', reaction.key)}
									></button>
									<button
										type="button"
										class="node-port node-port-out"
										aria-label={m.builder_connect_from({ node: selectedReaction?.name ?? reaction.type })}
										onpointerdown={(event) => startConnection(event, 'reaction', reaction.key, 'else')}
										onclick={(event) => startConnection(event, 'reaction', reaction.key, 'else')}
									></button>
								</article>
							{/each}
						{/if}
					</div>

					<div class="canvas-toolbar" aria-label={m.builder_canvas_label()}>
						<button type="button" onclick={() => setCanvasZoom(canvasZoom * 1.1)} aria-label={m.builder_zoom_in()}>+</button>
						<span>{Math.round(canvasZoom * 100)}%</span>
						<button type="button" onclick={() => setCanvasZoom(canvasZoom * 0.9)} aria-label={m.builder_zoom_out()}>−</button>
						<button type="button" onclick={fitCanvas} aria-label={m.builder_fit_canvas()}>{m.builder_fit_canvas()}</button>
					</div>

					<div class="canvas-minimap" aria-label={m.builder_canvas_overview()}>
						<span
							class="minimap-view"
							style={`left:${Math.max(0, -canvasPan.x / canvasZoom / 55)}px;top:${Math.max(0, -canvasPan.y / canvasZoom / 55)}px;width:${Math.min(110, (canvasViewport?.clientWidth ?? 0) / canvasZoom / 55)}px;height:${Math.min(70, (canvasViewport?.clientHeight ?? 0) / canvasZoom / 55)}px;`}
						></span>
						<span
							class="minimap-node trigger"
							style={`left:${canvasTriggerPosition.x / 55}px;top:${canvasTriggerPosition.y / 55}px;`}
						></span>
						{#if includeCondition}
							<span
								class="minimap-node condition"
								style={`left:${canvasConditionPosition.x / 55}px;top:${canvasConditionPosition.y / 55}px;`}
							></span>
						{/if}
						{#each thenReactions as reaction, index (reaction.key)}
							<span
								class="minimap-node"
								style={`left:${(reaction.x ?? (640 + index * 260)) / 55}px;top:${(reaction.y ?? 180) / 55}px;`}
							></span>
						{/each}
						{#each elseReactions as reaction, index (reaction.key)}
							<span
								class="minimap-node false-node"
								style={`left:${(reaction.x ?? (640 + index * 260)) / 55}px;top:${(reaction.y ?? 500) / 55}px;`}
							></span>
						{/each}
					</div>
				</div>

				<aside class="canvas-inspector" aria-label={m.builder_inspector_label()}>
					<h2>{m.builder_inspector_label()}</h2>
					{#if selectedCanvasNode?.kind === 'trigger'}
						<label for="canvas-trigger-type">{m.builder_trigger_label()}</label>
						<select
							id="canvas-trigger-type"
							value={triggerType}
							onchange={(event) => selectTrigger(event.currentTarget.value)}
						>
							{#each triggers as node (node.type)}
								<option value={node.type}>{node.serviceName} — {node.name}</option>
							{/each}
						</select>
						<NodeParameterFields
							node={selectedTrigger}
							values={triggerParams}
							fieldPrefix="canvas-inspector-trigger"
							errors={fieldErrors('trigger', 0)}
							onchange={updateTriggerParam}
						/>
					{:else if selectedCanvasNode?.kind === 'condition'}
						<label class="toggle-label" for="canvas-include-condition">
							<input
								id="canvas-include-condition"
								type="checkbox"
								checked={includeCondition}
								onchange={(event) => setConditionEnabled(event.currentTarget.checked)}
							/>
							<span>{m.builder_add_condition()}</span>
						</label>
						<div class="canvas-condition-fields">
							<label for="canvas-condition-left">{m.builder_condition_field_label()}</label>
							{#if selectedTrigger?.outputs?.length}
								<select
									id="canvas-condition-left"
									bind:value={conditionLeft}
									aria-invalid={conditionLeftErrors.length ? 'true' : undefined}
									onchange={() => clearParameterErrors('condition', 0, 'left')}
								>
									{#each selectedTrigger.outputs as output (output.key)}
										<option value={`{{trigger.${output.key}}}`}>{output.key}</option>
									{/each}
								</select>
							{:else}
								<input
									id="canvas-condition-left"
									bind:value={conditionLeft}
									aria-invalid={conditionLeftErrors.length ? 'true' : undefined}
									oninput={() => clearParameterErrors('condition', 0, 'left')}
								/>
							{/if}
							{#if conditionLeftErrors.length}
								<p class="field-error">{conditionLeftErrors.join(' ')}</p>
							{/if}
							<label for="canvas-condition-operator">{m.builder_condition_operator_label()}</label>
							<select
								id="canvas-condition-operator"
								value={conditionOperator}
								aria-invalid={conditionOperatorErrors.length ? 'true' : undefined}
								onchange={(event) => selectConditionOperator(event.currentTarget.value)}
							>
								{#each conditionOperators as operator (operator)}
									<option value={operator}>{m[`builder_operator_${operator}`]()}</option>
								{/each}
							</select>
							{#if conditionOperatorErrors.length}
								<p class="field-error">{conditionOperatorErrors.join(' ')}</p>
							{/if}
							{#if !emptyOperators.has(conditionOperator)}
								<label for="canvas-condition-right">{m.builder_condition_value_label()}</label>
								<select
									aria-label={m.builder_condition_value_type()}
									bind:value={conditionRightType}
									aria-invalid={conditionRightErrors.length ? 'true' : undefined}
									onchange={() => {
										conditionRight = '';
										clearParameterErrors('condition', 0, 'right');
									}}
								>
									<option value="string">{m.builder_value_string()}</option>
									<option value="number">{m.builder_value_number()}</option>
									<option value="boolean">{m.builder_value_boolean()}</option>
								</select>
								{#if conditionRightType === 'boolean'}
									<select
										id="canvas-condition-right"
										value={conditionRight === true ? 'true' : conditionRight === false ? 'false' : ''}
										aria-invalid={conditionRightErrors.length ? 'true' : undefined}
										onchange={(event) => {
											conditionRight =
												event.currentTarget.value === '' ? '' : event.currentTarget.value === 'true';
											clearParameterErrors('condition', 0, 'right');
										}}
									>
										<option value="">{m.builder_select_parameter()}</option>
										<option value="true">{m.builder_value_true()}</option>
										<option value="false">{m.builder_value_false()}</option>
									</select>
								{:else}
									<input
										id="canvas-condition-right"
										type={conditionRightType === 'number' ? 'number' : 'text'}
										value={conditionRight}
										aria-invalid={conditionRightErrors.length ? 'true' : undefined}
										oninput={(event) => {
											conditionRight =
												conditionRightType === 'number'
													? event.currentTarget.value === ''
														? ''
														: Number(event.currentTarget.value)
													: event.currentTarget.value;
											clearParameterErrors('condition', 0, 'right');
										}}
									/>
								{/if}
								{#if conditionRightErrors.length}
									<p class="field-error">{conditionRightErrors.join(' ')}</p>
								{/if}
							{/if}
						</div>
					{:else if selectedCanvasNode?.kind === 'reaction'}
						{@const reaction = getBranchReactions(selectedCanvasNode.branch).find((item) => item.key === selectedCanvasNode.key)}
						{@const selectedReaction = reactionOptions.find((node) => node.type === reaction?.type)}
						{#if reaction}
							<label for={`canvas-reaction-type-${reaction.key}`}>{m.builder_reaction_label()}</label>
							<select
								id={`canvas-reaction-type-${reaction.key}`}
								value={reaction.type}
								onchange={(event) => updateReactionType(selectedCanvasNode.branch, reaction.key, event.currentTarget.value)}
							>
								{#each reactionOptions as node (node.type)}
									<option value={node.type}>{node.serviceName} — {node.name}</option>
								{/each}
							</select>
							<NodeParameterFields
								node={selectedReaction}
								values={reaction.params}
								fieldPrefix={`canvas-reaction-${reaction.key}`}
								errors={fieldErrors(selectedCanvasNode.branch, getBranchReactions(selectedCanvasNode.branch).findIndex((item) => item.key === reaction.key))}
								references={getAvailableReferences(selectedCanvasNode.branch, getBranchReactions(selectedCanvasNode.branch).findIndex((item) => item.key === reaction.key))}
								onchange={(name, value) => updateReactionParam(selectedCanvasNode.branch, reaction.key, name, value)}
							/>
							<button
								type="button"
								class="remove-button"
								onclick={() => {
									removeReaction(selectedCanvasNode.branch, reaction.key);
									selectedCanvasNode = null;
								}}
							>{m.builder_remove_button()}</button>
						{/if}
					{:else}
						<p class="node-description">{m.builder_inspector_empty()}</p>
					{/if}
				</aside>
			</div>

			{#if validationErrors.length}
				<div class="error-summary" role="alert">
					<ul>
						{#each validationErrors as error, index (`canvas-${index}`)}
							<li>{error}</li>
						{/each}
					</ul>
				</div>
			{/if}
			{#if apiError}
				<div class="error-summary" role="alert">
					<p>{apiError}</p>
					{#if apiErrorDetails.length}
						<ul>
							{#each apiErrorDetails as detail, index (`canvas-api-${index}`)}
								<li>{detail}</li>
							{/each}
						</ul>
					{/if}
				</div>
			{/if}
			{#if apiSuccess}<p class="success-message" role="status">{apiSuccess}</p>{/if}
			{#if testRunError}<p class="error-summary" role="alert">{testRunError}</p>{/if}
			{#if testRunState}<p class="success-message" role="status">{testRunState}</p>{/if}

			<footer class="form-actions">
				{#if isEditing}
					<button
						class="secondary-button"
						type="button"
						disabled={testRunBusy || submitting}
						onclick={testWorkflowRun}
					>
						{testRunBusy ? m.builder_test_run_queuing() : m.builder_test_run()}
					</button>
				{/if}
				<button
					class="primary-button"
					type="button"
					disabled={submitting || Boolean(apiSuccess)}
					onclick={async () => {
						validationErrors = validateCanvas();
						if (validationErrors.length) return;
						await submitWorkflow();
					}}
				>
					{submitting
						? m.builder_submitting()
						: isEditing
							? m.builder_save_changes()
							: m.builder_create()}
				</button>
			</footer>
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
						<input
							id="include-condition"
							type="checkbox"
							checked={includeCondition}
							onchange={(event) => setConditionEnabled(event.currentTarget.checked)}
						/>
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
			{#if testRunError}
				<p class="error-summary" role="alert">{testRunError}</p>
			{/if}
			{#if testRunState}
				<p class="success-message" role="status" aria-live="polite">{testRunState}</p>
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
				{#if isEditing && currentStep === steps.length - 1}
					<button
						class="secondary-button"
						type="button"
						disabled={testRunBusy || submitting}
						onclick={testWorkflowRun}
					>
						{testRunBusy ? m.builder_test_run_queuing() : m.builder_test_run()}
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
	{/if}
</section>

<style>
	.builder {
		width: min(100% - 2rem, 52rem);
		margin: clamp(2rem, 7vw, 5rem) auto;
	}

	.builder.canvas-active {
		width: min(100% - 2rem, 96rem);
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

	.mode-switch {
		display: flex;
		gap: 0.5rem;
		margin-bottom: 1rem;
	}

	.mode-switch button {
		min-height: 2.75rem;
		padding: 0.65rem 1rem;
		border: 1px solid #53675e;
		border-radius: 0.5rem;
		background: #18211d;
		color: #d8e4de;
		font: inherit;
		font-weight: 700;
		cursor: pointer;
	}

	.mode-switch button.active {
		border-color: #ff8a3d;
		background: #ff8a3d;
		color: #0d1210;
	}

	.canvas-editor {
		display: grid;
		grid-template-columns: 11rem minmax(18rem, 1fr) 15rem;
		min-height: 44rem;
		border: 1px solid #29372f;
		border-radius: 0.75rem;
		background: #0d1210;
		overflow: hidden;
	}

	.node-palette {
		display: flex;
		flex-direction: column;
		gap: 0.65rem;
		max-height: 44rem;
		padding: 1rem;
		border-right: 1px solid #29372f;
		overflow-y: auto;
		background: #101914;
	}

	.palette-heading {
		display: grid;
		gap: 0.65rem;
	}

	.palette-heading h2 {
		margin: 0;
		color: #f3f7f5;
		font-family: var(--font-display);
		font-size: 1rem;
	}

	.node-palette h3 {
		margin: 0.6rem 0 0;
		color: #aab9b1;
		font-size: 0.75rem;
		letter-spacing: 0.1em;
		text-transform: uppercase;
	}

	.palette-heading input {
		width: 100%;
		min-height: 2.5rem;
		padding: 0.55rem 0.65rem;
		border: 1px solid #53675e;
		border-radius: 0.45rem;
		background: #0d1210;
		color: #f3f7f5;
		font: inherit;
	}

	.node-palette button {
		display: flex;
		align-items: center;
		gap: 0.65rem;
		width: 100%;
		min-height: 3.75rem;
		padding: 0.55rem;
		border: 1px solid #53675e;
		border-radius: 0.5rem;
		background: #18211d;
		color: #d8e4de;
		text-align: left;
		cursor: grab;
	}

	.node-palette button > span:last-child {
		display: grid;
		gap: 0.15rem;
	}

	.node-palette button small {
		color: #aab9b1;
		font-size: 0.78rem;
	}

	.palette-node-icon {
		display: grid;
		flex: 0 0 2rem;
		width: 2rem;
		height: 2rem;
		place-items: center;
		border: 1px solid #ff8a3d;
		border-radius: 50%;
		color: #ffb17e;
	}

	.palette-node-icon.event-icon {
		border-color: #ff8a3d;
		color: #ff8a3d;
	}

	.palette-node-icon.condition-icon {
		border-color: #d7b96a;
		color: #d7b96a;
	}

	.canvas-viewport {
		position: relative;
		min-width: 0;
		height: 44rem;
		overflow: hidden;
		background-color: #0d1210;
		background-image:
			linear-gradient(#1a2520 1px, transparent 1px),
			linear-gradient(90deg, #1a2520 1px, transparent 1px);
		background-size: 24px 24px;
		cursor: grab;
		touch-action: none;
	}

	.canvas-help {
		position: absolute;
		z-index: 3;
		top: 0.65rem;
		left: 0.75rem;
		max-width: min(38rem, calc(100% - 1.5rem));
		margin: 0;
		padding: 0.55rem 0.7rem;
		border: 1px solid #35443c;
		border-radius: 0.45rem;
		background: rgba(16, 25, 20, 0.94);
		color: #aab9b1;
		font-size: 0.76rem;
		line-height: 1.4;
		pointer-events: none;
	}

	.canvas-viewport:active {
		cursor: grabbing;
	}

	.canvas-viewport:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: -3px;
	}

	.canvas-stage {
		position: absolute;
		inset: 0 auto auto 0;
		width: 6000px;
		height: 1600px;
		transform-origin: 0 0;
		pointer-events: none;
	}

	.canvas-links {
		position: absolute;
		inset: 0;
		overflow: visible;
		pointer-events: none;
	}

	.canvas-links path {
		fill: none;
		stroke: #66786f;
		stroke-width: 3;
		stroke-linecap: round;
	}

	.canvas-links marker path {
		fill: #aab9b1;
		stroke: none;
	}

	.canvas-links .true-link {
		stroke: #78bd91;
	}

	.canvas-links .false-link {
		stroke: #c77d70;
	}

	.canvas-links .pending-link {
		stroke: #ffb17e;
		stroke-dasharray: 8 6;
	}

	.canvas-links text {
		font-size: 12px;
		font-weight: 700;
	}

	.canvas-links .true-label {
		fill: #9de0b5;
	}

	.canvas-links .false-label {
		fill: #ffb1a7;
	}

	.canvas-node {
		position: absolute;
		display: grid;
		width: 220px;
		min-height: 112px;
		align-content: start;
		gap: 0.25rem;
		padding: 0.8rem 1.8rem 0.8rem 0.8rem;
		border: 1px solid #53675e;
		border-radius: 0.65rem;
		background: #18211d;
		box-shadow: 0 8px 24px rgba(0, 0, 0, 0.24);
		cursor: move;
		pointer-events: auto;
		user-select: none;
	}

	.canvas-node.selected {
		border: 2px solid #ff8a3d;
		box-shadow: 0 0 0 3px rgba(255, 138, 61, 0.16);
	}

	.canvas-trigger {
		border-left: 4px solid #ff8a3d;
	}

	.canvas-condition-node {
		border-left: 4px solid #d7b96a;
	}

	.canvas-reaction {
		border-left: 4px solid #78bd91;
	}

	.canvas-reaction.false-node {
		border-left-color: #c77d70;
	}

	.canvas-node strong {
		color: #f3f7f5;
		font-size: 0.95rem;
	}

	.canvas-node small,
	.canvas-node-kind {
		color: #aab9b1;
		font-size: 0.75rem;
	}

	.canvas-node-kind {
		text-transform: uppercase;
		letter-spacing: 0.08em;
	}

	.node-inspect {
		position: absolute;
		top: 0.55rem;
		right: 0.55rem;
		width: 2rem;
		height: 2rem;
		padding: 0;
		border: 0;
		border-radius: 50%;
		background: transparent;
		color: #d8e4de;
		cursor: pointer;
	}

	.node-port {
		position: absolute;
		z-index: 2;
		width: 12px;
		height: 12px;
		padding: 0;
		border: 2px solid #d8e4de;
		border-radius: 50%;
		background: #101914;
		cursor: crosshair;
	}

	.node-port:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}

	.node-port-in {
		left: -7px;
		top: 50px;
	}

	.node-port-out,
	.node-port-false {
		right: -7px;
		top: 50px;
	}

	.node-port-false {
		top: 78px;
		border-color: #c77d70;
	}

	.true-port {
		border-color: #78bd91;
	}

	.canvas-toolbar {
		position: absolute;
		left: 0.75rem;
		bottom: 0.75rem;
		display: flex;
		align-items: center;
		gap: 1rem;
		padding: 0.35rem;
		border: 1px solid #53675e;
		border-radius: 0.55rem;
		background: #101914;
		color: #d8e4de;
		pointer-events: auto;
	}

	.canvas-toolbar button {
		min-width: 2.25rem;
		min-height: 2.25rem;
		border: 1px solid #53675e;
		border-radius: 0.4rem;
		background: #18211d;
		color: #d8e4de;
		font: inherit;
		font-weight: 700;
		cursor: pointer;
	}

	.canvas-toolbar span {
		min-width: 3.25rem;
		text-align: center;
		font-size: 0.82rem;
	}

	.canvas-minimap {
		position: absolute;
		right: 0.75rem;
		bottom: 0.75rem;
		width: 110px;
		height: 70px;
		border: 1px solid #53675e;
		border-radius: 0.45rem;
		background:
			linear-gradient(#1a2520 1px, transparent 1px),
			linear-gradient(90deg, #1a2520 1px, transparent 1px),
			#101914;
		background-size: 12px 12px;
		overflow: hidden;
		pointer-events: none;
	}

	.minimap-view {
		position: absolute;
		border: 1px solid rgba(243, 247, 245, 0.65);
		background: rgba(243, 247, 245, 0.08);
	}

	.minimap-node {
		position: absolute;
		width: 10px;
		height: 6px;
		border-radius: 2px;
		background: #78bd91;
	}

	.minimap-node.trigger {
		background: #ff8a3d;
	}

	.minimap-node.condition {
		background: #d7b96a;
	}

	.minimap-node.false-node {
		background: #c77d70;
	}

	.canvas-inspector {
		max-height: 44rem;
		padding: 1rem;
		border-left: 1px solid #29372f;
		overflow-y: auto;
		background: #101914;
	}

	.canvas-inspector h2 {
		margin: 0 0 1rem;
		color: #f3f7f5;
		font-family: var(--font-display);
		font-size: 1.1rem;
	}

	.canvas-inspector > label,
	.canvas-condition-fields label {
		display: block;
		margin: 0.75rem 0 0.35rem;
		color: #d8e4de;
		font-weight: 700;
	}

	.canvas-inspector select,
	.canvas-inspector input {
		width: 100%;
		min-height: 2.75rem;
		padding: 0.65rem 0.75rem;
		border: 1px solid #53675e;
		border-radius: 0.5rem;
		background: #0d1210;
		color: #f3f7f5;
		font: inherit;
	}

	.canvas-condition-fields {
		display: grid;
		gap: 0.35rem;
	}

	@media (max-width: 48rem) {
		.canvas-editor {
			grid-template-columns: minmax(0, 1fr);
		}

		.node-palette {
			max-height: 15rem;
			padding-right: 0;
			padding-bottom: 1rem;
			border-right: 0;
			border-bottom: 1px solid #29372f;
		}

		.canvas-viewport {
			height: 34rem;
		}

		.canvas-inspector {
			max-height: none;
			border-top: 1px solid #29372f;
			border-left: 0;
		}

		.canvas-condition-fields {
			grid-template-columns: 1fr;
		}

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
