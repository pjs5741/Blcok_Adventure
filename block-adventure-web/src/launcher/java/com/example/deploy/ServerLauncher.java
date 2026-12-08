package com.example.deploy;

import java.io.IOException;
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.nio.channels.FileChannel;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.nio.file.StandardOpenOption;
import java.security.DigestInputStream;
import java.security.MessageDigest;
import java.time.Duration;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HexFormat;
import java.util.concurrent.TimeUnit;

public final class ServerLauncher {
    private static final URI DEFAULT_SOURCE = URI.create(
            "https://github.com/pjs5741/Blcok_Adventure/releases/download/auto-deploy/");
    private static final Path STATE = Path.of(".block-adventure-deploy");
    private static final Path ACTIVE = STATE.resolve("active");
    private static final Path EXISTING = Path.of("block-adventure-web-1.1.0.jar");

    private final HttpClient http = HttpClient.newBuilder().connectTimeout(Duration.ofSeconds(8))
            .followRedirects(HttpClient.Redirect.NORMAL).build();
    private final URI source = URI.create(System.getProperty("block.deploy.source", DEFAULT_SOURCE.toString()));
    private final URI health;
    private final String[] serverArgs;
    private volatile Process server;
    private String current;
    private String rejected;

    private ServerLauncher(String[] args) {
        serverArgs = args;
        String port = Arrays.stream(args).filter(arg -> arg.startsWith("--server.port="))
                .map(arg -> arg.substring("--server.port=".length())).reduce((a, b) -> b)
                .orElseGet(() -> System.getenv().getOrDefault("SERVER_PORT", "8888"));
        health = URI.create("http://127.0.0.1:" + Integer.parseInt(port) + "/api/health");
    }

    public static void main(String[] args) throws Exception {
        Files.createDirectories(STATE);
        try (var lockFile = FileChannel.open(STATE.resolve("launcher.lock"),
                StandardOpenOption.CREATE, StandardOpenOption.WRITE);
             var lock = lockFile.tryLock()) {
            if (lock == null) throw new IllegalStateException("The deployment launcher is already running in this folder");
            var launcher = new ServerLauncher(args);
            Runtime.getRuntime().addShutdownHook(new Thread(() -> launcher.stop()));
            launcher.run();
        }
    }

    private void run() throws Exception {
        if (Files.isRegularFile(ACTIVE)) {
            String saved = Files.readString(ACTIVE).strip();
            if (isSha(saved) && Files.isRegularFile(jar(saved))) current = saved;
        }

        while (true) {
            if (server == null || !server.isAlive()) {
                try {
                    start(current == null ? EXISTING : jar(current));
                } catch (IOException e) {
                    System.err.println("Server start: " + e.getMessage());
                }
            }
            try {
                update();
            } catch (IOException e) {
                System.err.println("Deployment check: " + e.getMessage());
            }
            Thread.sleep(Math.max(1, Long.getLong("block.deploy.pollSeconds", 60)) * 1000);
        }
    }

    private void update() throws IOException, InterruptedException {
        var marker = http.send(request(source.resolve("server.sha256"), 15), HttpResponse.BodyHandlers.ofString());
        if (marker.statusCode() != 200) throw new IOException("update manifest returned HTTP " + marker.statusCode());
        String next = marker.body().strip();
        if (!isSha(next)) throw new IOException("invalid update checksum");
        if (next.equals(current) || next.equals(rejected)) return;

        Path candidate = jar(next);
        Path downloaded = Files.createTempFile(STATE, "download-", ".jar");
        try {
            var response = http.send(request(source.resolve("server.jar"), 240),
                    HttpResponse.BodyHandlers.ofFile(downloaded, StandardOpenOption.WRITE,
                            StandardOpenOption.TRUNCATE_EXISTING));
            if (response.statusCode() != 200 || !next.equals(sha256(downloaded)))
                throw new IOException("download could not be verified");
            Files.move(downloaded, candidate, StandardCopyOption.REPLACE_EXISTING);
        } finally {
            Files.deleteIfExists(downloaded);
        }

        String previous = current;
        stop();
        try {
            start(candidate);
            Path markerTemp = STATE.resolve("active.new");
            Files.writeString(markerTemp, next);
            Files.move(markerTemp, ACTIVE, StandardCopyOption.REPLACE_EXISTING, StandardCopyOption.ATOMIC_MOVE);
            current = next;
        } catch (IOException e) {
            rejected = next;
            stop();
            start(previous == null ? EXISTING : jar(previous));
            throw new IOException("rejected new build: " + e.getMessage(), e);
        }
        if (previous != null) Files.deleteIfExists(jar(previous));
        System.out.println("Deployed " + current.substring(0, 12));
    }

    private void start(Path target) throws IOException, InterruptedException {
        if (!Files.isRegularFile(target)) return;
        if (healthy()) throw new IOException("server port is already in use; stop the previous server first");
        String executable = System.getProperty("os.name").startsWith("Windows") ? "java.exe" : "java";
        var command = new ArrayList<>(Arrays.asList(Path.of(System.getProperty("java.home"), "bin", executable).toString(),
                "-jar", target.toString()));
        command.addAll(Arrays.asList(serverArgs));
        server = new ProcessBuilder(command).inheritIO().start();
        long deadline = System.nanoTime() + Duration.ofSeconds(45).toNanos();
        while (server.isAlive() && System.nanoTime() < deadline) {
            if (healthy()) return;
            Thread.sleep(500);
        }
        stop();
        throw new IOException(target + " did not become healthy");
    }

    private boolean healthy() throws InterruptedException {
        try {
            return http.send(request(health, 2), HttpResponse.BodyHandlers.discarding()).statusCode() == 200;
        } catch (IOException e) {
            return false;
        }
    }

    private synchronized void stop() {
        Process child = server;
        if (child == null) return;
        child.destroy();
        try {
            if (!child.waitFor(12, TimeUnit.SECONDS)) {
                child.destroyForcibly();
                child.waitFor();
            }
        } catch (InterruptedException e) {
            child.destroyForcibly();
            Thread.currentThread().interrupt();
        }
        server = null;
    }

    private static boolean isSha(String value) {
        return value.matches("[0-9a-f]{64}");
    }

    private static Path jar(String sha) {
        return STATE.resolve(sha + ".jar");
    }

    private static HttpRequest request(URI uri, long seconds) {
        return HttpRequest.newBuilder(uri).timeout(Duration.ofSeconds(seconds)).GET().build();
    }

    private static String sha256(Path file) throws IOException {
        try {
            var digest = MessageDigest.getInstance("SHA-256");
            try (var input = new DigestInputStream(Files.newInputStream(file), digest)) {
                input.transferTo(java.io.OutputStream.nullOutputStream());
            }
            return HexFormat.of().formatHex(digest.digest());
        } catch (java.security.NoSuchAlgorithmException e) {
            throw new AssertionError(e);
        }
    }
}
