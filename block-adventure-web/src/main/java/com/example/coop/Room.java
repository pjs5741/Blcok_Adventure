package com.example.coop;

import com.fasterxml.jackson.databind.JsonNode;
import org.springframework.web.socket.WebSocketSession;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Random;

//--- 2026-07-03 협동 방(2인). 로비→방→방장 시작→[공유 맵]→방장이 노드 선택→[공유 전투]→맵 복귀 반복.
// 맵은 클라가 시드로 생성(서버는 시드만 관리). 방장이 mapSelect로 진행(몹HP 동봉), 참여자는 mapEmote로 의견.
// 전투는 턴마다 데미지 합산 + 인텐트 브로드캐스트. 몹 처치 시 battleEnd로 맵 복귀.
public class Room {

    //--- 2026-07-20 폴백용 기본 풀(구 클라 호환). 정상 흐름에선 방장이 몹별 풀(intentPool)을 전송하고 그걸 씀.
    //--- 2026-07-13 삼키기(Devour) 추가
    private static final String[] INTENTS = { "RowAttack", "RowAttack", "ConvertBlocks", "Blind", "Freeze", "TimeBomb", "Devour" };
    //--- 2026-07-20 솔로 Tuning.IntentCooldown(=3)과 동일: 특수 인텐트 재등장 쿨다운(픽 횟수)
    private static final int INTENT_COOLDOWN = 3;

    private final String id;
    private final WebSocketMessenger messenger;

    private final WebSocketSession[] players = new WebSocketSession[2]; // 0=방장, 1=참여자
    private final String[] shortIds = new String[2];
    private final boolean[] roomReady = new boolean[2];
    private final int[] roomCharacter = new int[2];
    private final boolean[] nodeReady = new boolean[2];   //--- 2026-07-07 현재 노드 완료(맵 복귀). 둘 다여야 다음 노드 진행
    private boolean started;      // 게임 시작(맵 단계 진입)

    // 맵/전투 상태
    private int mapSeed;
    private int currentNodeId = -1;
    private boolean inBattle;
    private int monsterHp, monsterMaxHp;
    private int monsterSeed;              // 몬스터 프로필 동기화 시드
    private int coopAttackInterval = 3;   // 공격 주기(방장이 전달)
    private int attackCountdown;
    private static final int SHIELD_PER_DELAY = 10;
    private int pendingIntentSeed;
    private String resolvedIntent = "None";
    private boolean awaitingPattern;
    private final boolean[] patternDone = new boolean[2];
    private final int[] eaten = new int[2], shields = new int[2], delays = new int[2];
    private final int[] gridWidth = {11, 11}, gridHeight = {21, 21};
    private int battleTurn;               // 현재 전투의 진행 턴
    //--- 2026-07-20 이 전투 몹의 인텐트 풀(방장 전송, 없으면 INTENTS 폴백) + 특수 인텐트 쿨다운 (솔로 PickIntent와 동일 규칙)
    private String[] battleIntents;
    private final Map<String, Integer> intentCooldown = new HashMap<>();
    //--- 2026-07-20 다음 공격에 쓸 인텐트를 한 사이클 미리 정해둠(예고/텔레그래프용). resolve마다 nextIntent로 전송.
    private String pendingIntent = "None";

    private final boolean[] turnReady = new boolean[2];
    private final int[] dmg = new int[2];
    private final int[] poisonDamage = new int[2], burnDamage = new int[2];
    private final JsonNode[] grid = new JsonNode[2];

    private final Random rng = new Random();

    public Room(String id, WebSocketSession host, String hostId, WebSocketMessenger messenger) {
        this.id = id;
        this.messenger = messenger;
        players[0] = host;
        shortIds[0] = hostId;
        send(0, obj("type", "roomJoined", "roomId", id, "youAreHost", true, "playerIndex", 0));
        sendRoomUpdate();
    }

    public String getId() { return id; }
    public String getHostId() { return shortIds[0]; }
    public boolean isStarted() { return started; }
    public boolean isFull() { return players[0] != null && players[1] != null; }
    public boolean isEmpty() { return players[0] == null && players[1] == null; }
    public int playerCount() { return (players[0] != null ? 1 : 0) + (players[1] != null ? 1 : 0); }

    public synchronized List<WebSocketSession> members() {
        List<WebSocketSession> result = new ArrayList<>(2);
        if (players[0] != null) result.add(players[0]);
        if (players[1] != null) result.add(players[1]);
        return result;
    }

    public void addGuest(WebSocketSession guest, String guestId) {
        players[1] = guest;
        roomCharacter[1] = 0;
        shortIds[1] = guestId;
        send(1, obj("type", "roomJoined", "roomId", id, "youAreHost", false, "playerIndex", 1));
        sendRoomUpdate();
    }

    public void setReady(WebSocketSession s, boolean ready) {
        setReady(s, ready, 0);
    }

    public synchronized void setReady(WebSocketSession s, boolean ready, int character) {
        int i = indexOf(s);
        if (i < 0 || started) return;
        roomReady[i] = ready;
        roomCharacter[i] = character >= 0 && character <= 2 ? character : 0;
        sendRoomUpdate();
    }

    public void chat(WebSocketSession s, String text) {
        if (text == null || text.isBlank()) return;
        int i = indexOf(s);
        if (i < 0) return;
        Map<String, Object> msg = obj("type", "roomChat", "from", shortIds[i], "text", text);
        send(0, msg); send(1, msg);
    }

    // 방장 시작 → 공유 시드 전달, 맵 단계로
    public synchronized void startByHost(WebSocketSession s) {
        if (indexOf(s) != 0 || started) return;
        if (!isFull() || !roomReady[0] || !roomReady[1]) return;
        started = true;
        mapSeed = rng.nextInt();
        for (int i = 0; i < 2; i++)
            send(i, obj("type", "gameStart", "seed", mapSeed, "playerIndex", i,
                    "partnerCharacter", roomCharacter[1 - i]));
    }

    // ---------- 맵 ----------
    // 방장이 다음 노드 선택(몹HP는 방장이 노드 타입 보고 계산해 동봉) → 전투 시작
    public synchronized void onMapSelect(WebSocketSession s, JsonNode node) {
        if (indexOf(s) != 0 || !started || inBattle) return;   // 방장만, 전투 중 아님
        //--- 2026-07-07 둘 다 현재 노드 완료(맵 복귀)해야 다음 진행. 아니면 방장에게 대기 알림.
        if (!(nodeReady[0] && nodeReady[1])) { send(0, obj("type", "waitPartnerNode")); return; }
        nodeReady[0] = nodeReady[1] = false;   // 새 노드 진입 → 둘 다 다시 완료해야 함
        currentNodeId = node.path("nodeId").asInt(-1);
        monsterSeed = node.path("monsterSeed").asInt(0);
        boolean isBattle = node.path("isBattle").asBoolean(true);
        if (isBattle) {
            monsterMaxHp = Math.max(1, node.path("monsterHp").asInt(600));
            monsterHp = monsterMaxHp;
            coopAttackInterval = Math.max(1, node.path("attackInterval").asInt(3));
            //--- 2026-07-20 몹별 인텐트 풀(방장이 MonsterRegistry에서 뽑아 전송, 솔로와 동일). 없으면 기본 INTENTS 폴백.
            JsonNode pool = node.path("intentPool");
            if (pool.isArray() && pool.size() > 0) {
                battleIntents = new String[pool.size()];
                for (int k = 0; k < pool.size(); k++) battleIntents[k] = pool.get(k).asText();
            } else {
                battleIntents = null;
            }
            intentCooldown.clear();
            pendingIntent = pickIntent();
            pendingIntentSeed = rng.nextInt();
            attackCountdown = coopAttackInterval;
            awaitingPattern = false;
            patternDone[0] = patternDone[1] = false;   //--- 2026-07-20 첫 공격 인텐트 미리 정함(전투 시작부터 예고 가능)
            inBattle = true;
            battleTurn = 0;
            turnReady[0] = turnReady[1] = false;
            dmg[0] = dmg[1] = 0;
            grid[0] = grid[1] = null;
        }
        // 전투/비전투 모두 goNode 전송 → 클라가 노드 타입 보고 씬(전투/상점/휴식/이벤트) 라우팅. 비전투면 턴 루프 없음.
        for (int i = 0; i < 2; i++)
            send(i, obj("type", "goNode", "nodeId", currentNodeId,
                    "monsterHp", monsterHp, "monsterMaxHp", monsterMaxHp, "monsterSeed", monsterSeed,
                    "attackCountdown", coopAttackInterval, "initialIntent", isBattle ? pendingIntent : "None",
                    "turnId", isBattle ? 1 : 0, "initialIntentSeed", pendingIntentSeed));
    }

    // 노드 완료(맵 복귀) 신호. 둘 다 완료되면 진행 가능 알림.
    public synchronized void onNodeDone(WebSocketSession s) {
        int i = indexOf(s);
        if (i < 0) return;
        nodeReady[i] = true;
        if (nodeReady[0] && nodeReady[1]) { send(0, obj("type", "advanceReady")); send(1, obj("type", "advanceReady")); }
    }

    // 참여자(또는 누구든) 노드 클릭 → 의견 이모트 브로드캐스트
    public synchronized void onMapEmote(WebSocketSession s, JsonNode node) {
        int i = indexOf(s);
        if (i < 0 || !started) return;
        Map<String, Object> msg = obj("type", "emote", "from", shortIds[i], "nodeId", node.path("nodeId").asInt(-1));
        send(0, msg); send(1, msg);
    }

    // ---------- 전투 턴 동기화 ----------
    public synchronized void onTurnReady(WebSocketSession s, JsonNode node) {
        int i = indexOf(s);
        if (i < 0 || !inBattle || node.path("nodeId").asInt(currentNodeId) != currentNodeId) return;
        int expectedTurn = battleTurn + 1;
        int submittedTurn = node.path("turnId").asInt(-1);
        if (submittedTurn != expectedTurn || awaitingPattern) {
            send(i, obj("type", "turnRejected", "turnId", submittedTurn, "expectedTurnId", expectedTurn));
            return;
        }
        if (turnReady[i]) return; // 같은 턴 중복 제출은 다음 턴 데미지로 넘어가지 않게 무시
        turnReady[i] = true;
        dmg[i] = Math.max(0, node.path("damage").asInt(0));
        poisonDamage[i] = Math.max(0, node.path("poisonDamage").asInt(0));
        grid[i] = node.get("grid");
        readGridSize(i, node);
        shields[i] = Math.max(0, node.path("shieldStacks").asInt(0));
        delays[i] = Math.max(0, node.path("attackDelay").asInt(0));
        if (turnReady[0] && turnReady[1]) resolve();
        else send(i, obj("type", "waitPartner"));
    }

    private void readGridSize(int i, JsonNode node) {
        gridWidth[i] = node.path("gridWidth").asInt(11);
        gridHeight[i] = node.path("gridHeight").asInt(21);
    }

    private boolean validGrid(JsonNode node) {
        int w = node.path("gridWidth").asInt(11), h = node.path("gridHeight").asInt(21);
        return w > 0 && h > 0 && w <= 64 && h <= 64
                && node.path("grid").isArray() && node.path("grid").size() == w * h;
    }

    public synchronized void onGrid(WebSocketSession s, JsonNode node) {
        int i = indexOf(s);
        if (i < 0 || !inBattle || node.path("nodeId").asInt(currentNodeId) != currentNodeId || !validGrid(node)) return;
        readGridSize(i, node);
        send(1 - i, obj("type", "grid", "nodeId", currentNodeId, "partnerGrid", node.get("grid"),
                "partnerGridWidth", gridWidth[i], "partnerGridHeight", gridHeight[i]));
    }

    // 양쪽의 실제 패턴 연출/판 변경이 끝나야 공유 성장과 다음 턴을 확정한다.
    public synchronized void onPatternDone(WebSocketSession s, JsonNode node) {
        int i = indexOf(s);
        if (i < 0 || !inBattle || !awaitingPattern || patternDone[i]
                || node.path("nodeId").asInt(-1) != currentNodeId
                || node.path("turnId").asInt(-1) != battleTurn || !validGrid(node)) return;
        patternDone[i] = true;
        eaten[i] = "Devour".equals(resolvedIntent) ? Math.max(0, Math.min(4096, node.path("devouredBlocks").asInt(0))) : 0;
        burnDamage[i] = "SelfCleanse".equals(resolvedIntent) ? 0 : Math.max(0, node.path("burnDamage").asInt(0));
        grid[i] = node.get("grid");
        readGridSize(i, node);
        if (!patternDone[0] || !patternDone[1]) return;
        awaitingPattern = false;
        monsterHp = (int) Math.max(0L, (long) monsterHp - burnDamage[0] - burnDamage[1]);
        boolean dead = monsterHp == 0;
        if (dead) inBattle = false;
        for (int player = 0; player < 2; player++) {
            if (dead) send(player, obj("type", "battleEnd", "nodeId", currentNodeId));
            send(player, obj("type", "patternComplete", "nodeId", currentNodeId, "turnId", battleTurn,
                    "monsterHp", monsterHp, "monsterDead", dead, "ownBurnDamage", burnDamage[player],
                    "partnerBurnDamage", burnDamage[1-player],
                    "devouredBlocks", eaten[0] + eaten[1], "partnerGrid", grid[1-player],
                    "partnerGridWidth", gridWidth[1-player], "partnerGridHeight", gridHeight[1-player]));
        }
    }

    //--- 2026-07-20 솔로 Monster.PickIntent와 동일 규칙: 몹별 풀에서 쿨다운 안 걸린 후보 중 랜덤(중복=RowAttack 가중치).
    // 픽 시점마다 쿨다운 1 감소, 특수 인텐트는 뽑히면 INTENT_COOLDOWN회 쿨다운. 후보 없으면 RowAttack 폴백.
    private String pickIntent() {
        String[] pool = (battleIntents != null && battleIntents.length > 0) ? battleIntents : INTENTS;
        for (Map.Entry<String, Integer> e : intentCooldown.entrySet())
            if (e.getValue() > 0) e.setValue(e.getValue() - 1);
        List<String> cand = new ArrayList<>();
        for (String it : pool)
            if (intentCooldown.getOrDefault(it, 0) <= 0) cand.add(it);
        String picked = cand.isEmpty() ? "RowAttack" : cand.get(rng.nextInt(cand.size()));
        if (!"RowAttack".equals(picked)) intentCooldown.put(picked, INTENT_COOLDOWN);
        return picked;
    }

    private void resolve() {
        long total = (long) dmg[0] + dmg[1];
        monsterHp = (int) Math.max(0L, (long) monsterHp - total);
        if (monsterHp > 0)
            monsterHp = (int) Math.max(0L, (long) monsterHp - poisonDamage[0] - poisonDamage[1]);
        else
            poisonDamage[0] = poisonDamage[1] = 0;
        boolean dead = monsterHp <= 0;

        battleTurn++;
        String fireIntent = "None";
        int fireSeed = pendingIntentSeed;
        int[] shieldSpent = new int[2];
        if (!dead) {
            for (int i = 0; i < 2; i++)
                shieldSpent[i] = shields[i] / SHIELD_PER_DELAY * SHIELD_PER_DELAY;
        }
        long shieldTurns = shieldSpent[0] / SHIELD_PER_DELAY + (long) shieldSpent[1] / SHIELD_PER_DELAY;
        attackCountdown = (int) Math.min(Integer.MAX_VALUE, (long) attackCountdown + delays[0] + delays[1] + shieldTurns - 1);
        if (!dead && attackCountdown <= 0) {
            fireIntent = pendingIntent;
            pendingIntent = pickIntent();
            pendingIntentSeed = rng.nextInt();
            attackCountdown = coopAttackInterval;
        }
        resolvedIntent = fireIntent;
        awaitingPattern = !dead;
        patternDone[0] = patternDone[1] = false;
        eaten[0] = eaten[1] = 0;
        burnDamage[0] = burnDamage[1] = 0;
        for (int i = 0; i < 2; i++) {
            Map<String, Object> msg = obj("type", "resolve", "monsterHp", monsterHp,
                    "monsterMaxHp", monsterMaxHp, "monsterDead", dead, "intent", fireIntent,
                    "nextIntent", pendingIntent,   //--- 2026-07-20 다음 공격 예고(클라 텔레그래프)
                    "ownDamage", dmg[i], "partnerDamage", dmg[1 - i],
                    "ownPoisonDamage", poisonDamage[i], "partnerPoisonDamage", poisonDamage[1-i], "attackCountdown", attackCountdown,
                    "turnId", battleTurn, "battleEnd", dead, "nodeId", currentNodeId,
                    "intentSeed", fireSeed, "nextIntentSeed", pendingIntentSeed, "shieldSpent", shieldSpent[i],
                    "partnerShieldSpent", shieldSpent[1-i],
                    "partnerGridWidth", gridWidth[1-i], "partnerGridHeight", gridHeight[1-i]);
            msg.put("partnerGrid", grid[1 - i]);
            send(i, msg);
        }
        turnReady[0] = turnReady[1] = false;
        dmg[0] = dmg[1] = 0;
        if (dead) {
            inBattle = false;
        }
    }

    public synchronized void close(WebSocketSession leaving) {
        if (indexOf(leaving) < 0) return;
        close(leaving, obj("type", "partnerLeft"));
    }

    private void close(WebSocketSession leaving, Map<String, Object> message) {
        for (int i = 0; i < players.length; i++) {
            if (players[i] != leaving) send(i, message);
            players[i] = null;
            shortIds[i] = null;
            roomReady[i] = false;
            nodeReady[i] = false;
            turnReady[i] = false;
            dmg[i] = 0;
            grid[i] = null;
        }
        inBattle = false;
        awaitingPattern = false;
        started = false;
    }

    // ---------- 유틸 ----------
    private int indexOf(WebSocketSession s) {
        return s == players[0] ? 0 : (s == players[1] ? 1 : -1);
    }

    private void sendRoomUpdate() {
        Map<String, Object> msg = obj("type", "roomUpdate",
                "host", shortIds[0], "guest", shortIds[1],
                "hostReady", roomReady[0], "guestReady", roomReady[1]);
        send(0, msg); send(1, msg);
    }

    private Map<String, Object> obj(Object... kv) {
        Map<String, Object> m = new LinkedHashMap<>();
        for (int k = 0; k + 1 < kv.length; k += 2) m.put(String.valueOf(kv[k]), kv[k + 1]);
        return m;
    }

    private void send(int i, Map<String, Object> msg) {
        WebSocketSession s = players[i];
        messenger.send(s, msg);
    }
}
