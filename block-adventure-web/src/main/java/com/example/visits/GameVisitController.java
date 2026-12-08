package com.example.visits;

import jakarta.servlet.http.HttpServletRequest;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.PostMapping;
import org.springframework.web.bind.annotation.RequestBody;
import org.springframework.web.bind.annotation.RestController;

import java.io.IOException;
import java.sql.SQLException;
import java.util.regex.Pattern;

@RestController
class GameVisitController {
    private static final Logger log = LoggerFactory.getLogger(GameVisitController.class);
    private static final Pattern SESSION_ID = Pattern.compile("[a-f0-9]{32}");

    record Visit(String sessionId, String event) {}

    private final GameVisitStore store;
    private final VisitLocation location;

    GameVisitController(GameVisitStore store, VisitLocation location) {
        this.store = store;
        this.location = location;
    }

    @PostMapping(path = "/api/game-visits", consumes = MediaType.APPLICATION_JSON_VALUE)
    ResponseEntity<Void> record(@RequestBody Visit visit, HttpServletRequest request) {
        if (visit.sessionId() == null || !SESSION_ID.matcher(visit.sessionId()).matches()
                || visit.event() == null) return ResponseEntity.badRequest().build();
        GameVisitStore.Event event;
        try {
            event = GameVisitStore.Event.valueOf(visit.event());
        } catch (IllegalArgumentException e) {
            return ResponseEntity.badRequest().build();
        }

        try {
            // The server is reached directly via router port forwarding.
            String clientIp = request.getRemoteAddr();
            store.record(visit.sessionId(), event, clientIp, location.find(clientIp));
            return ResponseEntity.noContent().build();
        } catch (IOException | SQLException e) {
            log.warn("Could not record game visit: {}", e.getMessage());
            return ResponseEntity.status(503).build();
        }
    }
}
