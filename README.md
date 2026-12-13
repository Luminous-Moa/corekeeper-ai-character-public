# Core Keeper AI Character

## 1. 프로젝트 목표 및 설계 철학

Core Keeper 게임 세계 안에서 **AI 에이전트가 실제 플레이어 캐릭터(몸)를 갖고, 사용자와 자연어로 소통하며 협력·자율 생활하는 환경**을 구현합니다.

- **직접 사용자 = AI 에이전트**: 모드는 사람용 자동화 UI가 아니라 **AI 에이전트에게 게임 세계를 보고·알고·움직일 수 있는 인터페이스**를 제공하도록 설계되었으며, 사람은 그 동료와 함께 플레이하는 경험을 누립니다.
- **판단·계획과 실행의 분리**: 매 프레임 LLM으로 조작하는 대신, 상위 목표·다단계 계획·대화는 로컬 브리지와 LLM이 담당하고, 실시간 이동·전투·채집·제작·농사·정비 등 모든 말단 실행은 결정론적 C# 스크립트 엔진이 전담합니다.
- **관측 기반 공정성**: 게임 내부 데이터를 임의로 훔쳐보지 않고, 사람 화면과 같은 시야로 직접 관측·보유·공유받은 정보만 기반으로 길찾기와 계획을 수행합니다.
- **영속적 장기 기억과 협업**: 월드별 영속 기억 저장소(SQLite + 상태 파일)를 유지하며, 여러 AI 캐릭터가 공용 기지(상자·작업대·용광로·밭)의 자원과 시설을 조율해 함께 사용합니다.

---

## 2. 전체 아키텍처

```text
┌─────────────────────────────────────────────┐
│  Core Keeper Mod (C# / Official ModSDK)     │  Assets/AIPlayerSpike/
│  · Netcode Thin Client 실제 플레이어 스폰    │  CreateThinClientWorld · ClientInput
│  · Core/ (Unity-free 순수 규칙 코어)         │  이동·탐험·전투·생활·사실 스냅숏
│  · 100% 결정론적 실시간 실행 엔진            │  AIViewRect · 관측 타일 전용 A*
└─────────────────────┬───────────────────────┘
                      │ HTTP JSON (127.0.0.1:8331, /v1/plan · /v1/health)
┌─────────────────────▼───────────────────────┐
│  Local Bridge (Node.js 24 ESM)              │  Tools/ai-bridge/
│  · 프롬프트 선별·조립 및 캐시 최적화         │  select*.mjs · assemble.mjs
│  · 월드별 SQLite 기억 DB · recall · 앞단     │  memstore-db.mjs · recall-loop.mjs · front.mjs
│  · 영속 상태(방향·역할·약속) & 품질 가드     │  lasting.mjs · role-check.mjs · fail-recheck.mjs
│  · 멀티 백엔드 LLM 호출 계층                 │  llm/ (구독 CLI · 공식 SDK API)
└─────────────────────┬───────────────────────┘
                      │ 사용자 로컬 자격증명 (직접 연결, 중계 서버 없음)
┌─────────────────────▼───────────────────────┐
│  LLM Backends                               │
│  · claude-cli / codex-cli (구독 CLI)        │
│  · anthropic-api / openai-api (공식 SDK)    │
│  · (선택) 초저지연 보조 게이트 / 예·아니오   │
└─────────────────────────────────────────────┘
```

---

## 3. 핵심 구성 요소

### 3.1 AI 몸 구현 및 멀티플레이어 접속 (`Assets/AIPlayerSpike/`)
- **Unity Netcode Thin Client 접속**: NPC를 모방하지 않고 `CreateThinClientWorld`로 로컬 서버(`127.0.0.1`)에 실제 플레이어 엔티티로 접속합니다.
- **실제 클라이언트 입력 파이프라인**: 매 틱 `ClientInput`(이동 방향·바라보는 방향·조준·주 사용·손 슬롯·`cameraPosition`)을 전송합니다. `cameraPosition`을 AI 자기 위치로 갱신해 호스트와 멀리 떨어져 있어도 AI 주변 청크와 엔티티가 정상 시뮬레이션됩니다.
- **월드별 전용 캐릭터 영속 저장**: 호스트 세이브와 분리된 전용 캐릭터 파일(`AIPlayers/<world>/<member>.json`)로 가방·장비·스킬·체력·영혼을 60초 주기 및 퇴장 시 저장·복원합니다.
- **월드별 참여 제어**: 기본값은 꺼짐이며, 호스트 채팅 명령(`/ai on|off`)으로 월드별 참여 멤버를 제어합니다(`AIPlayers/<world>/settings.json`).

### 3.2 공정 관측 및 실시간 실행 엔진 (C#)
- **Unity-free 규칙 코어 분리 (`Core/`)**: 이동·탐험·전투·채집·제작·농사·보고 사실 모델의 핵심 규칙을 Unity 런타임과 분리해 결정론적으로 동작하고 오프라인 단위 테스트가 가능하도록 구성했습니다.
- **공정 시야 및 관측 기반 길찾기**
  - 호스트 카메라와 동일한 사각형 시야(`AIViewRect`)로만 주변 타일·적·물체를 관측합니다.
  - 게임 전역 길찾기(미관측 지형 누출 가능)를 쓰지 않고, 캐릭터가 직접 관측한 타일만 사용하는 모드 전용 A*(`AIWalkStep` · `TunnelSkill`)로 이동합니다.
- **전 영역 결정론적 스크립트 실행 (행동 말단 판단기 0%)**
  - **이동·탐험**: 벽 굴착, 물·구덩이·용암 블록 메우기 횡단(`cross-fill`), 막다른 길 돌파, 문 통과 및 닫기.
  - **전투**: 1:1 및 다수전(근접·원거리), 보스 판별, 장판·피해 바닥 회피, 체력 기준 회복 음식·물약 관리, 길뚫고 호스트·동료 돕기.
  - **생활·제작·정비**: 채집(이어 캐기 포함), 제작, 용광로 제련, 요리, 공용 밭 농사(바닥 고르기·씨앗 인출 포함), 장비 수리·업그레이드·분해, 따라가기, 무목표 대기, 수면·소모품 사용(`sleep`/`use`).
- **다중 AI 공용 기지 협업**
  - 기지 범위 판정(`base-area`), 본 기지·전초기지(`bases.json`), 상자 용도 분류 및 공용 재고 스냅숏, 시설 계획 겹침 차단(`station-intent`), 기지 벽 임시 굴착 후 복구 부채(`dig-fill-debt.json`), 레일 보호(`rail-guard`)를 지원합니다.
- **이벤트·정기 트리거 기반 비동기 보고**
  - 채팅(`host_said`), 목표·계획 완료/막힘, 장비 마모·파손(`gear_worn`/`gear_broken`), 제련 완료·겹침(`smelt_ready`/`smelt_overlap`), 희귀 자원 발견(`rare_find`), 전투 종료·저체력 및 약 2분 주기 점검 시에만 상위 판단을 요청합니다.
  - 상위 LLM 응답을 기다리는 동안에도 현재 실행을 멈추지 않으며, 응답 도착 시점의 최신 상태를 재검증해 적용합니다.
  - 보고와 함께 불변 구조화 사실 스냅숏(`goal_facts`, `events_facts`, `gear_facts`, `vitals_facts`, `obs_facts`, `world_facts`, `stock`)을 전달합니다.

### 3.3 로컬 브리지 & 판단 품질 파이프라인 (`Tools/ai-bridge/`, Node.js 24)
- **프롬프트 선별·조립 및 캐시 최적화 (`select.mjs` · `select-brief.mjs` · `select-retrieve.mjs` · `assemble.mjs`)**
  - 불변 시스템 프롬프트 영역을 앞쪽에 고정해 프롬프트 캐시(Prompt Caching) 적중률을 높이고, 현재 보고와 무관한 가변 규칙 섹션은 생략합니다.
  - 가방·기지 상자·시설 기준 제작 가능 수량과 부족 재료 같은 결정론적 수치는 브리지에서 계산해 사실로 주입하며, 한국어 품목명↔내부 게임 ID 변환을 단일 계층에서 처리합니다.
- **오판·헛약속·재실패를 줄이는 판단 가드**
  - **역할·약속 검수 (`role-check.mjs`)**: AI가 새 역할이나 약속(`standing`)을 기록할 때 별도 검수 호출로 실현 가능성을 확인하고 필요 시 재질의합니다.
  - **지난 실패 자동 재확인 (`fail-recheck.mjs`)**: 과거 실패 기록과 같은 계획을 선택하면 기록된 실패 사실을 붙여 같은 판단 안에서 한 번 더 확인합니다.
  - **막힌 계획 붙잡기 & 상위 결정권 보존**: 코드가 상위 지시를 임의 거절하거나 다음 단계로 넘기지 않고, 막힌 지점에 계획을 붙잡아 관측 사실·사유를 올려 상위 LLM이 재판단하도록 합니다.
- **통합 LLM 호출 계층 (`Tools/ai-bridge/llm/`)**
  - 구독 CLI(`claude-cli`, `codex-cli`)와 공식 SDK API(`@anthropic-ai/sdk`, `openai`)를 단일 인터페이스로 추상화해 멤버·역할별 백엔드·모델·추론 강도를 개별 지정합니다.
  - `preflight.mjs`로 실행 파일·로그인·상태를 사전 점검하고, 일시 타임아웃 시 쿨다운 기반 자동 재확인으로 영구 장애를 방지합니다.
  - 게임 연결이 끊기거나 보고가 폐기되면 `AbortSignal`을 브리지 하위 호출까지 전파합니다.
- **선택적 초저지연 보조 판정 층**
  - 행동 말단 선택에는 외부 판단 모델을 쓰지 않습니다.
  - 기억 앞단 게이트(`front.mjs`)와 모드 공용 예/아니오 판정(`AIYesNo`, 무덤 도움 응답 판정 등)에만 선택적으로 연동하며, 키 미설정·타임아웃 시 규칙 기반으로 무중단 폴백합니다.

### 3.4 장기 기억 시스템
- **월드별 SQLite 저장소 (`AIPlayers/<world>/memory.sqlite`, `memstore-db.mjs`)**
  - Node.js 24 내장 `node:sqlite`를 사용해 탐험 타일(`spatial_cells`), 상자·시설·광석 투영(`v_chest_current`, `v_station_current`, `tile_marks`), 발화(`utterances`), 경험·전투·실패 이벤트와 엔티티·장소 관계를 단일 트랜잭션 경계(`committed_sequence`) 기준으로 조회합니다.
- **목차 기반 `recall` 루프 (`recall-loop.mjs`)**
  - 매 호출에 전체 기억을 넣지 않고 경량 기억 목차(인덱스)만 상시 제공합니다. 과거 기록이 필요하면 LLM이 시간·횟수 예산 안에서 기억 그래프 질의(`{"decision":"recall"}`)를 실행해 정확한 사실만 가져옵니다.
- **기억 앞단 사전 탐색 (`front.mjs`)**
  - 호스트 발화(`host_said`) 등 과거 맥락이 필요한 호출에서는 본 응답 전에 관련 기억 쿼리를 선행 실행해 결과 블록을 주입합니다.
- **세션 간 영속 상태 (`lasting.json`, `lasting.mjs`)**
  - 재접속 후에도 유지되는 월드 방향(`direction`), 멤버별 역할·약속(`standing`), 프로젝트(`project`)를 별도 관리해 매 판단 턴에 포함합니다.
- **공정한 지식 개방(`known`) 및 실패 경험 학습(`experience`)**
  - 직접 관측·보유한 대상과 레시피만 점진 개방하며, 화면 밖 상자·시설도 마지막 관측 시점 기준으로 기억합니다.
  - 목표별 막힘 원인을 기록하고 도구 업그레이드·신규 구역 발견 등 조건 변화를 감지해 재도전 가능 여부를 판정합니다.

---

## 4. 보안 모델 및 실행 환경

- **로컬 루프백 전용 통신**: 브리지 HTTP 서버는 `127.0.0.1:8331`에만 바인딩되며 `Host`(`127.0.0.1`/`localhost`/`[::1]`), `Origin` 차단(403), `Content-Type: application/json`(415) 검증을 수행합니다.
- **`Skip Safety Checks` 요구 사유**: Core Keeper ModSDK에서 외부 HTTP 통신을 허용해 로컬 브리지(`127.0.0.1:8331`)와 통신하기 위해 필요합니다. 개발자 서버나 제3자 중계 서버로 데이터를 전송하지 않습니다.
- **자격증명 격리**: CLI 로그인 정보 및 API 키는 `%LOCALAPPDATA%\CoreKeeperAIBridge\`에 로컬 저장되며, 로그나 프롬프트에 출력되지 않습니다.
- **지원 환경**: Windows x64, Node.js 24 이상, 한국어 지원.
- **게임 지식 데이터 정책**: 배포 아카이브에 게임 지식 데이터(`Tools/knowledge/data`)가 포함되지 않은 경우, 브리지는 물건 이름 기준 모드로 폴백 동작합니다.

---

## 5. 설치 및 운영 도구 (`Tools/ai-bridge-setup/`)

- `setup.cmd`: `init` · `set` · `login` · `key` · `status` · `verify` 명령으로 브리지 환경과 AI 백엔드를 설정·검증합니다.
- `start-bridge.cmd`: 로컬 브리지 서버를 기동합니다.
- `INSTALL.md`: AI 에이전트(Claude Code, Codex 등)가 순서대로 읽고 설치를 수행하되, 계정 로그인·API 키 입력과 게임 UI 조작만 사용자에게 넘기도록 설계된 설치 절차서를 제공합니다.
- 배포 링크: `Steam Workshop (공개 예정)` · `[GitHub Releases](https://github.com/Luminous-Moa/corekeeper-ai-character-public/releases)`

---

## 6. 검증 및 테스트 체계

- **오프라인 단위·실행 테스트**: Unity 없이 `Core/` 순수 규칙과 실행 흐름을 검증하는 테스트 스위트(`Tools/core-tests/`, `Tools/execution-tests/`, `Tools/life-*-tests/`, `Tools/ai-bridge/test/`, `Tools/ai-bridge-setup/test/`).
- **통합 게이트 및 Unity 헤드리스 컴파일 (`gates.sh --unity`)**: 정적 계약 검사, 브리지·코어 테스트, Unity 헤드리스 빌드 컴파일 오류 0건 검증을 자동화합니다.
- **프롬프트 회귀 비교 도구 (`Tools/prompt-compare/`)**: 장면 기록을 바탕으로 변경 전·후 프롬프트와 보고 구조 차이를 재현·검증합니다.
