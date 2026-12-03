package com.example.coop;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.springframework.web.socket.TextMessage;
import org.springframework.web.socket.WebSocketSession;

import java.io.IOException;
import java.util.ArrayList;
import java.util.List;

import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.doAnswer;
import static org.mockito.Mockito.mock;
import static org.mockito.Mockito.when;

final class TestPlayer {
    private static final ObjectMapper JSON = new ObjectMapper();

    final WebSocketSession session = mock(WebSocketSession.class);
    private final List<JsonNode> received = new ArrayList<>();

    TestPlayer(String id) throws IOException {
        when(session.getId()).thenReturn(id);
        when(session.isOpen()).thenReturn(true);
        doAnswer(call -> {
            String payload = call.getArgument(0, TextMessage.class).getPayload();
            received.add(JSON.readTree(payload));
            return null;
        }).when(session).sendMessage(any());
    }

    List<JsonNode> messages(String type) {
        return received.stream().filter(message -> message.path("type").asText().equals(type)).toList();
    }

    void clearMessages() {
        received.clear();
    }
}
