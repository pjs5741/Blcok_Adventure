mergeInto(LibraryManager.library, {
  CoopChatShow: function (x, y, width, height, limit) {
    var canvas = Module.canvas;
    if (!canvas || document.fullscreenElement === canvas) return 0;

    var input = document.createElement('input');
    input.type = 'text';
    input.maxLength = limit;
    input.placeholder = '메시지 입력';
    input.setAttribute('aria-label', '협동 채팅 메시지');
    input.autocomplete = 'off';
    input.style.cssText = 'position:fixed;z-index:10000;box-sizing:border-box;padding:0 8px;' +
      'border:1px solid #6686a6;border-radius:2px;background:#deeaf6;color:#101f31;font-family:sans-serif;';

    var state = { input: input, composing: false, canvas: canvas };
    state.resize = function () {
      var rect = canvas.getBoundingClientRect();
      input.style.left = (rect.left + x * rect.width) + 'px';
      input.style.top = (rect.top + y * rect.height) + 'px';
      input.style.width = (width * rect.width) + 'px';
      input.style.height = (height * rect.height) + 'px';
      input.style.fontSize = Math.max(16, height * rect.height * 0.57) + 'px';
    };
    state.fullscreen = function () {
      if (document.fullscreenElement === canvas) {
        SendMessage('CoopBattleChat', 'OnChatCancelled');
      } else {
        (document.fullscreenElement || document.body).appendChild(input);
        state.resize();
      }
    };
    state.submit = function () {
      if (!state.composing) SendMessage('CoopBattleChat', 'OnChatSubmitted', input.value);
    };
    input.addEventListener('compositionstart', function () { state.composing = true; });
    input.addEventListener('compositionend', function () { state.composing = false; });
    input.addEventListener('keydown', function (event) {
      event.stopPropagation();
      if (state.composing || event.isComposing || event.keyCode === 229) return;
      if (event.key === 'Enter') {
        event.preventDefault();
        state.submit();
      } else if (event.key === 'Escape') {
        event.preventDefault();
        SendMessage('CoopBattleChat', 'OnChatCancelled');
      }
    });
    Module.blockAdventureChat = state;
    (document.fullscreenElement || document.body).appendChild(input);
    state.resize();
    window.addEventListener('resize', state.resize);
    window.addEventListener('scroll', state.resize, true);
    document.addEventListener('fullscreenchange', state.fullscreen);
    input.focus({ preventScroll: true });
    return 1;
  },

  CoopChatSubmit: function () {
    if (Module.blockAdventureChat) Module.blockAdventureChat.submit();
  },

  CoopChatHide: function () {
    var state = Module.blockAdventureChat;
    if (!state) return;
    Module.blockAdventureChat = null;
    window.removeEventListener('resize', state.resize);
    window.removeEventListener('scroll', state.resize, true);
    document.removeEventListener('fullscreenchange', state.fullscreen);
    state.input.remove();
    state.canvas.focus({ preventScroll: true });
  }
});
