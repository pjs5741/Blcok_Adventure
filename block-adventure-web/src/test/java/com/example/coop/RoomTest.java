package com.example.coop;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.junit.jupiter.api.Test;
import org.springframework.web.socket.TextMessage;
import org.springframework.web.socket.WebSocketSession;

import java.util.ArrayList;
import java.util.List;

import static org.assertj.core.api.Assertions.assertThat;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.doAnswer;
import static org.mockito.Mockito.mock;
import static org.mockito.Mockito.when;

class RoomTest {

    private final ObjectMapper mapper = new ObjectMapper();

    @Test
    void negativeDamageCannotHealMonster() throws Exception {
        SessionProbe host = session("host");
        SessionProbe guest = session("guest");
        Room room = new Room("P1", host.session, "P1", new WebSocketMessenger(mapper));
        room.addGuest(guest.session, "P2");

        room.setReady(host.session, true);
        room.setReady(guest.session, true);
        room.startByHost(host.session);
        room.onNodeDone(host.session);
        room.onNodeDone(guest.session);
        room.onMapSelect(host.session, json("""
                {"nodeId":1,"isBattle":true,"monsterHp":100,"attackInterval":3}
                """));

        host.payloads.clear();
        room.onTurnReady(host.session, json("{\"damage\":-50,\"grid\":[]}"));
        room.onTurnReady(guest.session, json("{\"damage\":0,\"grid\":[]}"));

        assertThat(host.messages())
                .filteredOn(n -> n.path("type").asText().equals("resolve"))
                .singleElement()
                .satisfies(n -> assertThat(n.path("monsterHp").asInt()).isEqualTo(100));

        room.close(host.session);
    }

    @Test
    void overflowingCombinedDamageStillKillsMonster() throws Exception {
        SessionProbe host = session("host");
        SessionProbe guest = session("guest");
        Room room = new Room("P1", host.session, "P1", new WebSocketMessenger(mapper));
        room.addGuest(guest.session, "P2");
        room.setReady(host.session, true);
        room.setReady(guest.session, true);
        room.startByHost(host.session);
        room.onNodeDone(host.session);
        room.onNodeDone(guest.session);
        room.onMapSelect(host.session, json("{\"nodeId\":1,\"isBattle\":true,\"monsterHp\":100}"));

        host.payloads.clear();
        room.onTurnReady(host.session, json("{\"damage\":2147483647}"));
        room.onTurnReady(guest.session, json("{\"damage\":2147483647}"));

        assertThat(host.messages())
                .anyMatch(n -> n.path("type").asText().equals("resolve")
                        && n.path("monsterHp").asInt() == 0
                        && n.path("monsterDead").asBoolean());

        room.close(host.session);
    }

    private JsonNode json(String value) throws Exception {
        return mapper.readTree(value);
    }

    private SessionProbe session(String id) throws Exception {
        WebSocketSession session = mock(WebSocketSession.class);
        List<String> payloads = new ArrayList<>();
        when(session.getId()).thenReturn(id);
        when(session.isOpen()).thenReturn(true);
        doAnswer(invocation -> {
            payloads.add(invocation.getArgument(0, TextMessage.class).getPayload());
            return null;
        }).when(session).sendMessage(any());
        return new SessionProbe(session, payloads);
    }

    private record SessionProbe(WebSocketSession session, List<String> payloads) {
        List<JsonNode> messages() {
            return payloads.stream().map(payload -> {
                try {
                    return new ObjectMapper().readTree(payload);
                } catch (Exception e) {
                    throw new AssertionError(e);
                }
            }).toList();
        }
    }
}
