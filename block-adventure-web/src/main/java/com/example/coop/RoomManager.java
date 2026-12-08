package com.example.coop;

import com.fasterxml.jackson.databind.JsonNode;
import org.springframework.stereotype.Component;
import org.springframework.scheduling.annotation.Scheduled;
import org.springframework.web.socket.WebSocketSession;
import org.springframework.web.socket.CloseStatus;

import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.atomic.AtomicInteger;
import java.time.Duration;
import java.io.IOException;

//--- 2026-07-03 로비 매니저. 연결=로비 등록. 방 목록/생성/참가/퇴장 + 로비 채팅. 방/전투는 Room이 담당.
@Component
public class RoomManager {

    private static final long HEARTBEAT_TIMEOUT_MS = Duration.ofMinutes(5).toMillis();

    private final WebSocketMessenger messenger;
    private final AtomicInteger counter = new AtomicInteger(1);
    private final Object lock = new Object();

    private final Map<String, WebSocketSession> sessions = new ConcurrentHashMap<>(); // sessionId -> session
    private final Map<String, String> shortIds = new ConcurrentHashMap<>();            // sessionId -> 표시용 짧은 ID
    private final Map<String, Room> rooms = new ConcurrentHashMap<>();                 // roomId -> Room
    private final Map<String, Room> roomBySession = new ConcurrentHashMap<>();          // sessionId -> Room
    private final Map<String, Long> lastSeen = new ConcurrentHashMap<>();

    public RoomManager(WebSocketMessenger messenger) {
        this.messenger = messenger;
    }

    // 연결 수립(afterConnectionEstablished) 시 로비 등록 — 클라의 전송 타이밍과 무관
    public void register(WebSocketSession s) {
        sessions.put(s.getId(), s);
        lastSeen.put(s.getId(), System.currentTimeMillis());
        String sid = "P" + counter.getAndIncrement();
        shortIds.put(s.getId(), sid);
        send(s, obj("type", "hello", "id", sid));
        sendLobby(s);
    }

    public void unregister(WebSocketSession s) {
        synchronized (lock) {
            sessions.remove(s.getId());
            lastSeen.remove(s.getId());
            shortIds.remove(s.getId());
            closeRoomFor(s);
        }
        broadcastLobby();
    }

    public void handle(WebSocketSession s, JsonNode node) {
        handle(s, node, System.currentTimeMillis());
    }

    void handle(WebSocketSession s, JsonNode node, long now) {
        synchronized (lock) {
            if (!sessions.containsKey(s.getId())) return;
            lastSeen.put(s.getId(), now);
            dispatch(s, node);
        }
    }

    private void dispatch(WebSocketSession s, JsonNode node) {
        String type = node.path("type").asText("");
        switch (type) {
            case "ping"       -> send(s, obj("type", "pong"));
            case "createRoom" -> createRoom(s);
            case "joinRoom"   -> joinRoom(s, node.path("roomId").asText(""));
            case "leaveRoom"  -> leaveRoom(s);
            case "lobbyChat"  -> lobbyChat(s, node.path("text").asText(""));
            case "requestLobby" -> sendLobby(s);
            case "roomChat"   -> withRoom(s, r -> r.chat(s, node.path("text").asText("")));
            case "ready"      -> withRoom(s, r -> r.setReady(s, node.path("ready").asBoolean(false), node.path("character").asInt(0)));
            case "startGame"  -> withRoom(s, r -> r.startByHost(s));
            case "mapSelect"  -> withRoom(s, r -> r.onMapSelect(s, node));   // 방장 노드 선택
            case "mapEmote"   -> withRoom(s, r -> r.onMapEmote(s, node));    // 참여자 의견
            case "nodeDone"   -> withRoom(s, r -> r.onNodeDone(s));          // 노드 완료(맵 복귀)
            case "turnReady"  -> withRoom(s, r -> r.onTurnReady(s, node));
            case "patternDone" -> withRoom(s, r -> r.onPatternDone(s, node));
            case "grid"       -> withRoom(s, r -> r.onGrid(s, node));
            default -> { /* 무시 */ }
        }
    }

    // ---------- 방 ----------
    private void createRoom(WebSocketSession s) {
        synchronized (lock) {
            if (roomBySession.containsKey(s.getId())) return;
            String id = shortIds.get(s.getId());   // 방 ID = 방장 표시 ID
            Room r = new Room(id, s, id, messenger);
            rooms.put(id, r);
            roomBySession.put(s.getId(), r);
        }
        broadcastLobby();
    }

    private void joinRoom(WebSocketSession s, String roomId) {
        synchronized (lock) {
            if (roomBySession.containsKey(s.getId())) return;
            Room r = rooms.get(roomId);
            if (r == null || r.isFull()) { send(s, obj("type", "joinFail")); return; }
            r.addGuest(s, shortIds.get(s.getId()));
            roomBySession.put(s.getId(), r);
        }
        broadcastLobby();
    }

    private void leaveRoom(WebSocketSession s) {
        synchronized (lock) {
            closeRoomFor(s);
        }
        sendLobby(s);
        broadcastLobby();
    }

    private void withRoom(WebSocketSession s, java.util.function.Consumer<Room> action) {
        synchronized (lock) {
            Room room = roomBySession.get(s.getId());
            if (room == null) return;
            action.accept(room);
        }
    }

    private void closeRoomFor(WebSocketSession leaving) {
        Room room = roomBySession.get(leaving.getId());
        if (room == null) return;

        removeRoom(room);
        room.close(leaving);
    }

    @Scheduled(fixedDelay = 1000)
    public void expireInactiveSessions() {
        expireInactiveSessions(System.currentTimeMillis());
    }

    void expireInactiveSessions(long now) {
        synchronized (lock) {
            for (WebSocketSession session : new ArrayList<>(sessions.values())) {
                Long seen = lastSeen.get(session.getId());
                if (seen == null || now - seen < HEARTBEAT_TIMEOUT_MS) continue;
                send(session, obj("type", "sessionEnded", "reason", "heartbeatTimeout"));
                unregister(session);
                try {
                    session.close(CloseStatus.GOING_AWAY);
                } catch (IOException ignored) {
                    // 방과 세션은 이미 제거했다. 소켓이 먼저 닫혔어도 정리는 완료된다.
                }
            }
        }
    }

    private void removeRoom(Room room) {
        for (WebSocketSession member : room.members()) roomBySession.remove(member.getId(), room);
        rooms.remove(room.getId(), room);
    }

    // ---------- 로비 채팅 ----------
    private void lobbyChat(WebSocketSession s, String text) {
        if (text == null || text.isBlank()) return;
        Map<String, Object> msg = obj("type", "lobbyChat", "from", shortIds.get(s.getId()), "text", text);
        for (WebSocketSession p : sessions.values()) send(p, msg);
    }

    // ---------- 로비 상태 ----------
    private List<Map<String, Object>> roomList() {
        List<Map<String, Object>> list = new ArrayList<>();
        for (Room r : rooms.values())
            list.add(obj("id", r.getId(), "host", r.getHostId(), "count", r.playerCount(), "started", r.isStarted()));
        return list;
    }

    private void sendLobby(WebSocketSession s) {
        Map<String, Object> msg = new LinkedHashMap<>();
        msg.put("type", "lobby");
        msg.put("rooms", roomList());
        send(s, msg);
    }

    private void broadcastLobby() {
        // 방에 안 들어간 세션에게만 로비 목록 갱신
        List<Map<String, Object>> list = roomList();
        for (Map.Entry<String, WebSocketSession> e : sessions.entrySet()) {
            if (roomBySession.containsKey(e.getKey())) continue;
            Map<String, Object> msg = new LinkedHashMap<>();
            msg.put("type", "lobby");
            msg.put("rooms", list);
            send(e.getValue(), msg);
        }
    }

    // ---------- 유틸 ----------
    private Map<String, Object> obj(Object... kv) {
        Map<String, Object> m = new LinkedHashMap<>();
        for (int i = 0; i + 1 < kv.length; i += 2) m.put(String.valueOf(kv[i]), kv[i + 1]);
        return m;
    }

    void sendError(WebSocketSession session, String code) {
        send(session, obj("type", "error", "code", code));
    }

    private void send(WebSocketSession s, Map<String, Object> msg) {
        messenger.send(s, msg);
    }
}
