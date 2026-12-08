package com.example.coop;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.junit.jupiter.api.AfterEach;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.io.IOException;
import java.util.List;

import static org.assertj.core.api.Assertions.assertThat;

class RoomTest {
    private final ObjectMapper mapper = new ObjectMapper();
    private TestPlayer host;
    private TestPlayer guest;
    private Room room;

    @BeforeEach
    void preparePlayersAndMap() throws IOException {
        host = new TestPlayer("host");
        guest = new TestPlayer("guest");
        room = new Room("P1", host.session, "P1", new WebSocketMessenger(mapper));
        room.addGuest(guest.session, "P2");
        room.setReady(host.session, true, 1);
        room.setReady(guest.session, true, 2);
        room.startByHost(host.session);
        room.onNodeDone(host.session);
        room.onNodeDone(guest.session);
    }

    @AfterEach
    void closeRoom() {
        room.close(host.session);
    }

    @Test
    void gameStartSendsTheOtherPlayersSelectedCharacter() {
        assertThat(host.messages("gameStart")).singleElement()
                .satisfies(message -> assertThat(message.path("partnerCharacter").asInt()).isEqualTo(2));
        assertThat(guest.messages("gameStart")).singleElement()
                .satisfies(message -> assertThat(message.path("partnerCharacter").asInt()).isEqualTo(1));
    }

    @Test
    void negativeDamageCannotHealMonster() {
        startBattle(100);

        submitDamage(host, 1, -50);
        submitDamage(guest, 1, 0);

        assertThat(host.messages("resolve")).singleElement()
                .satisfies(message -> assertThat(message.path("monsterHp").asInt()).isEqualTo(100));
    }

    @Test
    void overflowingCombinedDamageStillKillsMonster() {
        startBattle(100);

        submitDamage(host, 1, Integer.MAX_VALUE);
        submitDamage(guest, 1, Integer.MAX_VALUE);

        assertThat(host.messages("resolve")).singleElement().satisfies(message -> {
            assertThat(message.path("monsterHp").asInt()).isZero();
            assertThat(message.path("monsterDead").asBoolean()).isTrue();
        });
    }

    @Test
    void staleOrDuplicateTurnCannotBecomeNextTurnDamage() {
        startBattle(100);

        submitDamage(host, 1, 10);
        submitDamage(host, 1, 90);
        submitDamage(guest, 1, 0);
        submitDamage(host, 1, 90);
        submitDamage(host, 2, 0);
        submitDamage(guest, 2, 0);

        List<JsonNode> resolves = host.messages("resolve");
        assertThat(resolves).hasSize(2);
        assertThat(resolves).allSatisfy(message -> assertThat(message.path("monsterHp").asInt()).isEqualTo(90));
        assertThat(host.messages("turnRejected")).hasSize(1);
    }

    @Test
    void lethalResolveContainsBattleEndWithoutSeparateRaceMessage() {
        startBattle(10);

        submitDamage(host, 1, 10);
        submitDamage(guest, 1, 0);

        assertThat(host.messages("resolve")).singleElement().satisfies(message -> {
            assertThat(message.path("turnId").asInt()).isEqualTo(1);
            assertThat(message.path("battleEnd").asBoolean()).isTrue();
            assertThat(message.path("nodeId").asInt()).isEqualTo(1);
        });
        assertThat(host.messages("battleEnd")).isEmpty();
    }

    private void startBattle(int hp) {
        var node = mapper.createObjectNode()
                .put("nodeId", 1)
                .put("isBattle", true)
                .put("monsterHp", hp)
                .put("attackInterval", 3);
        room.onMapSelect(host.session, node);
        host.clearMessages();
        guest.clearMessages();
    }

    private void submitDamage(TestPlayer player, int turnId, int damage) {
        var turn = mapper.createObjectNode().put("turnId", turnId).put("damage", damage);
        room.onTurnReady(player.session, turn);
        var done = mapper.createObjectNode().put("nodeId", 1).put("turnId", turnId).put("gridWidth", 11).put("gridHeight", 21);
        var cells = done.putArray("grid");
        for (int i = 0; i < 231; i++) cells.add(0);
        room.onPatternDone(host.session, done);
        room.onPatternDone(guest.session, done);
    }
}
