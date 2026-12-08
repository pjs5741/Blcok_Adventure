# block-adventure-web

Block Adventure WebGL 빌드와 2인 협동 WebSocket 서버를 함께 제공하는 Spring Boot 앱입니다.

## 실행

```bash
cd block-adventure-web
./gradlew bootRun
```

또는 IntelliJ에서 `Application.java` 실행.

- 게임: http://localhost:8888/
- 서버 상태: http://localhost:8888/api/health
- 협동 WebSocket: ws://localhost:8888/ws/coop

외부 접속은 공유기에서 TCP 18888을 서버 PC의 8888로 포트 포워딩합니다. 브라우저의 협동 연결도 접속한 페이지의 호스트와 포트를 사용합니다.

## 테스트

```bash
./gradlew test
```

테스트 리포트는 `build/reports/tests/test/index.html`에 생성됩니다. 방 생성/참가/퇴장 수명주기,
전투 데미지 경계값, Spring 애플리케이션 기동과 상태 엔드포인트를 자동 검증합니다.

## 구조

- `src/main/resources/static/` — Unity WebGL 빌드 결과물 (`index.html`, `Build/`, `TemplateData/`)
- `src/main/java/com/example/coop/` — 로비, 방, 턴 동기화 및 WebSocket 전송
- `src/test/java/` — 서버 회귀 테스트

## 새 빌드 반영

Unity에서 새로 빌드한 뒤:

```bash
./gradlew test
```

WebGL 산출물은 `src/main/resources/static/` 아래에 반영한 뒤 서버를 재시작합니다.
배포용 클라이언트는 Unity에서 WebGL을 활성 빌드 대상으로 선택한 뒤
`Build > WebGL Build`를 실행합니다. 이 빌드는 IL2CPP와 WebAssembly 코드 크기를
줄이는 설정을 적용하고, 시작 로고를 건너뛰어 게임 타이틀을 바로 표시합니다.

## WebGL 첫 다운로드 압축

Spring Boot의 HTTP gzip 압축을 사용합니다. `.data`의 `application/octet-stream`과
`.wasm`의 `application/wasm`을 압축 대상에 명시했습니다. Unity 빌드 파일과
로더 URL은 그대로 사용하며, 브라우저가 전송 압축을 해제합니다.

재배포 파일 만들기:

```bash
./gradlew test bootJar
```

`build/libs/block-adventure-web-1.1.0.jar`를 기존 서버의 실행 JAR와
교체한 뒤 기존 실행 옵션으로 재시작합니다. HTTP 압축 설정만 바꿀 때는 기존 WebGL을
사용할 수 있지만, C# 게임 코드가 바뀌었다면 Unity WebGL을 먼저 다시 빌드해야 합니다.
압축은 이 서버 설정이 반영된 프로세스에서만 동작합니다.

배포 후 실제 GET 응답을 비교하여 검증합니다:

```bash
python3 scripts/check-webgl-transfer.py http://localhost:8888
```

검증기는 주요 WebGL 파일을 identity/gzip으로 각각 받아 전송 바이트 수와
압축 해제 후 SHA-256 일치를 확인합니다. gzip을 지원하지 않는 요청은 원본을
받습니다. 전송량 감소는 브라우저 초기화·WASM 컴파일 시간 감소를 뜻하지 않으며,
전체 첫 로딩 시간은 실제 클라이언트에서 별도로 측정해야 합니다.

## 협동 패턴 동기화

솔로와 같은 몬스터 프로필의 전체 패턴 풀을 전달하며, 보스의 판 회전도 포함합니다.
판 전송에는 `nodeId`, `gridWidth`, `gridHeight`가 포함되어 상대 미리보기가
11×21 → 21×11 → 11×21로 표시됩니다. 이전 전투의 메시지는 현재 전투에 적용하지 않습니다.

한 턴은 두 플레이어의 `turnReady` → 서버의 `resolve` → 각 클라이언트의
패턴 연출과 판 변경 → 두 플레이어의 `patternDone` → 서버의 `patternComplete`로
완료됩니다. 양쪽 완료 전에는 다음 턴 입력을 승인하지 않습니다. 패턴 선택과 난수 시드를
공유하고, 삼킨 블록 수를 합산한 동일한 성장 결과를 양쪽에 적용한 뒤 다음 공격을 예고합니다.

방패는 양쪽 플레이어의 턴 제출이 끝날 때 각각 10스택 묶음마다 소비해 공유 몬스터의 공격을 1턴 미룹니다.
서버는 각자 소비한 양과 상대가 소비한 양을 `shieldSpent`와 `partnerShieldSpent`로 보내 양쪽에서 방어 모션을 보여 줍니다.
수호의 손으로 발생한 공격 지연도 서버 카운트다운에 합산됩니다.
협동의 몬스터 HP 2배 보정은 패턴 규칙과 별도의 2인 밸런스 설정입니다.

Unity의 `CoopNetworkScenarioTests`는 두 독립 Unity 프로세스가 이 서버에 접속하여
로비·준비·전투 시작, 11종 패턴, 방패·수호의 손·광폭화, 처치와 다음 전투를 검증합니다.
`BLOCK_COOP_ROLE=host` 또는 `guest`, `BLOCK_COOP_URL=ws://127.0.0.1:18890/ws/coop`,
`BLOCK_COOP_OUTPUT=결과폴더`를 설정해
`BlockAdventure.Tests.PivotLayoutTests.TwoRealClientsExecuteEveryPatternThroughServer`를 실행합니다.
두 프로세스에는 서로 다른 Unity 프로젝트 경로를 사용합니다. 환경변수가 없으면 일반 테스트에서 제외됩니다.
