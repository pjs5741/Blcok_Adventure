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

## 몬스터 도감과 전투 아이콘

- 타이틀과 맵의 `몬스터 도감`에서 펼친 책을 연다. 왼쪽 페이지는 몬스터 이름과 초상화, 오른쪽은 선택한 패턴의 효과와 대응법이다. 아래 몬스터 탭과 인텐트 아이콘으로 넘기며, 거울은 실제 판과 반사된 판을 나란히 보여준다.
- 몬스터는 처음 만났을 때, 패턴은 해당 몬스터가 전투에서 실제로 사용했을 때 기록한다. 도감 기록은 현재 런의 세이브와 별개인 로컬 `PlayerPrefs`에 저장한다.
- 인텐트와 상태 아이콘에 같은 축소 필터, 밉맵, 압축 설정을 적용했다. 디스펠, 좌·우 중력, 거울, 판 회전, 정화의 그림을 다시 만들었다. 도감에서도 전투 HUD와 같은 인텐트 스프라이트를 불러온다.

<details>
<summary>도감 책과 인텐트 아이콘 생성 프롬프트 (내장 ImageGen)</summary>

> A single flat game UI background asset: a wide horizontal OPEN medieval bestiary book, seen straight from above in symmetrical orthographic plan view, on a fully transparent background. Book fills almost entire 3:2 landscape image, only 3% outer transparent margin. Two very large nearly rectangular blank warm pale parchment pages filling the spread, faded texture extremely subtle and uniform across both inside surfaces so dark black-brown Korean text at small sizes is perfectly legible when placed by UI later. Straight center gutter and thin bevel, restrained dark umber leather binding and narrow antique brass corner caps at the FOUR far outer corners only. Fine painterly pixel-art-inspired dungeon RPG material rendering with a warm muted gold edge, no exaggerated texture. Make both blank writing surfaces symmetrical, flat and as large as physically possible with the ornament strictly outside their safe areas. Absolutely no written text, letters, illustrations, marks, grid, title, UI buttons, bookmarks, tabs, hands or surrounding scenery. Genuine transparent alpha outside the book.

> Six cohesive original pixel art ability icon glyphs, asset sheet for a dark dungeon puzzle RPG. Exactly 3 equal columns by 2 equal rows with very large clear transparent gutters and each independent icon centered in its cell, none touch borders. Genuine transparent background and gaps, no matte, no shadows outside the silhouettes, no panels, no text or letters. Hard deliberate 32-pixel-style stair steps in chunky crisp pixel clusters, clear dark outlines with rim highlights and strongly readable at tiny HUD sizes, brightly colored. Similar scale and optical weight across rows. Top left: blue shield SPLIT into two visibly separated blue shards with a bright purple vertical lightning crack for dispel. Top middle: three ash gray stone blocks with a prominent cyan arrow pointing LEFT, exclusively left, for left gravity. Top right: matching three ash gray stone blocks with prominent cyan arrow pointing RIGHT, exclusively right, for right gravity. Bottom left: slightly tilted upright oval pale blue hand mirror in bronze frame with a distinct split and diamond white glint, read clearly as one mirror. Bottom middle: a tilted stone square board with four interior tile squares and two red orange circular arrows wrapped around it for rotate board. Bottom right: a single bright green and gold four pointed cleansing sparkle with two tiny integrated stars, recognizable green cleansing magic. Draw six clean isolated silhouettes with no extra decorative elements, no scattered random pixels, no soft gradients, simple silhouettes. Canvas has a perfectly regular three by two layout.

</details>

### 전투 캐릭터 도트와 거울 도감 그림

- 슬라임의 넓고 단순한 명암을 기준으로 플레이어, 슬라임, 좀비, 골렘, 1탄 보스, 거울 수호자의 도트를 다시 제작했다. 기존 스프라이트 스트립의 셀 수, 파일 GUID, 클립 길이와 상태를 유지했다. 공격 자세는 캐릭터에 맞춰 별도 프레임을 배치했다.
- 거울 수호자는 좌우 알파와 6프레임 대기 루프를 유지하며 본체와 촉수 외곽을 정리했다. 도감 초상도 새 대기 프레임을 사용한다.
- 거울 패턴 예시는 실제 플레이의 색과 효과 아이콘으로 그린 11칸짜리 판 두 개로 바꿨다. 왼쪽은 실제 배치, 오른쪽은 중앙 열을 유지하고 오른쪽 5열만 왼쪽 5열을 반사한 상태다.

<details>
<summary>캐릭터 도트 생성 프롬프트 (내장 ImageGen, 기존 스프라이트 참조)</summary>

**1탄 보스**

> Create a PRODUCTION pixel art character KEYFRAME ATLAS for an original 2D dungeon game. Reference image is a style and character lineup: far left slime shows the clean flat-color cluster style we need; CENTER dark armored horned knight is the ONLY subject to redraw; far right robot is irrelevant. Design the knight as clean low-res pixel art at genuine 48x48 pixel density: large flat color clusters, 3 clear tones per material, sharp binary stair step silhouettes, broad readable helmet/chest/shin shapes, simple directional lighting. Use dark slate/navy armor with bright muted pale steel face plate, two pale horn tips, deep red cape with one broad crimson accent, plain copper hilt and broad dark steel sword with one ember-red groove. No noise, no dithering, no speckles, no paint texture, no gradients, no isolated detail pixels inside body. Preserve original horned knight with cape and oversized sword, face to SCREEN RIGHT always (except briefly turns torso away when winding kick), one sword held securely in his own LEFT gauntlet throughout. Exactly 4 columns x 3 rows of equal cells in a 4:3 landscape image. Every pose isolated fully visible with transparent padding, feet and body size registered precisely through frames, upright frames same head height, same helmet, same sword. True transparent alpha, no backgrounds, no shadows, no effects, no labels. Read row-major: ROW 1: (1) grounded idle, sword down toward right; (2) subtle relaxed idle breath, sword tip a little down and cape moving; (3) thrust wind-up, weight shifted left onto rear foot, left gauntlet pulls sword back at waist; (4) full thrust extending sword horizontally to SCREEN RIGHT, clear front foot lunge, left gauntlet in line with blade. ROW 2: (5) thrust retract, sword halfway pulled back, torso still forward; (6) turning kick wind-up, looking over shoulder, knee tucked and sword DOWN toward left; (7) back-facing turning kick at full extension with RIGHT BOOT extended straight to SCREEN RIGHT at waist height, left gauntlet visibly grips sword hanging down away from kicking leg; (8) kick recovery, pull knee in and sword down, one grounded foot. ROW 3: (9) cast, upright, raises open right gauntlet, sword still in left pointed down; (10) recoil, crouches and leans left, blade dips; (11) death fall to one knee, sword touching floor, head droops; (12) death slumped seated near floor on left hip, sword laid flat in front, preserve horned helmet and red cape. 12 cells, clean transparent separation. Character height consistent within rows, visual weight in silhouette like the slime reference.

**거울 수호자**

> A game-ready 12-frame pixel art atlas of the mirror robot shown at the FAR RIGHT of the attached reference. Ignore other subjects except the far left slime as the simplicity benchmark. Redraw the mechanical guardian much cleaner: genuine 40x40 low-detail pixel art, broad flat pixel clusters, 2 or 3 shades per color, no dithering, no speckles, no thin copper line filigree. Simplify to a dark midnight navy oval mechanical chassis, one big teal eye on left side, one big icy cracked blue mirror plate on right side, warm bronze outer rim, FIVE clearly distinct thick short jointed mechanical tentacles with chunky claws. Preserve left-eye/right-mirror symmetry split in the current asset. Chassis stays fixed centered exactly in all cels, no orbit, no zoom, only tentacles change. Landscape sheet 4 equally spaced columns by 3 equally spaced rows with 12 full clean isolated cels, every cel centered, wide transparent gutters, genuine fully transparent backdrop, no shadow or ornaments outside the silhouette, no text. Row-major sequence: 1 resting five loose drooping claws; 2 windup all claws curl in tight; 3 cast two left arms stretch directly horizontally to screen LEFT, clamps open; 4 recoil left two arms swing up; 5 stagger all arms dangle with no strength; 6 recovery top arms lift first. Frames 7 to 12 a six-frame idle loop, matching frame 1 with gently swaying and curling arms only; upper claws rise little by little then sink smoothly and lower ends drift in counter-motion, minimal variation. Match chassis and color exactly between all 12 cels. No duplicate figure within any cell.

**슬라임**

> Draw a clean 2D pixel sprite reference atlas of the tiny olive-green smiling SLIME at far left of the attached lineup. That slime is already the right style; preserve its EXACT recognizable tiny cheerful olive-green silhouette, 2 black eyes and simple smile, low round body, subtle earthy green highlight and near-black clean outline. Add no neon effects or texture. Genuine extremely simple 24-pixel style, just three solid green clusters, crisp stair-stepped shape like the attachment, absolutely no dithering or speckles or outlines outside connected body. Exactly 3 equally sized columns by 2 equally sized rows, 6 isolated registered poses with ample genuine transparent gutters, centered and same baseline at bottom. Row-major: 1 idle rounded subtle smile, 2 idle soft squash a little wider, 3 whole slime springs slightly forward right in attack with eyes determined and rear compressed, 4 slime opens one big round mouth facing right to devour then presses flat against floor, 5 shallow recoil squashed back with pained closed eyes, 6 puddle flattened to ground with face gone. No text, shadows, gradients, or other objects.

**좀비**

> Match the genuinely clean low-res style of the left slime in reference, broad flat color clusters and three shades per material, no gradients, no dithering, no tiny noisy detail, bright readable outline on a dark dungeon background. Transparent sprite atlas, exactly 3 evenly spaced columns by 2 rows with each full figure centered and transparent gutters; all poses facing screen RIGHT, identical proportions, scale, palette, pixel density and baseline. Genuine hard-edged 40-pixel character art, no canvas artifacts or cast shadows. Six pose cells row-major and no captions. Redraw ONLY the second character from left, a hunched undead zombie with battered deep violet tunic, broad charcoal outline, olive-gray skin and one luminous pale amber eye, bare clawed hands, no weapon; keep readable asymmetrical stance. Pose 1 idle crouch reaching right; pose 2 subtle idle breathing shift; pose 3 a low reaching right swipe; pose 4 raises both arms and conjures with open palm facing right, no magic effect; pose 5 gets hit, recoils left hunching lower; pose 6 slumped kneeling on floor with the arms fallen.

**골렘**

> Match the genuinely clean low-res style of the left slime in reference, broad flat color clusters and three shades per material, no gradients, no dithering, no tiny noisy detail, bright readable outline on a dark dungeon background. Transparent sprite atlas, exactly 3 evenly spaced columns by 2 rows with each full figure centered and transparent gutters; all poses facing screen RIGHT, identical proportions, scale, palette, pixel density and baseline. Genuine hard-edged 40-pixel character art, no canvas artifacts or cast shadows. Six pose cells row-major and no captions. Redraw ONLY the third character from left, a squat massive bronze sandstone golem with large connected rocky slabs, wide fists and an icy turquoise core and eye, two distinct sturdy feet; use chunky warm rock tones. Pose 1 grounded idle, near fist lowered; pose 2 subtly shifts near shoulder but retains floor line; pose 3 punches strongly to the right with a big extended front fist; pose 4 raises both rocky hands, core visible; pose 5 leans back and crouches after being hit; pose 6 collapses into several big connected chest-shaped rocks on the floor with a dim core.

**플레이어**

> Match the genuinely clean low-res style of the left slime in reference, broad flat color clusters and three shades per material, no gradients, no dithering, no tiny noisy detail, bright readable outline on a dark dungeon background. Transparent sprite atlas, exactly 3 evenly spaced columns by 2 rows with each full figure centered and transparent gutters; all poses facing screen RIGHT, identical proportions, scale, palette, pixel density and baseline. Genuine hard-edged 40-pixel character art, no canvas artifacts or cast shadows. Six pose cells row-major and no captions. Redraw ONLY the far right character, the teal-hood adventurer with small round skin-colored face, brown boots, teal hood and cape, one short silver sword with copper hilt. Preserve cute small chibi adventurer look and right facing profile, a clean clear hood outline and eye, broad teal with restrained light turquoise highlight. Pose 1 idle guard sword low to right; pose 2 breathing idle with cape moving slightly; pose 3 sword slash forward, blade extended right at waist; pose 4 bold heavy overhead cut with sword swung diagonally down in front, front foot planted, no FX; pose 5 leans back in hit reaction with sword low; pose 6 one airborne jump with tucked knees, blade stays in hand. Keep the same teal hood, silhouette and colors in all poses.

**플레이어 공격 및 점프**

> Create one clean 3x3 sprite atlas of the EXACT turquoise hooded adventurer in the supplied art. Reuse exact palette, proportions, black outline, right facing profile, one sword, same body scale and same grounded foot line. Wide gutters, completely transparent, no effects or backdrop, exactly nine cells, each full character. Top row: 1 basic swing wind-up with sword drawn back at waist; 2 sword sweeps forward diagonally across chest; 3 blade finishes horizontal forward and arm fully extended, lunge forward. Middle row: 4 takes a strong step back and holds sword upright behind head; 5 heavy swing midstroke, extended sword across head diagonally upper-right; 6 heavy swing follow-through with sword sharply down-right near ground, forward knee bent. Bottom row: 7 lowers into jump crouch close to ground maintaining the sword guard; 8 jumps with knees bent feet up, cape trailing; 9 lands on one foot with other out and recovers sword guard. Exact coherent colored chunky pixel art, genuine transparent background. Position every cell on even grid, keep the same origin, same costume and lighting.

</details>

### 전투 배경

- 전투 장면에 [폐허가 된 석조 던전](Assets/Resources/UI/SceneBackgrounds/BattleDungeon-v2.png)을 적용했다. 480×270 텍스처를 포인트 필터로 확대하며, 중앙 벽과 캐릭터 뒤의 명암을 낮춰 보드와 동작이 먼저 보이게 했다.
- 같은 플레이어와 1탄 보스 상태에서 이전 배경과 새 배경을 비교 촬영했다. 맵 배경은 전투 화면과 별도의 리소스를 사용한다.

<details>
<summary>전투 배경 생성 프롬프트 (내장 ImageGen)</summary>

> Widescreen 16:9 opaque pixel-art RPG combat background, empty ruined subterranean fortress. A restrained, mature dark-fantasy mood, small number of well-shaped stone blocks with hand-placed pixel edges, front-facing side-view with ground along the lower quarter. Visual anchors: tall weathered broken sandstone-and-slate pillars at far left and far right in different states of ruin; just one distinctive narrow dark doorway in the background a little off-center, opening to teal darkness; one small amber lantern in a side alcove near outer right edge. A blue-gray chipped flagstone foreground with large rectangular slabs viewed at a shallow angle, restrained browns and cool blue highlights. Give the stone shapes enough variation and asymmetry to feel built, but keep the central 40 percent of the image and both lower side actor positions low contrast, dark midtones. About a 384x216 original pixel-canvas sensibility, chunky but delicately arranged graphic shadows, limited coherent palette, clearly hard edges, no visible seams of tiled repetition. Resist photorealism, painterly gradients and tight dithering. No saturated cartoon colors, no bloom, no floating embers, no vignette border, no characters, no board, no props covering the floors, no UI, no captions. Full bleed.

</details>

### 방패 발동과 방어 모션

- 방패는 플레이어 턴의 매칭이 끝난 뒤 현재 스택의 10개 묶음마다 공격 카운트다운을 1턴 미룬다. 공격 예정 턴 전에도 적용한다. 10개 미만의 잔여 스택은 다음 턴으로 넘긴다.
- 새 `Player_Guard` 클립의 방패를 앞으로 드는 시점에 스택을 차감하고 적 인텐트를 올린다. 플레이어에게 소모된 스택 수를, 적에게 늘어난 턴 수를 표시한다.
- 협동은 해석 시점에 서버가 각 플레이어의 소모량과 최종 카운트다운을 확정한다. 양쪽이 발동하면 두 캐릭터 모두 방어 모션을 재생하고 적의 지연이 합산된다.

<details>
<summary>플레이어 방어 스프라이트 생성 프롬프트 (내장 ImageGen)</summary>

> Create one transparent sprite sheet keyed from exactly the supplied teal-hood pixel hero. Same pixel density, colors, brown boots, head and cape, faces SCREEN RIGHT. Single sword remains in far hand pointing low. Add a simple bright blue medium shield in near hand only in the middle poses, large dark cobalt center with just one cyan edge. Sheet is exactly 3 evenly spaced columns by 2 rows. Full character centered with large transparent gutters, consistent size and foot row. Hand-placed crisp pixel art, black clean outline, limited palette, no smoothing, no background, no labels, no shadows. Animate pulling shield up then stepping into a firm braced guard, not getting hit and not attacking. Six clearly distinct poses in row-major order: 1 crouches briefly with hand low and begins raising shield; 2 pulls shield to mid-chest, right-facing boots spread and front knee bent; 3 hard braced full shield directly toward the right, body leans forward behind shield; 4 held block, torso pushes shield subtly forward, broad readable shield shape; 5 straightens knee and starts lowering the shield; 6 recovers to idle stance with sword low and shield lowered. No glow, no lightning, no hit sparks; only character and handheld shield. True transparent alpha. All six poses share the same original adventurer costume exactly.

</details>

### 전투 플레이테스트 반영

- 솔로 1보스는 첫 행동에 판을 눕힌다. 플레이어가 블록을 5번 놓는 동안 보스는 대기한다. 가로줄 2개를 지우면 즉시 판이 서고 보스는 2턴 동안 그로기에 빠져 1.5배 피해를 받는다. 제한 시간에 실패하면 원복 이후 광폭화한다.
- 판이 서 있을 때 보스 쪽 오른쪽에 회색 블록 두 줄이 생긴다. 두 줄이 판과 함께 돌고 나서 아래로 쏟아진다. 기존 블록을 그대로 두고, 위쪽 진입로가 열린 두 구멍을 고른다. 위아래 줄의 구멍은 서로 다른 열에 배치해 위에서부터 공략할 수 있게 했다. 플레이어가 놓은 블록의 매칭만 목표에 반영하고, 남은 도전용 회색 칸은 원복 전에 거둔다. 회전 중 시한폭탄 카운트다운은 멈춘다.
- 보스가 눕힌 판에서 죽으면 원복·낙하를 완료한 뒤 보상을 열고 11×21 보드로 저장한다. 예전 21×11 저장도 원래 좌표로 복구한다. 휴식에서 고른 줄을 지우면 위쪽 행만 한 줄씩 내린다.
- 슬라임은 시작 보드가 비면 아래 중앙을 포식 대상으로 예고한다. 빙결 표시와 블록 툴팁에서 남은 턴과 줄 제거 규칙을 안내한다. 시한폭탄은 스택 맨 위에 설치한다. 회전만으로 폭탄이 든 줄은 해체되지 않으며, 배치나 일반 폭탄으로 해체할 때 표시한다. 폭탄이 전투가 끝날 때 남아 있으면 회색 칸으로 넘긴다.
- 직접 피해가 없는 매칭에서는 플레이어 공격 모션을 생략한다. 일반 공격과 강공격은 공격 준비 프레임을 반복하던 구간을 대기 자세로 교체했다.

## 관련 미완/TODO
- **넉백**: 강공격=넉백 의도지만 몹 `knockBack`이 Hit 재사용 + 위치 밀림 코드 없음. → 실제 위치 넉백(FxTuning 값, PivotActor 방식) 미구현.
- **협동 텔레그래프 타이밍**: 인텐트가 공격 턴에만 정해져 Devour/Convert 예고가 카운트다운 중 안 뜸(솔로는 미리 뜸). 서버가 다음 인텐트를 한 사이클 먼저 보내면 해결(프로토콜 확장).
- **로비 WebGL 한글 IME**는 기존 Unity 입력창에서 브라우저 입력으로 옮기는 작업이 남았다. 전투 채팅은 별도 브라우저 입력을 사용한다.
- 사운드/SFX/BGM, 밸런스 패스, 플레이 URL, 보스 크기·강공격 리롤 육안 튜닝.
