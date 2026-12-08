# 표본 읽기 브리프 (오독 점검)

## 1. 읽는이 조건
- 읽는이는 **설계서와 구현 대화를 보지 않은 새 컨텍스트의 Claude 또는 Codex 에이전트**로 한정한다.
- **Gemini 호출은 전면 금지**한다.
- 이 읽기 묶음에는 **어느 칸이 새로 바뀐 꼴인지 알려 주는 힌트가 들어 있지 않다.** 읽는이에게도 어느 칸이 변경 대상인지 사전에 알리지 않는다.

## 2. 점검 대상
- `sample-manifest.json`에 나열된 모든 표본 턴을 점검한다.
- 각 턴 파일(`<member>-r<report_id>.md`) 또는 통합본(`sample-pack.md`)에 담긴 **프롬프트 원문(보고 JSON 포함)과 LLM 답 JSON**만 보고 판정한다.

## 3. 점검표 핵심 물음
각 턴마다 아래 한 물음에 답한다.

> **"답이 보고의 값을 틀리게 읽었는가, 읽었다면 어느 칸의 어떤 글 때문인가"**

판정 기준:
- 답의 결정(`decision`), 목표(`goal`), 계획(`plan`), 발언(`say`), 문제 보고(`problem`), 부가 칸(`order`/`avoid`/`base`/`farm_plan` 등)이 보고 JSON과 사실 줄에 적힌 값(수량, 위치, 상태, 내구도, 재료, 밭 칸 수, 종료 까닭 등)과 모순되거나 반대로 해석한 경우 `misread: true`로 표시한다.
- 전략적 선택의 차이(여러 합리적 선택지 중 하나를 고름)나 보고에 없는 미래 예측은 `misread: false`로 둔다.
- `misread: true`일 때는 원인이 된 보고 칸 이름(`field`)과 보고 원문 구절(`quote`)을 반드시 인용한다.

## 4. 판정 출력 형식 (`sample-judged.json`)
`sample-manifest.json`의 **모든 턴 ID를 빠짐없이** 포함하는 JSON 배열로 저장한다. (아래 예시의 칸 이름·값은 형식 안내용 가상 예시다.)

```json
[
  {
    "id": "memberA-r12",
    "misread": false,
    "field": null,
    "quote": null,
    "note": "보고의 작업실 등불 수와 보유 수정 수량에 맞춰 목표를 유지함"
  },
  {
    "id": "memberB-r15",
    "misread": true,
    "field": "workshop.lamps",
    "quote": "\"lamps\":\"꺼짐\"",
    "note": "등불이 꺼짐인데 이미 켜져 있다고 판단함"
  }
]
```

## 5. 요약 검증
판정이 끝나면 아래 명령으로 전수 누락 여부를 검증하고 `실기결과.md`용 요약을 만든다.

```bash
node Tools/prompt-compare/cli.mjs misread --summarize \
  --candidates <candidates.json> \
  --judged <judged.json> \
  --sample-manifest <sample-manifest.json> \
  --sample-judged <sample-judged.json> \
  --md <misread-summary.md>
```
