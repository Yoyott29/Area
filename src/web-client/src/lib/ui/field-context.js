import { createContext } from 'svelte';

// Field shares its ids with the control inside it (Input, Select, Textarea, CodeEditor…),
// so labels, hints and errors are wired without passing ids by hand.
// Value: { id, describedBy, invalid, required } (getters, reactive).
export const [getFieldContext, setFieldContext, hasFieldContext] = createContext();

export function useField() {
	return hasFieldContext() ? getFieldContext() : null;
}
