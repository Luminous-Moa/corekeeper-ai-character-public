# 데모 배포 패키징

Windows x64, Node 24 이상과 Windows 기본 `tar.exe`를 사용한다. 저장소 루트에서 실행한다.

```powershell
node Tools/release/pack.mjs --bridge-only --out dist/release
node Tools/release/pack.mjs --mod-dir "D:\build\AIPlayerSpike"
node Tools/release/pack.mjs --bridge-only --check-only
node Tools/release/test/pack.test.mjs
```

- 기본 출력은 `dist/release`다. `release.json`의 이름과 버전으로 zip을 만들고 이번 실행의 SHA-256을 `SHA256SUMS.txt`에 쓴다. `--check-only`는 임시 zip 검증까지 진행하고 결과물을 남기지 않는다.
- 전체 패킹에는 빌드된 모드가 필요하다. `--mod-dir` 생략 시 `CORE_KEEPER_DIR` 또는 기본 Steam 설치 폴더의 `CoreKeeper_Data/StreamingAssets/Mods/AIPlayerSpike`를 사용한다.
- 브리지는 실행 진입점에서 상대 import를 따라가고 배포용 문서·데이터·설치 도구·지식 구축 도구를 더한다. 로그, 테스트, 설치된 의존성, 로컬 지식 데이터, 사용자 설정과 비밀 파일은 제외한다.
- 모드는 `ModManifest.json`과 `Scripts/**/*.cs`만 담는다. 표시 이름과 모드 ID가 릴리스 메타와 일치하고 `skipSafetyChecks`가 true여야 한다.
- 압축 전과 해제 후 파일 목록, 금지 경로, 개발자 경로와 키 패턴, 상대 import 대상, 모드 메타를 검사한다. 해제한 브리지에서 `setup.mjs help`도 실행한다.
