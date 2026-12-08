# Core Keeper AI 캐릭터 — 설치 (에이전트용)

이 문서는 AI 에이전트가 읽고 차례대로 따라 한다. 단계는 나중에 바뀔 수 있다.

## 규칙
- 단계마다 **[에이전트]**(에이전트가 실행) 또는 **[사용자에게 넘김]**(사용자가 관리자 권한이 아닌 일반 PowerShell 창에서 실행)이다.
- [사용자에게 넘김] 단계의 명령은 에이전트가 실행하지 않는다. 전할 말(명령 포함)을 사용자에게 그대로 전하고, 사용자가 '끝'이라고 하면 그 단계의 확인을 실행한다.
- 확인이 기대와 다르면 다음 단계로 가지 않고 결과 줄을 사용자에게 보인다.
- 에이전트는 `%LOCALAPPDATA%\CoreKeeperAIBridge\secrets.dat`, `%LOCALAPPDATA%\CoreKeeperAIBridge\codex-home\auth.json`, `%LOCALAPPDATA%\CoreKeeperAIBridge\claude-config\`를 열거나 읽지 않는다. 토큰·키 값을 묻거나 받지 않는다.
- **Windows x64만 지원한다**(ARM Windows, macOS, Linux 안 됨).
- 아래 [에이전트] 단계의 `SETUP`은 설치 스크립트다.
  - PowerShell: `& "$env:LOCALAPPDATA\CoreKeeperAIBridge\app\Tools\ai-bridge-setup\setup.cmd"`
  - cmd(또는 셸이 cmd를 부를 때): `"%LOCALAPPDATA%\CoreKeeperAIBridge\app\Tools\ai-bridge-setup\setup.cmd"`

## 1. 전제 [에이전트]
- 할 일: `node -v`, `node -p process.arch`
- 확인: `v24.` 이상, `x64`
- 안 되면: Node가 없거나 24 미만이면 사용자에게 Node 24 설치를 부탁한다(예: `winget install OpenJS.NodeJS.LTS`). `x64`가 아니면 여기서 멈춘다.

## 2. 모드 넣기 [에이전트]
- 할 일: 릴리스의 모드 zip을 `…\Core Keeper\CoreKeeper_Data\StreamingAssets\Mods\AIPlayerSpike`에 푼다(있으면 지우고 새로).
- 확인: 그 폴더에 `ModManifest.json`이 있고 `"skipSafetyChecks": true`.

## 3. 게임의 Skip Safety Checks [사용자에게 넘김]
- 전할 말: "게임을 켜서 모드 화면에서 AI 캐릭터 모드가 켜졌는지, 외부 통신 허용을 받아들였는지 봐 주세요." (화면 문구: 실기 때 확인)
- 확인: 사용자가 '끝'.

## 4. 브리지 받기 [에이전트]
- 할 일: 릴리스의 브리지 zip을 `%LOCALAPPDATA%\CoreKeeperAIBridge\app\`에 푼다. 안에 `Tools\ai-bridge`, `Tools\ai-bridge-setup`, `Tools\knowledge`가 있다.
- 확인: `SETUP help` → 명령 목록이 나옴.
- 참고: 게임 지식 그래프 자료(`Tools\knowledge\data`)는 이 배포에 없다. 없으면 브리지는 물건 이름만으로 돈다.

## 5. 설치 [에이전트]
- 할 일: `SETUP init` (브리지가 켜져 있으면 먼저 사용자에게 브리지 창을 끄게 한다)
- 확인: 마지막 줄 `init 끝.`
- 안 되면: 출력 꼬리를 사용자에게 보인다. npm 설정은 바꾸지 않는다.

## 6. 캐릭터별 AI 정하기 [에이전트]
- 할 일: 사용자에게 어느 구독(Claude·ChatGPT)을 쓸지, API 방식을 쓸지 묻는다(키가 있는지만 묻고 값은 묻지 않는다; 키는 9단계에서 사용자가 직접 넣는다). 바꿀 칸만 `SETUP set <claude|gpt|gemini|grok|role:front|role:roleCheck> <claude-cli|codex-cli|anthropic-api|openai-api> [모델] [강도]`. 모델을 안 주면 그 방식의 기본 모델이 들어간다.
  - 예: Claude 구독만 있으면 `SETUP set gpt claude-cli`, `SETUP set gemini claude-cli`, `SETUP set grok claude-cli`.
- 확인: `SETUP status`의 '표:' 아래 줄. `경고:` 줄이 있으면 모델을 사용자와 다시 정한다.

## 7. claude 로그인 [사용자에게 넘김] (표에 claude-cli가 있을 때)
- 전할 말: "새 일반 PowerShell 창에서 아래를 실행해 주세요. 브라우저에서 승인하면 창에 토큰이 한 번 나옵니다. 토큰 전체를 먼저 복사한 뒤 Enter를 누르고, 다음 입력 칸(화면에 안 보임)에 붙여 넣고 Enter를 누르면 창이 지워집니다. 끝나면 창을 닫고 '끝'이라고 말해 주세요.
  `& "$env:LOCALAPPDATA\CoreKeeperAIBridge\app\Tools\ai-bridge-setup\setup.cmd" login claude`"
- 확인: `SETUP status` → `claude-cli: … 토큰 있음(…), 로그인 확인됨`
- 안 되면: `토큰 없음` → 7을 다시 부탁. `실행 파일` 문구 → 5로.

## 8. codex 로그인 [사용자에게 넘김] (표에 codex-cli가 있을 때)
- 전할 말: "새 PowerShell 창에서 아래를 실행하고 브라우저에서 승인해 주세요.
  `& "$env:LOCALAPPDATA\CoreKeeperAIBridge\app\Tools\ai-bridge-setup\setup.cmd" login codex`"
  (브라우저를 못 쓰면 끝에 ` --device-auth`)
- 확인: `SETUP status` → `codex-cli: … ChatGPT 로그인`

## 9. API 키 [사용자에게 넘김] (선택, 표에 API 방식이 있을 때)
- 전할 말: "새 PowerShell 창에서 아래를 실행하고 키를 붙여 넣어 주세요.
  `& "$env:LOCALAPPDATA\CoreKeeperAIBridge\app\Tools\ai-bridge-setup\setup.cmd" key anthropic`" (OpenAI 키면 끝을 `key openai`로)
- 확인: `SETUP status` → `키 있음`

## 10. Celeris 키 [사용자에게 넘김] (선택)
- 전할 말: "새 PowerShell 창에서 `& "$env:LOCALAPPDATA\CoreKeeperAIBridge\app\Tools\ai-bridge-setup\setup.cmd" key celeris`를 실행해 주세요." 없으면 기억 앞단이 늘 '필요'로 돈다.

## 11. 순정 확인 [에이전트] (선택, 사용자 동의 뒤)
- 할 일: `SETUP verify --yes` (표가 쓰는 CLI 방식을 한 번씩 실제로 부른다)
- 확인: `순정 확인 통과`

## 12. 브리지 켜기 [사용자에게 넘김]
- 전할 말: "새 PowerShell 창에서 `& "$env:LOCALAPPDATA\CoreKeeperAIBridge\app\Tools\ai-bridge-setup\start-bridge.cmd"`를 실행하고 그 창을 켜 두세요."
- 확인: `curl.exe -s http://127.0.0.1:8331/v1/health` → `"ok":true`

## 13. 끝
- 게임에서 AI를 들인다.
