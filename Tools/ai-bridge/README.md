# ai-bridge

모드와 각 멤버 구독 CLI 사이의 로컬 브리지다. 설정·스위치의 자세한 뜻은 `bridge.mjs` 머리 주석에 있다. 이 파일은 손으로 켜고 끄는 표시 파일만 모은다. 표시 파일은 모두 `logs/` 폴더에 두며, 브리지를 다시 켜지 않아도 다음 호출부터 적용된다.

| 표시 파일 | 하는 일 | 설정 키 |
|---|---|---|
| `prompt-select.off` | 프롬프트 선별 전체 끔 | `promptSelect` |
| `select-cut.off` / `select-facts.off` / `select-brief.off` | 선별의 세 부분을 하나씩 끔 | `selectCut` / `selectFacts` / `selectBrief` |
| `prompt-dump.on` | 호출마다 brief+첫 차례 전체를 `logs/prompts/`에 씀 | `promptDump` |
| `mem-front.off` | 기억 앞단 끔 | `memFront` (env `MEM_FRONT`) |
| `nonspeech-observe.off` | 비발화 근거 관측 끔(기본 켬; `.off`가 설정보다 우선, `.on`은 설정 `on:false`일 때 켬) | `nonSpeechObserve.on` |
| `last-join-orders.off` | 접속 끝 지시 처리 끔(기본 켬; `.off`가 설정보다 우선, `.on`은 설정 `on:false`일 때 켬) | `lastJoinOrders.on` |
| `lasting.off` | 오래 가는 것(방향·역할·약속·프로젝트, `lasting.mjs`) 끔(기본 켬): 턴에 블록이 없고, 답의 `standing`·`direction`·`project`·`project_why`는 떼어 내기만 하고 `AIPlayers/<world>/lasting.json`은 읽지도 쓰지도 않음 | `lasting.on` |
| `role-check.off` | 역할 검수(`role-check.mjs`) 끔(기본 켬): 답이 `standing`에 새로 적은 것을 별도 모델(`roleCheck.model`, 기본 sonnet)이 `role-check-list.md`에 비춰 판정하지 않고, 그 멤버에게 다시 묻지도 않음. 답은 적은 대로 저장됨 | `roleCheck.on` |

## 비발화 근거 관측 (관측만)

설계: 작업 세션 코어키퍼-AI-캐릭터 `work/2026-11/2026-11-15-비발화근거-관측/design.md` 6절. 코드: `nonspeech-observe.mjs`, 집계 `nsobs-agg.mjs`.

- **켜고 끄기**: 기본값은 켬이다(2026-11-17, 사용자 "관측 늘 켜"). 끄려면 `logs/nonspeech-observe.off` 파일을 만든다(내용은 비워도 된다, 다시 켜지 않아도 됨). 또는 `config.json`에 `"nonSpeechObserve": {"on": false}` — 이때는 `logs/nonspeech-observe.on` 파일이 있으면 켜진다. `.off`가 늘 이긴다.
- **하는 일**: host_said가 아닌 호출마다 `logs/nonspeech-observe.jsonl`에 한 줄을 쓴다. 장면 (a) 수리대 위치, (b) 상자 재고·접근 실패, (c) 열린 지시·계획에 쓸 근거가 실제 첫 입력에 있었는지, 이 캐릭터의 파일 기억에만 있었는지, 다른 멤버 기억에만 있었는지, 어디에도 없었는지를 적는다.
- **바꾸지 않는 것**: LLM 입력(brief·차례), `plan.jsonl`·`recall.jsonl`의 줄, 기억 파일과 SQLite, prefetch. 켜도 끄도 LLM이 받는 바이트는 같다.
- **SQLite**: 모드가 기억 DB를 쓸 때(2026-11-25부터 기본; `AIPlayers/memsql.off`가 있으면 안 씀)만 `memdb.mjs`(node:sqlite)를 동적으로 불러와 같은 줄에 나란히 적는다. 그 모듈이 없는 가지에서는 줄의 `db`에 `no_module`로 남고, 파일 기억 답은 그대로다.
- **`aReportFixed`**: 다른 멤버가 놓은 수리대를 보고에 싣는 모드 고침(basestock 가지)이 설치본에 들어가면 `config.json`에 `"nonSpeechObserve": {"on": true, "aReportFixed": true}`로 켠다. 그 전에는 (a)의 그런 경우가 `report_defect`로 따로 세어지고 반영 판단에서 빠진다.
- **예산**: `budgetMs`(기본 50). 넘으면 남은 장면의 주 항목은 `lookup_error: budget`이다. 사건 전체를 도는 계산은 기억 색인마다 덧붙은 사건만 이어 계산하며 예산 밖이다(줄의 `prep_ms`). 끔일 때는 시작 줄도 내지 않는다.
- **긴 판 자료**: 개발 플레이마다 켜 두고, 게임을 끌 때마다 `Player.log` 사본을 보관한다(게임이 다음 실행 때 덮어쓴다). b2(상자 길 없음)를 브리지 바깥에서 셀 때 쓴다. 한 사본에 접속이 여럿 들어 있어도 집계가 보고 번호로 접속을 나눈다.
- **집계**:

  ```
  node nsobs-agg.mjs --obs logs/nonspeech-observe.jsonl --recall logs/recall.jsonl --playerlog <Player.log 사본>[=<sess>[:<접속 번호>]] [--playerlog …] [--verify verify.json] [--sample 5 --sample-out rows.jsonl]
  ```

  항목별 지표, 놀이 시간 구간, 묶음, D4의 ①~③ 표시, 답 쪽 결과를 Markdown으로 낸다.
