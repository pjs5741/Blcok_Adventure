package com.example.coop;

import com.fasterxml.jackson.databind.ObjectMapper;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.web.socket.CloseStatus;

import java.io.IOException;
import java.time.Duration;
import java.util.List;

import static org.assertj.core.api.Assertions.assertThat;
import static org.mockito.Mockito.verify;

class RoomManagerTest {
    private final ObjectMapper mapper = new ObjectMapper();
    private final RoomManager manager = new RoomManager(new WebSocketMessenger(mapper));
    private TestPlayer host;
    private TestPlayer guest;
    private long now = 1_000;

    @BeforeEach
    void connectPlayers() throws IOException {
        host = new TestPlayer("host");
        guest = new TestPlayer("guest");
        manager.register(host.session);
        manager.register(guest.session);
    }

    @Test
    void leavingPlayerClosesRoomAndReleasesPartnerToLobby() {
        joinSameRoom();

        send(host, "leaveRoom");

        assertThat(guest.messages("partnerLeft")).hasSize(1);
        assertThat(guest.messages("lobby")).isNotEmpty();

        send(guest, "createRoom");

        assertThat(guest.messages("roomJoined")).anySatisfy(message -> {
            assertThat(message.path("roomId").asText()).isEqualTo("P2");
            assertThat(message.path("youAreHost").asBoolean()).isTrue();
        });
    }

    @Test
    void healthyPlayersCanWaitLongerThanFiveMinutesForATurn() {
        startBattle();
        send(host, "turnReady", "turnId", 1, "damage", 10);

        // 6분 동안 양쪽은 연결을 유지하고, 참여자는 아직 블록을 놓지 않는다.
        for (int heartbeat = 0; heartbeat < 24; heartbeat++) {
            now += Duration.ofSeconds(15).toMillis();
            send(host, "ping");
            send(guest, "ping");
            manager.expireInactiveSessions(now);
        }

        assertThat(host.messages("resolve")).isEmpty();
        assertThat(host.messages("partnerLeft")).isEmpty();
        assertThat(guest.messages("sessionEnded")).isEmpty();

        send(guest, "turnReady", "turnId", 1, "damage", 20);

        assertThat(host.messages("resolve")).singleElement()
                .satisfies(message -> assertThat(message.path("monsterHp").asInt()).isEqualTo(70));
    }

    @Test
    void missingHeartbeatExpiresAtFiveMinutesAndEndsBothPlayersSession() throws IOException {
        startBattle();
        send(guest, "ping");
        now += Duration.ofMinutes(5).toMillis() - 1;
        send(host, "ping");

        manager.expireInactiveSessions(now);

        assertThat(guest.messages("sessionEnded")).isEmpty();
        manager.expireInactiveSessions(++now);

        assertThat(guest.messages("sessionEnded")).singleElement()
                .satisfies(message -> assertThat(message.path("reason").asText()).isEqualTo("heartbeatTimeout"));
        assertThat(host.messages("partnerLeft")).hasSize(1);
        verify(guest.session).close(CloseStatus.GOING_AWAY);

        manager.expireInactiveSessions(++now);
        send(host, "createRoom");
        assertThat(host.messages("roomJoined")).hasSize(1);
        assertThat(host.messages("partnerLeft")).hasSize(1);
    }

    @Test
    void ordinaryMessagesAlsoKeepConnectionAlive() {
        startBattle();
        send(host, "ping");
        send(guest, "ping");
        now += Duration.ofMinutes(4).toMillis();
        send(host, "grid", "grid", List.of());
        send(guest, "grid", "grid", List.of());

        now += Duration.ofMinutes(1).toMillis();
        manager.expireInactiveSessions(now);

        assertThat(host.messages("sessionEnded")).isEmpty();
        assertThat(guest.messages("sessionEnded")).isEmpty();
    }

    private void startBattle() {
        joinSameRoom();
        send(host, "ready", "ready", true);
        send(guest, "ready", "ready", true);
        send(host, "startGame");
        send(host, "nodeDone");
        send(guest, "nodeDone");
        send(host, "mapSelect", "nodeId", 1, "isBattle", true, "monsterHp", 100);
        host.clearMessages();
        guest.clearMessages();
    }

    private void joinSameRoom() {
        send(host, "createRoom");
        send(guest, "joinRoom", "roomId", "P1");
    }

    private void send(TestPlayer player, String type, Object... fields) {
        var message = mapper.createObjectNode().put("type", type);
        for (int i = 0; i < fields.length; i += 2)
            message.set((String) fields[i], mapper.valueToTree(fields[i + 1]));
        manager.handle(player.session, message, now);
    }
}
