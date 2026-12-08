package com.example.visits;

import com.maxmind.db.Reader;
import jakarta.annotation.PreDestroy;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.core.io.Resource;
import org.springframework.stereotype.Component;

import java.io.IOException;
import java.net.InetAddress;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.util.List;
import java.util.Map;
import java.util.zip.GZIPInputStream;

@Component
class VisitLocation {
    private static final Logger log = LoggerFactory.getLogger(VisitLocation.class);
    private static final Region UNKNOWN = new Region(null, null);

    record Region(String country, String subdivision) {}

    private final Reader reader;

    VisitLocation(@Value("${game.visits.geo-db:}") String override,
                  @Value("${game.visits.db:./data/visits.db}") String databasePath,
                  @Value("classpath:geo/dbip-city-lite-2026-12.mmdb.gz") Resource bundled) {
        Reader database = null;
        try {
            if (!override.isBlank()) {
                database = new Reader(Path.of(override).toFile());
            } else if (bundled.exists()) {
                Path directory = Path.of(databasePath).toAbsolutePath().getParent();
                database = new Reader(unpack(bundled, directory).toFile());
            }
        } catch (IOException e) {
            log.warn("Could not open game visits location database: {}", e.getMessage());
        }
        reader = database;
    }

    private static Path unpack(Resource bundled, Path directory) throws IOException {
        String name = bundled.getFilename().replaceFirst("\\.gz$", "");
        Path database = directory.resolve(name);
        if (Files.isRegularFile(database)) return database;

        Files.createDirectories(directory);
        Path temp = Files.createTempFile(directory, "visit-geo-", ".part");
        try {
            try (var stream = bundled.getInputStream(); var compressed = new GZIPInputStream(stream)) {
                Files.copy(compressed, temp, StandardCopyOption.REPLACE_EXISTING);
            }
            return Files.move(temp, database, StandardCopyOption.ATOMIC_MOVE);
        } finally {
            Files.deleteIfExists(temp);
        }
    }

    Region find(String remoteAddress) {
        if (reader == null) return UNKNOWN;
        try {
            InetAddress ip = InetAddress.getByName(remoteAddress);
            if (ip.isAnyLocalAddress() || ip.isLoopbackAddress() || ip.isSiteLocalAddress()
                    || ip.isLinkLocalAddress() || ip.isMulticastAddress()) return UNKNOWN;

            Map<?, ?> result = reader.get(ip, Map.class);
            if (result == null || !(result.get("country") instanceof Map<?, ?> countryRecord)) return UNKNOWN;
            String country = (String) countryRecord.get("iso_code");
            if (!(result.get("subdivisions") instanceof List<?> subdivisions) || subdivisions.isEmpty()
                    || !(subdivisions.get(0) instanceof Map<?, ?> subdivision)) return new Region(country, null);
            if (country != null && subdivision.get("iso_code") instanceof String code)
                return new Region(country, country + "-" + code);
            if (subdivision.get("names") instanceof Map<?, ?> names) {
                String name = (String) names.get("ko");
                return new Region(country, name != null ? name : (String) names.get("en"));
            }
            return new Region(country, null);
        } catch (IOException e) {
            // The visit can still be counted without a location.
            return UNKNOWN;
        }
    }

    @PreDestroy
    void close() throws IOException {
        if (reader != null) reader.close();
    }
}
