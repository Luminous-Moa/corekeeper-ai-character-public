# CLI 판 올림 점검표

1. package.json에서 @anthropic-ai/claude-code와 @openai/codex 중 바꿀 판을 고정하고 package-lock.json과 설치 결과를 대조한다.
2. ../ai-bridge/llm/claude-cli.mjs의 BIN_REL(node_modules/@anthropic-ai/claude-code/bin/claude.exe), SHELL_MAX, 실행 인자와 auth status JSON의 loggedIn을 확인한다.
3. ../ai-bridge/llm/codex-cli.mjs의 PLATFORM_PKG와 EXE_IN_PKG(node_modules/@openai/codex-win32-x64/vendor/x86_64-pc-windows-msvc/bin/codex.exe), exec 인자와 login status 출력을 확인한다.
4. 두 어댑터의 LOGIN_RE·LIMIT_RE가 새 오류 문구를 분류하는지 확인한다. setup/secrets-cmd.mjs의 TOKEN_RE·TOKEN_FALLBACK_RE와 숨김 입력 경고는 가짜 토큰으로 시험한다.
5. tested-versions.json의 버전과 실제 --version 출력을 맞추고 setup.cmd status로 두 CLI의 설치와 로그인을 확인한다.
6. setup.cmd verify로 안내를 읽고 실제 호출 2회에 동의하면 setup.cmd verify --yes를 실행한다. 두 CLI 모두 응답 검증에 통과하는지 확인한다.
