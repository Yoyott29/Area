<script>
	import { onMount } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';

	const storageKey = 'area-color-vision-simulation';
	const modes = new Set(['none', 'protanopia', 'deuteranopia', 'tritanopia']);

	let mode = $state('none');
	let storageError = $state(false);

	onMount(() => {
		let savedMode;
		try {
			savedMode = localStorage.getItem(storageKey);
		} catch (error) {
			console.error('Unable to read the color vision simulation preference', error);
			storageError = true;
			return;
		}

		if (modes.has(savedMode)) {
			mode = savedMode;
			applyMode(savedMode);
		}
	});

	function changeMode(event) {
		const nextMode = event.currentTarget.value;
		if (!modes.has(nextMode)) {
			throw new Error(`Unsupported color vision simulation mode: ${nextMode}`);
		}

		mode = nextMode;
		applyMode(nextMode);

		try {
			localStorage.setItem(storageKey, nextMode);
			storageError = false;
		} catch (error) {
			console.error('Unable to save the color vision simulation preference', error);
			storageError = true;
		}
	}

	function applyMode(nextMode) {
		if (nextMode === 'none') {
			delete document.documentElement.dataset.colorVision;
		} else {
			document.documentElement.dataset.colorVision = nextMode;
		}
	}
</script>

<div class="color-vision-simulator">
	<label for="color-vision-mode">{m.color_vision_filter_label()}</label>
	<select
		id="color-vision-mode"
		aria-describedby="color-vision-help"
		value={mode}
		onchange={changeMode}
	>
		<option value="none">{m.color_vision_none()}</option>
		<option value="protanopia">{m.color_vision_protanopia()}</option>
		<option value="deuteranopia">{m.color_vision_deuteranopia()}</option>
		<option value="tritanopia">{m.color_vision_tritanopia()}</option>
	</select>
	<p id="color-vision-help">{m.color_vision_filter_help()}</p>
	{#if storageError}
		<p class="storage-error" role="status">{m.color_vision_storage_error()}</p>
	{/if}
</div>

<style>
	.color-vision-simulator {
		display: grid;
		gap: 0.25rem;
		min-width: 12rem;
	}

	label {
		color: #d8e4de;
		font-size: 0.8rem;
		font-weight: 600;
	}

	select {
		min-height: 2.75rem;
		padding: 0.5rem 2rem 0.5rem 0.75rem;
		border: 1px solid #53675e;
		border-radius: 0.5rem;
		background: #18211d;
		color: #d8e4de;
		font: inherit;
	}

	select:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}

	p {
		margin: 0;
		color: #b6c8bf;
		font-size: 0.7rem;
		line-height: 1.35;
	}

	.storage-error {
		color: #ffb17e;
	}
</style>
