# real-1122-scatter

11-22 실플레이 월드 326aa3c4의 04:26 지도(그날 AI가 시설을 흩어 놓은 뒤). 기지 지점 (0,0)에서 32칸 안 시설·상자 7개: 서쪽 4~8칸에 6개가 몰렸고 화로 하나가 동쪽 16칸. 설계 다시 상황, 앞 설계 = 이 지도로 낸 지금의 base-plan.json(gen 1).

## 채운 것
- area-input.json: C:\Users\user\AppData\LocalLow\Pugstorm\Core Keeper\AIPlayers\326aa3c4b412a53b6e7b493b6ef24a94\base-plan-input-base.json 복사(unix 1795321602, base (0,0), lo (-64,-64) n 129, objects 445)
- range: C:\Users\user\AppData\LocalLow\Pugstorm\Core Keeper\AIPlayers\326aa3c4b412a53b6e7b493b6ef24a94\base-areas.json의 base inside 155칸(구역 ["A"], 판단 unix 1795320153), 기준 시각 2026-11-22T04:26:42.000Z 뒤의 캐기 add_tiles 4칸 뺌
- previous: C:\Users\user\AppData\LocalLow\Pugstorm\Core Keeper\AIPlayers\326aa3c4b412a53b6e7b493b6ef24a94\base-plan.json의 gen 1 구역 4개(by claude, input map_hash 5cdfec391bfe5d2d) — 설계 다시 전의 지금 설계
- situation: 설계 다시 상황 한 줄(run.mjs가 1·2턴 프롬프트의 [그림 색] 앞에 넣음) — 사용자 요청으로 만든 상황, 실제 호스트 말 아님

## 추정한 것
- members 4: 월드 settings의 멤버 수(11-22·11-16) / 11-21·11-22 b39072f4는 기록에 없어 4로 둠
- near·move 켬: 지금 모드 기본값으로 추정(그때 스위치 상태는 기록에 없음)
- now = area-input의 unix
- 캐기 사실: 픽스처와 같은 대역(모든 자연 벽 캘 수 있음, 벽 장부 없음) — 실제 벽 장부·재료 데이터는 넣지 않음
- 밭 일군 칸·작물(타일 겹침 정보)은 파일에 없어 모두 맨땅으로 그려짐

## 비운 것
- to_place(앞으로 놓을 시설)·signal·farm_total·호스트 말·물건 장부(ledger_objects, 누가 놓았는지): 기록에 없어 비움
