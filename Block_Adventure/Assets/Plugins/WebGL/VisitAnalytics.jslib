mergeInto(LibraryManager.library, {
  $GameVisit: {
    id: null,
    sent: {},

    getId: function () {
      if (GameVisit.id) return GameVisit.id;
      var key = "block-adventure.visit-id";
      try {
        GameVisit.id = sessionStorage.getItem(key);
        if (/^[a-f0-9]{32}$/.test(GameVisit.id)) return GameVisit.id;
      } catch (_) {
        // Storage can be blocked. Keep the ID in memory for this page.
      }
      // getRandomValues also works when the game is served over plain HTTP.
      var bytes = crypto.getRandomValues(new Uint8Array(16));
      GameVisit.id = Array.from(bytes, function (byte) {
        return byte.toString(16).padStart(2, "0");
      }).join("");
      try {
        sessionStorage.setItem(key, GameVisit.id);
      } catch (_) {
        // The in-memory ID is sufficient for both events.
      }
      return GameVisit.id;
    }
  },

  ReportGameVisit__deps: ["$GameVisit"],
  ReportGameVisit: function (eventPtr) {
    var gameEvent = UTF8ToString(eventPtr);
    if (GameVisit.sent[gameEvent]) return;
    GameVisit.sent[gameEvent] = true;
    try {
      fetch("/api/game-visits", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ sessionId: GameVisit.getId(), event: gameEvent }),
        keepalive: true
      }).then(function (response) {
        if (!response.ok) delete GameVisit.sent[gameEvent];
      }).catch(function () {
        delete GameVisit.sent[gameEvent];
      });
    } catch (_) {
      delete GameVisit.sent[gameEvent];
    }
  }
});
