// Toast queue rendered by <Toaster /> (mounted once in the root layout).
// toast.success('Saved'), toast.error(message, { description, action: { label, onclick } }), toast.info(...)

let nextId = 1;

class Toasts {
	/** @type {Array<{ id: number, tone: 'success'|'error'|'info', title: string, description?: string, action?: { label: string, onclick: () => void }, duration: number }>} */
	items = $state([]);

	push(tone, title, { description, action, duration } = {}) {
		const id = nextId++;
		const toastDuration = duration ?? (tone === 'error' ? 8000 : 4500);
		this.items = [...this.items.slice(-4), { id, tone, title, description, action, duration: toastDuration }];
		return id;
	}

	dismiss(id) {
		this.items = this.items.filter((item) => item.id !== id);
	}

	clear() {
		this.items = [];
	}
}

export const toasts = new Toasts();

export const toast = {
	success: (title, options) => toasts.push('success', title, options),
	error: (title, options) => toasts.push('error', title, options),
	info: (title, options) => toasts.push('info', title, options),
	dismiss: (id) => toasts.dismiss(id)
};
