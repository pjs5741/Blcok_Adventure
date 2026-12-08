package com.example.visits;

import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.io.TempDir;
import org.springframework.http.MediaType;
import org.springframework.test.web.servlet.setup.MockMvcBuilders;

import java.nio.file.Path;
import java.sql.DriverManager;

import static org.assertj.core.api.Assertions.assertThat;
import static org.mockito.Mockito.mock;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

class GameVisitTest {
    @TempDir Path temp;

    @Test
    void eventsCanArriveOutOfOrderAndAreCountedOnceWithOnlyTheConnectionRegion() throws Exception {
        var database = temp.resolve("data/visits.db");
        java.nio.file.Files.createDirectories(database.getParent());
        try (var connection = DriverManager.getConnection("jdbc:sqlite:" + database);
             var statement = connection.createStatement()) {
            statement.executeUpdate("""
                    CREATE TABLE game_visits (
                        session_id TEXT PRIMARY KEY, title_viewed_at INTEGER,
                        first_block_at INTEGER, country TEXT, subdivision TEXT
                    )
                    """);
            statement.executeUpdate("INSERT INTO game_visits VALUES ('legacy', 1, NULL, 'DE', NULL)");
        }
        var location = mock(VisitLocation.class);
        when(location.find("8.8.8.8")).thenReturn(new VisitLocation.Region("KR", "KR-11"));
        var mvc = MockMvcBuilders.standaloneSetup(new GameVisitController(
                new GameVisitStore(database.toString()), location)).build();

        for (String event : new String[]{"FIRST_BLOCK_PLACED", "TITLE_VIEWED", "FIRST_BLOCK_PLACED"}) {
            mvc.perform(post("/api/game-visits")
                    .contentType(MediaType.APPLICATION_JSON)
                    .with(request -> {
                        request.setRemoteAddr("8.8.8.8");
                        return request;
                    })
                    .header("X-Forwarded-For", "1.1.1.1")
                    .content("""
                            {"sessionId":"aabbccddeeff00112233445566778899","event":"%s"}
                            """.formatted(event)))
                    .andExpect(status().isNoContent());
        }

        try (var connection = DriverManager.getConnection("jdbc:sqlite:" + database);
             var statement = connection.createStatement();
             var rows = statement.executeQuery("SELECT * FROM game_visits ORDER BY session_id")) {
            assertThat(rows.next()).isTrue();
            assertThat(rows.getLong("title_viewed_at")).isPositive();
            assertThat(rows.getLong("first_block_at")).isPositive();
            assertThat(rows.getString("country")).isEqualTo("KR");
            assertThat(rows.getString("subdivision")).isEqualTo("KR-11");
            assertThat(rows.getString("ip_address")).isEqualTo("8.8.8.8");
            assertThat(rows.next()).isTrue();
            assertThat(rows.getString("session_id")).isEqualTo("legacy");
            assertThat(rows.getString("country")).isEqualTo("DE");
            assertThat(rows.getString("ip_address")).isNull();
            assertThat(rows.next()).isFalse();
        }
    }
}
