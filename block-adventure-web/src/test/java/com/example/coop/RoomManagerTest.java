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
import static org.mockito.Mockito.mock;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.when;

class RoomManagerTest {

    private final ObjectMapper mapper = new ObjectMapper();
    private final RoomManager manager = new RoomManager(new WebSocketMessenger(mapper));

    @Test
    void leavingPlayerClosesRoomAndReleasesPartnerToLobby() throws Exception {
        SessionProbe host = session("host-session");
        SessionProbe guest = session("guest-session");
        manager.register(host.session);
        manager.register(guest.session);

        manager.handle(host.session, json("{\"type\":\"createRoom\"}"));
        manager.handle(guest.session, json("{\"type\":\"joinRoom\",\"roomId\":\"P1\"}"));
        manager.handle(host.session, json("{\"type\":\"leaveRoom\"}"));

        assertThat(guest.messages())
                .anyMatch(n -> n.path("type").asText().equals("partnerLeft"))
                .anyMatch(n -> n.path("type").asText().equals("lobby"));

        manager.handle(guest.session, json("{\"type\":\"createRoom\"}"));

        assertThat(guest.messages())
                .anyMatch(n -> n.path("type").asText().equals("roomJoined")
                        && n.path("roomId").asText().equals("P2")
                        && n.path("youAreHost").asBoolean());
    }

    private JsonNode json(String value) throws Exception {
        return mapper.readTree(value);
    }

    private SessionProbe session(String id) throws Exception {
        WebSocketSession session = mock(WebSocketSession.class);
        List<String> payloads = new ArrayList<>();
        when(session.getId()).thenReturn(id);
        when(session.isOpen()).thenReturn(true);
        verify(session, org.mockito.Mockito.never()).sendMessage(any());
        org.mockito.Mockito.doAnswer(invocation -> {
            payloads.add(invocation.getArgument(0, TextMessage.class).getPayload());
            return null;
        }).when(session).sendMessage(any());
        return new SessionProbe(session, payloads);
    }

    private record SessionProbe(WebSocketSession session, List<String> payloads) {
        List<JsonNode> messages() {
            ObjectMapper mapper = new ObjectMapper();
            return payloads.stream().map(payload -> {
                try {
                    return mapper.readTree(payload);
                } catch (Exception e) {
                    throw new AssertionError(e);
                }
            }).toList();
        }
    }
}
