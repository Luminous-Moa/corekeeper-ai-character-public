// seat-policy.mjs — shared seat model/provider policy constants (kept separate from llm/ adapters).
export const VIA_OK = ['claude', 'gpt'];
export const ALLOWED_WAYS = ['claude-cli', 'codex-cli', 'anthropic-api', 'openai-api'];
export const BANNED = /gemini|grok/i;
