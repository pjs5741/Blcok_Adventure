package com.example.visits;

import org.springframework.beans.factory.annotation.Value;
import org.springframework.stereotype.Component;
import org.sqlite.SQLiteDataSource;

import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.sql.Connection;
import java.sql.SQLException;
import java.sql.Types;
import java.time.Instant;

@Component
class GameVisitStore {
    enum Event { TITLE_VIEWED, FIRST_BLOCK_PLACED }

    private final Path databasePath;
    private final SQLiteDataSource dataSource = new SQLiteDataSource();
    private boolean initialized;

    GameVisitStore(@Value("${game.visits.db:./data/visits.db}") String databasePath) {
        this.databasePath = Path.of(databasePath).toAbsolutePath();
        dataSource.setUrl("jdbc:sqlite:" + this.databasePath);
    }

    synchronized void record(String sessionId, Event event, String clientIp, VisitLocation.Region region)
            throws IOException, SQLException {
        if (!initialized) Files.createDirectories(databasePath.getParent());
        try (var connection = dataSource.getConnection()) {
            initialize(connection);
            try (var statement = connection.prepareStatement("""
                    INSERT INTO game_visits (session_id, title_viewed_at, first_block_at, country, subdivision, ip_address)
                    VALUES (?, ?, ?, ?, ?, ?)
                    ON CONFLICT(session_id) DO UPDATE SET
                        title_viewed_at = COALESCE(game_visits.title_viewed_at, excluded.title_viewed_at),
                        first_block_at = COALESCE(game_visits.first_block_at, excluded.first_block_at),
                        ip_address = COALESCE(game_visits.ip_address, excluded.ip_address),
                        country = CASE WHEN game_visits.ip_address IS NULL THEN excluded.country ELSE game_visits.country END,
                        subdivision = CASE
                            WHEN game_visits.ip_address IS NULL THEN excluded.subdivision
                            ELSE game_visits.subdivision END
                    """)) {
                long now = Instant.now().getEpochSecond();
                statement.setString(1, sessionId);
                if (event == Event.TITLE_VIEWED) {
                    statement.setLong(2, now);
                    statement.setNull(3, Types.INTEGER);
                } else {
                    statement.setNull(2, Types.INTEGER);
                    statement.setLong(3, now);
                }
                statement.setString(4, region.country());
                statement.setString(5, region.subdivision());
                statement.setString(6, clientIp);
                statement.executeUpdate();
            }
        }
    }

    private void initialize(Connection connection) throws SQLException {
        if (initialized) return;
        try (var statement = connection.createStatement()) {
            statement.executeUpdate("""
                    CREATE TABLE IF NOT EXISTS game_visits (
                        session_id TEXT PRIMARY KEY,
                        title_viewed_at INTEGER,
                        first_block_at INTEGER,
                        country TEXT,
                        subdivision TEXT,
                        ip_address TEXT
                    )
                    """);
            boolean needsIpColumn;
            try (var columns = statement.executeQuery(
                    "SELECT 1 FROM pragma_table_info('game_visits') WHERE name = 'ip_address'")) {
                needsIpColumn = !columns.next();
            }
            if (needsIpColumn) statement.executeUpdate("ALTER TABLE game_visits ADD COLUMN ip_address TEXT");
        }
        initialized = true;
    }
}
