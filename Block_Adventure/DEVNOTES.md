# Block Adventure — 개발 기법 / 아키텍처 노트

이 프로젝트에서 반복적으로 쓰는 **기법·패턴·파이프라인·함정**을 한곳에 정리한 문서.
(클라 = Unity 2D `Block_Adventure/`, 서버 = Spring `block-adventure-web/`)

---

## 0. 아키텍처 한눈에

### 씬 흐름 & 데이터 유지
```mermaid
flowchart LR
    Title[TitleScene] -->|새 게임/이어하기| Map[MapScene]
    Map -->|노드 선택| Game[GameScene 전투]
    Map --> Shop[ShopScene]
    Map --> Rest[RestScene]
    Game -->|승리→보상→SaveSnapshot| Map
    Game -->|보스 처치 / 패배| End[EndScene]
    Shop --> Map
    Rest --> Map
```
- 씬 간 데이터는 **정적 상태 `Run`**(stats·deck·relics·mapState·gridSnapshot)을 경유. 씬은 파라미터를 직접 안 넘김.
- 유지 계층: `static`(Run/CoopSession, 씬 넘어 유지) · `SaveSystem`(PlayerPrefs+JSON, 앱 재시작 대비, 노드 경계마다 저장) · `DontDestroyOnLoad`(CoopClient, 살아있는 연결).

### 전투 턴 루프 (`GameManager.GameLoop`)
```mermaid
flowchart TD
    P[PlayerTurn: 블록 스폰→입력대기] --> C[Calculate: 매칭+중력 ProcessTurn]
    C --> D[DotPhase: 독·화상 틱]
    D --> deadchk{몬스터 죽음?}
    deadchk -->|예| Dead[DeadPhase: 데스모션 끝까지→보상→씬전환]
    deadchk -->|아니오| M[MonsterTurn: 카운트다운→AttackCoroutine]
    M --> over{천장 도달?}
    over -->|예| GG[GameOver→EndScene]
    over -->|아니오| P
    Dead --> exit([루프 종료])
```
- 솔로는 `MonsterTurnPhase`, 협동은 `CoopSyncPhase`(서버 resolve 대기)로 분기. 데드 페이즈는 `Monster.IsDeathPlaying`이 끝날 때까지 대기 후 보상.

### 협동 턴 동기화 (클라 ↔ 서버 `Room.java`)
```mermaid
sequenceDiagram
    participant A as 플레이어A
    participant S as 서버(Room)
    participant B as 플레이어B
    A->>S: turnReady(내 데미지, 그리드)
    B->>S: turnReady(내 데미지, 그리드)
    Note over S: 둘 다 도착 → resolve()<br/>HP 차감·다음 인텐트 미리 뽑기(pendingIntent)
    S-->>A: resolve(몹HP, 발동 intent, nextIntent 예고, 상대그리드)
    S-->>B: resolve(...)
    Note over A,B: 각자 공격연출→피격→인텐트 발동<br/>nextIntent로 텔레그래프 예고
    Note over S: 몹 사망 시 battleEnd → 맵 복귀/클리어
```
- 몹 인텐트 풀은 **방장이 `MonsterRegistry`에서 뽑아 전송**(C#/Java Random 불일치 회피, 단일 소스 유지). 자세히는 §9.

---

## 1. 튜닝/데이터 단일 소스

- **`FxTuning.asset`(ScriptableObject)** = 연출값 + 애니메이션 커브의 실시간 튜닝 단일 소스. 코드에서 `FxTuning.I`로 접근. 인스펙터에서 플레이 중 조정 가능.
- **`Tuning.cs`** = 밸런스 상수(데미지 배수, 쿨다운, 넉백 임계 등). `const`라 컴파일 타임 고정.
- **직렬화 필드 함정 (중요)**: 씬/에셋에 **이미 저장된 값이 코드 기본값을 덮어씀**. 그래서 `pivotDuration`·`monsterTelegraph` 등은 직렬화 필드를 버리고 **프로퍼티(`=> Tuning.X`)로 고정**해 씬 잔재값을 무시하게 함.
- **에셋에 없는 신규 필드 함정**: `FxTuning.asset`은 특정 시점까지의 필드만 직렬화돼 있음. 이후 추가한 필드(예: `corruptMarkColor`, `devour*`)는 에셋 YAML에 없어 **C# 초기값에 의존** → 인스펙터 튜닝이 안 됨. 값 바꾸려면 `FxTuning.cs` 초기값을 고치거나, 에디터에서 에셋을 한 번 터치해 재저장. **바꾸기 전 `grep`으로 그 필드가 `.asset`에 실제 있는지 확인할 것.**

## 2. 턴 루프 & 페이즈 구조 (`GameManager.cs`)

- `GameState`: PlayerTurn → Calculate → (Dot) → MonsterTurn → **Dead** → Reward / GameOverCheck.
- 각 페이즈는 코루틴. 루프는 `while (!종료 && !_coopEnded)`.
- **데드 페이즈 기법**: 몬스터가 죽으면 `Monster.IsDead`가 즉시 true(오브젝트 비활성 전). `DeadPhase()`가 `IsDeathPlaying`(데스 애니 재생 중)이 끝날 때까지 대기 후 보상 → 씬 전환. "죽어가는 중 다음 블록 스폰/몬스터 재공격" 버그 방지.
- `HasLivingMonster()`는 `activeSelf`가 아니라 **`!IsDead` 기준** (데스 모션 재생 중을 "살아있음"으로 오판하지 않게).

## 3. 몬스터 인텐트(패턴) 시스템 (`Monster.cs`, `MonsterRegistry.cs`)

- **풀 + 가중치**: 몹별 `intentPool`(배열). **중복 = 가중치**(RowAttack 2개 = 높은 빈도).
- **쿨다운**: 특수 인텐트는 뽑히면 `Tuning.IntentCooldown`(=3)회 재등장 금지. RowAttack은 필러라 연속 허용.
- **예고(텔레그래프)**: Devour/Convert는 인텐트 선택 시점에 대상 칸을 확정해 판에 마커 표시(`TelegraphMark`) → 카운트다운 동안 보여주고, 그 칸을 미리 지우면 회피(카운터플레이).
- **모션 분류**: `IsCastIntent()`로 몸으로 때리는 패턴(기본공격) vs 판 조작 패턴(Cast). 클립 없으면 `AnimHelper.TriggerOrFallback`로 기본공격 폴백.
- **새 패턴 추가 시 손대는 곳** (자동 아님): `MonsterIntent` enum → `IntentTitle/IntentDesc` → `IsCastIntent` → `RefreshTelegraph`(필요시) → `AttackCoroutine` switch → `BlockGrid`에 `ApplyXxx` 구현 → `Tuning`/`FxTuning` 값 → `MonsterRegistry` 풀 → (튜토리얼 필요시 `ContextTutorial`) → **서버 협동은 클라가 풀을 보내므로 서버 수정 불필요**(9번 참고).

## 4. 연출(Feel) 기법

- **`PivotActor.extraOffset` 포물선 이동**: transform을 직접 움직이면 `PivotActor.LateUpdate`가 덮어씀 → 대신 `extraOffset`을 a→b로 SmoothStep 보간 + 정점 아치(`arc`). 피벗 점프가격·삼키기·(예정)넉백에 재사용.
- **스케일 성장 연출**: 광폭화(`EnrageRoutine`)·삼키기 성장(`DevourGrowRoutine`)은 `localScale`을 Lerp. 광폭화는 기본색(`_baseColor`)까지 바꿔 이후 피격/독펄스 복귀색을 유지.
- **피격 틴트**: `HitEffect()`가 빨강 깜빡 후 `_baseColor` 복귀. 독은 보라 사인펄스(`Update`), 피격 중(`_hitting`)엔 양보.
- **HP바 보간**: 매 프레임 목표치로 Lerp(피격/사망과 무관).
- **카메라 셰이크**: `CameraShake.Instance.TriggerShake(dur, strength)` — 광폭화/폭발/성장에 사용.

## 5. 캐릭터 아트 파이프라인

**흐름**: ChatGPT 컨셉(1024px) → PIL로 64×64 NEAREST 다운스케일 → PixelLab "Animate with Text"로 애니 → `.pxo`(Pixelorama zip) → **프레임 추출로 가로 스트립 PNG** → `Assets/Art/<이름>/<이름>_<상태>.png` → **자동 빌더**.

- **`.pxo` → 스트립 변환 기법**: `.pxo`는 zip. `data.json`(프레임수/크기) + `image_data/frames/N/layer_1`(raw RGBA 64×64×4). PIL로 `Image.frombytes("RGBA",(64,64),bytes)` 후 가로 타일. (스크립트 예: scratchpad `pxo2strip.py`)
- **자동 빌더** (`MonsterAnimBuilder.cs` / `PlayerAnimBuilder.cs`): `Build/Monster Anim — <몹> 생성` 메뉴 → 스트립을 **코드로 슬라이스**(`ISpriteEditorDataProvider`, 64px 셀, PPU 16, Point 필터) → `.anim` 클립 + AnimatorController 자동 생성(→ `Resources/MonsterAnim/<몹>/`).
- **명명 규칙 필수 일치**: 상태명 `Idle/Basic_Attack/Cast_Attack/Hit/Death`, 트리거 `basicAttack/castAttack/hit/knockBack/death`. 코드(`Monster.cs`, `BattleManager` 필드)와 반드시 일치. `knockBack`은 전용 클립 없어 Hit 재사용(→ 넉백 TODO).
- **프로필 교체**: `MonsterProfile.animPath`(Resources 경로) + `artScale`로 몹별 컨트롤러 스왑(`Monster.SetProfile`). 일반 0.65 / 보스 0.9.
- **주의**: AI 애니는 "gentle/softly"가 졸음 유발 → "alert, eyes OPEN, head stays still" 명시. 무기 스윙은 주어를 캐릭터(전신)로("steps forward, torso twists") — 안 그러면 무기만 들썩. 몸 가로지르는 스윙은 손 바뀜 아티팩트 유발 → 내려치기/같은쪽 유지 + "held in the RIGHT hand in every frame".

## 6. UI 동적 생성

- **`UIBuilder`**: 코드로 UI 조립(`Text/Button/NewUI/SetAnchors/Stretch`). 씬에 없는 버튼도 런타임 생성(예: 보상 골드 버튼).
- **`UIScale.FixAll()`**: 창 크기 달라도 캔버스 스케일 통일(글씨 안 깨지게). 씬 진입 시 호출.
- **슬롯 배치 기법**(`RewardManager.RealignButtons`): 활성 버튼만 모아 위에서부터 앵커로 슬롯 채움. 고정 버튼(스킵)은 코너에 두고 리스트 x범위를 겹치지 않게 제한.
- **툴팁**: `TooltipTarget`(title/body) + 월드스페이스 캔버스면 `GraphicRaycaster`/`worldCamera` 보장.
- **UI 겹침 주의**: 텍스트 앵커의 **세로 범위가 겹치면 글씨가 포개짐** — 이름/가격 등은 y밴드를 분리.

## 7. 컨텍스트 튜토리얼 (`ContextTutorial.cs`)

- 상황이 "처음 일어나는 순간" `Time.timeScale=0`으로 멈추고 화면 어둡게 + 해당 위치만 **원형 스포트라이트**(절차 생성 텍스처, 구멍+소프트 가장자리) + 설명. 클릭하면 계속.
- **행동별 평생 1회**(PlayerPrefs `CtxTuto_<key>`). 인트로는 `tutorialSeen`.
- 리셋: `Build/Reset Tutorials (Intro + Context)` 메뉴 → `ContextTutorial.ResetAll()`(인트로 키까지 삭제).
- **협동에선 비활성**(일시정지가 상대 턴 타임아웃 유발).

## 8. 런/세이브 상태 (`Run.cs`)

- `Run` = 정적 런 상태(stats, ownedRelics, deck, mapState, **gridSnapshot**, lastResult). 씬 넘어가도 유지.
- 그리드 저장/복원으로 전투 간 판이 이어짐(솔로·협동 공통).

## 9. 협동 멀티 아키텍처 (`Multiplayer/` + 서버 `coop/`)

- **전송 계층 자동 분기**: 에디터/스탠드얼론=네이티브 `ClientWebSocket`, WebGL=브라우저 WebSocket(.jslib). 수신은 큐→메인스레드(`Update`) 디스패치.
- **서버 권위**: 몬스터 HP/공격 카운트다운/인텐트는 서버(`Room.java`)가 결정. 클라는 각자 자기 그리드 조작, 데미지만 서버로.
- **턴 동기화(resolve)**: 두 클라가 `turnReady`(데미지+그리드) 보내면 서버가 합산→몹 HP 갱신→인텐트 결정→양쪽에 `resolve` 브로드캐스트(15초 타임아웃 폴백). 몹 사망 시 `battleEnd`.
- **시드 동기**: 몹 프로필은 시드로 양쪽 동일 스폰(`MonsterRegistry.GetForNode(type, seed)`).
- **⚠️ C#/Java `Random` 시퀀스 다름**: 서버가 시드로 같은 몹을 재현 못 함 → **클라(방장)가 고른 몹의 인텐트 풀을 서버로 전송**(`mapSelect.intentPool`), 서버는 그 풀로 솔로와 동일 규칙(쿨다운/가중치) 선택. → **MonsterRegistry가 단일 소스**(서버에 풀 데이터 중복 없음).
- **실시간 그리드 전송**: 최대 5회/초로 체크하되 **직전과 달라졌을 때만** 전송(가만있으면 0회) → 파트너 미니뷰.
- **전투 채팅**은 화면 오른쪽 아래 버튼이나 Enter로 연다. Enter 또는 전송 버튼으로 보내고 Esc로 닫는다. 기존 방 채팅 메시지를 재사용하고 전투 화면에서는 최근 30개를 표시한다. 채팅을 열었을 때 로컬 블록 조작은 잠기며 협동 턴 처리는 계속된다.
- **전투 채팅의 WebGL 입력**은 브라우저 텍스트 필드로 연결했다. 한글 조합 중 Enter는 조합 확정에 쓰고, 다음 Enter나 전송 버튼으로 메시지를 보낸다. 로비의 기존 Unity 입력창은 별도다.
- 로컬 서버와 Unity 클라이언트 두 개로 전투 중 한글 채팅 송수신과 입력 잠금 해제를 검증했다. 기존 협동 14개 시나리오의 60개 턴 기록이 양쪽에서 일치했다. WebGL 브리지는 조합·전송·취소 이벤트를 별도로 시험했으며, Unity WebGL 빌드에서의 확인은 남았다.
- **협동 제외**: `Pivot`(판 회전) — 그리드 가로/세로가 바뀌면 파트너 미니뷰(고정 크기)가 깨짐. 그래서 클라가 풀 전송 시 Pivot 제외.
- **데드 파리티**: 서버 사망 확정 시 `Monster.EnsureDead()`로 로컬 데스모션 보장, 로컬 사망 시 다음 스폰 막고 `battleEnd` 대기(솔로 DeadPhase와 동일 취지).

## 10. 코딩 컨벤션

- **삭제 대신 주석 처리** + 위에 날짜/이유. 예: `//--- 2026-xx-xx <이유>`.
- 상태명/트리거명은 코드-애니메이터 **문자열 일치 필수**(오타 시 조용히 폴백/무동작).
- Awake=자기 참조/싱글톤, Start=타 객체 참조(순서 의존 회피).
- 데모 아닌 **실운영 수준**으로 설계.

## 11. 검증 기법 (에디터 없이도)

- **서버 단독 컴파일**: `~/.m2`·`~/.gradle`에서 jackson/spring jar 찾아 `javac -cp <jars> Room.java`로 타입 검증(Maven 미설치라도 가능).
- **Unity 컴파일**: MCP `recompile_scripts`(연결 불안정하면 재시도). 메뉴 실행은 큐 타임아웃 나도 실제로 실행될 수 있어 **파일시스템으로 결과 확인**.
- **.pxo/스프라이트 육안 확인**: 스트립 PNG를 직접 열어 색/방향/손 파지 확인.
- **씬 YAML 편집**: 앵커/좌표 등 소수 값만. `m_LocalPosition` 등은 유일 문자열로 매칭.

## 12. 오디오 / 설정

- `AudioManager`는 `BeforeSceneLoad`에 자동 생성되고 `DontDestroyOnLoad`로 유지된다. 외부 음원 의존 없이 SFX와 루프 BGM을 런타임 합성하며, 몬스터 이름을 시드로 사용해 종별 음색과 피격 변형을 만든다.
- 씬 테마: Title=`title`, Map/Event=`map`, Game=`battle`/`boss`, Shop/Rest=`rest`, End=`victory`/`defeat`. 전환은 1.2초 크로스페이드.
- 효과음은 `GameSound` ID로 호출한다. 코드 생성 버튼은 `UIBuilder.Button`에서 클릭음을 자동 부착하며, 씬에 직렬화된 기존 버튼은 해당 매니저에서 별도 연결한다.
- `GameSettingsUI`는 모든 씬 우상단에 자동 생성된다. 마스터/BGM/SFX/UI 볼륨, 음소거, 전체화면, 화면 흔들림, 번쩍임, 튜토리얼 초기화를 `PlayerPrefs`에 저장한다.
- 설정창을 열면 싱글은 `timeScale=0`, 협동은 서버 타임아웃 때문에 시간을 유지하고 `GameSettingsUI.IsOpen`으로 로컬 블록 입력만 막는다.
- 현재 오디오는 코드 합성 1차 패스다. 실제 플레이에서 음량/주파수/중복 레이어를 튜닝하고, 필요하면 같은 호출 API를 유지한 채 제작 WAV/OGG로 교체할 수 있다.

## 13. 보스 판 회전과 모래 낙하

### 구현한 동작

- 보스가 판을 90도 넘어뜨리면 판의 검은 바탕, 테두리, 블록이 함께 회전한다. 세 턴 경과 후에는 가로판에 추가로 놓은 블록까지 포함한 현재 배치가 세로로 돌아온다.
- 판이 눕거나 다시 설 때 움직일 수 있는 모든 블록이 한 칸씩 떨어진다. 바로 아래가 비면 수직 낙하하고, 받쳐져 있으면 옆 칸과 그쪽 대각선 아래 칸이 모두 비었을 때 대각선으로 이동한다. 양쪽이 열려 있으면 왼쪽부터 확인한다. 바닥에 닿거나 이동할 빈칸이 없어질 때까지 반복한다.
- 낙하 단계마다 실제 보드 칸을 갱신하고 블록을 도착 좌표에 맞춘다. 회전과 연쇄 처리 동안 다음 조각의 생성과 보드 블록 툴팁을 대기시킨다.
- 각 방향의 낙하가 끝나면 완성된 가로줄과 색 그룹을 검사한다. 일반 매칭과 같은 규칙으로 줄과 색을 제거하고, 각 제거 방식의 기존 낙하와 후속 연쇄를 처리한다. 공격, 색 효과, 골드도 같은 규칙을 따른다.
- 회전으로 생긴 공격이 보스를 쓰러뜨리면 사망 연출과 승리 처리가 이어진다. 회전은 솔로 보스 패턴이다.

구현 위치는 `Assets/Board/BlockGrid.Monster.cs`의 `PivotRoutine`과 `FlowAfterPivot`, `Assets/Board/BlockGrid.Matching.cs`의 `ResolveMatches`, `Assets/Manager/GameManager.cs`의 턴 흐름이다.

### 검증과 최종 플레이 확인

- Unity의 실제 전투 씬에서 판을 두 번 회전하고 원복했다. 블록이 빠지거나 중복되지 않는지, 도착한 화면 좌표와 보드 데이터가 일치하는지, 더 떨어질 블록이 남아 있는지, 카메라와 캐릭터 위치가 복구되는지 확인했다.
- 회전 후 떨어진 블록으로 가로줄 하나가 완성되어 보스 체력이 줄었고, 원복 후 떨어진 블록으로 같은 색 15칸이 연결되어 제거되는 것을 확인했다.
- 2026-12-03 Unity Edit Mode 전체 테스트는 41개 통과, 실패 0개였다. 환경 변수로 실행하는 영상 녹화와 두 클라이언트 서버 테스트는 전체 실행에서 건너뛰었다. 영상 녹화는 앞선 별도 실행에서 통과했다.
- 최종 직접 플레이에서는 가로판에서 실제로 조각을 놓는 세 턴의 흐름, 얼음·시한폭탄·공격 예고가 함께 있는 배치, 자동 연쇄 피해로 보스를 처치했을 때의 승리 전환을 확인한다. 자동 연쇄가 얼마나 자주 터지는지도 함께 본다.
- 이번 확인은 Unity 프로젝트 기준이다. 브라우저에서 같은 변경을 보려면 해당 소스로 WebGL을 다시 빌드해야 한다.

## 14. 경로 맵 장소 이미지

- 입구, 전투, 엘리트, 상점, 보스, 휴식, 이벤트에 직접 생성한 픽셀아트 스프라이트를 적용했다. 각 장소 이름을 그림 아래에 두고, 이동 가능한 노드는 금빛 윤곽과 글씨로 표시한다. 지나온 노드와 나중에 갈 노드는 밝기를 달리한다.
- 맵 영역은 골드와 하단 버튼 사이에 배치했다. 노드 사이 빈 배경에서도 드래그해 경로를 이동할 수 있다.
- 그림 리소스는 `Assets/Resources/MapNodes/`에 있고, 표시와 클릭은 `Assets/Map/MapView.cs`에서 관리한다. `MapNodesStayInsideContentAndEdgesFollowTheirCenters`는 스프라이트 로딩, 클릭 가능 여부와 여러 창 크기에서의 배치를 확인한다.
- Unity Edit Mode의 기존 테스트 41개와 맵 씬 캡처를 통과했다. 가로 경로의 네 행과 골드·하단 버튼이 한 화면에서 겹치지 않는 것을 렌더링으로 확인했다.

<details>
<summary>이미지 생성 프롬프트</summary>

내장 ImageGen에 투명 스프라이트 시트를 요청한 뒤 장소별 Unity 스프라이트로 잘랐다.

> Use case: illustration-story. Asset type: a single transparent sprite sheet for the route-map location buttons in the Unity game Block Adventure. Draw a coherent set of seven small, original dark-fantasy pixel art map-location illustrations on one fixed 4-column by 2-row atlas. Canvas portrait or square, preferably square. Exact tile center coordinates as fraction of entire canvas: column centers 12.5%, 37.5%, 62.5%, 87.5%; row centers 25%, 75%. Row 1 left to right: (1) an open iron dungeon gate with a warm lantern and stone steps, (2) two clearly crossed steel swords with leather handles, (3) a purple horned knight's helmet, (4) a rust-and-gold merchant chest with a few bright gold coins. Row 2 left to right: (5) an armored red skeletal warlord's helmet under a crown, (6) a warm orange campfire with a small ring of stones, (7) a blue carved standing stone with a glowing rune glyph, (8) entirely empty transparent tile. Each object must be centered in its own cell, square-ish and of equal scale, and must fit within 84% of the width of its cell and 48% of the height of its cell, with visibly large transparent gutters, never crossing boundaries. Crisp chunky 32-bit pixel art like a dungeon action RPG, deliberately square hard-edged pixel clusters, a small vivid palette, silhouettes that pop against a very dark teal stone dungeon background at icon sizes, subtle charcoal outlines and bright edges. Keep silhouettes separate. Actual transparent alpha around every object, no solid fill or permanent decorative frame. No UI components, no additional objects outside tiles, no labels, no letters, no numbers, no watermark.

</details>

## 15. 조각 배치의 가로줄과 색 매칭 미리보기

- 평소 전투에서 현재 조각을 놓아 완성할 가로줄의 양쪽 끝을 금빛으로 표시하고, 색 매칭 그룹의 바깥선을 밝게 표시한다. 흰색 블록의 외곽선에는 하늘빛을 사용해 블록 안쪽과 구별한다. 이동과 회전으로 착지 위치가 바뀌면 표시를 다시 계산하고, 조각이 고정되거나 홀드로 교체되면 이전 표시를 지운다.
- 예상 배치는 실제 판을 복사해 계산한다. 고정 시 폭발하는 폭탄, 회색 블록만 찬 줄, 빙결 상태까지 실제 제거 규칙을 사용한다. 미리보기는 첫 제거까지 표시하며 그 뒤의 연쇄는 실제 낙하 중에 볼 수 있다.
- Unity Edit Mode에서 43개 통과, 실패 0개였다. 실제 전투 씬에서 색 매칭만 뜨는 자리와 가로줄 두 줄이 함께 뜨는 자리를 번갈아 확인했고, 착지하면 예고한 줄과 색이 제거되어 몬스터에게 피해가 들어갔다.
- 밸런스 메모. 방어가 너무 자주 나오면 진행이 답답하다는 플레이 소감이 있었다. 다음 밸런스 검토 때 방패 블록의 등장 빈도와 방패 누적으로 몬스터 공격이 밀리는 턴 수를 따로 확인한다.

## 16. 전투 상태 배지

- 몬스터의 행동 예고, 공격까지 남은 턴, 독과 화상은 같은 어두운 배지와 독립된 숫자 칸을 쓴다. 흰 바탕이 포함됐던 줄 추가, 블록 변환, 삼키기, 얼림, 시한폭탄과 윤곽이 흐렸던 시야 가림 그림은 내장 ImageGen으로 만든 투명 아이콘으로 교체했다.
- 플레이어의 방패, 공격력 버프, 시야 가림은 플레이어 머리 위에 활성 상태만 모아 표시한다. 방패와 공격력에는 누적량을, 시야 가림에는 남은 턴을 표시한다. 배지가 캐릭터에 붙어 있어 판 회전 때 회피하고 돌아오는 동작을 따라간다.
- 방패·공격력·독·화상에는 작은 크기에서도 구분되는 전투 배지 그림을 `Assets/Resources/CombatStatusIcons/`에 넣었다.
- Unity Edit Mode에서 44개 통과, 실패 0개였다. 11종 행동 예고의 그림과 숫자, 플레이어 상태가 사라질 때의 표시, 판 회전과 원복 중 플레이어 배지 위치를 확인했다.

<details>
<summary>상태 아이콘 생성 프롬프트</summary>

> Generate one production sprite sheet on genuinely transparent alpha for five small dark fantasy pixel-art combat UI icons. Clean crisp chunky 24-bit pixel art with clearly recognizable silhouettes when displayed at 24 pixels. Square canvas divided precisely into a 3-column by 2-row grid, even grid centers x=16.7%,50%,83.3%, y=25%,75%. Each sprite is isolated, centered in its tile, fits within the middle 74% of its tile's width and height with ample fully transparent gutters. Top row left to right: (1) two gray masonry blocks side by side over a third block, with a small warm amber upward arrow to signify an added row, (2) one blue stone block dissolving into green-magenta corruption pixels, (3) the open jaw of a green slime monster swallowing one small amber square block. Bottom row left to right: (4) a strongly silhouetted pale cyan asymmetric ice crystal with a snowflake motif, (5) a round red-and-dark iron time bomb with a vivid gold fuse and a small clock dial, (6) nothing at all, fully transparent. All five icons have clean dark contour pixels with luminous highlights for readability on an almost-black navy badge. No panels, no squares behind subjects, no white matte, no checkerboard, no shadows separate from silhouettes, no writing, no digits, no frames, no surrounding UI. Alpha must be truly transparent around every icon.

> Generate a single transparent atlas with exactly five crisp, chunky dark fantasy pixel art status icons for Block Adventure's combat HUD. Extremely simple silhouettes, 3 to 5 colors each, bright with crisp complete edges, designed to remain obvious when reduced to just 20 pixels tall. Transparent square canvas with 3 equally sized columns by 2 rows, center the five icons within their cells, ample empty alpha gutters. Top row, left to right: (1) a cobalt blue medieval shield with bright cyan steel rim, (2) one diagonal bright silver broadsword with golden hilt and strong chunky blade, (3) a glowing violet poison potion bottle with one strong lavender highlight and a stopper. Bottom row left to right: (4) a vivid orange-red flame with bright yellow core, simple triangular shape, (5) a horizontally wide pale lavender eye outline crossed by a bright magenta slash indicating blindness, with clear high contrast color, (6) completely blank transparent tile. No background fill, no dark or white squares behind the subjects, no text, no numbers, no effects scattered outside the silhouettes, no watermark. Bright pixel highlights, true transparency around all five objects.

</details>

## 17. 플레이어와 보스의 복귀 모션

- 플레이어 평타와 강공격에는 검을 거두는 프레임과 대기 자세를 붙였다. 피격에는 자세를 가다듬는 프레임, 회피 점프에는 무릎을 굽혔다 펴는 착지 프레임을 넣었다. 도중에 회피 방향을 바꾸면 현재 위치에서 움직임을 이어간다.
- 1탄 보스는 판 회전 공격의 휘두름이 거의 끝날 때까지 타격 위치를 유지하고, 추가로 솟는 동작 없이 내려와 착지한다. 판은 착지 후 회전하고 플레이어는 그때 회피한다.
- 플레이어 공격은 복귀 프레임까지 끝난 다음 피해를 적용한다. 일반 몬스터 패턴은 기존 타격 진행률에서 처리한다.
- Unity Edit Mode에서 45개 통과, 실패 0개였다. 평타와 강공격의 복귀 중에는 보스 체력이 유지되고, 보스가 타격 위치를 유지한 뒤 착지해야 판이 회전하는 것을 확인했다. 점프 타격 위치를 낮춰 보스 자세가 화면에 들어오게 했다. 점프 정점에서 머리 위 행동 배지의 일부는 화면 위에 걸칠 수 있다.

### 1탄 보스의 검 그립

- 기존 일반 공격 프레임에서 검을 든 손과 손잡이 위치가 중간에 바뀌는 부분을 교체했다. 기본 공격은 대기 자세의 검을 왼손으로 들어 끝까지 찌르고, 잠시 뻗은 자세를 유지한 뒤 검을 당겨 돌아온다.
- 내장 ImageGen으로 보스 대기 자세를 참고한 새 포즈 6개를 생성했다. 이를 `Assets/Art/Boss/boss_attack.png`의 기존 64×64 슬롯 19개에 배치했다. 기존 스프라이트 참조, 재생 길이, 패턴과 피해 처리 순서를 유지한다.
- 찌르기 전에 몸을 뒤로 움직여 2프레임 동안 버티고, 다음 프레임에 몸과 검을 앞으로 밀어 넣는다. 스프라이트의 가로 피벗으로 몸의 이동을 표현하며, 착지와 판 회전에는 기존 액터 위치를 사용한다.

<details>
<summary>보스 찌르기 이미지 생성 프롬프트</summary>

> Use the supplied image as the strict design and pose reference for an in-game 64-pixel sprite. Create one transparent dark-fantasy pixel-art animation atlas with 6 frames in exactly 3 columns × 2 rows. The character is the SAME horned, shadowy black-and-bronze armored boss from the reference, with the exact same oversized helmet shape, red burning shredded cape, proportions and one dark red greatsword with a short bronze crossguard. Match his very dark red/brown limited palette and chunky 64px pixel art; do not modernize or redesign him. He is viewed in fixed right-facing side/three-quarter profile throughout, pointing to the right (the game mirrors him later). Keep feet at the same baseline within all six cells with no vertical bounce. Hold ONE sword in ONE hand: the same LEFT sword-hand that is on the screen-right/front edge of his silhouette in the reference. Keep its glove visibly wrapped tightly around the bronze grip in every pose. The other arm stays hidden behind the body and cape, never holds or touches a weapon. Keep the sword grip on the screen-right side of the torso, attached to the same forearm. EXPLICIT MOVEMENT: short straight thrust to the right, not a spinning slash. First row left to right: 1 exact reference-like guard ready pose with sword angled down-right; 2 bring the same sword level with the tip still pointed right, elbow bent; 3 coil slightly into a thrust, elbow still on the screen-right side and blade pointed right. Second row left to right: 4 clear full rightward thrust, the left arm and sword fully extended straight to the right with the tip fully inside its cell, shoulder visibly driving it; 5 pull the SAME sword halfway back along the same path, elbow bends; 6 lower the same sword to the original angled-down-right guard pose. At no point should the blade point left, the body turn front-facing, the sword transfer hands, or a second blade appear. Use no separate slash effects, no magical white streaks, no background. Each frame is independent in its own tile with fully transparent gutters, equal body scale, centered about x 45% within each cell to reserve reach room, feet around y 80% within each cell. Exact regular 3x2 atlas, no borders, labels, numbers, watermark; all six poses shown whole inside their own cells.

</details>

### 1탄 보스의 판 회전 발차기

- 판 회전에는 `Pivot_Kick` 전용 클립을 사용한다. 보스가 몸을 돌려 무릎을 접었다가 판 쪽으로 뒤꿈치를 뻗는다. 발이 닿는 프레임에 짧은 충격음과 화면 흔들림을 넣었다. 보스가 다리를 거두고 착지한 뒤 판이 돌아간다.
- 내장 ImageGen으로 기존 보스 모습을 참고한 투명 포즈 6개를 만들고 `Assets/Art/Boss/boss_pivot_kick.png`에 12프레임으로 배치했다. [판 회전 클립](Assets/Resources/MonsterAnim/Boss/boss_pivot_kick.anim)과 보스 컨트롤러에서 재생한다.
- Unity Edit Mode에서 45개가 통과했다. 실제 전투에서 기본 공격은 `Basic_Attack`을, 판 회전은 `Pivot_Kick`을 사용하고 착지 후 회전하는 것을 확인했다.

<details>
<summary>보스 발차기 이미지 생성 프롬프트</summary>

> Create a SINGLE transparent gameplay sprite sheet showing 6 sequential poses of the SAME dark armored horned boss in the supplied reference executing a turning back kick toward screen-right. 3 columns and 2 rows, exactly equal-size square tiles and clear transparent gutters, read left-to-right across each row. Match the original low-resolution pixel-art character silhouette, exact blackened bronze armor, ember-red torn cape, horned helmet and one red-black greatsword with bronze crossguard. Strict 3/4 side-view camera, actor scale and foot line consistent, same centered torso position in all six poses. In frame 1 the boss is in guard, facing and looking RIGHT. Frame 2: coiling weight onto the left planted leg, shoulders turn AWAY from the viewer, cape beginning to sweep. Frame 3: almost back-facing, look over the right shoulder toward the target, right knee pulled in tightly, windup clearly distinct. Frame 4: on the same left supporting leg, body twisted far away with back visible, drives the RIGHT armored boot and heel HARD straight toward the RIGHT edge at waist height with the right leg almost horizontal, leg fully extended, visible heel and sole at the farthest right point, body tilted left away from the target, visually unmistakable full kick. This kicking foot is the rightmost part of the sprite and must clearly read as an armored boot and extended leg, not a weapon. Frame 5: right knee re-chambers, both shoulders turn back toward the right, cape following. Frame 6: original two-foot guard facing right, sword low like in the original reference. THROUGHOUT: The single sword stays secured in the original left hand; during the three turning/kicking poses the sword is held down toward the LEFT of the artwork at ground level behind the attack, away from the kicking foot, with its fully visible hilt. No striking with the sword or weapon swaps. No second blade. Do not add speed lines, impact flashes, particles aside from the existing cape, a board, a scene, shadows outside the silhouette, text, grid lines, or a matte. Genuine transparent background with a clean alpha channel. Use dark low resolution 64-pixel game art, make the six silhouettes and the heel strike easy to distinguish at sprite scale.

</details>

## 2탄 거울 보스

- 싱글 맵에서 1탄 보스 처치 → 휴식 → 거울 수호자로 이어지고, 거울 수호자를 처치하면 런을 클리어한다. 기존 맵 시드의 앞쪽 노드 ID와 진행은 그대로 이어지며, 협동은 기존 맵을 사용한다.
- 첫 시전에 3턴 동안 판 오른쪽에 옅은 푸른 안개를 깔고 왼쪽을 반사한다. 안개는 가장자리로 갈수록 흐려지고 반사 블록 뒤에서 천천히 움직인다. 홀수 폭의 중앙 열은 실제 칸을 표시한다. 착지, 줄과 색 매칭은 실제 칸을 사용한다. 거울이 켜진 동안 줄 예고는 왼쪽 금빛 표시만 보이고, 색 매칭 외곽선도 안개 밖에만 그린다. 첫 시전 안내와 인텐트 툴팁에 규칙을 표시한다.
- 거울 지속 중 실제 가로줄을 합계 2개 지우면 반사가 파편과 함께 사라지고 보스가 그로기에 들어간다. 그로기를 일으킨 타격부터 받는 피해 1.5배가 적용되고, 보스가 다음 두 번의 행동을 건너뛴 뒤 회복한다. 3턴 안에 깨지 못하면 거울은 그로기 없이 만료된다.

### 거울 보스 외형 미리보기

- [거울 수호자 원화](Assets/Art/Boss/mirror_guardian.png)를 투명 픽셀 스프라이트로 생성했다. 왼쪽은 청록색 렌즈, 오른쪽은 깨진 거울이고, 금속 촉수 다섯 개가 몸통을 감싼다.
- [동작 스프라이트 시트](Assets/Resources/MonsterAnim/mirror_guardian_poses.png)에서 준비, 시전, 반동, 그로기, 회복을 재생한다. 준비할 때 촉수를 몸통에 감고 시전할 때 왼쪽 촉수 두 개를 보드 쪽으로 편다. 반동으로 위로 튄 촉수는 그로기에서 아래로 처지고, 회복 때 위쪽 촉수부터 다시 들어 올린다.
- [아이들 스프라이트 시트](Assets/Resources/MonsterAnim/mirror_guardian_idle.png)는 촉수 관절이 들렸다 내려오는 6프레임을 1.26초 주기로 반복한다. 몸통의 렌즈를 기준으로 프레임을 정렬했다.
- 왼쪽과 오른쪽 스프라이트는 항상 같은 프레임을 재생한다. 오른쪽은 대기와 거울 시전 중 알파 0.3이며, 시전 때 하늘빛이 더해진다. 그로기에 진입하면 오른쪽이 선명해지고 회복 때 다시 반투명해진다.
- `GameScene`을 Play Mode에서 실행한 뒤 Unity 메뉴 `Block Adventure > Mirror Boss Preview`에서 `Idle`, `Mirror`, `Staggered` 외형을 따로 검토할 수 있다.
- 실제 `GameScene`에 두 줄이 거의 완성된 판을 준비해 정상 시전, 예고, 배치, 파괴, 피해와 회복을 약 11초로 촬영했다. Unity Edit Mode 47개 통과, 기존 선택 실행 테스트 2개 제외. 기존 맵 시드와 휴식 이후 보스 연결, 반사와 실제 데이터의 분리, 피해 1.5배, 공격 2회 건너뛰기, 미파괴 상태에서의 만료를 확인했다.

<details>
<summary>거울 보스 이미지 생성 프롬프트</summary>

> Create ONE original boss sprite for Block Adventure, a dark fantasy pixel art dungeon puzzle RPG. Actual hard-edged limited palette pixel art with crisp square stepped clusters, like a finely rendered 128x128 retro hand-placed sprite, no gradients, no UI, no other objects, no backdrop, isolated on genuine transparent alpha. Entire centered silhouette with breathing room. A hovering mechanical mirror guardian, asymmetric elongated broken dark bronze and midnight-blue armored core packed around ONE bright elongated faceted teal eye offset slightly toward the left of image, with slim lilac magenta and warm copper highlights. Five thick sharply recognizable segmented metal tentacles curl out around and below it, like mechanical sea creature arms, alternating lengths, two curling toward image left (toward player), tips are small curved clamps. One fractured crescent of mirror glass is inset in the right side of the chassis. Dramatic readable cyan edge lighting and cream glints make both halves legible on dim backgrounds. Glints remain anchored to the silhouette, no floating particles, no shadow, no detached pixels outside silhouette. Nonhuman robot with no face, no sword, no legs, no text. Bold separation between tentacles, clear silhouette at a tiny size. Square overall canvas, art fills about 78 percent of the canvas and has equal padding left and right. It will later be split vertically at the exact center of the image, so place visually interesting mechanical structure on both sides, with at least three distinct cables on the left and at least two on the right.

</details>

<details>
<summary>거울 보스 동작 스프라이트 생성 프롬프트 (내장 ImageGen, 원화 참조)</summary>

> Use the reference as the exact character design for a hand-drawn pixel art game animation sprite sheet. OUTPUT A WIDE LANDSCAPE 3 COLUMNS by 2 ROWS sprite atlas, EXACTLY 6 isolated FULL-BODY instances with transparent background. Strict equal size cells, equal gutters, every instance centered on the exact respective cell center horizontally. Each sprite has width at most 82% and height at most 83% of its cell, never overlaps another cell. Same detailed retro RGB pixel art and bright left teal diamond eye, right cracked pale blue mirror, bronze and navy oval chassis, same five copper-clamp segmented cables and purple accents. Keep chassis size and center registered through all six panels (avoid whole sprite transformations), no changing camera, no border, no grid, no letters, no labels, no particles, no backdrop. The real pose change is in all the cables, drawn with sharply different bending each pose. Top left (1) IDLE: arms loose and hanging in relaxed S-curves, match reference. Top middle (2) WINDUP: all separated clamps curl up close to the shell, bent joints tucked near the core. Top right (3) CAST: two LEFT cables uncoil and extend in long nearly horizontal poses directly towards the LEFT like beams, open claws, the remaining arms spread right and downward in a braced shape. Bottom left (4) RECOIL: the extended claws whip backward and upward, asymmetrical cable arcs, the center eye remains facing camera. Bottom middle (5) STAGGER: every cable visibly collapses downward, upper claws drop below the lens center and hang slack, ends nearly touch the ground, the main mirror edge shows fully. Bottom right (6) RECOVERY: left upper and right upper cables visibly pulling back and lifting one at a time, lower cables still hanging loose. Transparency: all six full-body poses themselves fully opaque, with real transparent gaps between individual limbs. Exact same five cables and chassis across poses, genuine distinct silhouettes, avoid duplicate poses. Wide landscape atlas, even 3 by 2 placement of six sprites, side orthographic game view.

</details>

<details>
<summary>거울 보스 아이들 생성 프롬프트 (내장 ImageGen, 동작 시트 참조)</summary>

> Create a transparent pixel art sprite atlas in wide landscape 3 equal columns by 2 equal rows, 6 new animation cels of the SAME mirror guardian as the TOP LEFT reference cell. Only the top left reference pose defines the idle baseline. All SIX new cells depict a continuous subtle breathing loop while hovering with distinct limb drawings, no whole body tilting or scaling: the two upper clamps gently raise then sink, curl their pincers by a few pixels, each lower cable gently sways side to side with offset timing. From top-left to bottom-right the motion is successive; last cel returns near first for a seamless loop. Keep the bronze/navy oval body and the big glowing left teal diamond eye and pale white cracked mirror on right locked to precisely the exact same coordinates in each equal cell, identical body and size, same front view; movement in tendril joints only. Same 5 colorful segmented cables, same vivid bronze copper, cyan and violet, retro crisp detailed original pixel art style. Keep approx 10% margins and no neighboring overlaps. No attacks, no casting, no drastic limb movement. Transparent background, opaque foreground with true alpha, no shadows, no text, no additional effects and no grid lines.

</details>

---

## 관련 미완/TODO
- **넉백**: 강공격=넉백 의도지만 몹 `knockBack`이 Hit 재사용 + 위치 밀림 코드 없음. → 실제 위치 넉백(FxTuning 값, PivotActor 방식) 미구현.
- **협동 텔레그래프 타이밍**: 인텐트가 공격 턴에만 정해져 Devour/Convert 예고가 카운트다운 중 안 뜸(솔로는 미리 뜸). 서버가 다음 인텐트를 한 사이클 먼저 보내면 해결(프로토콜 확장).
- **로비 WebGL 한글 IME**는 기존 Unity 입력창에서 브라우저 입력으로 옮기는 작업이 남았다. 전투 채팅은 별도 브라우저 입력을 사용한다.
- 사운드/SFX/BGM, 밸런스 패스, 플레이 URL, 보스 크기·강공격 리롤 육안 튜닝.
