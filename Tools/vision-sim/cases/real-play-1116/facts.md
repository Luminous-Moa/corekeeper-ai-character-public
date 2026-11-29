# real-play-1116

11-16 실플레이 월드 0a026471, 기지 지점 (-33,12). 이 지도로 claude가 gen 2 설계를 냈다(map_hash 8e8af3fdc6b7e5d0). 앞 설계(gen 1)는 남아 있지 않아 첫 설계처럼 둔다.

## 채운 것
- area-input.json: C:\Dev\.head\sessions\코어키퍼-AI-캐릭터\work\2026-11\2026-11-15-기지설계-1단계\play-20261116\aiplayers-world\base-plan-input-base.json 복사(unix 1794825877, base (-33,12), lo (-97,-52) n 129, objects 800)
- range: C:\Dev\.head\sessions\코어키퍼-AI-캐릭터\work\2026-11\2026-11-15-기지설계-1단계\play-20261116\aiplayers-world\base-areas.json의 base inside 19985칸(구역 ["A","B","D","E","F","G","H","I"], 판단 unix 1794825873)

## 추정한 것
- members 4: 월드 settings의 멤버 수(11-22·11-16) / 11-21·11-22 b39072f4는 기록에 없어 4로 둠
- near·move 켬: 지금 모드 기본값으로 추정(그때 스위치 상태는 기록에 없음)
- now = area-input의 unix
- 캐기 사실: 픽스처와 같은 대역(모든 자연 벽 캘 수 있음, 벽 장부 없음) — 실제 벽 장부·재료 데이터는 넣지 않음
- 밭 일군 칸·작물(타일 겹침 정보)은 파일에 없어 모두 맨땅으로 그려짐

## 비운 것
- to_place(앞으로 놓을 시설)·signal·farm_total·호스트 말·물건 장부(ledger_objects, 누가 놓았는지): 기록에 없어 비움
