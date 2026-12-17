# ai-bridge

모드와 위쪽 LLM(구독 CLI·API) 사이의 로컬 브리지다. Node 24 이상(Windows x64)에서 혼자 뜬다.

## 설치·실행

- 설치·로그인·모델 표 설정·순정 확인은 `../ai-bridge-setup/INSTALL.md`와 `../ai-bridge-setup/setup.cmd`를 쓴다.
  - `setup.cmd init`: 전용 폴더(`%LOCALAPPDATA%\CoreKeeperAIBridge\`), 고정 판 CLI·SDK 설치
  - `setup.cmd set <캐릭터|role:front|role:roleCheck> <방식> [모델] [강도]`: 연결 방식·모델·강도 표 수정
  - `setup.cmd login claude` / `setup.cmd login codex` / `setup.cmd key anthropic|openai|celeris`: 사용자 창에서 로그인·키 저장
  - `setup.cmd status`: 표와 연결 상태 확인(비밀값 표시 없음)
- 실행: `../ai-bridge-setup/start-bridge.cmd` (또는 `node bridge.mjs`).
- 사용자 설정 파일 위치: `%LOCALAPPDATA%\CoreKeeperAIBridge\config.json` (`AI_BRIDGE_HOME` / `AI_BRIDGE_CONFIG`로 바꿀 수 있다). 기본 캐릭터·역할 표는 `llm/defaults.json`에 있다.
- 포트는 기본 8331이다. `setup.cmd port 9000`처럼 설정하면 `config.json`의 `port`를 모드와 브리지가 다시 시작할 때 함께 읽는다. 조회는 `setup.cmd port`, 초기화는 `setup.cmd port reset`이다. 브리지의 `AI_BRIDGE_PORT`와 모드의 `AIPlayers\bridge-port.txt`는 각각 이 설정보다 우선한다.
- 게임 월드 채팅에서 `/ai kgdump`를 입력한 뒤 `setup.cmd kg-build`를 실행하면 `%LOCALAPPDATA%\CoreKeeperAIBridge\knowledge`에 게임 지식이 생긴다. `AI_BRIDGE_HOME`을 지정하면 그 아래의 `knowledge`를 쓴다.
- 기본 로그·표시 파일 위치: `%LOCALAPPDATA%\CoreKeeperAIBridge\logs` (`AI_BRIDGE_HOME` 기준; `AI_BRIDGE_LOGS` 환경변수가 있으면 그 경로를 최우선으로 쓴다).

## 기억 앞단의 검색어 생성

`role:front`는 기본적으로 `claude-cli`에서 `claude-sonnet-5-5`를 `low`로 호출한다. 검색어 생성 제한 시간은 기본 8초다. `memFrontNew`를 사용할 때 `config.json`의 `memFrontQuerySec` 또는 환경변수 `MEM_FRONT_QUERY_SEC`로 3~30초 사이에서 정할 수 있다. 환경변수가 설정 파일보다 우선하고, 같은 곳에 새 이름과 이전 이름이 함께 있으면 새 이름을 쓴다.

`<로그 폴더>/front.jsonl`에서 `query_gen_ms`는 검색어 생성 호출 시간, `query_ms`는 생성한 검색어로 기억과 게임 지식을 조회하고 결과를 정리한 시간이다. `query_gen_usage`는 생성 호출의 사용량이고 `reuse.queries`가 참이면 이전에 생성한 검색어 목록을 재사용했다. 이전 기록과 함께 분석할 때는 `test/front-log.mjs`의 `normalizeFrontLog()`로 각 행을 읽는다.

## 표시 파일 (`%LOCALAPPDATA%\CoreKeeperAIBridge\logs`, 또는 `AI_BRIDGE_LOGS`)

표시 파일은 모두 브리지 로그 폴더(기본 `%LOCALAPPDATA%\CoreKeeperAIBridge\logs`, `AI_BRIDGE_HOME` 변경 시 `<AI_BRIDGE_HOME>\logs`, `AI_BRIDGE_LOGS` 지정 시 그 폴더)에 두며, 브리지를 다시 켜지 않아도 다음 호출부터 적용된다.

| 표시 파일 | 하는 일 | 설정 키 |
|---|---|---|
| `prompt-select.off` | 프롬프트 선별 전체 끔 | `promptSelect` |
| `select-cut.off` / `select-facts.off` / `select-brief.off` | 선별의 세 부분을 하나씩 끔 | `selectCut` / `selectFacts` / `selectBrief` |
| `prompt-dump.on` | 호출마다 brief+첫 차례 전체를 `<로그 폴더>/prompts/`에 씀 | `promptDump` |
| `mem-front.off` | 기억 앞단 끔 | `memFront` (env `MEM_FRONT`) |
| `nonspeech-observe.on` / `.off` | 비발화 근거 관측 켬/끔(기본 꺼짐; `.on` 또는 설정 `on:true`일 때 켬, `.off`가 늘 우선) | `nonSpeechObserve.on` |
| `last-join-orders.off` | 접속 끝 지시 처리 끔(기본 켬; `.off`가 설정보다 우선, `.on`은 설정 `on:false`일 때 켬) | `lastJoinOrders.on` |
| `lasting.off` | 오래 가는 것(방향·역할·약속·프로젝트, `lasting.mjs`) 끔(기본 켬): 턴에 블록이 없고, 답의 `standing`·`direction`·`project`·`project_why`는 떼어 내기만 하고 `AIPlayers/<world>/lasting.json`은 읽지도 쓰지도 않음 | `lasting.on` |
| `role-check.off` | 역할 검수(`role-check.mjs`) 끔(기본 켬): 답이 `standing`에 새로 적은 것을 역할 검수 모델(`roles.roleCheck`)이 `role-check-list.md`에 비춰 판정하지 않고, 그 멤버에게 다시 묻지도 않음. 답은 적은 대로 저장됨 | `roleCheck.on` |
| `fail-recheck.off` | 지난 실패 다시 묻기(`fail-recheck.mjs`) 끔(기본 켬): 답(`set`)의 mode 있는 farm 단계와 같은 일의 지난 실패(모드의 `act` 기록)를 찾아 그 판단 안에서 한 번 다시 묻지 않음. 기억 질의의 act 줄은 모드 기록(`AIPlayers/actlog.off`)을 따름. 로그 `<로그 폴더>/fail-recheck.jsonl`, plan.jsonl `fail_recheck` | `failRecheck.on`, `failRecheck.members` |

## 비발화 근거 관측 (관측만)

코드: `nonspeech-observe.mjs`, 집계 `nsobs-agg.mjs`.

- **켜고 끄기**: 기본값은 꺼짐이다. 켜려면 로그 폴더에 `nonspeech-observe.on` 파일을 만들거나(내용은 비워도 된다, 다시 켜지 않아도 됨) `config.json`에 `"nonSpeechObserve": {"on": true}`를 둔다. 끄려면 `nonspeech-observe.off` 파일을 만든다(`.off`가 설정과 `.on`보다 늘 이긴다).
- **하는 일**: host_said가 아닌 호출마다 `<로그 폴더>/nonspeech-observe.jsonl`에 한 줄을 쓴다. 장면 (a) 수리대 위치, (b) 상자 재고·접근 실패, (c) 열린 지시·계획에 쓸 근거가 실제 첫 입력에 있었는지, 이 캐릭터의 파일 기억에만 있었는지, 다른 멤버 기억에만 있었는지, 어디에도 없었는지를 적는다.
- **바꾸지 않는 것**: LLM 입력(brief·차례), `plan.jsonl`·`recall.jsonl`의 줄, 기억 파일과 SQLite, prefetch. 켜도 끄도 LLM이 받는 바이트는 같다.
- **SQLite**: 모드가 기억 DB를 쓸 때(`AIPlayers/memsql.off`가 있으면 안 씀)만 `memdb.mjs`(node:sqlite)를 동적으로 불러와 같은 줄에 나란히 적는다.
- **`aReportFixed`**: 다른 멤버가 놓은 수리대를 보고에 싣는 모드 빌드가 설치되면 `config.json`에 `"nonSpeechObserve": {"on": true, "aReportFixed": true}`로 켠다. 그 전에는 (a)의 그런 경우가 `report_defect`로 따로 세어지고 반영 판단에서 빠진다.
- **예산**: `budgetMs`(기본 50). 넘으면 남은 장면의 주 항목은 `lookup_error: budget`이다. 사건 전체를 도는 계산은 기억 색인마다 덧붙은 사건만 이어 계산하며 예산 밖이다(줄의 `prep_ms`). 끔일 때는 시작 줄도 내지 않는다.
- **집계**:

  ```
  node nsobs-agg.mjs --obs "<로그 폴더>/nonspeech-observe.jsonl" --recall "<로그 폴더>/recall.jsonl" --playerlog <Player.log 사본>[=<sess>[:<접속 번호>]] [--playerlog …] [--verify verify.json] [--sample 5 --sample-out rows.jsonl]
  ```
