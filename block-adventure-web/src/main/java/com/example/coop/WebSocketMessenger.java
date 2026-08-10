package com.example.coop;

import com.fasterxml.jackson.databind.ObjectMapper;
import org.springframework.stereotype.Component;
import org.springframework.web.socket.TextMessage;
import org.springframework.web.socket.WebSocketSession;

import java.io.IOException;
import java.util.Map;

@Component
public class WebSocketMessenger {

    private final ObjectMapper mapper;

    public WebSocketMessenger(ObjectMapper mapper) {
        this.mapper = mapper;
    }

    public boolean send(WebSocketSession session, Map<String, Object> message) {
        if (session == null || !session.isOpen()) return false;
        try {
            // StandardWebSocketSession은 동시에 여러 스레드가 sendMessage를 호출해도 안전하지 않다.
            synchronized (session) {
                if (!session.isOpen()) return false;
                session.sendMessage(new TextMessage(mapper.writeValueAsString(message)));
            }
            return true;
        } catch (IOException | RuntimeException e) {
            return false;
        }
    }
}
