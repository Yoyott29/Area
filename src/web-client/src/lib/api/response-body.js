export async function readResponseBody(response) {
	const text = await response.text();
	if (!text) return null;

	try {
		return JSON.parse(text);
	} catch (error) {
		if (response.ok) throw error;
		return text;
	}
}
