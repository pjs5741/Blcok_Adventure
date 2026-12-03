// 2026-07-01 WebGL용 브라우저 WebSocket 브리지. Unity WebGL은 C# 네이티브 소켓이 안 되므로 브라우저 WebSocket을 사용.
// 수신/상태는 SendMessage로 Unity GameObject "CoopClient"의 메서드를 호출해 전달.
mergeInto(LibraryManager.library, {
  CoopConnect: function (urlPtr) {
    var url = UTF8ToString(urlPtr);
    try {
      if (window.coopWs) {
        window.coopWs.onopen = window.coopWs.onmessage = window.coopWs.onclose = window.coopWs.onerror = null;
        try { window.coopWs.close(); } catch (e) {}
      }
      var ws = new WebSocket(url);
      window.coopWs = ws;
      ws.onopen    = function ()  { if (window.coopWs === ws) SendMessage('CoopClient', 'OnSocketOpen'); };
      ws.onmessage = function (e) { if (window.coopWs === ws) SendMessage('CoopClient', 'OnSocketMessage', e.data); };
      ws.onclose   = function ()  { if (window.coopWs === ws) { window.coopWs = null; SendMessage('CoopClient', 'OnSocketClose'); } };
      ws.onerror   = function ()  { if (window.coopWs === ws) SendMessage('CoopClient', 'OnSocketClose'); };
    } catch (err) {
      SendMessage('CoopClient', 'OnSocketClose');
    }
  },

  CoopSend: function (msgPtr) {
    var msg = UTF8ToString(msgPtr);
    if (window.coopWs && window.coopWs.readyState === 1) window.coopWs.send(msg);
  },

  CoopClose: function () {
    if (window.coopWs) {
      window.coopWs.onopen = window.coopWs.onmessage = window.coopWs.onclose = window.coopWs.onerror = null;
      try { window.coopWs.close(); } catch (e) {}
      window.coopWs = null;
    }
  }
});
