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
