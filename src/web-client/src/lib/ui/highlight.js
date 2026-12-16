// Minimal syntax tint for CodeEditor / JsonView. Returns escaped HTML with <span class="tk-*">.

const escape = (text) => text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

const KEYWORDS =
	'const|let|var|function|return|if|else|for|while|do|of|in|new|typeof|instanceof|true|false|null|undefined|this|async|await|try|catch|finally|throw|class|extends|switch|case|break|continue|default|delete|void';

const PATTERNS = {
	js: new RegExp(
		[
			'(\\/\\/[^\\n]*|\\/\\*[\\s\\S]*?\\*\\/)', // 1 comment
			'(\\{\\{[^}\\n]*\\}\\})', // 2 reference
			'("(?:\\\\.|[^"\\\\\\n])*"|\'(?:\\\\.|[^\'\\\\\\n])*\'|`(?:\\\\.|[^`\\\\])*`)', // 3 string
			'\\b(\\d+(?:\\.\\d+)?)\\b', // 4 number
			`\\b(${KEYWORDS})\\b`, // 5 keyword
			'(\\$input|\\bconsole)\\b' // 6 builtin
		].join('|'),
		'g'
	),
	json: new RegExp(
		[
			'(\\{\\{[^}\\n]*\\}\\})', // 1 reference
			'("(?:\\\\.|[^"\\\\])*")(\\s*:)?', // 2 string, 3 colon (→ key)
			'(-?\\b\\d+(?:\\.\\d+)?(?:[eE][+-]?\\d+)?\\b)', // 4 number
			'\\b(true|false|null)\\b' // 5 literal
		].join('|'),
		'g'
	),
	text: /(\{\{[^}\n]*\}\})/g
};

function wrap(kind, text) {
	return `<span class="tk-${kind}">${escape(text)}</span>`;
}

/** @param {string} code @param {'js'|'json'|'text'} language */
export function highlight(code, language = 'js') {
	const pattern = PATTERNS[language] ?? PATTERNS.text;
	pattern.lastIndex = 0;
	let html = '';
	let last = 0;
	for (const match of code.matchAll(pattern)) {
		html += escape(code.slice(last, match.index));
		last = match.index + match[0].length;
		if (language === 'js') {
			if (match[1]) html += wrap('comment', match[1]);
			else if (match[2]) html += wrap('ref', match[2]);
			else if (match[3]) html += wrap('string', match[3]);
			else if (match[4]) html += wrap('number', match[4]);
			else if (match[5]) html += wrap('keyword', match[5]);
			else if (match[6]) html += wrap('builtin', match[6]);
		} else if (language === 'json') {
			if (match[1]) html += wrap('ref', match[1]);
			else if (match[2]) html += wrap(match[3] ? 'key' : 'string', match[2]) + escape(match[3] ?? '');
			else if (match[4]) html += wrap('number', match[4]);
			else if (match[5]) html += wrap('keyword', match[5]);
		} else {
			html += wrap('ref', match[1]);
		}
	}
	return html + escape(code.slice(last));
}
